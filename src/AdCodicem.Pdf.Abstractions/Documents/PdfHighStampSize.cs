namespace AdCodicem.Pdf.Documents;

/// <summary>A size given by its height (<see cref="PdfStampSize.High"/>).</summary>
public sealed record PdfHighStampSize : PdfStampSize
{
    internal PdfHighStampSize(PdfLength height) => Height = height;

    /// <summary>Gets the height.</summary>
    public PdfLength Height { get; }
}
