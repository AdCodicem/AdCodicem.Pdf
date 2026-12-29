namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What size the sheets of an imposition have (<see cref="PdfImpositionOptions.Sheet"/>): one made from the pages' own
/// (<see cref="PdfSheetFromPages"/>), or a given one (<see cref="PdfFixedSheet"/>). Immutable.
/// </summary>
public closed record PdfImpositionSheet
{
    /// <summary>Gets the sheet made from the pages: they keep their size. The default.</summary>
    public static PdfSheetFromPages FromPages { get; } = new();

    /// <summary>Gives a sheet of <paramref name="size"/>, the pages scaled to its cells.</summary>
    /// <param name="size">The size, as it is: <see cref="PdfPageSize.Landscape"/> gives it lying, as a booklet or two columns want it.</param>
    /// <returns>The sheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="size"/> is null.</exception>
    public static PdfFixedSheet Of(PdfPageSize size)
    {
        ArgumentNullException.ThrowIfNull(size);
        return new PdfFixedSheet(size);
    }
}
