namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontDescriptorMismatch"/>: every font's descriptor names it as its <c>/BaseFont</c> does.
/// </summary>
/// <remarks>
/// The descriptor's <c>/FontName</c> is not the font's <c>/BaseFont</c>, the subset tag — <c>ABCDEF+</c> — compared with the rest (ISO 32000-1, Table 122): a reader that looks the font up by one name finds another. A Type 3 font, whose descriptor is optional and whose name is its own, is not judged. A warning (ADR 45). The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontDescriptorMismatchRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontDescriptorMismatch;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.DescriptorMismatch;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Write the same name in /BaseFont and the descriptor's /FontName.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
