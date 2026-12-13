namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.FontSubtypeInvalid"/>: every font's <c>/Subtype</c> names a font a resource dictionary may name.
/// </summary>
/// <remarks>
/// A font without <c>/Subtype</c>, or whose subtype is none of <c>/Type0</c>, <c>/Type1</c>, <c>/MMType1</c>, <c>/Type3</c> and <c>/TrueType</c> — a CIDFont named directly included —: the subtype tells a font's kinds apart, and readers draw its text as they guess (iPRES <c>t02-04-01-005</c>, <c>-006</c>). Such a font is judged by this rule alone. A warning (ADR 45). The fonts judged are those a <c>/Font</c> resource dictionary names wherever the document draws
/// (<see cref="FontCensus"/>), one finding per font, at the font's object, or at the object whose resources write it; the
/// analysis the font rules share reads dictionaries, never a font program (<see cref="FontCheck"/>).
/// </remarks>
internal sealed class FontSubtypeInvalidRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.FontSubtypeInvalid;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.Fonts.SubtypeInvalid;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Give the font the /Subtype of its kind.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
