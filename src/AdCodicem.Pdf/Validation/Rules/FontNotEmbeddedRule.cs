namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontNotEmbedded"/>: says which fonts embed no program.
/// </summary>
/// <remarks>
/// A font whose descriptor — a Type 0 font's CIDFont's — holds no <c>/FontFile</c>, <c>/FontFile2</c> or <c>/FontFile3</c>, and whose <c>/BaseFont</c> is not exactly one of the standard 14 names: a reader draws its text with a font of its own, which may look otherwise. Legal, and worth knowing: information. A Type 3 font holds its glyphs, and is never reported. The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontNotEmbeddedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontNotEmbedded;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.NotEmbedded;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, null);
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
