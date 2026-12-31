using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf flatten FILE -o OUT</c>: draws annotations into the pages they are on (<see cref="IPdfAnnotator.Flatten"/>) and, with <c>--layers</c>, makes
/// the layers content as any other (<see cref="IPdfLayerCollection.Flatten(PdfLayerEvent)"/>).
/// </summary>
internal sealed class FlattenCommand(IDocumentOpener opener, Func<PdfAnnotatorOptions, IPdfAnnotator> annotators) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-flatten-1.json";

    private static readonly ToolOption Output = new("--output", "The file to write, which may be FILE.", "OUT", "-o");
    private static readonly ToolOption As = new("--as", "Which annotations are drawn, by where they are seen: everything, the default, printed or shown.", "MODE");
    private static readonly ToolOption Layers = new("--layers", "Flatten the layers of the document too: what they show is ordinary content, what they hide is gone; as printed with --as printed, else as on a screen.");
    private static readonly ToolOption RemoveBrokenClaims =
        new("--remove-broken-claims", "Draw an annotation without an appearance even where that breaks the PDF/A or PDF/UA conformance the document claims, and take the claim out.");
    private static readonly ToolOption Incremental = new("--incremental", "Save as an incremental update, which leaves in the file what the annotations said, and the signed revisions as they are.");
    private static readonly ToolOption AllowInvalidating = new("--allow-invalidating-signatures", "Write the edit even where it voids a signature.");

    /// <inheritdoc/>
    public string Name => "flatten";

    /// <inheritdoc/>
    public string Summary => "Draw annotations into the pages, and the layers with them, so that nobody can take them out.";

    /// <inheritdoc/>
    public string Synopsis => "flatten FILE -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } =
        [Output, OutputFile.OverwriteBut("FILE needs no asking"), As, Edits.Type, Edits.By, Edits.Pages, Layers, RemoveBrokenClaims, Incremental, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("FILE");
        var output = arguments.Required(Output);
        var mode = arguments.Value(As.Name) switch
        {
            null or "everything" => PdfFlattenMode.Everything,
            "printed" => PdfFlattenMode.AsPrinted,
            "shown" => PdfFlattenMode.AsShown,
            var other => throw new ToolUsageException($"Invalid value '{other.Printable()}' of {As.Name}: everything, printed or shown."),
        };
        var filter = Edits.Taken(arguments);

        if (filter.Subtypes.Contains(PdfAnnotationSubtype.Link))
        {
            throw new ToolUsageException($"Invalid value 'Link' of {Edits.Type.Name}: a link shows nothing to draw; annotations FILE remove takes it out.");
        }

        var options = new PdfFlattenOptions { Mode = mode, Filter = filter, KeepsLayers = !arguments.Has(Layers.Name) };
        using var file = OutputFile.For(output, arguments, console, input);
        FlattenResult result;
        IReadOnlyList<string> unmatched;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            DocumentOpener.RequirePages(document, input);
            LayerCount? layers = null;
            unmatched = Edits.Unmatched(document, filter);
            var flattened = Edits.Edit(document, filter, input, () =>
            {
                // Before: a mark drawn into its page may take the layer made for it along.
                var before = arguments.Has(Layers.Name) ? document.Layers.Count : 0;
                var drawn = annotators(Edits.Annotating(arguments)).Flatten(document, options);

                if (arguments.Has(Layers.Name))
                {
                    var annotations = document.Annotations.Count();
                    document.Layers.Flatten(mode == PdfFlattenMode.AsPrinted ? PdfLayerEvent.Print : PdfLayerEvent.View);
                    layers = new LayerCount(before, document.Layers.Count, annotations - document.Annotations.Count());
                }

                return drawn;
            });
            result = new FlattenResult(flattened, layers, DocumentSaver.Save(document, file, Edits.Saving(arguments), input, cancellationToken));
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            WriteText(console.Out, result, output);
        }

        foreach (var line in unmatched)
        {
            console.Error.WriteLine(line);
        }

        // What was to be fixed may still change: a script that relies on it must not take it for done.
        return result.Layers is { After: > 0 } ? ToolExitCode.Undecided : ToolExitCode.Success;
    }

    private static void WriteText(TextWriter writer, FlattenResult result, string output)
    {
        var layers = result.Layers is { } count ? $" and {Counted(count.Before - count.After, "layer")}" : string.Empty;
        writer.WriteLine($"Flattened {Counted(result.Annotations, "annotation")}{layers} into {output.Printable()}: {result.Saved.ModeInWords}, {result.Saved.BytesWritten} bytes.");

        if (result.Layers is { Annotations: > 0 and var hidden })
        {
            writer.WriteLine($"  {Counted(hidden, "annotation")} not flattened went with the layers that hid {(hidden == 1 ? "it" : "them")}.");
        }

        if (result.Layers is { After: > 0 and var left })
        {
            writer.WriteLine($"  {Counted(left, "layer")} stayed: a page that draws in {(left == 1 ? "it" : "them")} could not be read.");
        }

        writer.WriteCountsByCode(result.Saved);
    }

    private static void WriteJson(Utf8JsonWriter writer, FlattenResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteNumber("flattened", result.Annotations);

        if (result.Layers is { } layers)
        {
            writer.WriteStartObject("layers");
            writer.WriteNumber("before", layers.Before);
            writer.WriteNumber("after", layers.After);
            writer.WriteNumber("annotationsRemoved", layers.Annotations);
            writer.WriteEndObject();
        }

        writer.WriteSaved(result.Saved);
        writer.WriteEndObject();
    }

    private static string Counted(int count, string noun) => count == 0 ? $"no {noun}" : string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");

    /// <summary>What became of the layers.</summary>
    /// <param name="Before">How many the document had.</param>
    /// <param name="After">How many it has.</param>
    /// <param name="Annotations">How many annotations left went with those that hid them, which the library's report does not say.</param>
    private sealed record LayerCount(int Before, int After, int Annotations);

    /// <summary>What a run did.</summary>
    /// <param name="Annotations">How many annotations were drawn into the pages.</param>
    /// <param name="Layers">The layers; null where they were not asked to be flattened.</param>
    /// <param name="Saved">What the save gave.</param>
    private sealed record FlattenResult(int Annotations, LayerCount? Layers, PdfSaveResult Saved);
}
