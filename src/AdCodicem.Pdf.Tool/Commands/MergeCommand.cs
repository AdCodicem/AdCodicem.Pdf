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

    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The file to write; it may be one of the parts.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", null, null, "Merge a certified part even though its certification is voided.");
    private static readonly ToolOption Plan =
        new("--plan", null, "PLAN", "A JSON file giving the parts and the assembly's policies (adpdf-merge-plan-1.json).");

    /// <inheritdoc/>
    public string Name => "merge";

    /// <inheritdoc/>
    public string Summary => "Make one document of several, each whole or some of its pages.";

    /// <inheritdoc/>
    public string Synopsis => "merge -o OUT [--plan PLAN] IN[:PAGES]...";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, Plan, AllowInvalidating, ToolOption.NoLimits, ToolOption.Json];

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
        var unbounded = arguments.Has(ToolOption.NoLimits.Name);
        var inputs = plan?.Parts ?? ArgumentParts(arguments.Positionals);

        // The assembler refuses a base past the last part as it writes: named here, before any part is read.
        if (plan is not null && plan.Options.BasePart >= inputs.Count)
        {
            throw new ToolUsageException($"{plan.Path}: basePart is {plan.Options.BasePart}, past the {inputs.Count} part{(inputs.Count == 1 ? "" : "s")} merged.");
        }

        // So it does an order of fronts and backs, for any other number of parts than two.
        if (plan?.Options.PageOrder.Kind == PdfPageOrderKind.Duplex && inputs.Count != 2)
        {
            throw new ToolUsageException($"{plan.Path}: pageOrder is duplex, which takes two parts, the fronts then the backs, and {inputs.Count} {(inputs.Count == 1 ? "is" : "are")} merged.");
        }

        var parts = new List<PdfAssemblyPart>(inputs.Count);

        foreach (var (path, options) in inputs)
        {
            if (options.Pages is { } pages)
            {
                Check(path, pages, unbounded);
            }

            parts.Add(PdfAssemblyPart.FromFile(path, options));
        }

        var allowInvalidating = arguments.Has(AllowInvalidating.Name) || plan?.AllowInvalidatingSignatures == true;
        var assembler = Assembler((plan?.Options ?? new PdfAssemblyOptions()) with
        {
            ReaderOptions = DocumentOpener.ReaderOptions(unbounded),
            SaveOptions = new PdfSaveOptions { AllowInvalidatingSignatures = allowInvalidating },
        }, plan);
        var analyzed = Analyze(assembler, parts, cancellationToken);

        // The assembler refuses explicit ranges past the last page as it writes, once the pages are counted: named here first.
        if (plan?.Options.PageLabels is { Kind: PdfPageLabelPlanKind.Explicit, Labels.Ranges: [.., var last] } && (int)last.StartIndex >= analyzed.PageCount)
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

        var file = new OutputFile(output, beside: true);
        PdfOperationReport report;
        long bytes;

        try
        {
            (report, bytes) = Write(assembler, analyzed, file, cancellationToken);
        }
        catch
        {
            file.Discard();
            throw;
        }

        file.Commit();
        var result = new MergeResult(analyzed, bytes, report);

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(result, WriteJson);
        }
        else
        {
            var noun = analyzed.Parts.Count == 1 ? "part" : "parts";
            console.Out.WriteLine($"Merged {analyzed.Parts.Count} {noun} into {output.Printable()}: {analyzed.PageCount} pages, {bytes} bytes.");
            console.Out.WriteCountsByCode(report);
        }

        return ToolExitCode.Success;
    }

    /// <summary>The parts the command line names, each with the library's default options.</summary>
    private static List<MergePlanPart> ArgumentParts(IReadOnlyList<string> arguments)
    {
        var parts = new List<MergePlanPart>(arguments.Count);

        foreach (var argument in arguments)
        {
            var (path, pages) = Split(argument);
            parts.Add(new MergePlanPart(path, new PdfAssemblyPartOptions { Pages = pages }));
        }

        return parts;
    }

    /// <summary>
    /// Splits <c>IN:PAGES</c>: an argument that names a file as it stands is the whole file, so that a path holding a colon —
    /// <c>C:\case\a.pdf</c> — is read as a path; otherwise the text after the longest start that names a file gives the pages,
    /// or, where none does, after the first colon a selection follows, so that the refusal names the file.
    /// </summary>
    /// <exception cref="ToolUsageException">What follows a file is no selection.</exception>
    internal static (string Path, PdfPageSelection? Pages) Split(string argument)
    {
        if (File.Exists(argument))
        {
            return (argument, null);
        }

        for (var colon = argument.LastIndexOf(':'); colon > 0; colon = argument.LastIndexOf(':', colon - 1))
        {
            if (colon < argument.Length - 1 && File.Exists(argument[..colon]))
            {
                return (argument[..colon], PageSelections.Parse(argument[(colon + 1)..]));
            }
        }

        for (var colon = argument.IndexOf(':', StringComparison.Ordinal); colon >= 0; colon = argument.IndexOf(':', colon + 1))
        {
            if (colon > 0 && PdfPageSelection.TryParse(argument[(colon + 1)..], out var pages))
            {
                return (argument[..colon], pages);
            }
        }

        return (argument, null);
    }

    /// <summary>
    /// Checks <paramref name="pages"/> against the file at <paramref name="path"/>, so that pages it lacks, or named twice, are
    /// refused as the command line's fault. The file is opened for that alone, and closed before the next: one part open at a
    /// time.
    /// </summary>
    private void Check(string path, PdfPageSelection pages, bool unbounded)
    {
        using var document = opener.Open(path, allowEncrypted: false, unbounded);

        if (document.Pages.Count == 0)
        {
            throw new ToolInputException($"{path}: the document has no page to take.");
        }

        try
        {
            _ = pages.ResolveIn(document, refuseRepeats: true);
        }
        catch (ToolUsageException exception)
        {
            throw new ToolUsageException($"{path}: {exception.Message}");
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

    private static IPdfAssemblyPlan Analyze(IPdfAssembler assembler, List<PdfAssemblyPart> parts, CancellationToken cancellationToken)
    {
        try
        {
            return assembler.Analyze(parts, cancellationToken: cancellationToken);
        }
        catch (PdfEncryptedException exception)
        {
            throw new ToolInputException($"{exception.Message} A part cannot be encrypted until M16.", exception);
        }
        // A part its signature policy refuses is refused by the plan, before a byte is written: the refusal's own exit code.
        catch (Exception exception) when (exception is (PdfException and not PdfSignatureInvalidationException) or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new ToolInputException(exception is PdfException library ? ToolApplication.ForTheTool(library) : exception.Message, exception);
        }
    }

    private static (PdfOperationReport Report, long Bytes) Write(IPdfAssembler assembler, IPdfAssemblyPlan plan, OutputFile file, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(file.WritePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var report = assembler.Write(plan, stream, cancellationToken: cancellationToken);
            return (report, stream.Length);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{file.Output}: {exception.Message}", exception);
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, MergeResult result)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteStartArray("parts");

        foreach (var part in result.Plan.Parts)
        {
            writer.WriteStartObject();
            writer.WriteNumber("sourcePages", part.SourcePageCount);
            writer.WriteNumber("pages", part.PageCount);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("pages", result.Plan.PageCount);
        writer.WriteNumber("bytesWritten", result.BytesWritten);
        writer.WriteOperationEntries("report", result.Report);
        writer.WriteOperationDiagnostics("diagnostics", result.Report);
        writer.WriteNumber("suppressedDiagnostics", result.Report.SuppressedCount);
        writer.WriteEndObject();
    }

    private sealed record MergeResult(IPdfAssemblyPlan Plan, long BytesWritten, PdfOperationReport Report);
}
