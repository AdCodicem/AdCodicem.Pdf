namespace AdCodicem.Pdf.Documents;

/// <summary>The view of a rectangle of a page, made with <see cref="PdfOpenView.Rectangle"/>: <c>viewrect=36,72,200,100</c>.</summary>
public sealed record PdfRectangleView : PdfOpenView
{
    internal PdfRectangleView(double left, double top, double width, double height) => (Left, Top, Width, Height) = (left, top, width, height);

    /// <summary>Gets the rectangle's distance from the page's left edge.</summary>
    public double Left { get; }

    /// <summary>Gets the rectangle's distance from the page's top edge.</summary>
    public double Top { get; }

    /// <summary>Gets the rectangle's width.</summary>
    public double Width { get; }

    /// <summary>Gets the rectangle's height.</summary>
    public double Height { get; }
}
