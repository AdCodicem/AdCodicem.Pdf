using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf bates IN... -o DIR</c>: numbers the pages of a set of documents, one after the other, through <see cref="IPdfStamper.Number"/>. The
/// files, and the map of their numbers, are all written or none is.
/// </summary>
internal sealed class BatesCommand(IDocumentOpener opener, Func<PdfStampOptions, IPdfStamper> stampers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-bates-1.json";

    private static readonly ToolOption Output = new("--output", "The folder to write the files in, each under its own name; made if missing.", "DIR", "-o");
    private static readonly ToolOption Overwrite = new(OutputFile.Overwrite.Name, "Replace the files that exist, the inputs too where DIR is their folder.");
    private static readonly ToolOption Prefix = new("--prefix", "The text before each number; may be empty.", "TEXT") { TakesEmpty = true };
    private static readonly ToolOption Digits = new("--digits", "How many digits a number has, zeros before it: 1 to 19. One that needs more has more.", "N");
    private static readonly ToolOption Start = new("--start", "The first page's number; 1 by default.", "N");
    private static readonly ToolOption Position = new("--position", "Where the numbers stand, as stamp's --position says; bottom-right by default.", "PLACE");
    private static readonly ToolOption Barcode = new("--barcode", "Also put each number in a code above it: a barcode specification without its data, as in code128 or \"qr?width=40\".", "SPEC");
    private static readonly ToolOption Map = new("--map", "Also write which numbers each file was given, as JSON.", "MAP");
    private static readonly ToolOption Labels = new("--labels", "Make the numbers the pages' labels too, which a reader shows and searches by.");
    private static readonly ToolOption RemoveBrokenClaims = new("--remove-broken-claims", "Number a document whose PDF/A or PDF/UA conformance the numbers break, and take the claim out.");
    private static readonly ToolOption RefuseReplacement = new("--refuse-replacement", "Refuse a document that has Bates numbers of this tool's or this library's, instead of replacing them.");
    private static readonly ToolOption Incremental = new("--incremental", "Save each as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating = new("--allow-invalidating-signatures", "Write the numbers even where they void a signature.");

    /// <inheritdoc/>
    public string Name => "bates";

    /// <inheritdoc/>
    public string Summary => "Number the pages of a set of documents, one number a page.";

    /// <inheritdoc/>
    public string Synopsis => "bates IN... -o DIR --prefix TEXT --digits N";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, Overwrite, Prefix, Digits, Start, Position, Barcode, Map, Labels, RemoveBrokenClaims, RefuseReplacement, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var inputs = arguments.Positionals.Count > 0 ? arguments.Positionals : throw new ToolUsageException("Missing argument: IN, one file at least.");
        var folder = arguments.Required(Output);
        _ = arguments.Required(Prefix);
        _ = arguments.Required(Digits);
        var numbering = NumberingOf(arguments);
        var next = arguments.Made(Start, "1", static text => PdfBatesNumber.Create(Whole<long>(text)));
        numbering = arguments.Value(Barcode.Name) is { } code ? BarcodeMarks.Numbered(numbering, code, Barcode, next) : numbering;
        var outputs = OutputsOf(inputs, folder);
        var map = arguments.Value(Map.Name);
        CheckMap(map, inputs, outputs);

        var stamper = stampers(new PdfStampOptions
        {
            Conformance = arguments.Has(RemoveBrokenClaims.Name) ? PdfConformancePolicy.RemoveBrokenClaims : PdfConformancePolicy.RefuseConformanceLoss,
            ReplacesMarks = !arguments.Has(RefuseReplacement.Name),
        });
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var set = new OutputSet(folder);
        set.MakeFolder();

        // The map too, where it goes beside the documents.
        set.RefuseOneName(map is not null && OutputFile.SameFile(Path.GetDirectoryName(Path.GetFullPath(map)) ?? map, folder) ? [.. inputs, map] : inputs);

        // Every place is looked at before a document is read: a refusal after hundreds would cost as many saves.
        var files = new ReplacedOutput[outputs.Length];

        for (var at = 0; at < files.Length; at++)
        {
            set.Add(files[at] = OutputFile.Placed(outputs[at], arguments));
        }

        var mapFile = map is null ? null : OutputFile.For(map, arguments, console);

        if (mapFile is not null)
        {
            set.Add(mapFile);
        }

        var numbered = new List<NumberedFile>(files.Length);

        foreach (var (file, input) in files.Zip(inputs))
        {
            using var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));
            DocumentOpener.RequirePages(document, input);
            var (range, saved) = Number(stamper, document, numbering, next, file, options, input, cancellationToken);
            numbered.Add(new NumberedFile(input, file.Output, document.Pages.Count, range, saved));
            next = range.Next;
        }

        if (mapFile is not null)
        {
            var written = new PdfBatesMap(numbered.Select(static file => new PdfBatesMapEntry(Path.GetFileName(file.Output), file.Range))).ToJson();
            _ = mapFile.Write(stream =>
            {
                stream.Write(Encoding.UTF8.GetBytes(written));
                return true;
            });
        }

        set.Commit(console.Error);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(numbered, WriteJson);
        }
        else
        {
            WriteText(console.Out, numbered, folder);
        }

        return ToolExitCode.Success;
    }

    private static PdfBatesNumbering NumberingOf(ToolArguments arguments)
    {
        var numbering = new PdfBatesNumbering { PageLabels = arguments.Has(Labels.Name) ? PdfBatesPageLabels.Mirror : PdfBatesPageLabels.Keep };
        numbering = arguments.Made(Prefix, string.Empty, text => numbering with { Prefix = text });
        numbering = arguments.Made(Digits, string.Empty, text => numbering with { Digits = Whole<int>(text) });
        return arguments.Value(Position.Name) is { } place ? numbering with { Place = MarkPlaces.Named(place, Position) } : numbering;
    }

    private static T Whole<T>(string text)
        where T : struct, IBinaryInteger<T> =>
        T.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : throw new ArgumentException("It is no whole number, or too large a one.");

    /// <summary>Gives where each of <paramref name="inputs"/> goes in <paramref name="folder"/>: under its own name.</summary>
    private static string[] OutputsOf(IReadOnlyList<string> inputs, string folder)
    {
        var outputs = new string[inputs.Count];

        for (var at = 0; at < outputs.Length; at++)
        {
            var name = Path.GetFileName(inputs[at]);

            // A blank name is one Windows does not have, and the map refuses.
            outputs[at] = string.IsNullOrWhiteSpace(name) || name is "." or ".." ? throw new ToolUsageException($"{inputs[at]}: names no file.") : Path.Combine(folder, name);
        }

        return outputs;
    }

    private static void CheckMap(string? map, IReadOnlyList<string> inputs, string[] outputs)
    {
        if (map is null)
        {
            return;
        }

        ReplacedOutput.RefuseFolder(map);

        foreach (var file in (ReadOnlySpan<string>)[.. inputs, .. outputs])
        {
            if (OutputFile.SameFile(file, map))
            {
                throw new ToolUsageException($"{map}: is one of the documents; name another file after {Map.Name}.");
            }
        }
    }

    /// <summary>Numbers <paramref name="document"/> and writes it, what stops either naming <paramref name="input"/>: one of many.</summary>
    private static (PdfBatesRange Range, PdfSaveResult Saved) Number(
        IPdfStamper stamper, IPdfDocument document, PdfBatesNumbering numbering, PdfBatesNumber first, ReplacedOutput file, PdfSaveOptions options, string input, CancellationToken cancellationToken)
    {
        try
        {
            var range = stamper.Number(document, numbering, first);
            return (range, DocumentSaver.Save(document, file, options, input, cancellationToken));
        }
        catch (OverflowException exception)
        {
            throw new ToolUsageException($"{input}: {exception.Message}");
        }
        catch (InvalidOperationException exception)
        {
            throw MarkRefusals.OfReplacement(exception, input) ?? (Exception)new ToolInputException($"{input}: {MarkRefusals.PagesFromOne(exception.Message)}", exception);
        }
        catch (PdfConformanceException exception)
        {
            throw new ToolRefusedException($"{input}: {MarkRefusals.OfClaim(exception)}", exception);
        }
        catch (ToolRefusedException exception)
        {
            throw new ToolRefusedException($"{input}: {exception.Message}", exception) { Remedy = exception.Remedy };
        }
        catch (PdfException exception)
        {
            throw new ToolInputException($"{input}: {ToolApplication.ForTheTool(exception)}", exception);
        }
    }

    private static void WriteText(TextWriter writer, List<NumberedFile> files, string folder)
    {
        var pages = 0L;

        foreach (var file in files)
        {
            pages += file.Range.Count;
            writer.WriteLine($"{file.Input.Printable()}: {file.Range.ToString().Printable()}");
            writer.WriteCountsByCode(file.Saved);
        }

        var last = files[^1].Range;
        writer.WriteLine($"Numbered {pages} {(pages == 1 ? "page" : "pages")} of {files.Count} {(files.Count == 1 ? "file" : "files")} into {folder.Printable()}; next {last.TextOf(last.Next).Printable()}.");
    }

    private static void WriteJson(Utf8JsonWriter writer, List<NumberedFile> files)
    {
        var first = files[0].Range;
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("prefix", first.Prefix);
        writer.WriteNumber("digits", first.Digits);
        writer.WriteStartArray("documents");

        foreach (var (input, output, pages, range, saved) in files)
        {
            writer.WriteStartObject();
            writer.WriteString("input", input);
            writer.WriteString("output", output);
            writer.WriteNumber("pages", pages);
            writer.WriteNumber("first", range.First.Value);

            // Every page of the document is numbered, and it has one.
            writer.WriteNumber("last", range.Last!.Value.Value);
            writer.WriteString("mode", saved.Mode.ToCamelCase());
            writer.WriteString("version", saved.Version.Value);
            writer.WriteNumber("bytesWritten", saved.BytesWritten);
            writer.WriteOperationEntries("report", saved.Report);
            writer.WriteDiagnostics("diagnostics", saved.Diagnostics);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("next", files[^1].Range.Next.Value);
        writer.WriteEndObject();
    }

    /// <summary>A document numbered: where it was read and written, its pages, and the numbers they were given.</summary>
    private sealed record NumberedFile(string Input, string Output, int Pages, PdfBatesRange Range, PdfSaveResult Saved);
}
