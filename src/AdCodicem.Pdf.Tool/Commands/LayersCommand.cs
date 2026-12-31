using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf layers FILE list|remove</c>: M11's layers — those of a document, with what each shows when it is opened as when it is printed, and one taken
/// out with all it holds.
/// </summary>
internal sealed class LayersCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-layers-1.json";

    /// <summary>The most characters the names of the layers have in all for JSON to give them, without <c>--no-limits</c>.</summary>
    internal const int MaxNames = 16 * 1024 * 1024;

    /// <summary>How many names a refusal lists.</summary>
    private const int ListedNames = 20;

    /// <summary>How much of a name a line shows.</summary>
    private const int ShownLength = 80;

    private static readonly ToolOption Output = new("--output", "remove: the file to write, which may be FILE.", "OUT", "-o");
    private static readonly ToolOption Incremental =
        new("--incremental", "remove: save as an incremental update, which keeps in the file what the layer held, and leaves the signed revisions as they are.");
    private static readonly ToolOption NoLimits =
        ToolOption.NoLimits with { Description = "Read without the reader's limits, nor that of the names list gives as JSON, for a file you trust." };

    private static readonly ToolOption AllowInvalidating = new("--allow-invalidating-signatures", "remove: write the edit even where it voids a signature.");

    /// <summary>What goes with a removal only.</summary>
    private static readonly ToolOption[] OfEdit = [Output, OutputFile.Overwrite, Incremental, AllowInvalidating];

    /// <inheritdoc/>
    public string Name => "layers";

    /// <inheritdoc/>
    public string Summary => "List the layers of a document, or remove one with all it holds.";

    /// <inheritdoc/>
    public string Synopsis => "layers FILE list | remove NAME -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("FILE needs no asking", "remove: replace"), Incremental, AllowInvalidating, NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var positionals = arguments.Positionals;

        if (positionals.Count < 2)
        {
            throw new ToolUsageException(positionals.Count == 0 ? "Missing arguments: FILE, then the action." : "Missing argument: the action, list or remove.");
        }

        var expected = positionals[1] switch
        {
            "list" => 2,
            "remove" => 3,
            _ => throw new ToolUsageException($"Unknown action '{positionals[1].Printable()}': list or remove."),
        };

        if (positionals.Count > expected)
        {
            throw new ToolUsageException($"Unexpected argument '{positionals[expected].Printable()}': {(expected == 2 ? "list takes none" : "one layer is removed at a time, and a name with a space is quoted")}.");
        }

        if (expected == 3)
        {
            return positionals.Count == expected
                ? Remove(positionals[0], positionals[2], arguments, console, cancellationToken)
                : throw new ToolUsageException("Missing argument: the name of the layer to remove, as list shows it.");
        }

        if (Array.Find(OfEdit, option => arguments.Has(option.Name)) is { } stray)
        {
            throw new ToolUsageException($"Option '{stray.Name}' goes with remove only.");
        }

        return List(positionals[0], arguments, console);
    }

    private ToolExitCode List(string input, ToolArguments arguments, ToolConsole console)
    {
        using var document = opener.Open(input, allowEncrypted: false, arguments.Has(NoLimits.Name));
        var layers = document.Layers;
        var listed = new Listed(
            layers,
            layers.VisibilityFor(PdfLayerEvent.View),
            layers.VisibilityFor(PdfLayerEvent.Print),
            layers.VisibilityFor(PdfLayerEvent.Export),
            new HashSet<int>(layers.Default.Locked.Select(static layer => layer.Id.Number), SeededComparer.Instance));

        if (arguments.Has(ToolOption.Json.Name))
        {
            // Many layers may share one long name, which a file holds once and the answer for each: refused before it is begun.
            if (!arguments.Has(NoLimits.Name) && LengthOf(layers) > MaxNames)
            {
                throw new ToolInputException(string.Create(
                    CultureInfo.InvariantCulture, $"{input}: the names of its layers have more than {MaxNames} characters in all. Run with --no-limits to list them whole, for a file you trust, or without --json."));
            }

            console.WriteJson((listed, document.Diagnostics), static (writer, state) =>
            {
                var listed = state.listed;
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", "list");
                writer.WriteStartArray("layers");

                foreach (var layer in listed.Layers)
                {
                    writer.WriteStartObject();
                    writer.WriteString("name", layer.Name);
                    writer.WriteObjectId("object", layer.Id);
                    writer.WriteBoolean("shown", listed.Screen.Shows(layer));
                    writer.WriteBoolean("printed", listed.Paper.Shows(layer));
                    writer.WriteBoolean("exported", listed.Export.Shows(layer));
                    writer.WriteBoolean("locked", listed.Locked.Contains(layer.Id.Number));
                    writer.WriteEndObject();

                    // What was written so far is not held until the end.
                    writer.Flush();
                }

                writer.WriteEndArray();
                writer.WriteDiagnostics("diagnostics", state.Diagnostics);
                writer.WriteEndObject();
            });
            return ToolExitCode.Success;
        }

        var writer = console.Out;
        writer.WriteLine($"{Counted(layers.Count)} in {input.Printable()}{(layers.Count > 0 ? ":" : ".")}");

        foreach (var layer in layers)
        {
            var seen = (listed.Screen.Shows(layer), listed.Paper.Shows(layer)) switch
            {
                (true, true) => "shown and printed",
                (true, false) => "shown, not printed",
                (false, true) => "printed, not shown",
                (false, false) => "hidden",
            };
            writer.WriteLine($"  {Shown(layer.Name)}: {seen}{(listed.Locked.Contains(layer.Id.Number) ? ", locked" : string.Empty)}");
        }

        writer.WriteDiagnosticLines(document.Diagnostics);
        return ToolExitCode.Success;
    }

    private ToolExitCode Remove(string input, string name, ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var output = arguments.Required(Output);
        var options = new PdfSaveOptions
        {
            Mode = arguments.Has(Incremental.Name) ? PdfSaveMode.Incremental : PdfSaveMode.FullRewrite,
            Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures,
        };
        using var file = OutputFile.For(output, arguments, console, input);
        RemoveResult result;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(NoLimits.Name)))
        {
            DocumentOpener.Settle(document);
            var layers = document.Layers;
            var before = layers.Count;

            // Several layers may have one name, as those of the parts of a merge: the user sees one, and has it gone.
            var named = layers.Where(layer => layer.Name == name).Select(static layer => layer.Id.Number).ToHashSet(SeededComparer.Instance);

            if (named.Count == 0)
            {
                throw new ToolUsageException($"{input}: {(NamesIn(layers) is { Length: > 0 } known
                    ? $"no layer is named '{name.Shortened(ShownLength).Printable()}'; the document has: {known}"
                    : $"the document has no layer{(before == 0 ? string.Empty : " with a name")}")}.");
            }

            try
            {
                _ = PdfDocument.Of(document).Layers.RemoveNamed(name);
            }
            catch (InvalidOperationException exception)
            {
                throw new ToolInputException($"{input}: {exception.Message}", exception);
            }

            // One stays, hidden, where a page that could not be read may draw it: the report says which.
            var left = layers.Count(layer => named.Contains(layer.Id.Number));
            result = new RemoveResult(name, named.Count - left, left, before, layers.Count, DocumentSaver.Save(document, file, options, input, cancellationToken));
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, static (writer, result) =>
            {
                writer.WriteStartObject();
                writer.WriteString("$schema", SchemaUri);
                writer.WriteString("action", "remove");
                writer.WriteString("name", result.Name);
                writer.WriteNumber("removed", result.Removed);
                writer.WriteNumber("hidden", result.Hidden);
                writer.WriteStartObject("count");
                writer.WriteNumber("before", result.Before);
                writer.WriteNumber("after", result.After);
                writer.WriteEndObject();
                writer.WriteString("mode", result.Saved.Mode.ToCamelCase());
                writer.WriteString("version", result.Saved.Version.Value);
                writer.WriteNumber("bytesWritten", result.Saved.BytesWritten);
                writer.WriteOperationEntries("report", result.Saved.Report);
                writer.WriteDiagnostics("diagnostics", result.Saved.Diagnostics);
                writer.WriteEndObject();
            });
        }
        else
        {
            var writer = console.Out;
            var mode = result.Saved.Mode == PdfSaveMode.Incremental ? "incremental update" : "full rewrite";
            writer.WriteLine($"Removed {Counted(result.Removed)} named {Shown(name)} from {output.Printable()}: {Counted(result.After)} left, {mode}, {result.Saved.BytesWritten} bytes.");

            if (result.Hidden > 0)
            {
                writer.WriteLine($"  {Counted(result.Hidden)} of that name stayed, hidden: a page that draws in it could not be read.");
            }

            writer.WriteCountsByCode(result.Saved);
        }

        // What was to leave the document may still be in it: a script that relies on it must not take it for done.
        return result.Hidden > 0 ? ToolExitCode.Undecided : ToolExitCode.Success;
    }

    /// <summary>
    /// Gives the first names of the layers as a refusal lists them; empty where none has one. Told apart by what is shown of each: a file may give any number of layers one name
    /// as long as it likes.
    /// </summary>
    private static string NamesIn(IPdfLayerCollection layers)
    {
        var known = new List<string>();
        var isCut = false;
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var layer in layers)
        {
            if (layer.Name.Length == 0 || !seen.Add(Shown(layer.Name)))
            {
                continue;
            }

            if (known.Count == ListedNames)
            {
                known.Add("…");
                break;
            }

            known.Add(Shown(layer.Name));
            isCut |= known[^1] != layer.Name;
        }

        return $"{string.Join(", ", known)}{(isCut && LengthOf(layers) <= MaxNames ? "; list --json gives a name whole" : string.Empty)}";
    }

    /// <summary>How many characters the names of the layers have in all.</summary>
    private static long LengthOf(IPdfLayerCollection layers) => layers.Sum(static layer => (long)layer.Name.Length);

    private static string Shown(string name) => name.Length == 0 ? "(no name)" : name.Shortened(ShownLength).Printable();

    private static string Counted(int count) => count switch
    {
        0 => "no layer",
        1 => "1 layer",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} layers"),
    };

    /// <summary>The layers of a document, and what is shown of them.</summary>
    private sealed record Listed(IPdfLayerCollection Layers, PdfLayerVisibility Screen, PdfLayerVisibility Paper, PdfLayerVisibility Export, HashSet<int> Locked);

    /// <summary>What a removal did.</summary>
    /// <param name="Name">The name given.</param>
    /// <param name="Removed">How many layers of that name are gone.</param>
    /// <param name="Hidden">How many stayed, hidden.</param>
    /// <param name="Before">How many layers the document had.</param>
    /// <param name="After">How many it has.</param>
    /// <param name="Saved">What the save gave.</param>
    private sealed record RemoveResult(string Name, int Removed, int Hidden, int Before, int After, PdfSaveResult Saved);
}
