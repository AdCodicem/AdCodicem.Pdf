using System.ComponentModel;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A drawing of the caller's own in a stamp: written once in the document, whatever the pages that show it. A <see cref="PdfStampPerPageDrawing"/> is drawn for each.</summary>
/// <remarks>
/// It is drawn by each save, not when the stamp is put on a document, and once at most for each time a stamp that holds it was put on. What it throws ends the save. A document saved
/// twice has the same bytes where it draws the same.
/// </remarks>
public sealed record PdfStampDrawing : PdfStampElement
{
    /// <summary>Initializes a drawing.</summary>
    /// <param name="width">How wide it is, in points.</param>
    /// <param name="height">How high it is, in points.</param>
    /// <param name="draw">Draws it, from its lower-left corner, at the origin: what goes past its width or its height is not shown.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is not above 0, or no finite number a reader holds.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="draw"/> is null.</exception>
    public PdfStampDrawing(double width, double height, Action<IPdfCanvas> draw)
    {
        CheckSize(width, height);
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
    public PdfStampDrawing(double width, double height, Func<IPdfCanvas, Task> draw) =>
        throw new NotSupportedException("A drawing is drawn at once: await the data before the save, then draw.");

    /// <summary>Gets how wide it is, in points.</summary>
    public double Width { get; }

    /// <summary>Gets how high it is, in points.</summary>
    public double Height { get; }

    /// <summary>Gets what draws it.</summary>
    public Action<IPdfCanvas> Draw { get; }

    /// <summary>Refuses the size of a drawing that has none, or that no reader holds.</summary>
    internal static void CheckSize(double width, double height)
    {
        PdfContentWriter.CheckNumber(width, nameof(width));
        PdfContentWriter.CheckNumber(height, nameof(height));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }
}
