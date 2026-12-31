using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The window a viewer shows an annotation's text in, a popup annotation written beside it.</summary>
/// <param name="IsOpen">Whether it is shown before anyone asks.</param>
internal sealed record AnnotationWindow(bool IsOpen)
{
    private const double Width = 180;
    private const double Height = 120;

    /// <summary>Gives where the window is: right of <paramref name="annotation"/>, its top level with it, brought within the page where it would pass it.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="page">What a viewer shows of the page.</param>
    public static PdfRectangle Beside(PdfRectangle annotation, PdfRectangle page)
    {
        var width = Math.Min(Width, page.Width);
        var height = Math.Min(Height, page.Height);
        var left = Math.Max(page.Left, Math.Min(annotation.Right, page.Right - width));
        var top = Math.Min(page.Top, Math.Max(annotation.Top, page.Bottom + height));
        return new PdfRectangle(left, top - height, left + width, top);
    }
}
