namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One of the things a stamp is made of, stacked from its top, each in the middle of it: a line of text
/// (<see cref="PdfStampLine"/>), a rule (<see cref="PdfStampRule"/>), a drawing (<see cref="PdfStampDrawing"/>), one for each page (<see cref="PdfStampPerPageDrawing"/>), a
/// page of another document (<see cref="PdfStampPage"/>) or an image (<see cref="PdfStampImage"/>). Immutable.
/// </summary>
public closed record PdfStampElement
{
    private protected PdfStampElement()
    {
    }
}
