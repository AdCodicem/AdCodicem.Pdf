using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf collate -o OUT IN[:PAGES]...</c>: a merge whose pages are taken from each part in turn, or put back in order from
/// the fronts and the backs of a scan. A merge plan's <c>pageOrder</c> says the same of a merge with its other options.
/// </summary>
internal sealed class CollateCommand(IDocumentOpener opener, Func<PdfAssemblyOptions, IPdfAssembler> assemblers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-collate-1.json";

    private const string PagesPrefix = "pages=";

    private static readonly ToolOption Output = new("--output", "The file to write; it may be one of the parts.", "OUT", "-o");
    private static readonly ToolOption By =
        new("--by", "pages=N, N pages of each part in turn, 1 by default; duplex, the fronts then the backs scanned from the last; or duplex=in-order.", "ORDER");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Collate a certified part even though its certification is voided.");

    /// <inheritdoc/>
    public string Name => "collate";

    /// <inheritdoc/>
    public string Summary => "Make one document of several, their pages interleaved.";

    /// <inheritdoc/>
    public string Synopsis => "collate -o OUT IN[:PAGES]...";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.Overwrite, By, AssemblyParts.Links, ToolOption.KeepUnusedResources, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        if (arguments.Positionals.Count == 0)
        {
            throw new ToolUsageException("Missing argument: IN, one or more.");
        }

        var output = arguments.Required(Output);
        var order = arguments.Value(By.Name) is { } by ? OrderOf(by) : PdfPageOrder.Collate();
        var links = AssemblyParts.LinksOf(arguments);
        var inputs = AssemblyParts.Named(arguments.Positionals);

        // The assembler refuses it as it analyzes: named here, before any part is read.
        if (order is PdfDuplexPageOrder && inputs.Count != 2)
        {
            throw new ToolUsageException($"Option '{By.Name}' is duplex, which takes two parts, the fronts then the backs, and {inputs.Count} {(inputs.Count == 1 ? "is" : "are")} given.");
        }

        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        using var file = OutputFile.For(output, arguments, console, [.. inputs.Select(part => part.Path)]);
        var parts = AssemblyParts.From(inputs, opener, unbounded);
        var assembler = assemblers(new PdfAssemblyOptions
        {
            PageOrder = order,
            PieceLinks = links,
            ReaderOptions = DocumentOpener.ReaderOptions(unbounded),
            SaveOptions = new PdfSaveOptions { Signatures = arguments.Has(AllowInvalidating.Name) ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures, PruneResources = !arguments.Has(ToolOption.KeepUnusedResources.Name) },
        });
        var result = assembler.WriteFile(assembler.AnalyzeParts(parts, cancellationToken), file, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson((order, result), WriteJson);
        }
        else
        {
            console.Out.WriteAssembly("Collated", result, output);
        }

        return ToolExitCode.Success;
    }

    private static PdfPageOrder OrderOf(string value) => value switch
    {
        "duplex" => PdfPageOrder.Duplex(),
        "duplex=in-order" => PdfPageOrder.Duplex(reverseBacks: false),
        _ when value.StartsWith(PagesPrefix, StringComparison.Ordinal)
            && int.TryParse(value.AsSpan(PagesPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var size) && size > 0 => PdfPageOrder.Collate(size),
        _ => throw new ToolUsageException($"Invalid order '{value.Printable()}': pages=N, N from 1, duplex, or duplex=in-order."),
    };

    private static void WriteJson(Utf8JsonWriter writer, (PdfPageOrder Order, AssemblyResult Result) state)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartObject("order");

        // OrderOf gives no sequential order.
        switch (state.Order)
        {
            case PdfCollatedPageOrder collated:
                writer.WriteString("kind", "collate");
                writer.WriteNumber("groupSize", collated.GroupSize);
                break;
            case PdfDuplexPageOrder duplex:
                writer.WriteString("kind", "duplex");
                writer.WriteBoolean("reverseBacks", duplex.ReverseBacks);
                break;
        }

        writer.WriteEndObject();
        writer.WriteAssembly(state.Result);
        writer.WriteEndObject();
    }
}
