namespace AdCodicem.Pdf.Documents;

/// <summary>A box taken away (<see cref="PdfBoxChange.Remove"/>).</summary>
public sealed record PdfRemovedBox : PdfBoxChange
{
    internal PdfRemovedBox()
    {
    }
}
