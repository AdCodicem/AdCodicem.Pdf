namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamCheckedInPart"/>: reports each stream reachable from the trailer whose data was not decoded whole.
/// </summary>
/// <remarks>
/// A content rule (ADR 57): it decodes stream data, and <see cref="PdfValidatorOptions.IncludeContentRules"/> leaves it out.
/// What it reports is the analysis the content rules share (<see cref="StreamDataCheck"/>), one finding per stream.
/// </remarks>
internal sealed class StreamCheckedInPartRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamCheckedInPart;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public bool ReadsContent => true;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.StreamData.CheckedInPart;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, null);
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
