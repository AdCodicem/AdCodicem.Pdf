using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>The rows and the columns of a table, whose cells share their widths: what the box that is seen of it holds.</summary>
/// <param name="style">What the table asks for.</param>
/// <param name="columnCount">How many columns it has.</param>
/// <param name="columns">Those its columns say something of, in order.</param>
/// <param name="rows">Its rows, those of its header first and those of its footer last.</param>
/// <param name="groups">The groups they are in, in the same order.</param>
internal sealed class TableGrid(ComputedStyle style, int columnCount, IReadOnlyList<TableColumn> columns, TableRow[] rows, IReadOnlyList<TableRowGroup> groups)
{
    private CollapsedBorders? _borders;

    /// <summary>How many rows have no cells any more.</summary>
    private int _gone;

    /// <summary>Gets what the table asks for.</summary>
    internal ComputedStyle Style { get; } = style;

    /// <summary>Gets how many columns it has.</summary>
    internal int ColumnCount { get; } = columnCount;

    /// <summary>Gets what its columns say, in order; nothing of those no element is of.</summary>
    internal IReadOnlyList<TableColumn> Columns { get; } = columns;

    /// <summary>Gets its rows, in the order they are laid out.</summary>
    internal IReadOnlyList<TableRow> Rows { get; } = rows;

    /// <summary>Gets the groups of its rows, in the same order.</summary>
    internal IReadOnlyList<TableRowGroup> Groups { get; } = groups;

    /// <summary>Gets the blocks it is laid out as, one for each group of rows, each with one for each row, or for rows a cell has together (<see cref="TableBand"/>).</summary>
    internal required BlockChildren Blocks { get; init; }

    /// <summary>Gets whether its cells share their borders (<c>border-collapse</c>).</summary>
    internal bool IsCollapsed => IsCollapsedIn(Style);

    /// <summary>Gets what is between two columns, and two rows.</summary>
    internal (LayoutUnit Across, LayoutUnit Down) Spacing => Style.List.BorderSpacing is ListValue { Items: [LengthValue across, LengthValue down] } && !IsCollapsed && ColumnCount > 0
        ? (LayoutUnit.Of(across.Pixels), LayoutUnit.Of(down.Pixels))
        : default;

    /// <summary>Gets or sets what the cells ask of the widths of the columns; null until it is asked for: each that is in another table is asked again by the one around.</summary>
    internal ColumnWidths? Widths { get; set; }

    /// <summary>Gets or sets how wide the table may be, where a column that asks for a share has it ask for more, and where it has not; null until it is asked for.</summary>
    internal (IntrinsicSizes? WithShares, IntrinsicSizes? Without) Sizes { get; set; }

    /// <summary>Gets or sets where the columns are, in the width last asked for.</summary>
    internal (LayoutUnit Width, ColumnPlaces Places)? Places { get; set; }

    /// <summary>Gets how high the rows are where the table asks for more than they do, for each width and height asked for. Kept, or a table in another would be laid out twice for each around.</summary>
    internal List<(LayoutUnit Width, LayoutUnit Height, RowSize[] Sizes)> Heights { get; } = [];

    /// <summary>Gets its rows as they were laid out to find these, from the first on, where they are to be put at their place at once.</summary>
    internal Queue<BlockLayout.LaidOutRows> Kept { get; } = [];

    /// <summary>Gets or sets which of these are for the page under way.</summary>
    internal RowSize[]? Stretched { get; set; }

    /// <summary>Gives what the columns say of one.</summary>
    /// <param name="column">The column.</param>
    /// <returns>What they say; null where they say nothing of it.</returns>
    internal TableColumn? ColumnAt(int column)
    {
        var (from, to) = (0, Columns.Count - 1);

        while (from <= to)
        {
            var middle = (from + to) / 2;
            var found = Columns[middle];

            if (column < found.Start)
            {
                to = middle - 1;
            }
            else if (column >= found.End)
            {
                from = middle + 1;
            }
            else
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Gives the borders the cells share, before some rows.</summary>
    /// <param name="band">The rows.</param>
    /// <param name="cancellationToken">Checked at each row.</param>
    /// <returns>The borders, to read from the first of these rows on.</returns>
    internal CollapsedBorders BordersAt(TableBand band, CancellationToken cancellationToken)
    {
        _borders ??= new CollapsedBorders(Style, ColumnCount, Columns, Rows, cancellationToken);
        _borders.GoTo(band.Before, band.Start);

        return _borders;
    }

    /// <summary>
    /// Lets go of what its columns come to, once its last rows are laid out: a document may have many tables, each of many columns for one cell. Where some of its rows have no cells any more
    /// that is kept: the last may be laid out again on the next page, and the columns could not be found as they were.
    /// </summary>
    internal void LetGo()
    {
        if (_gone == 0)
        {
            (Widths, Places, _borders) = (null, null, null);
        }
    }

    /// <summary>Lets go of the cells of the rows before one, which are not laid out again. Where a page may be of another width, and what they ask of it was not kept, they are.</summary>
    /// <param name="row">The row.</param>
    internal void LetGoBefore(int row)
    {
        if (Widths is null || Heights.Count > 0)
        {
            return;
        }

        for (; _gone < row; _gone++)
        {
            rows[_gone] = rows[_gone] with { Cells = [] };
        }
    }

    /// <summary>Gives the table with others in place of its cells.</summary>
    /// <param name="cellFor">Gives what is in the place of each.</param>
    /// <returns>The table.</returns>
    internal TableGrid With(Func<BlockBox, BlockBox> cellFor)
    {
        var rows = Rows.Select(row => row with { Cells = [.. row.Cells.Select(cell => cell with { Box = cellFor(cell.Box) })] }).ToArray();
        var blocks = new List<Box>();
        var grid = new TableGrid(Style, ColumnCount, Columns, rows, Groups) { Blocks = new BlockChildren(blocks) };

        foreach (var group in Blocks.Cast<BlockBox>())
        {
            var bands = group.Blocks!.Cast<BlockBox>().Select(box => new BlockBox(box.Style, box.Source, box.Kind, (TableBand)box.Content.Value! with { Grid = grid }) { Order = box.Order });
            blocks.Add(new BlockBox(group.Style, group.Source, group.Kind, new BlockChildren([.. bands])) { Order = group.Order });
        }

        return grid;
    }

    /// <summary>Gives the rows that are laid out with one: those that its cells, and theirs, go into.</summary>
    /// <param name="start">The row, which no cell from above goes into.</param>
    /// <param name="before">The first row of those before.</param>
    /// <returns>The rows.</returns>
    internal TableBand BandAt(int start, int before)
    {
        var end = start + 1;

        for (var row = start; row < end; row++)
        {
            foreach (var cell in Rows[row].Cells)
            {
                end = Math.Max(end, row + cell.Rows);
            }
        }

        return new TableBand(this, start, end - start, before);
    }

    /// <summary>Gives whether the cells of a table share their borders.</summary>
    /// <param name="style">What the table asks for.</param>
    /// <returns>Whether they do.</returns>
    internal static bool IsCollapsedIn(ComputedStyle style) => style.List.BorderCollapse == Keyword.Collapse;
}

/// <summary>Rows of a table that are laid out together: one, or those that a cell that takes many goes through.</summary>
/// <param name="Grid">The table.</param>
/// <param name="Start">The first.</param>
/// <param name="Count">How many.</param>
/// <param name="Before">The first of those before it; its own where none are.</param>
internal sealed record TableBand(TableGrid Grid, int Start, int Count, int Before)
{
    /// <summary>Gets the row after the last.</summary>
    internal int End => Start + Count;
}
