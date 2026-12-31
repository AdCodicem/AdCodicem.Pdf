using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>The sheets of an imposition, and where each page of the document lies on them.</summary>
/// <param name="Sheets">The sheets, in order.</param>
/// <param name="SheetOf">The sheet of each page, by the page's index.</param>
/// <param name="Placements">Where each page lies on its sheet, by the page's index.</param>
/// <param name="Borders">Whether a line is drawn around each page.</param>
/// <param name="Flattens">Whether the annotations a printer shows are drawn.</param>
internal sealed record ImposedPages(IReadOnlyList<PdfImposedSheet> Sheets, int[] SheetOf, PagePlacement[] Placements, bool Borders, bool Flattens)
{
    /// <summary>What takes the page drawn upright, its lower-left corner at the origin (<see cref="PageForm"/>), to its place on the sheet.</summary>
    public static ContentMatrix Drawing(PdfImposedPage cell)
    {
        var (bounds, scale) = (cell.Bounds, cell.Scale);
        return cell.Turned
            ? new ContentMatrix(0, scale, -scale, 0, bounds.Right, bounds.Bottom)
            : new ContentMatrix(scale, 0, 0, scale, bounds.Left, bounds.Bottom);
    }
}
