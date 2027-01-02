using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A row of a table.</summary>
/// <param name="Style">What its element asks for.</param>
/// <param name="Group">The group it is in.</param>
/// <param name="Cells">The cells that start in it, in the order of their columns.</param>
internal sealed record TableRow(ComputedStyle Style, TableRowGroup Group, IReadOnlyList<TableCell> Cells)
{
    /// <summary>Gets whether it takes no room, and its cells are not seen (<c>visibility: collapse</c>; CSS 2.2, section 17.5.5).</summary>
    internal bool IsCollapsed => Style.Text.Visibility == Keyword.Collapse;
}

/// <summary>A group of rows.</summary>
/// <param name="Style">What its element asks for; for one that none has, a style that asks for nothing.</param>
/// <param name="Start">Its first row.</param>
/// <param name="Count">How many it has.</param>
internal sealed record TableRowGroup(ComputedStyle Style, int Start, int Count)
{
    /// <summary>Gets the row after the last.</summary>
    internal int End => Start + Count;
}
