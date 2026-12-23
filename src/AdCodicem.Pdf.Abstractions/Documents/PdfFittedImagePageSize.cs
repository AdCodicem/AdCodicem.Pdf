namespace AdCodicem.Pdf.Documents;

/// <summary>A box the caller gives, the image scaled to it (<see cref="PdfImagePageSize.Fit"/>).</summary>
public sealed record PdfFittedImagePageSize : PdfImagePageSize
{
    internal PdfFittedImagePageSize(PdfRectangle box, double margin)
    {
        if (!(box.Width >= 3 && box.Height >= 3 && double.IsFinite(box.Width) && double.IsFinite(box.Height)))
        {
            throw new ArgumentException("A page is 3 points wide and high at least.", nameof(box));
        }

        if (!(margin >= 0 && Math.Min(box.Width, box.Height) - (2 * margin) >= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(margin), margin, "The margin is negative, or leaves less than a point for the image.");
        }

        Box = box;
        Margin = margin;
    }

    /// <summary>Gets the page's box: its width and its height alone are read.</summary>
    public PdfRectangle Box { get; }

    /// <summary>Gets the margin kept on each side of <see cref="Box"/>, in points.</summary>
    public double Margin { get; }
}
