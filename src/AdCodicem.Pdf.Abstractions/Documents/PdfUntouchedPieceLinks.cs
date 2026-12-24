namespace AdCodicem.Pdf.Documents;

/// <summary>The choice that leaves every link to a file as its part has it (<see cref="PdfPieceLinks.Untouched"/>).</summary>
public sealed record PdfUntouchedPieceLinks : PdfPieceLinks
{
    internal PdfUntouchedPieceLinks()
    {
    }
}
