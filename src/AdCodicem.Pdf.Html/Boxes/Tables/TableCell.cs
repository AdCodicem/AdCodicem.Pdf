using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A cell at its place in a table.</summary>
/// <param name="Box">What is laid out: what the cell holds, its padding and its border.</param>
/// <param name="Style">What its element asks for: its sizes too, which its columns and its rows are made by.</param>
/// <param name="Column">The first column it takes.</param>
/// <param name="Columns">How many it takes.</param>
/// <param name="Rows">How many rows it takes, its own the first.</param>
/// <param name="IsHidden">Whether nothing is seen of it, nor of what is under it: it is empty, and asks for that (<c>empty-cells</c>).</param>
internal readonly record struct TableCell(BlockBox Box, ComputedStyle Style, int Column, int Columns, int Rows, bool IsHidden);
