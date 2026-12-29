namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The part of a page a crop keeps (<see cref="IPdfPageGeometry.Crop"/>): a <see cref="PdfCropRectangle"/> or
/// <see cref="PdfCropMargins"/>, which the members below give.
/// </summary>
public closed record PdfCropArea
{
    /// <summary>Gives the area of a rectangle, in the page's own units and coordinates.</summary>
    /// <param name="box">The rectangle kept.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentException"><paramref name="box"/> covers no area.</exception>
    public static PdfCropArea Rectangle(PdfRectangle box) => new PdfCropRectangle(box);

    /// <summary>Gives what is left of the visible page once as much is taken from each side.</summary>
    /// <param name="all">What is taken from each side, in points as the reader sees the page.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The margin is negative or no finite number.</exception>
    public static PdfCropArea Margins(double all) => new PdfCropMargins(all, all, all, all);

    /// <summary>Gives what is left of the visible page once its margins are taken, each named as the reader sees the page.</summary>
    /// <param name="left">What is taken from the left, in points.</param>
    /// <param name="top">What is taken from the top, in points.</param>
    /// <param name="right">What is taken from the right, in points.</param>
    /// <param name="bottom">What is taken from the bottom, in points.</param>
    /// <returns>The area.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A margin is negative or no finite number.</exception>
    public static PdfCropArea Margins(double left, double top, double right, double bottom) => new PdfCropMargins(left, top, right, bottom);
}
