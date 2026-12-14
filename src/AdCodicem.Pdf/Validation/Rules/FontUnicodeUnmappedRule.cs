namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontUnicodeUnmapped"/>: says which fonts' text maps to Unicode by no method of ISO 32000-1 9.10.2.
/// </summary>
/// <remarks>
/// No <c>/ToUnicode</c>, and, for a simple font, a <c>/Differences</c> naming a character outside the standard Latin set and the Symbol font (method b — a predefined encoding, or none, maps); for a Type 0 font, neither a predefined CMap other than Identity nor a CIDFont of the Adobe-GB1, -CNS1, -Japan1 or -Korea1 collection (method c). A symbolic simple font's codes name glyphs of its own, which no method maps, and it is left out. Its text cannot be extracted or searched: information. The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontUnicodeUnmappedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontUnicodeUnmapped;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Information;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.UnicodeUnmapped;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, null);
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
