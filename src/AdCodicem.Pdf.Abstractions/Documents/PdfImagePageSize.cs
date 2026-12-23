namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The size of the page made of an image: the image's true size — its pixels divided by its resolution —, limited to an A4
/// sheet or not, or a box the caller gives. No size changes a pixel of the image: it is drawn larger or smaller.
/// </summary>
public sealed record PdfImagePageSize
{
    private PdfImagePageSize(PdfImagePageSizeKind kind, PdfRectangle? box, double margin)
    {
        Kind = kind;
        Box = box;
        Margin = margin;
    }

    /// <summary>
    /// Gets the image's true size, up to an A4 sheet, upright or on its side: a larger page is scaled down to that limit,
    /// its proportions kept, and reported (<see cref="PdfOperationCode.ImageScaledDown"/>). A page larger by half a millimeter
    /// at most counts as within it, as a scan of a whole sheet is by a pixel or two. The default.
    /// </summary>
    public static PdfImagePageSize TrueSizeUpToA4 { get; } = new(PdfImagePageSizeKind.TrueSizeUpToA4, null, 0);

    /// <summary>Gets the image's true size, with no limit.</summary>
    public static PdfImagePageSize TrueSize { get; } = new(PdfImagePageSizeKind.TrueSize, null, 0);

    /// <summary>Gets how the page takes its size.</summary>
    public PdfImagePageSizeKind Kind { get; }

    /// <summary>Gets the page's box, where the caller gives one (<see cref="Fit"/>); null for the other sizes.</summary>
    public PdfRectangle? Box { get; }

    /// <summary>Gets the margin kept on each side of <see cref="Box"/>, in points; 0 for the other sizes.</summary>
    public double Margin { get; }

    /// <summary>
    /// Gives a page of the size of <paramref name="box"/>, the image drawn as large as its proportions let it be within the
    /// margins, scaled down or up, and centered. The box is taken as it is given: it does not turn to follow the image.
    /// </summary>
    /// <param name="box">
    /// The page's size, such as <see cref="PdfRectangle.A4"/>: only its width and its height are read, the page's lower-left
    /// corner being the origin.
    /// </param>
    /// <param name="margin">The margin kept on each side, in points.</param>
    /// <returns>The size.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> is less than 3 points wide or high, the least a page may be.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="margin"/> is negative or no finite number, or leaves less than a point for the image.
    /// </exception>
    public static PdfImagePageSize Fit(PdfRectangle box, double margin = 0)
    {
        if (!(box.Width >= 3 && box.Height >= 3 && double.IsFinite(box.Width) && double.IsFinite(box.Height)))
        {
            throw new ArgumentException("A page is 3 points wide and high at least.", nameof(box));
        }

        if (!(margin >= 0 && Math.Min(box.Width, box.Height) - (2 * margin) >= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(margin), margin, "The margin is negative, or leaves less than a point for the image.");
        }

        return new(PdfImagePageSizeKind.Fit, box, margin);
    }
}
