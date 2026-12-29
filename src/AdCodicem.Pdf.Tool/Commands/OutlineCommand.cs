using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf outline FILE export|import</c>: M07's outline as a value — a document's bookmarks written as the JSON
/// <c>outline-1.json</c> describes, and put back from it.
/// </summary>
internal sealed class OutlineCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows; the outline itself follows <c>outline-1.json</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-outline-1.json";

    /// <summary>
    /// The longest JSON read without <c>--no-limits</c>, which holds it whole: an outline of a book is some hundred kilobytes, and
    /// the million items <see cref="PdfOutlineJsonOptions.MaxItems"/> allows take some 64 bytes each.
    /// </summary>
    internal const int MaxLength = 64 * 1024 * 1024;

    private const string Remedy = " Run with --no-limits to read past it, for a file you trust.";

    // What PdfOutline.ToJson indents: past it, the indentation outweighs what it says.
    private const int IndentedDepth = 16;
    private const int IndentedCount = 10_000;

    /// <summary>The bounds of the JSON under <c>--no-limits</c>: none.</summary>
    internal static readonly PdfOutlineJsonOptions Unbounded = new() { MaxDepth = int.MaxValue, MaxItems = int.MaxValue, MaxTitleLength = int.MaxValue };

    private static readonly ToolOption Output =
        new("--output", "import: the PDF file to write, which may be FILE; export: the JSON file to write, the standard output by default.", "OUT", "-o");
    private static readonly ToolOption Incremental = new("--incremental", "import: save as an incremental update, which leaves the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "import: write the edit even where it voids a signature.");

    private static readonly ToolOption NoLimits =
        ToolOption.NoLimits with { Description = "Read without the reader's limits, nor those of the JSON's length, depth, items and titles, for files you trust." };

    /// <inheritdoc/>
    public string Name => "outline";

    /// <inheritdoc/>
    public string Summary => "Export a document's bookmarks as JSON, or replace them from it.";

    /// <inheritdoc/>
    public string Synopsis => "outline FILE export [-o OUT] | import JSON -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.OverwriteBut("import: FILE needs no asking, JSON is never replaced; export: FILE is never replaced"), Incremental, AllowInvalidating, NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var positionals = arguments.Positionals;

        if (positionals.Count < 2)
        {
            throw new ToolUsageException(positionals.Count == 0
                ? "Missing arguments: FILE, then the action."
                : "Missing argument: the action, export or import.");
        }

        var expected = positionals[1] switch
        {
            "export" => 2,
            "import" => 3,
            _ => throw new ToolUsageException($"Unknown action '{positionals[1].Printable()}': export or import."),
        };

        if (positionals.Count > expected)
        {
            throw new ToolUsageException($"Unexpected argument '{positionals[expected].Printable()}'.");
        }

        if (expected == 2)
        {
            foreach (var option in (ToolOption[])[Incremental, AllowInvalidating])
            {
                if (arguments.Has(option.Name))
                {
                    throw new ToolUsageException($"Option '{option.Name}' goes with import only.");
                }
            }

            return Export(positionals[0], arguments, console);
        }

        return positionals.Count == expected
            ? Import(positionals[0], positionals[2], arguments, console, cancellationToken)
            : throw new ToolUsageException("Missing argument: the JSON file to import.");
    }

    private ToolExitCode Export(string input, ToolArguments arguments, ToolConsole console)
    {
        var output = arguments.Value(Output.Name);

        if (output is null && arguments.Has(OutputFile.Overwrite.Name))
        {
            throw new ToolUsageException($"Option '{OutputFile.Overwrite.Name}' goes with {Output.Name} only.");
        }

        // The JSON of a PDF's bookmarks is no edit of it: written over it, the document would be lost.
        if (output is not null && OutputFile.SameFile(input, output))
        {
            throw new ToolUsageException($"{output}: is the document itself, which the JSON of its bookmarks would replace.");
        }

        using var file = output is null ? null : OutputFile.For(output, arguments, console);
        using var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name));
        var outline = document.Outline;
        var labels = document.Pages.Labels;

        if (file is null)
        {
            console.Out.Flush();
            WriteOutline(console.OutputStream, outline, labels);

            // The standard output is the outline alone, to be piped: what the reader met goes beside it.
            console.Error.WriteDiagnosticLines(document.Diagnostics);
            return ToolExitCode.Success;
        }

        var bytes = file.Write(stream =>
        {
            WriteOutline(stream, outline, labels);
            return stream.Length;
        });
        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((outline, bytes, document.Diagnostics), static (writer, state) =>
            {
                WriteHead(writer, "export", state.outline);
                writer.WriteNumber("bytesWritten", state.bytes);
                writer.WriteDiagnostics("diagnostics", state.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            console.Out.WriteLine($"Exported {Count(outline)} into {file.Output.Printable()}: {bytes} bytes.");
            console.Out.WriteDiagnosticLines(document.Diagnostics);
        }

        return ToolExitCode.Success;
    }

    private ToolExitCode Import(string input, string json, ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var output = arguments.Required(Output);

        if (OutputFile.SameFile(json, output))
        {
            throw new ToolUsageException($"{output}: is the JSON to import, which the document would replace.");
        }

        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var (outline, read) = ReadOutline(json, unbounded);
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var file = OutputFile.For(output, arguments, console, input);
        PdfSaveResult saved;

        using (var document = opener.Open(input, allowEncrypted: false, unbounded))
        {
            try
            {
                document.SetOutline(outline);
            }
            catch (ArgumentException exception)
            {
                throw new ToolUsageException($"{json}: {exception.WithoutParameter()}");
            }
            catch (InvalidOperationException exception)
            {
                throw new ToolInputException($"{input}: {exception.Message} Run adpdf repair first, with --mode rebuild where the default repair is not enough.", exception);
            }

            saved = DocumentSaver.Save(document, file, options, input, cancellationToken);
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((outline, read, saved), static (writer, state) =>
            {
                WriteHead(writer, "import", state.outline);
                writer.WriteString("mode", state.saved.Mode.ToCamelCase());
                writer.WriteString("version", state.saved.Version.Value);
                writer.WriteNumber("bytesWritten", state.saved.BytesWritten);
                writer.WriteOperationEntries("report", state.read.Entries.Concat(state.saved.Report.Entries));
                writer.WriteDiagnostics("diagnostics", state.saved.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            var mode = saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
            console.Out.WriteLine($"Imported {Count(outline)} into {output.Printable()}: {mode}, {saved.BytesWritten} bytes.");
            console.Out.WriteCountsByCode([read, saved.Report]);
        }

        return ToolExitCode.Success;
    }

    private static (PdfOutline Outline, PdfOperationReport Report) ReadOutline(string path, bool unbounded)
    {
        ReadOnlyMemory<byte> bytes;

        try
        {
            using var file = File.OpenRead(path);
            bytes = MergePlan.ReadAll(file, path, unbounded ? Array.MaxLength - 1 : MaxLength, "outline", unbounded ? "" : Remedy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            throw new ToolInputException($"{path}: {exception.Message}", exception);
        }

        try
        {
            var outline = PdfOutline.FromJson(bytes.Span, out var report, unbounded ? Unbounded : PdfOutlineJsonOptions.Default);
            return (outline, report);
        }
        catch (JsonException exception)
        {
            // A bound's refusal names the property that lifts it, an option of the library's: the tool's stands in its place.
            var property = exception.Message.LastIndexOf($", {nameof(PdfOutlineJsonOptions)}.", StringComparison.Ordinal);
            var message = property < 0 ? exception.Message : $"{exception.Message.AsSpan(0, property)}.{Remedy}";
            throw new ToolUsageException($"{path.Printable()}: {message.Printable()}");
        }
    }

    /// <summary>Writes the outline as <see cref="PdfOutline.ToJson"/> gives it, to a stream rather than a string, and a line feed.</summary>
    private static void WriteOutline(Stream stream, PdfOutline outline, PdfPageLabels? labels)
    {
        var options = ToolConsole.JsonOptions with
        {
            Indented = outline.Depth <= IndentedDepth && outline.Count <= IndentedCount,
        };

        using (var writer = new Utf8JsonWriter(stream, options))
        {
            outline.WriteJson(writer, labels);
        }

        stream.WriteByte((byte)'\n');
        stream.Flush();
    }

    private static void WriteHead(Utf8JsonWriter writer, string action, PdfOutline outline)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("action", action);
        writer.WriteNumber("items", outline.Count);
        writer.WriteNumber("depth", outline.Depth);
    }

    private static string Count(PdfOutline outline) => outline.Count switch
    {
        0 => "no bookmark",
        1 => "1 bookmark",
        _ => $"{outline.Count} bookmarks, {outline.Depth} {(outline.Depth == 1 ? "level" : "levels")} deep,",
    };
}
