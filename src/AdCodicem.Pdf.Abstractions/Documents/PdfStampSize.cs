namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The size a page of another document, or an image, is drawn at in a stamp: its own, a width or a height the caller gives, or the
/// largest the page it is put on shows whole. Its proportions are always kept.
/// </summary>
/// <remarks>
/// It is the size on paper as long as the whole stamp, with its other elements and its frame, fits in the room its place leaves it on
/// the page (<see cref="PdfStamp.Place"/>): a larger stamp is scaled down to it, whatever the size.
/// One of <see cref="PdfTrueStampSize"/>, <see cref="PdfWideStampSize"/>, <see cref="PdfHighStampSize"/> and
/// <see cref="PdfFittedStampSize"/>, which the members below give.
/// </remarks>
public closed record PdfStampSize
{
    /// <summary>
    /// Gets the size it has: a page's as a viewer shows it, turned as its <c>/Rotate</c> says; an image's pixels divided by its
    /// resolution. The default. An A4 letterhead alone in its stamp is so scaled down under a page of US Letter size, and not up under an A3 one.
    /// </summary>
    public static PdfStampSize TrueSize { get; } = new PdfTrueStampSize();

    /// <summary>
    /// Gets the largest size that fits the visible part of the page it is put on, turned as its stamp is, scaled down or up: a letterhead of A4 size under a
    /// page of US Letter size. Each page it is put on has its own. With a line of text under it, a frame around it or an offset from an
    /// edge, the stamp may be larger than its room, and is then scaled down whole. The size is the visible part's whatever the area its place is
    /// measured in (<see cref="PdfMarkPlace.Area"/>).
    /// </summary>
    public static PdfStampSize FitPage { get; } = new PdfFittedStampSize();

    /// <summary>Gives a size by its width.</summary>
    /// <param name="points">The width, in points of 1/72 inch on paper.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not above 0, or is past 1,000,000,000,000.</exception>
    public static PdfStampSize Wide(double points) => new PdfWideStampSize(Checked(points));

    /// <summary>Gives a size by its height.</summary>
    /// <param name="points">The height, in points of 1/72 inch on paper.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not above 0, or is past 1,000,000,000,000.</exception>
    public static PdfStampSize High(double points) => new PdfHighStampSize(Checked(points));

    private static double Checked(double points) => points is > 0 and <= 1e12
        ? points
        : throw new ArgumentOutOfRangeException(nameof(points), points, "A size is a number of points above 0, and no more than 1,000,000,000,000.");
}
