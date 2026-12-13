namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontEncodingInvalid"/>: every font's <c>/Encoding</c> names an encoding its kind may use, or is well formed.
/// </summary>
/// <remarks>
/// A simple font's <c>/Encoding</c>, or its encoding dictionary's <c>/BaseEncoding</c>, names none of <c>MacRomanEncoding</c>, <c>MacExpertEncoding</c> and <c>WinAnsiEncoding</c>, or its <c>/Differences</c> is not codes followed by names; a Type 0 font's names no predefined CMap and is no embedded CMap (ISO 32000-1, Tables 111, 114 and 121, 9.7.5.2). Readers take the font's own encoding, or guess: a warning (ADR 45). The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontEncodingInvalidRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontEncodingInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.EncodingInvalid;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Name a predefined encoding, or write an encoding dictionary of codes and names.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
