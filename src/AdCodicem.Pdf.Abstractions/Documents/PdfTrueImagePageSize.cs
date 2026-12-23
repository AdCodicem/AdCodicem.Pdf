namespace AdCodicem.Pdf.Documents;

/// <summary>The image's true size, whatever it is (<see cref="PdfImagePageSize.TrueSize"/>).</summary>
public sealed record PdfTrueImagePageSize : PdfImagePageSize
{
    internal PdfTrueImagePageSize()
    {
    }
}
