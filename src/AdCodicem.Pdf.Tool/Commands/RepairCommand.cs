using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Cli;

/// <summary>
/// <c>adpdf repair IN -o OUT</c>: M05's repair, analyzed and applied, the report written as text or as JSON. The output is
/// written beside its final place and moved into it, so that a failure leaves it as it was; it may be the input.
/// </summary>
internal sealed class RepairCommand(IDocumentOpener opener) : IToolCommand
{
    /// <summary>The schema the JSON follows.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-repair-1.json";

    private static readonly ToolOption Output = new("--output", "The repaired file to write; it may be the input.", "OUT", "-o");
    private static readonly ToolOption Mode = new("--mode", "conservative (the default): an incremental update; rebuild: a full rewrite.", "MODE");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", "Write the repair even where it voids a signature.");

    private static readonly ToolOption NoContent =
        new("--no-content", "Leave out the content rules, which decode the streams and check the changes made after a signature: faster, but neither is reported.");

    /// <inheritdoc/>
    public string Name => "repair";

    /// <inheritdoc/>
    public string Summary => "Repair a damaged file, each change justified by a finding.";

    /// <inheritdoc/>
    public string Synopsis => "repair IN -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, OutputFile.Overwrite, Mode, AllowInvalidating, NoContent, ToolOption.NoLimits, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = arguments.Single("IN");
        var output = arguments.Required(Output);
        var options = new PdfRepairOptions
        {
            Mode = ModeOf(arguments.Value(Mode.Name)),
            AllowInvalidatingSignatures = arguments.Has(AllowInvalidating.Name),
            IncludeContentRules = !arguments.Has(NoContent.Name),
        };

        using var file = OutputFile.For(output, arguments, console, input);
        PdfRepairReport report;

        using (var document = opener.Open(input, allowEncrypted: false, arguments.Has(ToolOption.NoLimits.Name)))
        {
            var repairer = new PdfRepairer(options);
            var plan = repairer.Analyze(document, cancellationToken: cancellationToken);
            report = Apply(repairer, plan, document, input, file, cancellationToken);
        }

        file.Commit();

        if (arguments.Has(ToolOption.Json.Name))
        {
            console.WriteJson(report, WriteJson);
        }
        else
        {
            WriteText(console.Out, report, output);
        }

        return LeavesErrors(report) ? ToolExitCode.Findings : ToolExitCode.Success;
    }

    /// <summary>
    /// Whether the repair left a finding at error severity it counts as a fault (<see cref="PdfRepairReport.LeavesFaults"/>):
    /// one only a rebuild repairs, one that cannot be restored, or one whose remedy was taken out.
    /// </summary>
    internal static bool LeavesErrors(PdfRepairReport report)
    {
        foreach (var exclusion in report.LeftAlone)
        {
            if (exclusion.Finding.Severity == PdfValidationSeverity.Error
                && exclusion.Reason is PdfRepairExclusionReason.NeedsRebuild or PdfRepairExclusionReason.NotRestorable or PdfRepairExclusionReason.RemovedByCaller)
            {
                return true;
            }
        }

        return false;
    }

    private static PdfRepairReport Apply(PdfRepairer repairer, PdfRepairPlan plan, IPdfDocument document, string input, OutputFile file, CancellationToken cancellationToken)
    {
        try
        {
            return file.Write(
                path => repairer.Apply(plan, path, cancellationToken: cancellationToken),
                stream => repairer.Apply(plan, stream, cancellationToken: cancellationToken));
        }
        catch (PdfSignatureInvalidationException exception) when (repairer.Options.Mode == PdfRepairMode.Rebuild)
        {
            throw SignatureRefusals.OfRebuild(exception, document);
        }
        catch (PdfEncryptedException exception)
        {
            throw new ToolInputException($"{input}: the document is encrypted, which this version cannot write back.", exception);
        }
        // A conservative repair, an update, that must number an object of its own where the input names the last number there
        // is: a rebuild numbers the objects again. The tool repairs from no callback, so no other save or read can be running.
        catch (InvalidOperationException exception)
        {
            throw new ToolInputException($"{input}: {exception.Message} Run with --mode rebuild, which numbers the objects again.", exception);
        }
    }

    private static PdfRepairMode ModeOf(string? value) => value switch
    {
        null => PdfRepairMode.Conservative,
        _ when string.Equals(value, "conservative", StringComparison.OrdinalIgnoreCase) => PdfRepairMode.Conservative,
        _ when string.Equals(value, "rebuild", StringComparison.OrdinalIgnoreCase) => PdfRepairMode.Rebuild,
        _ => throw new ToolUsageException($"Unknown mode '{value}': conservative or rebuild."),
    };

    private static void WriteText(TextWriter writer, PdfRepairReport report, string output)
    {
        writer.WriteLine(report.IsEmpty
            ? $"Nothing to repair: {output.Printable()} written as it was ({report.BytesWritten} bytes)."
            : $"Repaired into {output.Printable()}: {report.Mode.ToCamelCase()}, {report.BytesWritten} bytes.");

        if (report.Applied.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Applied:");

            foreach (var remedy in report.Applied)
            {
                writer.WriteLine($"  {remedy.Kind.ToCamelCase(),-24}{remedy.Finding.RuleId}  {remedy.Description.Printable()}");
            }
        }

        if (report.LeftAlone.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Left alone:");

            foreach (var exclusion in report.LeftAlone)
            {
                writer.WriteLine($"  {exclusion.Reason.ToCamelCase(),-24}{exclusion.Finding.RuleId}  {exclusion.Finding.Message.Printable()}");
            }
        }

        if (report.Losses.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Lost:");

            foreach (var loss in report.Losses)
            {
                writer.WriteLine($"  {loss.Kind.ToCamelCase(),-24}{loss.Description.Printable()}");
            }
        }

        if (report.LeavesFaults)
        {
            writer.WriteLine();
            writer.WriteLine("The file still has faults the repair could not mend.");
        }

        if (report.SkippedRuleIds.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine($"Content not checked: {string.Join(", ", report.SkippedRuleIds)} left out; a stream whose data does not decode, and a change made after a signature, are not reported.");
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, PdfRepairReport report)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("mode", report.Mode.ToCamelCase());

        if (report.Revision is { } revision)
        {
            writer.WriteNumber("revision", revision);
        }

        writer.WriteNumber("bytesWritten", report.BytesWritten);
        writer.WriteBoolean("isEmpty", report.IsEmpty);
        writer.WriteBoolean("leavesFaults", report.LeavesFaults);

        writer.WriteStartArray("applied");

        foreach (var remedy in report.Applied)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", remedy.Kind.ToCamelCase());
            writer.WriteString("ruleId", remedy.Finding.RuleId.Value);
            writer.WriteString("severity", remedy.Finding.Severity.ToCamelCase());

            if (remedy.Object is { } id)
            {
                writer.WriteObjectId("object", id);
            }

            if (remedy.Revision is { } remedyRevision)
            {
                writer.WriteNumber("revision", remedyRevision);
            }

            writer.WriteString("description", remedy.Description);

            if (remedy.LossDescription is { } loss)
            {
                writer.WriteString("loss", loss);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("leftAlone");

        foreach (var exclusion in report.LeftAlone)
        {
            writer.WriteStartObject();
            writer.WriteString("reason", exclusion.Reason.ToCamelCase());
            writer.WriteString("ruleId", exclusion.Finding.RuleId.Value);
            writer.WriteString("severity", exclusion.Finding.Severity.ToCamelCase());
            writer.WriteString("message", exclusion.Finding.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("losses");

        foreach (var loss in report.Losses)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", loss.Kind.ToCamelCase());

            if (loss.PageIndex is { } page)
            {
                writer.WriteNumber("pageIndex", page);
            }

            if (loss.Position is { } position)
            {
                writer.WriteNumber("position", position);
            }

            writer.WriteString("description", loss.Description);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("skippedRules");

        foreach (var ruleId in report.SkippedRuleIds)
        {
            writer.WriteStringValue(ruleId.Value);
        }

        writer.WriteEndArray();

        writer.WriteDiagnostics("diagnostics", report.Diagnostics);
        writer.WriteEndObject();
    }
}
