using System.Buffers;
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

    private static readonly SearchValues<char> RangeCharacters = SearchValues.Create("0123456789z,-");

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

        var parts = new List<PdfAssemblyPart>(inputs.Count);

        foreach (var (path, pages, options) in inputs)
        {
            var given = pages is null ? options : options with { Pages = RangesOf(path, pages, unbounded) };
            parts.Add(PdfAssemblyPart.FromFile(path, given == PdfAssemblyPartOptions.Default ? null : given));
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
            parts.Add(new MergePlanPart(path, pages, PdfAssemblyPartOptions.Default));
        }

        return parts;
    }

    /// <summary>
    /// Splits <c>IN:PAGES</c>: an argument that names a file as it stands is the whole file, so that a path holding a colon —
    /// <c>C:\case\a.pdf</c> — is read as a path; otherwise the text after the last colon, when it is page ranges, gives the
    /// pages.
    /// </summary>
    internal static (string Path, PageRanges? Pages) Split(string argument)
    {
        var colon = argument.LastIndexOf(':');

        if (colon <= 0 || colon == argument.Length - 1 || File.Exists(argument) || !IsRanges(argument.AsSpan(colon + 1)))
        {
            return (argument, null);
        }

        return (argument[..colon], PageRanges.Parse(argument[(colon + 1)..]));
    }

    private static bool IsRanges(ReadOnlySpan<char> text) => !text.ContainsAnyExcept(RangeCharacters);

    /// <summary>
    /// The library's ranges for the pages <paramref name="pages"/> names in the file at <paramref name="path"/>, counted against
    /// its pages: each run of pages that follow one another is one range, so that a range written backward gives one range a
    /// page.
    /// </summary>
    private List<PdfPageRange> RangesOf(string path, PageRanges pages, bool unbounded)
    {
        int count;

        // The file is opened for its page count alone, and closed before the next: one part open at a time.
        using (var document = opener.Open(path, allowEncrypted: false, unbounded))
        {
            count = document.Pages.Count;
        }

        if (count == 0)
        {
            throw new ToolInputException($"{path}: the document has no page to take.");
        }

        IReadOnlyList<int> named;

        try
        {
            named = pages.Resolve(count, refuseRepeats: true);
        }
        catch (ToolUsageException exception)
        {
            throw new ToolUsageException($"{path}: {exception.Message}");
        }

        var ranges = new List<PdfPageRange>();
        var first = named[0];
        var last = first;

        for (var at = 1; at <= named.Count; at++)
        {
            if (at < named.Count && named[at] == last + 1)
            {
                last = named[at];
                continue;
            }

            ranges.Add(new PdfPageRange((PdfPageIndex)first, (PdfPageIndex)last));

            if (at < named.Count)
            {
                first = last = named[at];
            }
        }

        return ranges;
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
            // The tool runs with invariant globalization: the message ends with the parameter's name, as the runtime words it.
            var message = exception.Message.Replace($" (Parameter '{exception.ParamName}')", string.Empty, StringComparison.Ordinal);
            throw new ToolInputException($"{packet}: {message}", exception);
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
