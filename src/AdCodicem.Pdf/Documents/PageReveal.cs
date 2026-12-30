using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a change of a page's geometry shows that the page did not: the content there is clipped, and an annotation, which is no content, is
/// not. Everything is in the coordinates the page had before the change.
/// </summary>
/// <param name="Before">What the page showed.</param>
/// <param name="After">What it shows once changed.</param>
/// <param name="Rotate">How the page is turned, before the change and after it.</param>
internal sealed record PageReveal(PdfRectangle Before, PdfRectangle After, PdfPageRotation Rotate)
{
    // The flags of an annotation (ISO 32000-1, 12.5.3).
    private const long Hidden = 1 << 1;
    private const long Print = 1 << 2;
    private const long NoRotate = 1 << 4;
    private const long NoView = 1 << 5;

    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Popup = PdfName.Get("Popup");
    private static readonly PdfName Rect = PdfName.Get("Rect");

    /// <summary>
    /// Whether <paramref name="annotation"/>, as it is before it moves, lay wholly outside what the page showed and is, in part at least, in
    /// what it shows: not one that is neither shown nor printed, nor a comment's window, which a viewer places as it likes.
    /// </summary>
    public bool Shows(PdfDictionary annotation)
    {
        var flags = annotation.GetInteger(F, 0);

        if ((flags & Hidden) != 0 || (flags & (NoView | Print)) == NoView || annotation.GetName(PdfName.Subtype) == Popup ||
            PdfPage.Box(annotation.GetRaw(Rect)) is not { } box)
        {
            return false;
        }

        var area = (flags & NoRotate) != 0 ? Upright(box) : box;
        return !Overlap(Before, area) && Overlap(After, area);
    }

    /// <summary>Whether two areas have a part in common, which a side they share, rounded, is not.</summary>
    private static bool Overlap(PdfRectangle first, PdfRectangle second) =>
        first.IntersectionWith(second) is { Width: > PageGeometry.Tolerance, Height: > PageGeometry.Tolerance };

    /// <summary>Gives where a viewer draws what stays upright whatever the page's rotation: hung from the upper left corner of its rectangle.</summary>
    private PdfRectangle Upright(PdfRectangle box)
    {
        var turn = PageMatrix.Turn((360 - Rotate.Value) % 360 / 90);
        return turn.Then(PageMatrix.Translation(box.Left, box.Top)).Apply(new PdfRectangle(0, -box.Height, box.Width, 0));
    }
}
