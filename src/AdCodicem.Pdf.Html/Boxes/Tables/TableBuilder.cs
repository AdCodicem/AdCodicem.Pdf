using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>
/// Makes a table of the boxes of its parts: adds those that are missing (CSS Tables 3, section 3.1; CSS 2.2, section 17.2.1), gives each cell its place (HTML
/// Standard, 4.9.12), and has the whole laid out as blocks: one around the table and its captions, one for the rows in it, one for each group and one for each
/// row, so that a page ends between two rows as it does between two blocks.
/// </summary>
/// <param name="styles">The styles of the document.</param>
/// <param name="limits">How much they may have.</param>
/// <param name="cancellationToken">Checked at each row of a table whose cells share their borders.</param>
internal sealed class TableBuilder(IBoxStyles styles, TableLimits limits, CancellationToken cancellationToken)
{
    /// <summary>How many columns one cell may take, and how many rows: what the HTML Standard says (4.9.11), so that no valid value is more.</summary>
    private const int MaxColumnSpan = 1_000;
    private const int MaxRowSpan = 65_534;

    private readonly TableLimits _limits = limits;
    private readonly CancellationToken _cancellationToken = cancellationToken;
    private readonly TableStyles _styles = new(styles);

    /// <summary>How many more places with no cell of their own there may be.</summary>
    private int _slots = limits.MaxSlots;

    /// <summary>Makes the box of a table, or of parts of one that no table is around.</summary>
    /// <param name="style">What the table asks for; for one that is missing, the style of a box of no element.</param>
    /// <param name="source">What it is of.</param>
    /// <param name="parts">The boxes that are in it, each of a part with those of its own.</param>
    /// <param name="placing">How it is placed in what is around it.</param>
    /// <param name="order">Where it starts among the boxes of the document.</param>
    /// <returns>The box.</returns>
    internal BlockBox Build(ComputedStyle style, BoxSource source, IReadOnlyList<Box> parts, BoxPlacing placing, int order)
    {
        var table = new Table(this, style, source);

        foreach (var (role, box) in Fixed(parts, TableRole.Table, style, source))
        {
            switch (role)
            {
                case TableRole.Caption:
                    // In a box of its own, out of which its margins do not go: those of two captions are both there, as in browsers.
                    table.Captions.Add((box, new BlockBox(_styles.AnonymousIn(style), source, BlockKind.Root, new BlockChildren([box])) { Order = box.Order }));
                    break;
                case TableRole.ColumnGroup or TableRole.Column:
                    table.AddColumns(box, role);
                    break;
                default:
                    table.Groups.Add(box);
                    break;
            }
        }

        return table.Finish(placing, order);
    }

    /// <summary>Puts the parts of a table that are among blocks in tables that are missing.</summary>
    /// <param name="boxes">The blocks.</param>
    /// <param name="style">The style of what they are in.</param>
    /// <param name="source">What that is.</param>
    /// <returns>The blocks, with tables for the parts.</returns>
    internal List<Box> Enclose(IReadOnlyList<Box> boxes, ComputedStyle style, BoxSource source)
    {
        var all = new List<Box>(boxes.Count);
        var loose = new List<Box>();

        foreach (var box in boxes)
        {
            if (TableRoles.IsPart(RoleOf(box)))
            {
                loose.Add(box);
                continue;
            }

            EndLoose();
            all.Add(box);
        }

        EndLoose();

        return all;

        void EndLoose()
        {
            if (loose.Count > 0)
            {
                all.Add(Build(_styles.AnonymousIn(style), source, loose, BoxPlacing.InFlow, loose[0].Order));
                loose.Clear();
            }
        }
    }

    /// <summary>Gives the parts a box holds, those it is to hold put in one that is missing where they are not.</summary>
    private List<(TableRole Role, BlockBox Box)> Fixed(IReadOnlyList<Box> parts, TableRole around, ComputedStyle style, BoxSource source)
    {
        var all = new List<(TableRole, BlockBox)>(parts.Count);
        var loose = new List<Box>();

        foreach (var part in parts)
        {
            var role = RoleOf(part);

            if (IsIn(around, role))
            {
                AddLoose();
                all.Add((role, (BlockBox)part));
            }
            else
            {
                loose.Add(part);
            }
        }

        AddLoose();

        return all;

        void AddLoose()
        {
            if (loose.Count == 0)
            {
                return;
            }

            var inside = around switch
            {
                TableRole.Table => TableRole.RowGroup,
                TableRole.RowGroup => TableRole.Row,
                _ => TableRole.Cell,
            };

            // What a cell holds is laid out, and is not shared out again.
            var content = inside == TableRole.Cell && loose is [BlockBox { Kind: BlockKind.Anonymous } lines] ? lines.Content : new BlockChildren(inside == TableRole.Cell ? Enclose(loose, style, source) : [.. loose]);
            var box = new BlockBox(_styles.AnonymousIn(style), source, BlockKind.Root, content) { Order = loose[0].Order };

            if (loose is [BlockBox { Kind: BlockKind.Anonymous } given] && inside == TableRole.Cell)
            {
                box.AssignBefore(given.Starts);
                Give(given.Ends, box);
            }

            all.Add((inside, box));
            loose.Clear();
        }
    }

    /// <summary>Gives whether a part is where it is to be.</summary>
    private static bool IsIn(TableRole around, TableRole inside) => around switch
    {
        TableRole.Table => inside is TableRole.Caption or TableRole.ColumnGroup or TableRole.Column or TableRole.RowGroup,
        TableRole.RowGroup => inside is TableRole.Row,
        _ => inside is TableRole.Cell,
    };

    /// <summary>Gives what a box is to the table it is in.</summary>
    /// <param name="box">The box.</param>
    /// <returns>What it is; nothing for one that is an image, or lines.</returns>
    internal static TableRole RoleOf(Box box) => box is BlockBox { Kind: not BlockKind.Anonymous } ? TableRoles.Of(box.Style.Box.Display) : TableRole.None;

    private static IReadOnlyList<Box> PartsOf(BlockBox box) => box.Content is BlockChildren children ? [.. children] : [];

    /// <summary>Gives the margins of the pages what another box gave them.</summary>
    private static void Give(IReadOnlyList<PageAssignment> ends, Box box)
    {
        foreach (var assignment in ends)
        {
            box.AssignAfter(assignment);
        }
    }

    /// <summary>Has a box give what another gives to the margins of the pages.</summary>
    private static BlockBox Take(BlockBox from, BlockBox box)
    {
        box.AssignBefore(from.Starts);
        Give(from.Ends, box);

        return box;
    }

    /// <summary>Gives how many columns or rows an element of HTML says it takes.</summary>
    private static int SpanOf(BoxSource source, string name, int most) =>
        source is { Part: CssPseudoElement.None, Element: var element }
            && element.NamespaceUri == NamespaceNames.HtmlUri
            && element.LocalName is "td" or "th" or "col" or "colgroup"
            && element.GetAttribute(name) is { } text
            && LegacyValues.ReadCount(text) is { } count
            ? Math.Min(count, most)
            : 1;

    /// <summary>Counts places that have no cell of their own, and gives whether there may be as many.</summary>
    private bool Takes(int slots, IElement table)
    {
        if (slots <= _slots)
        {
            _slots -= slots;

            return true;
        }

        _slots = 0;
        _limits.TooLong(table);

        return false;
    }

    /// <summary>A table under way.</summary>
    private sealed class Table(TableBuilder builder, ComputedStyle table, BoxSource source)
    {
        private readonly List<TableColumn> _columns = [];

        private readonly List<(BlockBox Box, int Group, List<PlacedCell> Cells)> _rows = [];
        private readonly List<(BlockBox Box, int Start, int Count)> _groups = [];

        /// <summary>The row after the last that a cell above takes, for each column.</summary>
        private int[] _taken = [];

        /// <summary>The row after the last that any cell takes.</summary>
        private int _takenTo;

        /// <summary>How many of the declared columns cells from the rows above take, each counted once however many of these do.</summary>
        private int _held;

        /// <summary>How many of these are taken no more from a row on, for each row of the group under way, and the one after.</summary>
        private int[] _freed = [];

        /// <summary>Whether what the columns ask for is seen where a row has no cell.</summary>
        private readonly bool _hasLines = TableGrid.IsCollapsedIn(table);

        private int _declared;
        private int _count;

        public List<(BlockBox Box, BlockBox Around)> Captions { get; } = [];

        public List<BlockBox> Groups { get; } = [];

        public void AddColumns(BlockBox box, TableRole role)
        {
            var start = _declared;

            if (role == TableRole.Column)
            {
                AddColumns(box.Source, box.Style, group: null);

                return;
            }

            var inside = PartsOf(box).Where(static part => RoleOf(part) == TableRole.Column).ToList();
            var first = _columns.Count;

            if (inside.Count == 0)
            {
                AddColumns(box.Source, style: null, group: null);
            }

            foreach (var column in inside)
            {
                AddColumns(column.Source, column.Style, group: null);
            }

            var group = new TableColumnGroup(box.Style, start, _declared - start);

            for (var index = first; index < _columns.Count; index++)
            {
                _columns[index] = _columns[index] with { Group = group };
            }
        }

        private void AddColumns(BoxSource of, ComputedStyle? style, TableColumnGroup? group)
        {
            var count = Held(Math.Max(SpanOf(of, "span", MaxColumnSpan), 1), _declared);

            if (count > 0)
            {
                _columns.Add(new TableColumn(_declared, count, style, group));
                _declared += count;
            }
        }

        /// <summary>Gives how many of the columns asked for there may be from one on, and says so where it is less.</summary>
        private int Held(int asked, int column)
        {
            var room = builder._limits.MaxColumns - column;

            if (asked > room)
            {
                builder._limits.TooWide(source.Element);
            }

            return Math.Min(asked, room);
        }

        public BlockBox Finish(BoxPlacing placing, int order)
        {
            foreach (var group in InOrder())
            {
                AddRows(group);
            }

            var count = Math.Max(_declared, _count);
            var rows = MakeRows(borders: null, out var groups);
            BoxEdges? border = null;

            if (TableGrid.IsCollapsedIn(table))
            {
                var borders = new CollapsedBorders(table, count, _columns, rows, builder._cancellationToken).Measure(out var around);
                (rows, border) = (MakeRows(borders, out groups), around);
            }

            var blocks = new List<Box>(groups.Count);
            var grid = new TableGrid(table, count, _columns, rows, groups) { Blocks = new BlockChildren(blocks) };
            AddBlocks(grid, blocks);

            var seen = new BlockBox(builder._styles.GridOf(table, border), source, BlockKind.Root, grid) { Order = order };
            var above = Captions.Where(static caption => caption.Box.Style.List.CaptionSide != Keyword.Bottom);
            var below = Captions.Where(static caption => caption.Box.Style.List.CaptionSide == Keyword.Bottom);

            return new BlockBox(builder._styles.WrapperOf(table), source, BlockKind.Table, new BlockChildren([.. above.Select(static caption => caption.Around), seen, .. below.Select(static caption => caption.Around)]))
            {
                Placing = placing,
                Order = order,
            };
        }

        /// <summary>Gives the groups as they are laid out: the first header before all, the first footer after all (CSS 2.2, section 17.2).</summary>
        private List<BlockBox> InOrder()
        {
            var header = Groups.Find(static group => group.Style.Box.Display == Keyword.TableHeaderGroup);
            var footer = Groups.Find(static group => group.Style.Box.Display == Keyword.TableFooterGroup);
            List<BlockBox> all = [.. Groups.Where(group => group != header && group != footer)];

            if (header is not null)
            {
                all.Insert(0, header);
            }

            if (footer is not null)
            {
                all.Add(footer);
            }

            return all;
        }

        private void AddRows(BlockBox group)
        {
            var start = _rows.Count;
            var parts = builder.Fixed(PartsOf(group), TableRole.RowGroup, group.Style, group.Source);

            // How many cells of the rows above go through each, and how many of these end before it.
            var through = 0;
            var ending = new int[parts.Count + 1];
            (_held, _freed) = (0, new int[parts.Count + 1]);

            foreach (var (_, row) in parts)
            {
                var index = _rows.Count;
                through -= ending[index - start];
                _held -= _freed[index - start];

                if (!builder.Takes(through, source.Element))
                {
                    break;
                }

                var cells = new List<PlacedCell>();
                _rows.Add((row, _groups.Count, cells));
                var own = AddCells(row, index, start, parts.Count, cells);

                foreach (var cell in cells)
                {
                    ending[index + cell.Rows - start]++;
                    through++;
                }

                if (_hasLines && !builder.Takes(_declared - _held - own, source.Element))
                {
                    break;
                }
            }

            _groups.Add((group, start, _rows.Count - start));

            // No cell goes on in another group, even one that has lost the rows it asked for.
            if (_takenTo > _rows.Count)
            {
                Array.Clear(_taken);
                _takenTo = 0;
            }
        }

        /// <summary>Adds the cells of a row, and gives how many of the declared columns those of this row alone take that none from above does.</summary>
        private int AddCells(BlockBox row, int index, int start, int count, List<PlacedCell> cells)
        {
            var (column, own, end) = (0, 0, start + count);

            foreach (var (_, cell) in builder.Fixed(PartsOf(row), TableRole.Row, row.Style, row.Source))
            {
                column = NextFree(column, index);
                var columns = Held(Math.Max(SpanOf(cell.Source, "colspan", MaxColumnSpan), 1), column);

                if (columns == 0)
                {
                    break;
                }

                var rows = SpanOf(cell.Source, "rowspan", MaxRowSpan) is > 0 and var asked ? Math.Min(asked, end - index) : end - index;
                cells.Add(new PlacedCell(cell, column, columns, rows));
                column += columns;
                _count = Math.Max(_count, column);

                if (rows > 1)
                {
                    Keep(column - columns, columns, index, rows, start);
                }
                else if (_hasLines)
                {
                    own += FreeOf(column - columns, Math.Min(column, _declared), index);
                }
            }

            return own;
        }

        /// <summary>Gives how many columns, from one to another, no cell from a row above takes in a row: one may be over them, where a wide cell goes through another.</summary>
        private int FreeOf(int start, int end, int row)
        {
            var free = Math.Max(end - start, 0);

            for (var column = start; row < _takenTo && column < Math.Min(end, _taken.Length); column++)
            {
                free -= _taken[column] > row ? 1 : 0;
            }

            return free;
        }

        /// <summary>Gives the first column, from one on, that no cell from a row above takes in a row.</summary>
        private int NextFree(int column, int row)
        {
            if (row >= _takenTo || column >= _taken.Length)
            {
                return column;
            }

            var free = _taken.AsSpan(column).IndexOfAnyInRange(0, row);

            return free < 0 ? _taken.Length : column + free;
        }

        /// <summary>Keeps columns for a cell of some rows, from one on, in the group that starts at another.</summary>
        private void Keep(int start, int count, int row, int rows, int group)
        {
            var end = row + rows;

            if (_taken.Length < start + count)
            {
                Array.Resize(ref _taken, Math.Max(start + count, Math.Min(2 * _taken.Length, builder._limits.MaxColumns)));
            }

            for (var column = start; column < start + count; column++)
            {
                var before = _taken[column];
                _taken[column] = Math.Max(before, end);

                if (column >= _declared)
                {
                    continue;
                }

                if (before > row)
                {
                    _freed[before - group]--;
                }
                else
                {
                    _held++;
                }

                _freed[_taken[column] - group]++;
            }

            _takenTo = Math.Max(_takenTo, end);
        }

        private TableRow[] MakeRows(BoxEdges[][]? borders, out List<TableRowGroup> groups)
        {
            groups = [.. _groups.Select(static group => new TableRowGroup(group.Box.Style, group.Start, group.Count))];
            var all = new TableRow[_rows.Count];

            for (var index = 0; index < _rows.Count; index++)
            {
                var (box, group, placed) = _rows[index];
                var cells = new TableCell[placed.Count];

                for (var place = 0; place < cells.Length; place++)
                {
                    // Rows that were left out are none that it takes.
                    var cell = placed[place];
                    cells[place] = MakeCell(cell with { Rows = Math.Min(cell.Rows, groups[group].Start + groups[group].Count - index) }, borders?[index][place]);
                }

                all[index] = new TableRow(box.Style, groups[group], cells);
            }

            return all;
        }

        private TableCell MakeCell(PlacedCell cell, BoxEdges? border)
        {
            var (box, style) = (cell.Box, cell.Box.Style);
            var isHidden = style.List.EmptyCells == Keyword.Hide && !TableGrid.IsCollapsedIn(table) && box.Content is BlockChildren { IsEmpty: true };
            var made = Take(box, new BlockBox(builder._styles.CellOf(style, border, isHidden), box.Source, BlockKind.Root, box.Content, box.IsClipped, box.Marker) { Order = box.Order });

            return new TableCell(made, style, cell.Column, cell.Columns, cell.Rows, isHidden);
        }

        /// <summary>Makes a block for each group, which has one for each row, or for the rows that a cell has together.</summary>
        private void AddBlocks(TableGrid grid, List<Box> blocks)
        {
            var before = 0;

            foreach (var (box, start, count) in _groups)
            {
                var bands = new List<Box>();

                for (var row = start; row < start + count;)
                {
                    var band = grid.BandAt(row, before);
                    bands.Add(MakeBand(band));
                    (before, row) = (row, band.End);
                }

                blocks.Add(Take(box, new BlockBox(builder._styles.RowsOf(box.Style), box.Source, BlockKind.Flow, new BlockChildren(bands.ToArray())) { Order = box.Order }));
            }
        }

        private BlockBox MakeBand(TableBand band)
        {
            var (first, last) = (_rows[band.Start].Box, _rows[band.End - 1].Box);
            var style = builder._styles.RowsOf(first.Style);

            if (band.Count > 1)
            {
                // No page ends in it, and only what its first and its last row ask for is around it.
                style = builder._styles.AnonymousIn(first.Style).With(
                    (PropertyId.BreakBefore, Keywords.ValueOf(first.Style.Page.BreakBefore)),
                    (PropertyId.BreakAfter, Keywords.ValueOf(last.Style.Page.BreakAfter)),
                    (PropertyId.Page, first.Style.Page.Page));
            }

            var box = new BlockBox(style, first.Source, BlockKind.Flow, band) { Order = first.Order };

            for (var row = band.End - 1; row >= band.Start; row--)
            {
                box.AssignBefore(_rows[row].Box.Ends);
                box.AssignBefore(_rows[row].Box.Starts);
            }

            return box;
        }
    }

    /// <summary>A cell, once its place is known.</summary>
    /// <param name="Box">The cell.</param>
    /// <param name="Column">The first column it takes.</param>
    /// <param name="Columns">How many it takes.</param>
    /// <param name="Rows">How many rows it takes.</param>
    private readonly record struct PlacedCell(BlockBox Box, int Column, int Columns, int Rows);
}
