namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamDataMalformed"/>: reports each stream reachable from the trailer whose data decodes whole but not as its filters write it.
/// </summary>
/// <remarks>
/// A content rule (ADR 57): it decodes stream data, and <see cref="PdfValidatorOptions.IncludeContentRules"/> leaves it out.
/// What it reports is the analysis the content rules share (<see cref="StreamDataCheck"/>), one finding per stream.
/// </remarks>
internal sealed class StreamDataMalformedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamDataMalformed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public bool ReadsContent => true;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.StreamData.Malformed;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Encode the stream's data again with its filters.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
