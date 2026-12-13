namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontMetricsMissing"/>: every font gives the metrics its kind requires.
/// </summary>
/// <remarks>
/// A simple font lacks <c>/FirstChar</c>, <c>/LastChar</c> or <c>/Widths</c>, or, but for a Type 3 font, <c>/FontDescriptor</c>; or a CIDFont lacks <c>/FontDescriptor</c> (ISO 32000-1, Tables 111, 112 and 117). The standard 14 fonts of <c>/Subtype /Type1</c> are spared, as ISO 32000-1 spares them. Readers take the widths from the program, or guess them, and read the text as meant: a warning (ADR 45). The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontMetricsMissingRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontMetricsMissing;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.MetricsMissing;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Give the font its /FirstChar, /LastChar, /Widths and /FontDescriptor.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
