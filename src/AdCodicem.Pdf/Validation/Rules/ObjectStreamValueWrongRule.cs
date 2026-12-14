namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.XRefObjectStreamValueWrong"/>: an object stream's <c>/N</c>, <c>/First</c> and
/// <c>/Length</c> are integers.
/// </summary>
/// <remarks>
/// ISO 32000-1 makes them integers (Tables 5 and 16). One written as a real with no fractional part is read as the
/// integer it equals, as MuPDF, PDFBox and pdf.js read it — qpdf and poppler lose the stream's objects —: a warning
/// (ADR 45). One with a fractional part is another fault: a <c>/N</c> or a <c>/First</c> leaves the stream unreadable,
/// which <see cref="PdfValidationRuleId.XRefObjectStreamBroken"/> reports, and a <c>/Length</c> is recovered through the
/// stream's <c>endstream</c>, which the reader reports and the stream rules of M02's fourth slice are to judge. Each
/// object stream the index places an object in is judged, as it is for
/// <see cref="PdfValidationRuleId.XRefObjectStreamCircular"/>.
/// </remarks>
internal sealed class ObjectStreamValueWrongRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.XRefObjectStreamValueWrong;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var findings = context.ObjectStreams.IntegersWrittenAsReals;

        foreach (var finding in findings)
        {
            context.Report(this, finding.Location, finding.Message, "Write the value as an integer.");
        }

        // What the analysis counted past the room the report had when it was made, which it did not write (#168).
        context.Count(this, findings.Unkept);
    }
}
