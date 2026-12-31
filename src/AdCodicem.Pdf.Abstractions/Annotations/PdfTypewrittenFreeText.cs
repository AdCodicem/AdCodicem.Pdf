namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// A free text typed on the page, as on a form to be filled by hand (<see cref="PdfFreeTextKind.Typewritten"/>). It looks as a plain one does: a viewer
/// may give its editor another tool.
/// </summary>
public sealed record PdfTypewrittenFreeText : PdfFreeTextKind
{
    internal PdfTypewrittenFreeText()
    {
    }
}
