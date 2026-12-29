namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One of the things a stamp is made of, stacked from its top, each in the middle of it: a line of text
/// (<see cref="PdfStampLine"/>), a rule (<see cref="PdfStampRule"/>) or a drawing
/// (<see cref="PdfStampDrawing"/>). Immutable.
/// </summary>
public closed record PdfStampElement
{
    private protected PdfStampElement()
    {
    }
}
