using System.ComponentModel;

namespace AdCodicem.Pdf.Documents;

/// <summary>A drawing of the caller's own in a stamp that knows the page it lies on, and is drawn and written for each: a <see cref="PdfStampDrawing"/> is drawn once, for them all.</summary>
/// <remarks>
/// Each save draws it once for each page the stamp is on, as it comes to write the page, in no order to count on. What it throws ends the save, and leaves the document
/// as it was. A document saved twice has the same bytes where it draws the same.
/// </remarks>
public sealed record PdfStampPerPageDrawing : PdfStampElement
{
    /// <summary>Initializes a drawing.</summary>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">Draws it for the page given, from its lower-left corner, at the origin: what goes past its width or its height is not shown.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not above 0, or no finite number a reader holds.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    public PdfStampPerPageDrawing(double width, double height, Action<IPdfCanvas, PdfMarkPage> draw)
    {
        PdfStampDrawing.CheckSize(width, height);
        ArgumentNullException.ThrowIfNull(draw);
        (Width, Height, Draw) = (width, height, draw);
    }

    /// <summary>Refuses, as the caller compiles, a drawing that awaits, as <c>Drawing</c> of the builders does.</summary>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">The drawing.</param>
    /// <exception cref="NotSupportedException">Always, where a caller reaches it all the same.</exception>
    [Obsolete("A drawing is drawn at once: await the data before the save, then draw.", error: true)]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public PdfStampPerPageDrawing(double width, double height, Func<IPdfCanvas, PdfMarkPage, Task> draw) =>
        throw new NotSupportedException("A drawing is drawn at once: await the data before the save, then draw.");

    /// <summary>Gets how wide it is, in points.</summary>
    public double Width { get; }

    /// <summary>Gets how high it is, in points.</summary>
    public double Height { get; }

    /// <summary>Gets what draws it for a page.</summary>
    public Action<IPdfCanvas, PdfMarkPage> Draw { get; }
}
