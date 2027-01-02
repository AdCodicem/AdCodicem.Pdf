using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <content>Tables (CSS 2.2, section 17; CSS Tables 3).</content>
internal sealed partial class BlockLayout
{
    /// <summary>How many cells are around what is measured. The columns of a table in one make the cell no wider than what they hold, whatever share they ask for: as in browsers.</summary>
    private int _cellsAround;

    /// <summary>How many columns a table has whose widths are kept from when it is measured until it is laid out. Those of wider ones are found again: a document may have many, each of one cell.</summary>
    private const int MostKept = 64;

    /// <summary>For how many widths of its pages a table is laid out whole to find how high its rows are to be. A document may have a page of its own width for each row.</summary>
    private const int MostStretched = 8;

    /// <summary>What was found of a table and its captions, which may be many: they are gone through once, and not on each page the table is on.</summary>
    private readonly ConditionalWeakTable<BlockBox, Captioned> _captioned = [];

    /// <summary>Gives the width of a box.</summary>
    /// <param name="box">The box.</param>
    /// <param name="sizing">What its style asks for.</param>
    /// <param name="stretched">The width that takes all there is, the margins aside.</param>
    /// <param name="around">The width of what it is in.</param>
    /// <param name="fits">Whether it is as wide as what it holds, where nothing says how wide it is.</param>
    private LayoutUnit WidthOf(Box box, in BoxSizing sizing, LayoutUnit stretched, LayoutUnit around, bool fits) => box is BlockBox { Kind: BlockKind.Table } table
        ? WidthOfTable(table, stretched, around)
        : sizing.WidthIn(stretched, fits || box is ReplacedBox, this);

    /// <summary>Gives the width of a table and of its captions: that of its columns, whatever it asks for, and no less than a caption needs.</summary>
    /// <param name="table">The box of the table and of its captions, which has no border.</param>
    /// <param name="stretched">The width that takes all there is, the margins aside.</param>
    /// <param name="around">What a share of the width is of; null where it is not known.</param>
    private LayoutUnit WidthOfTable(BlockBox table, LayoutUnit stretched, LayoutUnit? around)
    {
        var (grid, least) = _captioned.GetValue(table, Measure);
        var edges = new BoxSizing(grid, around, height: null).Edges.Across;
        var sizes = SizesOf((TableGrid)grid.Content.Value!);
        sizes = new IntrinsicSizes(sizes.Least + edges, sizes.Most + edges);
        var box = ((TableGrid)grid.Content.Value!).Style.Box;
        var width = Asked(box.Width) ?? sizes.Fit(stretched);
        width = Asked(box.MaxWidth) is { } most ? LayoutUnit.Shorter(width, most) : width;
        width = Asked(box.MinWidth) is { } wide ? LayoutUnit.Longer(width, wide) : width;

        return LayoutUnit.Longer(LayoutUnit.Longer(width, sizes.Least), least);

        Captioned Measure(BlockBox table)
        {
            var (least, grid) = (LayoutUnit.Zero, default(BlockBox));

            foreach (var child in table.Blocks!)
            {
                if (child is BlockBox { Content: TableGrid } found)
                {
                    grid = found;
                }
                else if (BoxOpening.Applies(child))
                {
                    least = LayoutUnit.Longer(least, ContributionOf(child, height: null).Least);
                }
            }

            return new Captioned(grid!, least);
        }

        LayoutUnit? Asked(StyleValue value) => value switch
        {
            KeywordValue { Keyword: Keyword.MinContent } => sizes.Least,
            KeywordValue { Keyword: Keyword.MaxContent } => sizes.Most,
            KeywordValue { Keyword: Keyword.FitContent } => sizes.Fit(stretched),
            _ => BoxSizing.LengthOf(value, around) is { } length ? box.BoxSizing == Keyword.ContentBox ? length + edges : length : null,
        };
    }

    /// <summary>Gives how wide the columns of a table may be in all.</summary>
    private IntrinsicSizes SizesOf(TableGrid grid)
    {
        var holdsShares = _cellsAround == 0;

        if ((holdsShares ? grid.Sizes.WithShares : grid.Sizes.Without) is { } known)
        {
            return known;
        }

        var sizes = WidthsOf(grid).Measure(holdsShares);
        grid.Sizes = holdsShares ? grid.Sizes with { WithShares = sizes } : grid.Sizes with { Without = sizes };
        grid.Widths = grid.ColumnCount > MostKept ? null : grid.Widths;

        return sizes;
    }

    private ColumnWidths WidthsOf(TableGrid grid)
    {
        if (grid.Widths is { } known)
        {
            return known;
        }

        // What the cells hold has no part in it where the table says how wide it is (CSS 2.2, section 17.5.2.1).
        var isFixed = grid.Style.Box is { TableLayout: Keyword.Fixed, Width: not KeywordValue };
        ColumnWidths widths = isFixed ? new FixedColumns(grid.ColumnCount, grid.Spacing.Across, BoxSizing.IsShare(grid.Style.Box.Width)) : new AutomaticColumns(grid.ColumnCount, grid.Spacing.Across);

        foreach (var column in grid.Columns)
        {
            // A group says how wide its columns are where it names none of them (HTML Standard, 4.9.3). Where it does, browsers take a length from it, and no share.
            var own = (column.Style ?? column.Group?.Style) is { } asked ? DemandOf(asked, default, LayoutUnit.Zero) : default;

            if (!isFixed && !own.IsGiven && column.Group?.Style.Box.Width is LengthValue least)
            {
                own = own with { Most = LayoutUnit.Of(least.Pixels), IsGiven = true };
            }

            widths.AddColumns(column.Start, column.Count, own);
        }

        for (var row = 0; row < grid.Rows.Count && !(isFixed && row > 0); row++)
        {
            foreach (var cell in grid.Rows[row].Cells)
            {
                Check();
                var edges = new BoxSizing(cell.Box, width: null, height: null).Edges.Across;

                if (isFixed)
                {
                    var added = cell.Style.Box.BoxSizing == Keyword.ContentBox ? edges : LayoutUnit.Zero;
                    widths.AddCell(cell.Column, cell.Columns, DemandOf(cell.Style, default, edges, isHeld: false) with { Least = added });
                    continue;
                }

                _cellsAround++;
                widths.AddCell(cell.Column, cell.Columns, DemandOf(cell.Style, ContributionOf(cell.Box, height: null), edges));
                _cellsAround--;
            }
        }

        return grid.Widths = widths;
    }

    /// <summary>Gives what a cell or a column asks for, from what it holds (CSS Tables 3, section 4.2).</summary>
    /// <param name="style">What it says.</param>
    /// <param name="held">The widths of what it holds, its border and its padding in.</param>
    /// <param name="edges">Its border and its padding.</param>
    /// <param name="isHeld">Whether it is held to the least that it says: it is not where what it holds has no part in the widths.</param>
    private static ColumnDemand DemandOf(ComputedStyle style, IntrinsicSizes held, LayoutUnit edges, bool isHeld = true)
    {
        var box = style.Box;
        var added = box.BoxSizing == Keyword.ContentBox ? edges : LayoutUnit.Zero;
        var given = box.Width is LengthValue width ? LayoutUnit.Of(width.Pixels) + added : default(LayoutUnit?);
        var (least, most) = (held.Least, given ?? held.Most);
        var share = box.Width is PercentageValue { Percent: > 0 and var asked } ? asked : default(double?);

        if (box.MaxWidth is LengthValue widest)
        {
            var limit = LayoutUnit.Of(widest.Pixels) + added;
            (least, most) = (LayoutUnit.Shorter(least, limit), LayoutUnit.Shorter(most, limit));
        }

        least = isHeld && box.MinWidth is LengthValue narrowest ? LayoutUnit.Longer(least, LayoutUnit.Of(narrowest.Pixels) + added) : least;

        return new ColumnDemand(least, LayoutUnit.Longer(least, most), share, given is not null);
    }

    /// <summary>Gives where the columns are in a width.</summary>
    private ColumnPlaces PlacesOf(TableGrid grid, LayoutUnit width)
    {
        if (grid.Places is not { } known || known.Width != width)
        {
            grid.Places = known = (width, WidthsOf(grid).PlacesFor(width));
        }

        return known.Places;
    }

    /// <summary>Finds how high the rows are where the table is to be higher than they are. All are laid out for it. On pages nothing but their heights is kept.</summary>
    /// <param name="grid">The table.</param>
    /// <param name="width">The width of its columns in all.</param>
    /// <param name="height">How high they are to be in all, at least.</param>
    /// <param name="isKept">Whether the table is laid out whole next: what its rows are is then kept for it. Otherwise what is in many tables one in the other would be laid out again for each.</param>
    private void Stretch(TableGrid grid, LayoutUnit width, LayoutUnit height, bool isKept)
    {
        foreach (var (foundWidth, foundHeight, found) in grid.Heights)
        {
            if (foundWidth == width && foundHeight == height)
            {
                grid.Stretched = found;

                return;
            }
        }

        if (grid.Heights.Count == MostStretched)
        {
            grid.Stretched = grid.Heights[0].Sizes;

            return;
        }

        var sizes = new RowSize[grid.Rows.Count];

        for (var start = 0; start < sizes.Length;)
        {
            var band = grid.BandAt(start, before: start);
            var rows = new LaidOutRows(band);
            LayOut(rows, width);
            rows.Sizes.CopyTo(sizes.AsSpan(start));

            if (isKept)
            {
                grid.Kept.Enqueue(rows);
            }

            start = band.End;
        }

        ShareOut(grid, sizes, height);
        grid.Heights.Add((width, height, sizes));
        grid.Stretched = sizes;
    }

    /// <summary>Makes rows higher until they come to a height: first their groups, those of the body where there is one, then those of each (CSS 2.2, section 17.5.3, leaves it to the browsers).</summary>
    private static void ShareOut(TableGrid grid, RowSize[] sizes, LayoutUnit height)
    {
        var hasBody = grid.Groups.Any(IsOfBody);
        var groups = grid.Groups.Where(group => group.Count > 0 && (!hasBody || IsOfBody(group))).ToArray();
        var heights = new RowSize[groups.Length];
        var spacing = grid.Spacing.Down;
        var others = height - spacing;

        foreach (var group in grid.Groups.Where(static group => group.Count > 0))
        {
            others -= HeightOf(group) + spacing;
        }

        for (var index = 0; index < groups.Length; index++)
        {
            heights[index] = new RowSize(HeightOf(groups[index]), IsGiven: false, Share: null, StartsCells: false);
            others += heights[index].Height;
        }

        RowHeights.Fill(heights, others, others);

        for (var index = 0; index < groups.Length; index++)
        {
            var (start, count, whole) = (groups[index].Start, groups[index].Count, heights[index].Height);
            RowHeights.Fill(sizes.AsSpan(start, count), whole - SpacesIn(groups[index]), whole);
        }

        LayoutUnit HeightOf(TableRowGroup group)
        {
            var sum = SpacesIn(group);

            for (var row = group.Start; row < group.Start + group.Count; row++)
            {
                sum += sizes[row].Height;
            }

            return sum;
        }

        LayoutUnit SpacesIn(TableRowGroup group)
        {
            var shown = 0;

            for (var row = group.Start; row < group.Start + group.Count; row++)
            {
                shown += grid.Rows[row].IsCollapsed ? 0 : 1;
            }

            return LayoutUnit.Of(spacing.Pixels * Math.Max(shown - 1, 0));
        }

        static bool IsOfBody(TableRowGroup group) => group.Count > 0 && group.Style.Box.Display is not (Keyword.TableHeaderGroup or Keyword.TableFooterGroup);
    }

    /// <summary>Lays out the cells of some rows, and finds how high these are for them.</summary>
    private void LayOut(LaidOutRows rows, LayoutUnit width)
    {
        var (grid, band) = (rows.Band.Grid, rows.Band);
        var places = PlacesOf(grid, width);
        var within = width - grid.Spacing.Across - grid.Spacing.Across;

        for (var row = band.Start; row < band.End; row++)
        {
            var size = Given(default, grid.Rows[row].Style, LayoutUnit.Zero);
            var (above, below) = (LayoutUnit.Zero, LayoutUnit.Zero);

            foreach (var cell in grid.Rows[row].Cells)
            {
                var around = new ContainingBlock(places.WidthOf(cell.Column, cell.Columns), Height: null, grid.Style.IsRightToLeft, within, width);
                var fragment = (BoxFragment)LayOut(BlockFrame.Alone(cell.Box, isCell: true), around, fits: false).Fragment;

                // A share of the width is of that of its row, as in browsers.
                var shift = BoxSizing.ShiftOf(cell.Box.Style, around with { Width = within });
                var edges = fragment.Border.Down + fragment.Padding.Down;
                var asked = Given(size with { Height = fragment.Height }, cell.Style, cell.Style.Box.BoxSizing == Keyword.ContentBox ? edges : LayoutUnit.Zero);
                var baseline = IsOnBaseline(cell) ? fragment.FirstLine?.Baseline ?? fragment.Height - fragment.Border.Bottom - fragment.Padding.Bottom : default(LayoutUnit?);
                rows.Cells.Add(new LaidOutCell(cell, row, fragment, shift, asked.Height, baseline));
                above = LayoutUnit.Longer(above, baseline ?? LayoutUnit.Zero);

                if (cell.Rows > 1)
                {
                    size = size with { StartsCells = true };
                    continue;
                }

                size = asked with { Height = LayoutUnit.Longer(size.Height, asked.Height) };
                below = LayoutUnit.Longer(below, baseline is { } own ? fragment.Height - own : LayoutUnit.Zero);
            }

            rows.Baselines[row - band.Start] = above;
            rows.Sizes[row - band.Start] = grid.Rows[row].IsCollapsed ? default : size with { Height = LayoutUnit.Longer(size.Height, above + below) };
        }

        if (band.Count > 1)
        {
            foreach (var cell in rows.Cells.Where(static cell => cell.Cell.Rows > 1).OrderBy(static cell => cell.Row + cell.Cell.Rows).ThenByDescending(static cell => cell.Row))
            {
                // As many rows as the band has are gone through for each.
                cancellationToken.ThrowIfCancellationRequested();
                RowHeights.Suit(rows.Sizes.AsSpan(cell.Row - band.Start, cell.Cell.Rows), LayoutUnit.Of(cell.Height.Pixels - (grid.Spacing.Down.Pixels * (cell.Cell.Rows - 1))));
            }
        }
    }

    /// <summary>Gives a row the height that it asks for, or that a cell of it does.</summary>
    private static RowSize Given(RowSize size, ComputedStyle style, LayoutUnit edges) => style.Box.Height switch
    {
        LengthValue height => size with { Height = LayoutUnit.Longer(size.Height, LayoutUnit.Of(height.Pixels) + edges), IsGiven = true },
        PercentageValue { Percent: > 0 and var share } => size with { Share = Math.Max(size.Share ?? 0, share) },
        _ => size,
    };

    /// <summary>Gives whether the first line of a cell stands where those of the others of its row do: any value but three says so (CSS 2.2, section 17.5.3).</summary>
    private static bool IsOnBaseline(in TableCell cell) =>
        cell.Style.Box.VerticalAlign is not KeywordValue { Keyword: Keyword.Top or Keyword.Middle or Keyword.Bottom } && cell.Box.Content is not BlockChildren { IsEmpty: true };

    /// <summary>Lays out rows, each cell as high as its rows are.</summary>
    /// <param name="frame">The block that has them.</param>
    /// <param name="band">The rows.</param>
    /// <param name="width">The width of the columns in all.</param>
    private BandFragment LayOutBand(BlockFrame frame, TableBand band, LayoutUnit width)
    {
        var grid = band.Grid;

        if (!grid.Kept.TryDequeue(out var rows))
        {
            rows = new LaidOutRows(band);
            LayOut(rows, width);
        }

        if (grid.Stretched is { } stretched)
        {
            for (var row = 0; row < band.Count; row++)
            {
                // What was found in another width may be less than they need in this one.
                rows.Sizes[row] = rows.Sizes[row] with { Height = LayoutUnit.Longer(rows.Sizes[row].Height, stretched[band.Start + row].Height) };
            }
        }

        var places = PlacesOf(grid, width);
        var tops = new LayoutUnit[band.Count + 1];
        var at = LayoutUnit.Zero;

        for (var row = 0; row < band.Count; row++)
        {
            at += grid.Rows[band.Start + row].IsCollapsed ? LayoutUnit.Zero : grid.Spacing.Down;
            tops[row] = at;
            at += rows.Sizes[row].Height;
        }

        tops[^1] = at;
        var cells = new List<PlacedFragment>(rows.Cells.Count);
        var seen = new List<(TableCell, int, LayoutUnit, LayoutUnit)>(rows.Cells.Count);
        var line = default(FirstLine?);

        foreach (var cell in rows.Cells)
        {
            if (grid.Rows[cell.Row].IsCollapsed)
            {
                continue;
            }

            var (first, last) = (cell.Row - band.Start, cell.Row - band.Start + cell.Cell.Rows - 1);
            var height = tops[last] + rows.Sizes[last].Height - tops[first];
            var room = height - cell.Fragment.Height;
            var down = cell.Baseline is { } own ? rows.Baselines[first] - own : cell.Cell.Style.Box.VerticalAlign switch
            {
                KeywordValue { Keyword: Keyword.Top } => LayoutUnit.Zero,
                KeywordValue { Keyword: Keyword.Bottom } => room,
                _ => new LayoutUnit(room.Count / 2),
            };
            var placed = cell.Fragment.Stretched(height, LayoutUnit.Longer(down, LayoutUnit.Zero));
            seen.Add((cell.Cell, cell.Row, tops[first], height));
            var (x, y) = (places.StartOf(cell.Cell.Column) + cell.Shift.Left, tops[first] + cell.Shift.Top);
            PlaceAbsolutes(frame, placed, x, y);
            cells.Add(new PlacedFragment(x, y, placed));

            // What is beside the table stands where the cells of its first row do together (CSS 2.2, section 17.5.3).
            if (first == 0 && cell.Baseline is not null)
            {
                line ??= new FirstLine(tops[0] + (placed.FirstLine?.Top ?? LayoutUnit.Zero), tops[0] + rows.Baselines[0]);
            }
        }

        var end = at + (band.End == grid.Rows.Count ? grid.Spacing.Down : LayoutUnit.Zero);

        if (line is null)
        {
            // None does: it stands where the lowest of what the cells may hold ends.
            var least = rows.Cells.Where(static cell => cell is { Cell.Rows: 1 }).Where(cell => cell.Row == band.Start).Select(static cell => cell.Fragment.Border.Bottom + cell.Fragment.Padding.Bottom).DefaultIfEmpty().Min();
            line = new FirstLine(tops[0], tops[0] + rows.Sizes[0].Height - least);
        }

        var areas = new BandAreas(band, places, tops);

        var fragment = new BandFragment(width, end, cells, line, areas.Backgrounds(seen), areas.Borders(cancellationToken));

        if (band.End == grid.Rows.Count)
        {
            grid.LetGo();
        }

        return fragment;
    }

    /// <summary>Puts at their place the absolutely positioned boxes of a cell that it contains, now that it is as high as its row, and has what is around it know of the others.</summary>
    /// <param name="frame">The block that has the row.</param>
    /// <param name="cell">The cell.</param>
    /// <param name="left">Where it starts, from that block.</param>
    /// <param name="top">Where it does above.</param>
    private void PlaceAbsolutes(BlockFrame frame, BoxFragment cell, LayoutUnit left, LayoutUnit top)
    {
        if (cell.Unplaced.Count == 0)
        {
            return;
        }

        if (StackingOrder.IsPositioned(cell.BoxStyle))
        {
            var within = new ContainingBlock(cell.Width - cell.Border.Across, cell.Height - cell.Border.Down, cell.BoxStyle.IsRightToLeft);
            cell.Add(cell.Unplaced.Select(box => LayOutAbsolute(box, cell.Border.Left, cell.Border.Top, within, done: default, page: null, LayoutUnit.Max)));
            cell.Settle();

            return;
        }

        var (x, y) = (frame.ContentLeft + left, frame.TopOf(default) + frame.Edges.Top + top);

        foreach (var box in cell.Unplaced)
        {
            frame.Contain(box.Moved(x, y), frame.Meet(line: -1));
        }
    }

    /// <summary>What was found of a table and its captions.</summary>
    /// <param name="Grid">The box that is seen of the table.</param>
    /// <param name="Least">The width no caption goes under.</param>
    private sealed record Captioned(BlockBox Grid, LayoutUnit Least);

    /// <summary>A cell laid out, before its row has a height.</summary>
    /// <param name="Cell">The cell.</param>
    /// <param name="Row">Its first row.</param>
    /// <param name="Fragment">What it is, as high as what it holds.</param>
    /// <param name="Shift">How far its style moves it from its place.</param>
    /// <param name="Height">How high it asks to be at least.</param>
    /// <param name="Baseline">Where its first line stands, where it is to be with those of the others; null where it is not.</param>
    internal readonly record struct LaidOutCell(TableCell Cell, int Row, BoxFragment Fragment, (LayoutUnit Left, LayoutUnit Top) Shift, LayoutUnit Height, LayoutUnit? Baseline);

    /// <summary>Rows under way.</summary>
    /// <param name="band">Which.</param>
    internal sealed class LaidOutRows(TableBand band)
    {
        /// <summary>Gets which they are.</summary>
        internal TableBand Band { get; } = band;

        /// <summary>Gets their cells.</summary>
        internal List<LaidOutCell> Cells { get; } = [];

        /// <summary>Gets how high each is.</summary>
        internal RowSize[] Sizes { get; } = new RowSize[band.Count];

        /// <summary>Gets where the first lines of the cells of each stand, from its top.</summary>
        internal LayoutUnit[] Baselines { get; } = new LayoutUnit[band.Count];
    }
}
