namespace AdCodicem.Pdf.Documents;

/// <summary>A size given by its width (<see cref="PdfStampSize.Wide"/>).</summary>
public sealed record PdfWideStampSize : PdfStampSize
{
    internal PdfWideStampSize(PdfLength width) => Width = width;

    /// <summary>Gets the width.</summary>
    public PdfLength Width { get; }
}
