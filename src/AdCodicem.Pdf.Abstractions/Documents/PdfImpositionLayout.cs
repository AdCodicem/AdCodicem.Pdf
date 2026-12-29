namespace AdCodicem.Pdf.Documents;

/// <summary>
/// How an imposition lays pages on sheets (<see cref="PdfImpositionOptions.Layout"/>): in a grid
/// (<see cref="PdfGridLayout"/>), or as a booklet to fold (<see cref="PdfBookletLayout"/>). Immutable.
/// </summary>
/// <remarks>
/// In a document read from right to left (<see cref="PdfViewerPreferences.Direction"/>), both are mirrored: the first column is the
/// right one, and the booklet opens on its right edge.
/// </remarks>
public closed record PdfImpositionLayout
{
    /// <summary>Gives the layout that fills a grid with the pages in order.</summary>
    /// <param name="columns">How many columns the grid has, from 1 to 100.</param>
    /// <param name="rows">How many rows it has, from 1 to 100.</param>
    /// <param name="order">In which order the pages fill it.</param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="columns"/> or <paramref name="rows"/> is not from 1 to 100, or <paramref name="order"/> is not one of
    /// <see cref="PdfGridOrder"/>'s.
    /// </exception>
    public static PdfGridLayout Grid(int columns, int rows, PdfGridOrder order = PdfGridOrder.Across) => new(columns, rows, order);

    /// <summary>Gets the layout of a booklet: two pages a side, ordered for sheets printed on both sides and folded together.</summary>
    public static PdfBookletLayout Booklet { get; } = new();
}
