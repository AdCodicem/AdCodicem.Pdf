namespace AdCodicem.Pdf.Documents;

/// <summary>A size given by its width (<see cref="PdfStampSize.Wide"/>).</summary>
public sealed record PdfWideStampSize : PdfStampSize
{
    internal PdfWideStampSize(double width) => Width = width;

    /// <summary>Gets the width, in points.</summary>
    public double Width { get; }
}
