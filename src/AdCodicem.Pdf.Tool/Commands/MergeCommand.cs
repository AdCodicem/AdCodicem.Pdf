using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf merge -o OUT IN[:PAGES]...</c>: M06's assembly service, each part a file and the pages it gives, analyzed and
/// then written to a file beside the output, moved into place once whole. The service is made for the run from
/// <paramref name="assemblers"/>, under the options the command's own give.
/// </summary>
internal sealed class MergeCommand(IDocumentOpener opener, Func<PdfAssemblyOptions, IPdfAssembler> assemblers) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-1.json";

    private static readonly ToolOption Output = new("--output", "The file to write; it may be one of the parts.", "OUT", "-o");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Merge a certified part even though its certification is voided.");
    private static readonly ToolOption Plan =
        new("--plan", "A JSON file giving the parts and the assembly's policies (adpdf-merge-plan-1.json).", "PLAN");

    /// <inheritdoc/>
    public string Name => "merge";

    /// <inheritdoc/>
    public string Summary => "Make one document of several, each whole or some of its pages.";

    /// <inheritdoc/>
    public string Synopsis => "merge -o OUT [--plan PLAN] IN[:PAGES]...";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.OverwriteBut("a part needs no asking, the plan and the packet it names are never replaced"), Plan, AssemblyParts.Links, ToolOption.KeepUnusedResources, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var plan = arguments.Value(Plan.Name) is { } planPath ? MergePlan.Read(planPath) : null;

        if (plan?.Parts is not null && arguments.Positionals.Count > 0)
        {
            throw new ToolUsageException("The plan names its parts: give no IN beside it, or leave parts out of the plan.");
        }

        if (plan?.Parts is null && arguments.Positionals.Count == 0)
        {
            throw new ToolUsageException("Missing argument: IN, one or more.");
        }

        var output = arguments.Required(Output);
        var links = AssemblyParts.LinksOf(arguments);
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var inputs = plan?.Parts ?? AssemblyParts.Named(arguments.Positionals);

        // The assembler refuses a base past the last part as it writes: named here, before any part is read.
        if (plan is not null && plan.Options.BasePart >= inputs.Count)
        {
            throw new ToolUsageException($"{plan.Path}: basePart is {plan.Options.BasePart}, past the {inputs.Count} part{(inputs.Count == 1 ? "" : "s")} merged.");
        }

        // So it does an order of fronts and backs, for any other number of parts than two.
        if (plan?.Options.PageOrder is PdfDuplexPageOrder && inputs.Count != 2)
        {
            throw new ToolUsageException($"{plan.Path}: pageOrder is duplex, which takes two parts, the fronts then the backs, and {inputs.Count} {(inputs.Count == 1 ? "is" : "are")} merged.");
        }

        foreach (var read in (ReadOnlySpan<string?>)[plan?.Path, plan?.MetadataPath])
        {
            if (read is not null && OutputFile.SameFile(read, output))
            {
                throw new ToolUsageException($"{output}: is a file the plan is read from; name another file after -o.");
            }
        }

        using var file = OutputFile.For(output, arguments, console, [.. inputs.Select(part => part.Path)]);
        var parts = AssemblyParts.From(inputs, opener, unbounded);
        var allowInvalidating = arguments.Has(AllowInvalidating.Name) || plan?.AllowInvalidatingSignatures == true;
        var assembler = Assembler((plan?.Options ?? new PdfAssemblyOptions()) with
        {
            PieceLinks = links,
            ReaderOptions = DocumentOpener.ReaderOptions(unbounded),
            SaveOptions = new PdfSaveOptions { Signatures = allowInvalidating ? PdfSignaturePolicy.AllowInvalidatingSignatures : PdfSignaturePolicy.ProtectSignatures, PruneResources = !arguments.Has(ToolOption.KeepUnusedResources.Name) },
        }, plan);
        var analyzed = Analyze(assembler, parts, plan, cancellationToken);

        // The assembler refuses explicit ranges past the last page as it writes, once the pages are counted: named here first.
        if (plan?.Options.PageLabels is PdfExplicitPageLabels { Labels.Ranges: [.., var last] } && (int)last.StartIndex >= analyzed.PageCount)
        {
            throw new ToolUsageException(
                $"{plan.Path}: pageLabels gives a range at startIndex {(int)last.StartIndex}, past the {analyzed.PageCount} page{(analyzed.PageCount == 1 ? "" : "s")} merged.");
        }

        // So it refuses an opening past the last page: named here too, the plan with it.
        if (plan?.Options.OpenAction?.Destination is { } opened && (int)opened.Page >= analyzed.PageCount)
        {
            throw new ToolUsageException(
                $"{plan.Path}: openAction opens at pageIndex {(int)opened.Page}, past the {analyzed.PageCount} page{(analyzed.PageCount == 1 ? "" : "s")} merged.");
        }

        var result = assembler.WriteFile(analyzed, file, cancellationToken);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            console.Out.WriteAssembly("Merged", result, output);
        }

        return ToolExitCode.Success;
    }

    /// <summary>Analyzes <paramref name="parts"/>, a signed one the plan's <c>signedParts</c> refuses named with what the plan can say instead.</summary>
    /// <exception cref="ToolRefusedException">The plan refuses a signed part.</exception>
    private static IPdfAssemblyPlan Analyze(IPdfAssembler assembler, IReadOnlyList<PdfAssemblyPart> parts, MergePlan? plan, CancellationToken cancellationToken)
    {
        try
        {
            return assembler.AnalyzeParts(parts, cancellationToken);
        }
        // A certified part is refused for its permission, by a policy the option lifts.
        catch (PdfSignatureInvalidationException exception) when (plan?.Options.SignedParts == PdfSignedPartPolicy.Refuse && exception.Permission is null)
        {
            throw SignatureRefusals.OfSignedPart(exception, plan.Path);
        }
    }

    /// <summary>
    /// Builds the assembler under <paramref name="options"/>: one refuses, as it is built, a packet the plan's <c>metadata</c>
    /// names that the library cannot edit, refused here naming the file.
    /// </summary>
    private IPdfAssembler Assembler(PdfAssemblyOptions options, MergePlan? plan)
    {
        try
        {
            return assemblers(options);
        }
        catch (ArgumentException exception) when (plan?.MetadataPath is { } packet)
        {
            throw new ToolInputException($"{packet}: {exception.WithoutParameter()}", exception);
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, AssemblyResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteAssembly(result);
        writer.WriteEndObject();
    }
}
