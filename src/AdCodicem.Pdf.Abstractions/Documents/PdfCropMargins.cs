namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What is taken from each side of the visible page, in points of 1/72 inch as the reader sees it, its rotation and its user unit counted
/// (<see cref="PdfCropArea.Margins(double, double, double, double)"/>).
/// </summary>
public sealed record PdfCropMargins : PdfCropArea
{
    internal PdfCropMargins(double left, double top, double right, double bottom)
    {
        Left = PageMargin.Checked(left, nameof(left));
        Top = PageMargin.Checked(top, nameof(top));
        Right = PageMargin.Checked(right, nameof(right));
        Bottom = PageMargin.Checked(bottom, nameof(bottom));
    }

    /// <summary>Gets what is taken from the left.</summary>
    public double Left { get; }

    /// <summary>Gets what is taken from the top.</summary>
    public double Top { get; }

    /// <summary>Gets what is taken from the right.</summary>
    public double Right { get; }

    /// <summary>Gets what is taken from the bottom.</summary>
    public double Bottom { get; }
}
