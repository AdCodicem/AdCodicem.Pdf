using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Finds what is drawn under and over the cells of some rows, and is not theirs alone.</summary>
/// <param name="band">The rows.</param>
/// <param name="places">Where the columns are.</param>
/// <param name="tops">Where each row starts, from the top of the first; then where the last ends.</param>
internal sealed class BandAreas(TableBand band, ColumnPlaces places, LayoutUnit[] tops)
{
    /// <summary>
    /// Gives the backgrounds of the groups of columns, of the columns, of the groups of rows, then of the rows: each is seen under the cells, and not between them (CSS
    /// Tables 3, section 5.3.2).
    /// </summary>
    /// <param name="cells">Where the cells are; one that is hidden has nothing under it, and one that is seen has all, were the row itself hidden: as in browsers.</param>
    /// <returns>The areas, in the order they are painted.</returns>
    internal IReadOnlyList<ColoredArea> Backgrounds(IReadOnlyList<(TableCell Cell, int Row, LayoutUnit Top, LayoutUnit Height)> cells)
    {
        List<ColoredArea>? areas = null;
        var grid = band.Grid;

        for (var layer = 0; layer < 4; layer++)
        {
            foreach (var (cell, row, top, height) in cells)
            {
                var style = layer switch
                {
                    0 => grid.ColumnAt(cell.Column)?.Group?.Style,
                    1 => grid.ColumnAt(cell.Column)?.Style,
                    2 => grid.Rows[row].Group.Style,
                    _ => grid.Rows[row].Style,
                };

                if (cell.IsHidden || cell.Style.Text.Visibility != Keyword.Visible || style is null || style.ColorOf(style.Background.BackgroundColor) is not { Alpha: > 0 } color)
                {
                    continue;
                }

                Add(areas ??= [], new ColoredArea(places.StartOf(cell.Column), top, places.WidthOf(cell.Column, cell.Columns), height, color));
            }
        }

        return areas ?? [];
    }

    /// <summary>Gives the borders the cells share, each half on one side of the line between two: those above each row, and under the last of the table, then those beside each cell.</summary>
    /// <param name="cancellationToken">Checked at each row.</param>
    /// <returns>The areas.</returns>
    internal IReadOnlyList<ColoredArea> Borders(CancellationToken cancellationToken)
    {
        var grid = band.Grid;

        // They are the table's, whatever its cells say.
        if (!grid.IsCollapsed || grid.ColumnCount == 0 || grid.Style.Text.Visibility != Keyword.Visible)
        {
            return [];
        }

        var areas = new List<ColoredArea>();
        var borders = grid.BordersAt(band, cancellationToken);

        // For the line on the left of each column, its last area and one: the rows a cell goes through may be many, and each of their lines is one area.
        var last = band.Count > 1 ? new int[grid.ColumnCount + 1] : [];

        for (var row = 0; row <= band.Count; row++)
        {
            if (row == band.Count && band.End < grid.Rows.Count)
            {
                break;
            }

            borders.Read();
            var (top, lines) = (tops[row], borders.Lines);

            for (var index = 0; index < lines.Count; index++)
            {
                var (start, end, edge, _, _) = lines[index];
                var before = index > 0 && lines[index - 1].End == start ? lines[index - 1].Edge : default;
                var after = index + 1 < lines.Count && lines[index + 1].Start == end ? lines[index + 1].Edge : default;
                var left = places.StartOf(start) - Reach(edge, borders.DownAt(start), before, isFirst: false);
                var right = places.StartOf(end) + Reach(edge, borders.DownAt(end), after, isFirst: true);
                Add(areas, new ColoredArea(left, top - edge.Half, right - left, edge.Width, edge.Color!));
            }

            foreach (var side in borders.Sides)
            {
                AddCorner(side.Column);
            }

            foreach (var side in borders.SidesAbove)
            {
                // Those that go on below are seen to.
                if (!borders.HasSide(side.Column))
                {
                    AddCorner(side.Column);
                }
            }

            foreach (var side in borders.Sides)
            {
                var across = borders.AcrossAt(side.Column);
                var from = across.Color is null || (side.Edge.Weight > across.Weight && side.Edge == borders.DownAt(side.Column)) ? top : top + across.Half;
                AddDown(areas, last, side.Column, new ColoredArea(places.StartOf(side.Column) - side.Edge.Half, from, side.Edge.Width, LayoutUnit.Longer(tops[row + 1] - from, LayoutUnit.Zero), side.Edge.Color!));
            }

            // Where what goes down is the stronger, it has the place where it meets what goes across.
            void AddCorner(int column)
            {
                if (borders.DownAt(column) is { Color: { } color } down && borders.AcrossAt(column) is { Color: not null } across && down.Weight > across.Weight)
                {
                    areas.Add(new ColoredArea(places.StartOf(column) - down.Half, top - across.Half, down.Width, across.Width, color));
                }
            }
        }

        return areas;
    }

    /// <summary>Gives how far past the line between two columns what is above a cell goes. Where they meet, the strongest has the corner, and what goes across of two alike.</summary>
    /// <param name="own">What goes across.</param>
    /// <param name="down">What goes down there.</param>
    /// <param name="other">What goes on across from there.</param>
    /// <param name="isFirst">Whether it is seen before one that is alike.</param>
    private static LayoutUnit Reach(in CollapsedEdge own, in CollapsedEdge down, in CollapsedEdge other, bool isFirst) =>
        down.Weight > own.Weight || other.Weight > own.Weight || (other.Weight == own.Weight && !isFirst) ? LayoutUnit.Zero - down.Half : down.Half;

    /// <summary>Adds an area, or has the last go on to it where the two are one.</summary>
    private static void Add(List<ColoredArea> areas, in ColoredArea area)
    {
        if (areas is [.., var last] && last.Top == area.Top && last.Height == area.Height && last.Left <= area.Left && last.Left + last.Width >= area.Left && last.Color == area.Color && last.Color.Alpha >= 1)
        {
            areas[^1] = last with { Width = LayoutUnit.Longer(last.Width, area.Left + area.Width - last.Left) };
        }
        else
        {
            areas.Add(area);
        }
    }

    /// <summary>Adds an area that goes down beside a column, or has the one above go on to it where the two are one.</summary>
    private static void AddDown(List<ColoredArea> areas, int[] last, int index, in ColoredArea area)
    {
        if (last.Length > 0 && last[index] is > 0 and var known && areas[known - 1] is var above && above.Top + above.Height == area.Top && above.Width == area.Width && above.Color == area.Color)
        {
            areas[known - 1] = above with { Height = above.Height + area.Height };

            return;
        }

        areas.Add(area);

        if (last.Length > 0)
        {
            last[index] = areas.Count;
        }
    }
}
