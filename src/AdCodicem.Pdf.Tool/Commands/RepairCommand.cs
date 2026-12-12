using System.Text.Json;
using AdCodicem.Pdf.Diagnostics;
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
    public const string SchemaUri = ToolJson.SchemaBase + "adpdf-repair-1.json";

    private static readonly ToolOption Output = new("--output", "-o", "OUT", "The repaired file to write; it may be the input.");
    private static readonly ToolOption Mode = new("--mode", null, "MODE", "conservative (the default): an incremental update; rebuild: a full rewrite.");
    private static readonly ToolOption AllowInvalidating =
        new("--allow-invalidating-signatures", null, null, "Write the repair even where it voids a signature.");

    /// <inheritdoc/>
    public string Name => "repair";

    /// <inheritdoc/>
    public string Summary => "Repair a damaged file, each change justified by a finding.";

    /// <inheritdoc/>
    public string Synopsis => "repair IN -o OUT";

    /// <inheritdoc/>
    public IReadOnlyList<ToolOption> Options { get; } = [Output, Mode, AllowInvalidating, ToolOption.Json];

    /// <inheritdoc/>
    public ToolExitCode Run(ToolArguments arguments, ToolConsole console, CancellationToken cancellationToken)
    {
        var input = ToolCommandArguments.Single(arguments, "IN");
        var output = ToolCommandArguments.Required(arguments, Output);
        var options = new PdfRepairOptions
        {
            Mode = ModeOf(arguments.Value(Mode.Name)),
            AllowInvalidatingSignatures = arguments.Has(AllowInvalidating.Name),
        };

        // The library will not replace the file a document reads while it holds it open: a repair in place is written
        // beside it, and moved over it once the document is closed.
        var inPlace = SameFile(input, output);
        var target = inPlace ? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!, $".{Path.GetFileName(output)}.{Path.GetRandomFileName()}") : output;
        PdfRepairReport report;

        using (var document = opener.Open(input, allowEncrypted: false))
        {
            var repairer = new PdfRepairer(options);
            var plan = repairer.Analyze(document, cancellationToken: cancellationToken);
            report = Apply(repairer, plan, input, target, cancellationToken);
        }

        if (inPlace)
        {
            Replace(target, output);
        }

        if (arguments.Has(ToolOption.Json.Name))
        {
            ToolJson.Write(console, report, WriteJson);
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

    private static PdfRepairReport Apply(PdfRepairer repairer, PdfRepairPlan plan, string input, string output, CancellationToken cancellationToken)
    {
        try
        {
            return repairer.Apply(plan, output, cancellationToken: cancellationToken);
        }
        catch (PdfEncryptedException exception)
        {
            throw new ToolInputException($"{input}: the document is encrypted, which this version cannot write back.", exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PdfWriteException)
        {
            throw new ToolOutputException($"{output}: {exception.Message}", exception);
        }
    }

    /// <summary>Whether <paramref name="first"/> and <paramref name="second"/> name the same file, as their full paths say.</summary>
    internal static bool SameFile(string first, string second) => string.Equals(
        Path.GetFullPath(first),
        Path.GetFullPath(second),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void Replace(string written, string output)
    {
        try
        {
            File.Move(written, output, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(written);
            throw new ToolOutputException($"{output}: {exception.Message}", exception);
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
            ? $"Nothing to repair: {ToolText.Printable(output)} written as it was ({report.BytesWritten} bytes)."
            : $"Repaired into {ToolText.Printable(output)}: {ToolText.Camel(report.Mode)}, {report.BytesWritten} bytes.");

        if (report.Applied.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Applied:");

            foreach (var remedy in report.Applied)
            {
                writer.WriteLine($"  {ToolText.Camel(remedy.Kind),-24}{remedy.Finding.RuleId}  {ToolText.Printable(remedy.Description)}");
            }
        }

        if (report.LeftAlone.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Left alone:");

            foreach (var exclusion in report.LeftAlone)
            {
                writer.WriteLine($"  {ToolText.Camel(exclusion.Reason),-24}{exclusion.Finding.RuleId}  {ToolText.Printable(exclusion.Finding.Message)}");
            }
        }

        if (report.Losses.Count > 0)
        {
            writer.WriteLine();
            writer.WriteLine("Lost:");

            foreach (var loss in report.Losses)
            {
                writer.WriteLine($"  {ToolText.Camel(loss.Kind),-24}{ToolText.Printable(loss.Description)}");
            }
        }

        if (report.LeavesFaults)
        {
            writer.WriteLine();
            writer.WriteLine("The file still has faults the repair could not mend.");
        }
    }

    private static void WriteJson(Utf8JsonWriter writer, PdfRepairReport report)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);
        writer.WriteString("mode", ToolText.Camel(report.Mode));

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
            writer.WriteString("kind", ToolText.Camel(remedy.Kind));
            writer.WriteString("ruleId", remedy.Finding.RuleId);
            writer.WriteString("severity", ToolText.Camel(remedy.Finding.Severity));

            if (remedy.Object is { } id)
            {
                ToolJsonObjects.WriteObjectId(writer, "object", id);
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
            writer.WriteString("reason", ToolText.Camel(exclusion.Reason));
            writer.WriteString("ruleId", exclusion.Finding.RuleId);
            writer.WriteString("severity", ToolText.Camel(exclusion.Finding.Severity));
            writer.WriteString("message", exclusion.Finding.Message);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("losses");

        foreach (var loss in report.Losses)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", ToolText.Camel(loss.Kind));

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

        ToolJsonObjects.WriteDiagnostics(writer, "diagnostics", report.Diagnostics);
        writer.WriteEndObject();
    }
}
