namespace AdCodicem.Pdf.Documents;

/// <summary>The view of a page magnified, made with <see cref="PdfOpenView.Magnified(double)"/>: <c>zoom=150</c> or <c>zoom=150,36,72</c>.</summary>
public sealed record PdfZoomView : PdfOpenView
{
    internal PdfZoomView(PdfMagnification zoom, (double Left, double Top)? corner = null) => (Zoom, Left, Top) = (zoom, corner?.Left, corner?.Top);

    /// <summary>Gets the magnification.</summary>
    public PdfMagnification Zoom { get; }

    /// <summary>
    /// Gets the distance from the page's left edge of the point shown at the window's upper left corner; null, with
    /// <see cref="Top"/>, where no point is given.
    /// </summary>
    public double? Left { get; }

    /// <summary>Gets the distance of that point from the page's top edge; null, with <see cref="Left"/>, where no point is given.</summary>
    public double? Top { get; }
}
