namespace AdCodicem.Pdf.Documents;

/// <summary>A box left as it is (<see cref="PdfBoxChange.Keep"/>).</summary>
public sealed record PdfKeptBox : PdfBoxChange
{
    internal PdfKeptBox()
    {
    }
}
