namespace AdCodicem.Pdf.Documents;

/// <summary>The largest size that fits the visible part of the page drawn on (<see cref="PdfStampSize.FitPage"/>).</summary>
public sealed record PdfFittedStampSize : PdfStampSize
{
    internal PdfFittedStampSize()
    {
    }
}
