namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.MetadataDateMalformed"/>: every value the Arlington PDF Model types as a date is one, in
/// a form readers accept.
/// </summary>
/// <remarks>
/// <para>
/// The model types about seventy keys as a date alone — the document information's <c>/CreationDate</c> and
/// <c>/ModDate</c>, an annotation's <c>/CreationDate</c>, a signature's <c>/M</c>, an embedded file's dates,
/// <c>/LastModified</c> — each a string ISO 32000-1 writes <c>D:YYYYMMDDHHmmSSOHH'mm</c> (7.9.4). A string read so is
/// judged by what poppler's parser reads (<see cref="DateSyntax"/>), which checks no field's range and ignores what follows
/// the fields: what it refuses is a string no field reads from, words or nothing. A key the model also allows any text
/// string, as an annotation's <c>/M</c>, is not judged. The values judged are those the Arlington walk types, as the
/// other rules of the model are (<see cref="ArlingtonWalk"/>).
/// </para>
/// <para>
/// A reader shows no date, or a wrong one: the file reads as written otherwise, a warning (ADR 45). One finding per type
/// and key, at the first occurrence in walk order. An encrypted document's dates are ciphertext before M16, and not
/// judged.
/// </para>
/// </remarks>
internal sealed class DateMalformedRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.MetadataDateMalformed;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        foreach (var finding in context.Arlington.DatesMalformed)
        {
            context.Report(this, finding.Location, finding.Message, ArlingtonText.Remedy(ArlingtonWalk.Rule.DateMalformed));
        }
    }
}
