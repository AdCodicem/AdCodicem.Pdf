namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontWidthsMismatch"/>: every simple font's <c>/Widths</c> holds a width for each code from <c>/FirstChar</c> to <c>/LastChar</c>.
/// </summary>
/// <remarks>
/// Fewer widths leave codes past them without one, which readers take from the descriptor's <c>/MissingWidth</c> or the program; more name no code; a <c>/FirstChar</c> past <c>/LastChar</c> gives none a width (ISO 32000-1, Table 111): a warning (ADR 45). Widths checked against the embedded program's advances are PDF/A's rule, M20's. The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontWidthsMismatchRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontWidthsMismatch;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.WidthsMismatch;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Give /Widths one width for each code from /FirstChar to /LastChar.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
