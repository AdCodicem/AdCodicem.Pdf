using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using EdgeSide = AdCodicem.Pdf.Html.Boxes.CollapsedEdge.Side;
using Source = AdCodicem.Pdf.Html.Boxes.CollapsedEdge.Source;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>
/// The borders that the boxes of a table share, found row after row: what is kept is a row's, however many there are. They are found twice, for how wide the cells
/// are before the layout, then for what is drawn.
/// </summary>
/// <remarks>A row costs what its cells do, with those that go through it, and not what its columns do: a few cells may have a table be of thousands.</remarks>
internal sealed class CollapsedBorders
{
    private readonly IReadOnlyList<TableRow> _rows;
    private readonly int _columnCount;
    private readonly CancellationToken _cancellationToken;

    /// <summary>What columns, their groups and the table ask for along each line between two columns, and above and below each column of the table.</summary>
    private readonly CollapsedEdge[] _columnSides;
    private readonly CollapsedEdge[] _columnTops;
    private readonly CollapsedEdge[] _columnBottoms;

    /// <summary>The lines between two columns that the columns ask for something along.</summary>
    private readonly List<int> _askedLines = [];

    private readonly List<Line> _lines = [];
    private List<CellRun> _cells = [];
    private List<CellRun> _cellsAbove = [];
    private List<Side> _sides = [];
    private List<Side> _sidesAbove = [];
    private CollapsedEdge[] _sideAt;
    private CollapsedEdge[] _sideAboveAt;
    private int _next;

    /// <summary>Starts at the first row.</summary>
    /// <param name="table">What the table asks for.</param>
    /// <param name="columnCount">How many columns it has.</param>
    /// <param name="columns">Those its columns say something of.</param>
    /// <param name="rows">Its rows.</param>
    /// <param name="cancellationToken">Checked at each row, which may have as many columns as a table.</param>
    internal CollapsedBorders(ComputedStyle table, int columnCount, IReadOnlyList<TableColumn> columns, IReadOnlyList<TableRow> rows, CancellationToken cancellationToken)
    {
        (_rows, _columnCount, _cancellationToken) = (rows, columnCount, cancellationToken);
        _columnSides = new CollapsedEdge[columnCount + 1];
        _columnTops = new CollapsedEdge[columnCount];
        _columnBottoms = new CollapsedEdge[columnCount];
        _sideAt = new CollapsedEdge[columnCount + 1];
        _sideAboveAt = new CollapsedEdge[columnCount + 1];

        foreach (var column in columns)
        {
            if (column.Style is { } style)
            {
                for (var index = column.Start; index < column.End; index++)
                {
                    AddColumns(style, index, index + 1, Source.Column);
                }
            }

            if (column.Group is { } group && group.Start == column.Start)
            {
                AddColumns(group.Style, group.Start, group.Start + group.Count, Source.ColumnGroup);
            }
        }

        if (columnCount > 0)
        {
            AddColumns(table, 0, columnCount, Source.Table);
        }

        for (var line = 1; line < columnCount; line++)
        {
            if (_columnSides[line] != default)
            {
                _askedLines.Add(line);
            }
        }
    }

    /// <summary>Gets the borders that are seen above the cells of the row come to, from the left; none where a cell goes through. After the last row, those under the table.</summary>
    internal IReadOnlyList<Line> Lines => _lines;

    /// <summary>Gets those that are seen beside its cells, from the left; none after the last row.</summary>
    internal IReadOnlyList<Side> Sides => _sides;

    /// <summary>Gets the same in the row above that one.</summary>
    internal IReadOnlyList<Side> SidesAbove => _sidesAbove;

    /// <summary>Gives the stronger of what goes down to where the left of a column meets what is above the row, and of what goes down from there.</summary>
    /// <param name="column">The column; their number for the right of the last.</param>
    /// <returns>The border.</returns>
    internal CollapsedEdge DownAt(int column) => CollapsedEdge.Stronger(_sideAboveAt[column], _sideAt[column]);

    /// <summary>Gives whether a border is seen on the left of a column, in the row.</summary>
    /// <param name="column">The column; their number for the right of the last.</param>
    /// <returns>Whether one is.</returns>
    internal bool HasSide(int column) => _sideAt[column] != default;

    /// <summary>Gives the stronger of what comes across to there, above the row, and of what goes on.</summary>
    /// <param name="column">The column; their number for the right of the last.</param>
    /// <returns>The border.</returns>
    internal CollapsedEdge AcrossAt(int column) => CollapsedEdge.Stronger(LineAt(column - 1), LineAt(column));

    /// <summary>Goes to a row. The sides are those of the one before it then.</summary>
    /// <param name="before">A row before it that no cell goes into, from one above.</param>
    /// <param name="row">The row.</param>
    internal void GoTo(int before, int row)
    {
        if (_next == row)
        {
            return;
        }

        _cells.Clear();
        _next = row;

        for (var index = before; index < row; index++)
        {
            Place(index);
        }

        // Nothing is above the first, whatever was read before it was asked for again.
        ReadSides(row > 0 ? row - 1 : _rows.Count);
    }

    /// <summary>Reads the next row, or what is under the last.</summary>
    internal void Read()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        var row = _next++;
        (_sides, _sidesAbove) = (_sidesAbove, _sides);
        (_sideAt, _sideAboveAt) = (_sideAboveAt, _sideAt);

        // After the last, no cell goes on.
        Place(row);
        ReadSides(row);
        ReadLines(row);
    }

    /// <summary>Gives how much of the border around it each cell has, and the table: half of the widest along each side.</summary>
    /// <param name="table">What the table has: nothing of it is outside.</param>
    /// <returns>The borders of the cells, in the order of the rows and of their cells.</returns>
    internal BoxEdges[][] Measure(out BoxEdges table)
    {
        var cells = new BoxEdges[_rows.Count][];
        table = default;

        for (var row = 0; row <= _rows.Count; row++)
        {
            Read();

            if (row < _rows.Count)
            {
                cells[row] = new BoxEdges[_rows[row].Cells.Count];
            }

            foreach (var line in _lines)
            {
                if (line.Above is { } above)
                {
                    ref var own = ref cells[above.Row][above.Index];
                    own = own with { Bottom = LayoutUnit.Longer(own.Bottom, line.Edge.Half) };
                }

                if (line.Below is { } below)
                {
                    ref var own = ref cells[below.Row][below.Index];
                    own = own with { Top = LayoutUnit.Longer(own.Top, line.Edge.Half) };
                }

                table = row == 0 ? table with { Top = LayoutUnit.Longer(table.Top, line.Edge.Half) } : table;
                table = row == _rows.Count ? table with { Bottom = LayoutUnit.Longer(table.Bottom, line.Edge.Half) } : table;
            }

            foreach (var side in _sides)
            {
                if (side.Before is { } before)
                {
                    ref var own = ref cells[before.Row][before.Index];
                    own = own with { Right = LayoutUnit.Longer(own.Right, side.Edge.Half) };
                }

                if (side.After is { } after)
                {
                    ref var own = ref cells[after.Row][after.Index];
                    own = own with { Left = LayoutUnit.Longer(own.Left, side.Edge.Half) };
                }

                table = side.Column == 0 ? table with { Left = LayoutUnit.Longer(table.Left, side.Edge.Half) } : table;
                table = side.Column == _columnCount ? table with { Right = LayoutUnit.Longer(table.Right, side.Edge.Half) } : table;
            }
        }

        return cells;
    }

    private void AddColumns(ComputedStyle style, int start, int end, Source source)
    {
        _columnSides[start] = CollapsedEdge.Stronger(_columnSides[start], CollapsedEdge.Of(style, EdgeSide.Left, source));
        _columnSides[end] = CollapsedEdge.Stronger(_columnSides[end], CollapsedEdge.Of(style, EdgeSide.Right, source));
        var (top, bottom) = (CollapsedEdge.Of(style, EdgeSide.Top, source), CollapsedEdge.Of(style, EdgeSide.Bottom, source));

        for (var index = start; index < end; index++)
        {
            _columnTops[index] = CollapsedEdge.Stronger(_columnTops[index], top);
            _columnBottoms[index] = CollapsedEdge.Stronger(_columnBottoms[index], bottom);
        }
    }

    /// <summary>Finds the cells of a row: its own, and between them those from the rows above that go on in it.</summary>
    private void Place(int row)
    {
        (_cells, _cellsAbove) = (_cellsAbove, _cells);
        _cells.Clear();

        if (row == _rows.Count)
        {
            return;
        }

        var (above, from) = (0, 0);

        foreach (var (index, cell) in _rows[row].Cells.Index())
        {
            GoOn(cell.Column);
            _cells.Add(new CellRun(cell.Column, cell.Column + cell.Columns, row, index));
            from = cell.Column + cell.Columns;
        }

        GoOn(_columnCount);

        // A cell that takes many columns is over what comes from above.
        void GoOn(int to)
        {
            for (; above < _cellsAbove.Count && _cellsAbove[above].Start < to; above++)
            {
                var run = _cellsAbove[above];

                if (run.Row + _rows[run.Row].Cells[run.Index].Rows > row && run.End > from)
                {
                    _cells.Add(run with { Start = Math.Max(run.Start, from), End = Math.Min(run.End, to) });
                }

                if (run.End > to)
                {
                    break;
                }
            }
        }
    }

    /// <summary>Finds what is above each column: nothing where a cell goes through, else what the cells, the rows, the groups, and at the ends the columns and the table, ask for.</summary>
    private void ReadLines(int row)
    {
        var (above, below) = (row > 0 ? _rows[row - 1] : null, row < _rows.Count ? _rows[row] : null);
        var across = CollapsedEdge.Stronger(above is null ? default : CollapsedEdge.Of(above.Style, EdgeSide.Bottom, Source.Row), below is null ? default : CollapsedEdge.Of(below.Style, EdgeSide.Top, Source.Row));

        if (above is not null && above.Group.End == row)
        {
            across = CollapsedEdge.Stronger(across, CollapsedEdge.Of(above.Group.Style, EdgeSide.Bottom, Source.RowGroup));
        }

        if (below is not null && below.Group.Start == row)
        {
            across = CollapsedEdge.Stronger(across, CollapsedEdge.Of(below.Group.Style, EdgeSide.Top, Source.RowGroup));
        }

        _lines.Clear();
        var (one, other) = (0, 0);

        for (var start = 0; start < _columnCount;)
        {
            var end = _columnCount;
            var (over, under) = (RunAt(_cellsAbove, ref one, start, ref end), RunAt(_cells, ref other, start, ref end));
            var ends = (row == 0 ? _columnTops[start] : default, row == _rows.Count ? _columnBottoms[start] : default);

            // The columns ask for something at the ends of the table alone.
            for (var index = start + 1; row == 0 && index < end; index++)
            {
                end = _columnTops[index] == ends.Item1 ? end : index;
            }

            for (var index = start + 1; row == _rows.Count && index < end; index++)
            {
                end = _columnBottoms[index] == ends.Item2 ? end : index;
            }

            if (over is null || under is null || (over.Value.Row, over.Value.Index) != (under.Value.Row, under.Value.Index))
            {
                var edge = CollapsedEdge.Stronger(EdgeOf(over, EdgeSide.Bottom), EdgeOf(under, EdgeSide.Top));
                edge = CollapsedEdge.Stronger(CollapsedEdge.Stronger(CollapsedEdge.Stronger(edge, across), ends.Item1), ends.Item2).Seen;

                if (edge != default)
                {
                    _lines.Add(new Line(start, end, edge, over, under));
                }
            }

            start = end;
        }
    }

    private void ReadSides(int row)
    {
        foreach (var side in _sides)
        {
            _sideAt[side.Column] = default;
        }

        _sides.Clear();

        if (row == _rows.Count || _columnCount == 0)
        {
            return;
        }

        var (style, group) = (_rows[row].Style, _rows[row].Group.Style);
        var (at, before) = (0, default(CellRun?));

        foreach (var run in _cells)
        {
            if (run.Start > at)
            {
                Add(at, before, null);
                AddAsked(at, run.Start);
                before = null;
            }

            Add(run.Start, before, run);
            (at, before) = (run.End, run);
        }

        if (at < _columnCount)
        {
            Add(at, before, null);
            AddAsked(at, _columnCount);
            before = null;
        }

        Add(_columnCount, before, null);

        // Where there is no cell, what the columns ask for is still seen.
        void AddAsked(int from, int to)
        {
            var asked = _askedLines.BinarySearch(from + 1);

            for (asked = asked < 0 ? ~asked : asked; asked < _askedLines.Count && _askedLines[asked] < to; asked++)
            {
                Add(_askedLines[asked], null, null);
            }
        }

        void Add(int column, CellRun? one, CellRun? other)
        {
            var edge = CollapsedEdge.Stronger(EdgeOf(one, EdgeSide.Right), EdgeOf(other, EdgeSide.Left));
            edge = column == 0 ? CollapsedEdge.Stronger(edge, CollapsedEdge.Stronger(CollapsedEdge.Of(style, EdgeSide.Left, Source.Row), CollapsedEdge.Of(group, EdgeSide.Left, Source.RowGroup))) : edge;
            edge = column == _columnCount ? CollapsedEdge.Stronger(edge, CollapsedEdge.Stronger(CollapsedEdge.Of(style, EdgeSide.Right, Source.Row), CollapsedEdge.Of(group, EdgeSide.Right, Source.RowGroup))) : edge;
            edge = CollapsedEdge.Stronger(edge, _columnSides[column]).Seen;

            if (edge != default)
            {
                _sides.Add(new Side(column, edge, one, other));
                _sideAt[column] = edge;
            }
        }
    }

    private CollapsedEdge EdgeOf(CellRun? run, EdgeSide side) => run is { } cell ? CollapsedEdge.Of(_rows[cell.Row].Cells[cell.Index].Style, side, Source.Cell) : default;

    /// <summary>Gives the border above a column; none where there is none, or no column.</summary>
    private CollapsedEdge LineAt(int column)
    {
        var (from, to) = (0, _lines.Count - 1);

        while (from <= to)
        {
            var middle = (from + to) / 2;
            var line = _lines[middle];

            if (column >= line.Start && column < line.End)
            {
                return line.Edge;
            }

            (from, to) = column < line.Start ? (from, middle - 1) : (middle + 1, to);
        }

        return default;
    }

    /// <summary>Gives the cell that is in a column, and where what is there ends.</summary>
    private static CellRun? RunAt(List<CellRun> runs, ref int index, int column, ref int end)
    {
        while (index < runs.Count && runs[index].End <= column)
        {
            index++;
        }

        if (index == runs.Count)
        {
            return null;
        }

        var run = runs[index];
        end = Math.Min(end, run.Start > column ? run.Start : run.End);

        return run.Start > column ? null : run;
    }

    /// <summary>Columns of a row that a cell is in.</summary>
    /// <param name="Start">The first.</param>
    /// <param name="End">The one after the last.</param>
    /// <param name="Row">The first row of the cell.</param>
    /// <param name="Index">Its place there.</param>
    internal readonly record struct CellRun(int Start, int End, int Row, int Index);

    /// <summary>A border above some columns.</summary>
    /// <param name="Start">The first.</param>
    /// <param name="End">The one after the last.</param>
    /// <param name="Edge">The border.</param>
    /// <param name="Above">The cell over it; null where there is none.</param>
    /// <param name="Below">The cell under it; null where there is none.</param>
    internal readonly record struct Line(int Start, int End, CollapsedEdge Edge, CellRun? Above, CellRun? Below);

    /// <summary>A border on the left of a column.</summary>
    /// <param name="Column">The column; their number for the right of the last.</param>
    /// <param name="Edge">The border.</param>
    /// <param name="Before">The cell before it; null where there is none.</param>
    /// <param name="After">The cell after it; null where there is none.</param>
    internal readonly record struct Side(int Column, CollapsedEdge Edge, CellRun? Before, CellRun? After);
}
