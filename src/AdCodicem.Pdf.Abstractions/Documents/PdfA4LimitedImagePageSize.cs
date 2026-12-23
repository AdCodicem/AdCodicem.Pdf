namespace AdCodicem.Pdf.Documents;

/// <summary>The image's true size, scaled down to an A4 sheet where it is larger (<see cref="PdfImagePageSize.TrueSizeUpToA4"/>).</summary>
public sealed record PdfA4LimitedImagePageSize : PdfImagePageSize
{
    internal PdfA4LimitedImagePageSize()
    {
    }
}
