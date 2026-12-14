using System.Text.Json;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Writes a <see cref="PdfValidationReport"/> as the JSON <c>docs/website/static/schemas/validation-report-1.json</c>
/// describes, member by member: no serializer reflects over the report, so that the format is the one the schema gives,
/// whatever the report's members become, and trimming and Native AOT keep it.
/// </summary>
internal static class ValidationReportJson
{
    /// <summary>Where the schema the JSON follows is published, which the JSON names under <c>$schema</c>.</summary>
    public const string SchemaUri = "https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json";

    /// <summary>
    /// The layout <see cref="PdfValidationReport.WriteJson(Stream)"/> writes: indented by two spaces, lines ended by a line
    /// feed, and only what JSON requires escaped — quotes, backslashes and control characters —, so that a message's
    /// apostrophe reads as one. A message quotes the file in printable ASCII alone (<see cref="IO.FileQuote"/>).
    /// </summary>
    public static JsonWriterOptions Options { get; } = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Writes <paramref name="report"/> to <paramref name="writer"/>.</summary>
    public static void Write(PdfValidationReport report, Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("$schema", SchemaUri);

        writer.WriteStartObject("profile");
        writer.WriteString("name", report.ProfileName);
        writer.WriteNumber("version", report.ProfileVersion);
        writer.WriteEndObject();

        writer.WriteStartObject("counts");
        writer.WriteNumber("errors", report.ErrorCount);
        writer.WriteNumber("warnings", report.WarningCount);
        writer.WriteNumber("information", report.InformationCount);
        writer.WriteNumber("suppressed", report.SuppressedCount);
        writer.WriteEndObject();

        WriteRuleIds(writer, "rules", report.ReportingRuleIds);
        WriteRuleIds(writer, "skippedRules", report.SkippedRuleIds);

        writer.WriteStartArray("findings");

        foreach (var finding in report.Findings)
        {
            WriteFinding(writer, finding);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteRuleIds(Utf8JsonWriter writer, string name, IReadOnlyList<PdfValidationRuleId> ids)
    {
        writer.WriteStartArray(name);

        foreach (var id in ids)
        {
            writer.WriteStringValue(id.Value);
        }

        writer.WriteEndArray();
    }

    private static void WriteFinding(Utf8JsonWriter writer, PdfValidationFinding finding)
    {
        writer.WriteStartObject();
        writer.WriteString("ruleId", finding.RuleId.Value);
        writer.WriteString("severity", finding.Severity switch
        {
            PdfValidationSeverity.Error => "error",
            PdfValidationSeverity.Warning => "warning",
            _ => "information",
        });

        writer.WriteStartObject("location");

        if (finding.Location.Object is { } id)
        {
            writer.WriteStartObject("object");
            writer.WriteNumber("number", id.Number);
            writer.WriteNumber("generation", id.Generation);
            writer.WriteEndObject();
        }

        if (finding.Location.Position is { } position)
        {
            writer.WriteNumber("position", position);
        }

        if (finding.Location.PageIndex is { } page)
        {
            writer.WriteNumber("pageIndex", page);
        }

        writer.WriteEndObject();
        writer.WriteString("message", finding.Message);

        if (finding.Remedy is { } remedy)
        {
            writer.WriteString("remedy", remedy);
        }

        writer.WriteEndObject();
    }
}
