namespace AdCodicem.Pdf.Documents;

/// <summary>The order that lists each part's pages after those of the part before it (<see cref="PdfPageOrder.Sequential"/>).</summary>
public sealed record PdfSequentialPageOrder : PdfPageOrder
{
    internal PdfSequentialPageOrder()
    {
    }
}
