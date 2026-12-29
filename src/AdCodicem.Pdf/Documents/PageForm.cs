using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A page written as a form XObject (<see cref="PageForms"/>): drawn as it is, it shows the page upright, its lower-left corner at the origin.</summary>
/// <param name="Width">The width of the page as its reader sees it, in points.</param>
/// <param name="Height">Its height.</param>
/// <param name="Matrix">What takes the page's default user space to the form as drawn: where its annotations and destinations lie.</param>
/// <param name="Target">The form in the output; null where the page has no content, and nothing is to be drawn.</param>
internal readonly record struct PageForm(double Width, double Height, ContentMatrix Matrix, PdfFormReference? Target = null)
{
    /// <summary>How wide or high what a stamp draws may be, in points: past it, a file's box is larger than any page asks.</summary>
    private const double Largest = 1e12;

    /// <summary>Gives what the page is scaled by to be of <paramref name="size"/> in an area of <paramref name="width"/> by <paramref name="height"/> points.</summary>
    /// <returns>The scale; 0 where it is too small to be written, or what it gives is larger than any page asks: nothing is to be drawn.</returns>
    public double ScaleAt(PdfStampSize size, double width, double height)
    {
        var scale = size switch
        {
            PdfTrueStampSize => 1,
            PdfWideStampSize wide => wide.Width / Width,
            PdfHighStampSize high => high.Height / Height,
            PdfFittedStampSize => Math.Min(width / Width, height / Height),
        };
        return scale >= 1e-9 && Width * scale <= Largest && Height * scale <= Largest ? scale : 0;
    }
}
