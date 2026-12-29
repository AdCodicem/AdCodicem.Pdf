namespace AdCodicem.Pdf.Documents;

/// <summary>A size given by its height (<see cref="PdfStampSize.High"/>).</summary>
public sealed record PdfHighStampSize : PdfStampSize
{
    internal PdfHighStampSize(double height) => Height = height;

    /// <summary>Gets the height, in points.</summary>
    public double Height { get; }
}
