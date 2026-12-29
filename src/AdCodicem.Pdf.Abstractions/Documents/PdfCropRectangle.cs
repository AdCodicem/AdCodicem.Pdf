namespace AdCodicem.Pdf.Documents;

/// <summary>A rectangle in the page's own units and coordinates (<see cref="PdfCropArea.Rectangle"/>).</summary>
public sealed record PdfCropRectangle : PdfCropArea
{
    internal PdfCropRectangle(PdfRectangle box) =>
        Box = box.IsEmpty ? throw new ArgumentException("A page is cropped to a rectangle that covers an area.", nameof(box)) : box;

    /// <summary>Gets the rectangle kept.</summary>
    public PdfRectangle Box { get; }
}
