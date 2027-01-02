using System.Runtime.InteropServices;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Lays out the items of a flexible box (CSS Flexible Box Layout 1, section 9), where no page ends in it.</summary>
/// <remarks>
/// Lengths along a line are from where its items are put, and lengths across from where the lines are: each item is given its place from the left and the top
/// once all are known. An item is laid out to know what its height is, and again only where another that it is given shows in it
/// (<see cref="ItemHeights"/>).
/// </remarks>
internal sealed class FlexLayout
{
    private readonly BlockLayout _boxes;
    private readonly ComputedStyle _style;
    private readonly ContainingBlock _inside;
    private readonly Func<LayoutUnit, LayoutUnit> _heightWith;

    /// <summary>Whether the items go one under the other, and the lines side by side.</summary>
    private readonly bool _isColumn;

    private readonly bool _isMultiLine;

    /// <summary>Whether a line goes the other way than the text or the blocks do.</summary>
    private readonly bool _isReversed;

    /// <summary>Whether the lines go the other way than blocks do.</summary>
    private readonly bool _isWrapReversed;

    /// <summary>Whether a line is put from the right or from the bottom.</summary>
    private readonly bool _isFromMainEnd;

    /// <summary>Whether the lines are.</summary>
    private readonly bool _isFromCrossEnd;

    private readonly LayoutUnit _mainGap;
    private readonly LayoutUnit _crossGap;

    private readonly List<FlexItem> _items = [];
    private readonly List<FlexLine> _lines = [];

    /// <summary>The items of a line that may still grow or shrink.</summary>
    private readonly List<FlexItem> _active = [];

    /// <summary>The cross size of the line of each item that is not there.</summary>
    private Dictionary<FlexItem, LayoutUnit>? _struts;

    /// <summary>Reads the style of a flexible box.</summary>
    /// <param name="boxes">What lays out the items.</param>
    /// <param name="box">The flexible box.</param>
    /// <param name="inside">What it holds, whose height is known where its style gives it.</param>
    /// <param name="heightWith">Gives the height of what it holds once it is known what the items take.</param>
    internal FlexLayout(BlockLayout boxes, BlockBox box, in ContainingBlock inside, Func<LayoutUnit, LayoutUnit> heightWith)
    {
        (_boxes, _style, _inside, _heightWith) = (boxes, box.Style, inside, heightWith);
        var flex = _style.Flex;
        _isColumn = flex.FlexDirection is Keyword.Column or Keyword.ColumnReverse;
        _isReversed = flex.FlexDirection is Keyword.RowReverse or Keyword.ColumnReverse;
        _isMultiLine = flex.FlexWrap != Keyword.Nowrap;
        _isWrapReversed = flex.FlexWrap == Keyword.WrapReverse;
        _isFromMainEnd = _isReversed != (!_isColumn && inside.IsRightToLeft);
        _isFromCrossEnd = _isWrapReversed != (_isColumn && inside.IsRightToLeft);
        var (rows, columns) = (GapOf(flex.RowGap, inside.Height), GapOf(flex.ColumnGap, inside.Width));
        (_mainGap, _crossGap) = _isColumn ? (rows, columns) : (columns, rows);
    }

    /// <summary>Gets the items, in the order they are put, each at its place once <see cref="LayOut"/> has returned.</summary>
    internal IReadOnlyList<FlexItem> Items => _items;

    /// <summary>Gets the height of what the flexible box holds.</summary>
    internal LayoutUnit Height { get; private set; }

    /// <summary>Gets where the first line of the flexible box is, which it stands on among others (section 8.5); null where it has no item.</summary>
    internal FirstLine? FirstLine { get; private set; }

    /// <summary>Gets where it stands by its last line, from the top of what it holds; null where it has no item.</summary>
    internal LayoutUnit? LastBaseline { get; private set; }

    /// <summary>Gives the widths of a flexible box that depend on nothing around it (section 9.9).</summary>
    /// <param name="boxes">What measures the items.</param>
    /// <param name="box">The flexible box.</param>
    /// <param name="children">What it holds.</param>
    /// <param name="height">The height of what it holds; null where it is not known.</param>
    /// <returns>The widths of what it holds.</returns>
    internal static IntrinsicSizes Measure(BlockLayout boxes, BlockBox box, BlockChildren children, LayoutUnit? height)
    {
        var flex = box.Style.Flex;
        var isColumn = flex.FlexDirection is Keyword.Column or Keyword.ColumnReverse;
        var isMultiLine = flex.FlexWrap != Keyword.Nowrap;
        var gap = GapOf(flex.ColumnGap, whole: null);
        var (least, most, longestLeast, longestMost, count) = (LayoutUnit.Zero, LayoutUnit.Zero, LayoutUnit.Zero, LayoutUnit.Zero, 0);

        foreach (var child in children)
        {
            boxes.Check();

            if (child.Placing == BoxPlacing.Absolute || child.Style.Text.Visibility == Keyword.Collapse)
            {
                continue;
            }

            var sizing = new BoxSizing(child, width: null, height);
            var own = isColumn ? sizing.ContributionOf(boxes) : sizing.ItemContributionOf(isMultiLine, isMultiLine ? null : HeightStretched(sizing, SelfAlignment.Of(child.Style, box.Style), height), boxes);
            var before = count++ == 0 ? LayoutUnit.Zero : gap;
            (least, most) = (least + before + own.Least, most + before + own.Most);
            (longestLeast, longestMost) = (LayoutUnit.Longer(longestLeast, own.Least), LayoutUnit.Longer(longestMost, own.Most));
        }

        if (!isColumn)
        {
            return new IntrinsicSizes(LayoutUnit.Longer(isMultiLine ? longestLeast : least, LayoutUnit.Zero), LayoutUnit.Longer(most, LayoutUnit.Zero));
        }

        if (isMultiLine && (height ?? MostHeightOf(box)) is { } room)
        {
            // How many columns there are is known once the items are laid out, as wide as the widest asks for.
            var columns = new FlexLayout(boxes, box, new ContainingBlock(longestMost, height, box.Style.IsRightToLeft), static content => content);
            longestMost = LayoutUnit.Longer(longestMost, columns.WidthOfColumns(children, room));
        }

        return new IntrinsicSizes(longestLeast, longestMost);
    }

    /// <summary>Lays out the items, and gives each its place.</summary>
    /// <param name="children">What the flexible box holds. What is out of the flow is not looked at.</param>
    internal void LayOut(BlockChildren children)
    {
        Gather(children);
        var room = _isColumn ? _inside.Height ?? MostHeight : _inside.Width;
        Size(room);

        if (_items.Exists(static item => item.IsCollapsed))
        {
            // The lines they were in keep their cross size, and all the rest is as if they were not there (section 4.4).
            _struts = [];

            foreach (var line in _lines)
            {
                foreach (var item in ItemsOf(line))
                {
                    if (item.IsCollapsed)
                    {
                        _struts.Add(item, line.Cross);
                        (item.Hypothetical, item.MainMargins) = (LayoutUnit.Zero, LayoutUnit.Zero);
                    }
                }
            }

            Size(room);
        }

        Place();
    }

    /// <summary>Gets or sets the most height of what the flexible box holds; null where its style says none.</summary>
    internal LayoutUnit? MostHeight { get; init; }

    private static LayoutUnit? MostHeightOf(BlockBox box)
    {
        var sizing = new BoxSizing(box, width: null, height: null);

        return sizing.MostInnerHeight;
    }

    private static LayoutUnit GapOf(StyleValue gap, LayoutUnit? whole) => BoxSizing.LengthOf(gap, whole) ?? LayoutUnit.Zero;

    private LayoutUnit WidthOfColumns(BlockChildren children, LayoutUnit room)
    {
        Gather(children);
        Collect(room);
        var width = LayoutUnit.Zero;

        for (var index = 0; index < _lines.Count; index++)
        {
            var line = LayoutUnit.Zero;

            foreach (var item in ItemsOf(_lines[index]))
            {
                line = LayoutUnit.Longer(line, item.OuterCross);
            }

            width += line + (index == 0 ? LayoutUnit.Zero : _crossGap);
        }

        return width;
    }

    private ReadOnlySpan<FlexItem> ItemsOf(in FlexLine line) => CollectionsMarshal.AsSpan(_items).Slice(line.First, line.Count);

    /// <summary>Reads the items, in the order that <c>order</c> puts them (section 5.4), and gives each the size it has before it grows or shrinks (section 9.2).</summary>
    private void Gather(BlockChildren children)
    {
        var isOrdered = true;

        foreach (var child in children)
        {
            if (child.Placing == BoxPlacing.Absolute)
            {
                continue;
            }

            var item = new FlexItem(child, new BoxSizing(child, _inside.Width, _inside.Height) { IsAroundRightToLeft = _inside.IsRightToLeft }, SelfAlignment.Of(child.Style, _style));
            isOrdered &= _items.Count == 0 || _items[^1].Box.Style.Flex.Order <= child.Style.Flex.Order;
            _items.Add(item);

            if (_isColumn)
            {
                SizeInColumn(item);
            }
            else
            {
                SizeInRow(item);
            }
        }

        if (!isOrdered)
        {
            // Those of the same order stay as they are in the document, which a list that sorts itself does not see to.
            var sorted = _items.OrderBy(static item => item.Box.Style.Flex.Order).ToList();
            _items.Clear();
            _items.AddRange(sorted);
        }
    }

    private void SizeInRow(FlexItem item)
    {
        var (sizing, margins) = (item.Sizing, item.Sizing.Margins);
        (item.MainMargins, item.CrossMargins, item.MainEdges) = (margins.Across, margins.Down, sizing.Edges.Across);
        var available = _inside.Width - margins.Across;
        var height = HeightStretched(item);
        item.Base = sizing.BaseWidth(available, height, _boxes);
        item.Most = sizing.MostWidth(available, _boxes);

        if (!sizing.IsBaseWidthOwn)
        {
            item.Least = sizing.LeastWidth(available, height, _boxes);
        }

        Hold(item);
    }

    private void SizeInColumn(FlexItem item)
    {
        var (sizing, margins) = (item.Sizing, item.Sizing.Margins);
        (item.MainMargins, item.CrossMargins, item.MainEdges) = (margins.Down, margins.Across, sizing.Edges.Down);
        item.Cross = WidthIn(item, _inside.Width, isLine: !_isMultiLine);
        item.Base = sizing.BaseHeight ?? sizing.HeightFrom(item.Cross) ?? ContentHeight(item);
        item.Most = sizing.IsNeverHigherThanContent ? ContentHeight(item) : sizing.MostHeight ?? LayoutUnit.Max;

        if (!sizing.IsBaseHeightOwn)
        {
            item.Least = LeastHeight(item);
        }

        Hold(item);
    }

    /// <summary>Gives the height of an item that is as high as its line, where that is known before the line is: it has one line, whose height is that of the flexible box (section 9.8).</summary>
    private LayoutUnit? HeightStretched(FlexItem item) => _isMultiLine ? null : HeightStretched(item.Sizing, item.Alignment, _inside.Height);

    private static LayoutUnit? HeightStretched(in BoxSizing sizing, SelfAlignment alignment, LayoutUnit? line) =>
        line is { } height && IsStretchedDown(sizing, alignment) ? sizing.Held(height - sizing.Margins.Down) : null;

    /// <summary>Gives the width of an item of a column.</summary>
    /// <param name="item">The item.</param>
    /// <param name="width">That of its line, or what there is for it.</param>
    /// <param name="isLine">Whether it is that of its line, which an item may be stretched to.</param>
    private LayoutUnit WidthIn(FlexItem item, LayoutUnit width, bool isLine)
    {
        var available = LayoutUnit.Longer(width - item.CrossMargins, item.Sizing.Edges.Across);

        return isLine && IsStretched(item) ? item.Sizing.WidthStretched(available, _boxes) : item.Sizing.WidthIn(available, fits: true, _boxes);
    }

    private LayoutUnit ContentHeight(FlexItem item) => _boxes.LayOutItem(item.Box, _inside, new ItemSize(item.Cross, ItemHeight.OfContent)).Fragment.Height;

    private LayoutUnit LeastHeight(FlexItem item) =>
        item.Sizing.IsNeverLowerThanContent ? ContentHeight(item)
        : item.Sizing.IsLeastHeightOfContent ? item.Sizing.LeastHeightWith(ContentHeight(item), !item.Sizing.IsWidthOfHeight || (!_isMultiLine && IsStretched(item)) ? item.Cross : null) : item.Sizing.LeastHeight;

    /// <summary>Gives whether an item is as high, or as wide, as its line is across (section 8.3).</summary>
    private bool IsStretched(FlexItem item)
    {
        if (!_isColumn)
        {
            return IsStretchedDown(item.Sizing, item.Alignment);
        }

        var (_, right, _, left) = item.Sizing.AutoMargins;

        return item.Alignment.Place == ItemAlignment.Stretch && item.Sizing.IsWidthAuto && !left && !right;
    }

    private static bool IsStretchedDown(in BoxSizing sizing, SelfAlignment alignment)
    {
        var (top, _, bottom, _) = sizing.AutoMargins;

        return alignment.Place == ItemAlignment.Stretch && sizing.IsHeightAuto && !top && !bottom;
    }

    private static void Hold(FlexItem item) =>
        item.Hypothetical = LayoutUnit.Longer(item.MainEdges, LayoutUnit.Longer(item.Least ?? LayoutUnit.Zero, LayoutUnit.Shorter(item.Base, item.Most)));

    /// <summary>Puts the items in lines, gives them their sizes, and the lines theirs (sections 9.3 and 9.4).</summary>
    /// <param name="room">What a line may be long; null where nothing says it.</param>
    private void Size(LayoutUnit? room)
    {
        Collect(room);
        var main = _inside.Width;

        if (_isColumn)
        {
            var longest = LayoutUnit.Zero;

            foreach (var line in _lines)
            {
                longest = LayoutUnit.Longer(longest, LengthOf(line));
            }

            main = Height = _inside.Height ?? _heightWith(longest);
        }

        var lines = CollectionsMarshal.AsSpan(_lines);

        foreach (ref var line in lines)
        {
            Flex(ItemsOf(line), main);

            foreach (var item in ItemsOf(line))
            {
                SizeAcross(item);
            }

            SizeAcross(ref line);
        }

        SizeLines(lines);

        foreach (ref var line in lines)
        {
            foreach (var item in ItemsOf(line))
            {
                Stretch(item, line.Cross);
            }
        }
    }

    private LayoutUnit LengthOf(in FlexLine line)
    {
        var length = new LayoutUnit(int.CreateSaturating((long)_mainGap.Count * Math.Max(line.Count - 1, 0)));

        foreach (var item in ItemsOf(line))
        {
            length += item.Hypothetical + item.MainMargins;
        }

        return length;
    }

    /// <summary>Puts the items in lines (section 9.3). Those that are not there are in none, and give theirs the cross size it had with them.</summary>
    private void Collect(LayoutUnit? room)
    {
        _lines.Clear();
        var (shown, first) = (0, 0);
        var (length, strut) = (LayoutUnit.Zero, LayoutUnit.Zero);

        for (var index = 0; index < _items.Count; index++)
        {
            var item = _items[index];
            var isGone = _struts is not null && item.IsCollapsed;
            var outer = item.Hypothetical + item.MainMargins;
            var gap = shown == first || isGone ? LayoutUnit.Zero : _mainGap;

            if (_isMultiLine && shown > first && length + gap + outer > room)
            {
                _lines.Add(new FlexLine(first, shown - first) { Strut = strut });
                (first, length, strut, gap) = (shown, LayoutUnit.Zero, LayoutUnit.Zero, LayoutUnit.Zero);
            }

            length += gap + outer;

            if (isGone)
            {
                strut = LayoutUnit.Longer(strut, _struts![item]);
            }
            else
            {
                _items[shown++] = item;
            }
        }

        _items.RemoveRange(shown, _items.Count - shown);

        if (shown > first || strut > LayoutUnit.Zero)
        {
            _lines.Add(new FlexLine(first, shown - first) { Strut = strut });
        }
    }

    /// <summary>Has the items of a line grow or shrink to its length (section 9.7).</summary>
    private void Flex(ReadOnlySpan<FlexItem> items, LayoutUnit length)
    {
        long taken = (long)_mainGap.Count * Math.Max(items.Length - 1, 0);
        var outer = taken;

        foreach (var item in items)
        {
            outer += item.Hypothetical.Count + (long)item.MainMargins.Count;
        }

        var grows = outer < length.Count;
        var initial = length.Count - taken;
        _active.Clear();

        foreach (var item in items)
        {
            initial -= item.MainMargins.Count;

            if ((grows ? item.Grow : item.Shrink) == 0 || (grows ? item.Base > item.Hypothetical : item.Base < item.Hypothetical))
            {
                item.Main = item.Hypothetical;
                initial -= item.Main.Count;
            }
            else
            {
                // One that grows is never under its least size, which it started from.
                item.Least ??= grows ? null : _isColumn ? LeastHeight(item) : item.Sizing.LeastWidth(_inside.Width - item.MainMargins, HeightStretched(item), _boxes);
                initial -= item.Base.Count;
                _active.Add(item);
            }
        }

        // What there would be for those still to be sized, were they to stay as they are. Each turn sizes one at least.
        var free = initial;

        while (_active.Count > 0)
        {
            _boxes.Check();
            free = Share(free, initial, grows);
        }
    }

    /// <summary>Shares the room between the items that are not sized, and sizes those that it takes past what they are held to, or all.</summary>
    /// <returns>The room for those that are left.</returns>
    private long Share(long free, long initial, bool grows)
    {
        var (factors, weights) = (0.0, 0.0);

        foreach (var item in _active)
        {
            factors += grows ? item.Grow : item.Shrink;
            weights += WeightOf(item, grows);
        }

        double shared = free;

        if (factors < 1 && Math.Abs(initial * factors) < Math.Abs(shared))
        {
            shared = initial * factors;
        }

        // Each has what the sum so far comes to: cut to 64ths one by one, they would not come to the length of the line.
        var (sum, given, violation) = (0.0, 0L, 0L);

        foreach (var item in _active)
        {
            sum += WeightOf(item, grows);
            var upTo = weights > 0 ? (long)Math.Round(shared * (sum / weights)) : 0;
            var size = item.Base.Count + upTo - given;
            given = upTo;
            var held = Math.Max(Math.Max(Math.Min(size, item.Most.Count), (item.Least ?? LayoutUnit.Zero).Count), item.MainEdges.Count);
            item.Main = new LayoutUnit(int.CreateSaturating(held));
            item.Violation = held - size;
            violation += item.Violation;
        }

        var left = 0;

        for (var index = 0; index < _active.Count; index++)
        {
            var item = _active[index];

            if (violation == 0 || (violation > 0 ? item.Violation > 0 : item.Violation < 0))
            {
                free -= item.Main.Count - (long)item.Base.Count;
            }
            else
            {
                _active[left++] = item;
            }
        }

        _active.RemoveRange(left, _active.Count - left);

        return free;
    }

    private static double WeightOf(FlexItem item, bool grows) => grows ? item.Grow : item.Shrink * Math.Max((item.Base - item.MainEdges).Count, 0);

    /// <summary>Gives an item the cross size it has before its line has one (section 9.4).</summary>
    private void SizeAcross(FlexItem item)
    {
        if (_isColumn)
        {
            if (_isMultiLine || !IsStretched(item))
            {
                item.Cross = item.Sizing.WidthOfRatio(item.Main, _inside.Width - item.CrossMargins, _boxes) ?? item.Cross;
            }

            return;
        }

        item.Result = _boxes.LayOutItem(item.Box, _inside, new ItemSize(item.Main, HeightStretched(item) is { } height ? new GivenHeight(height, IsDefinite: true) : ItemHeight.OfStyle));
        item.Cross = item.Result.Fragment.Height;
    }

    private void SizeAcross(ref FlexLine line)
    {
        var (cross, first, last) = (LayoutUnit.Zero, BaselineGroup.None, BaselineGroup.None);

        foreach (var item in ItemsOf(line))
        {
            if (StandOf(item) is { } stand)
            {
                var above = item.Sizing.Margins.Top + stand;
                var below = item.OuterCross - above;
                first = item.Alignment.Place == ItemAlignment.Baseline ? first.With(above, below) : first;
                last = item.Alignment.Place == ItemAlignment.LastBaseline ? last.With(above, below) : last;
            }
            else
            {
                cross = LayoutUnit.Longer(cross, item.OuterCross);
            }
        }

        (line.FirstLines, line.LastLines) = (first, last);
        line.Cross = LayoutUnit.Longer(LayoutUnit.Longer(cross, line.Strut), LayoutUnit.Longer(first.Height, last.Height));
    }

    /// <summary>Gives where the letters of an item stand, where it goes by that; null where it does not. One with no line stands on its border.</summary>
    private LayoutUnit? StandOf(FlexItem item)
    {
        var (top, _, bottom, _) = item.Sizing.AutoMargins;

        return _isColumn || top || bottom ? null : item.Alignment.Place switch
        {
            ItemAlignment.Baseline => item.Result.Fragment.FirstLine?.Baseline ?? item.Cross,
            ItemAlignment.LastBaseline => Baselines.LastOf(item.Result.Fragment) ?? item.Cross,
            _ => null,
        };
    }

    /// <summary>Gives the lines their cross size and their place, where that of the flexible box is known.</summary>
    private void SizeLines(Span<FlexLine> lines)
    {
        var taken = new LayoutUnit(int.CreateSaturating((long)_crossGap.Count * Math.Max(lines.Length - 1, 0)));

        foreach (ref var line in lines)
        {
            taken += line.Cross;
        }

        var across = _inside.Width;

        if (!_isColumn)
        {
            across = Height = _heightWith(taken);
        }

        if (!_isMultiLine)
        {
            foreach (ref var line in lines)
            {
                line.Cross = across;
            }

            return;
        }

        var alignment = ContentAlignment.Of(_style.Flex.AlignContent);
        var free = across - taken;
        var grown = alignment.Placing == ContentPlacing.Stretch && free > LayoutUnit.Zero ? free.Count : 0L;
        var spacing = Spacing.Of(alignment, free, Math.Max(lines.Length, 1), isReversed: _isWrapReversed, _isFromCrossEnd);
        var end = LayoutUnit.Zero;

        for (var index = 0; index < lines.Length; index++)
        {
            ref var line = ref lines[index];
            line.Cross += new LayoutUnit((int)((grown * (index + 1) / lines.Length) - (grown * index / lines.Length)));
            line.Start = end + spacing.Of(index);
            end += line.Cross + _crossGap;
        }
    }

    /// <summary>Gives an item that is as large across as its line the size of it, and lays out each that is not.</summary>
    private void Stretch(FlexItem item, LayoutUnit cross)
    {
        if (_isColumn)
        {
            item.Cross = _isMultiLine && IsStretched(item) ? WidthIn(item, cross, isLine: true) : item.Cross;
            item.Result = _boxes.LayOutItem(item.Box, _inside, new ItemSize(item.Cross, new GivenHeight(item.Main, _inside.Height is not null || item.Sizing.BaseHeight is not null || item.Sizing.HeightFrom(item.Cross) is not null)));
        }
        else if (IsStretched(item) && HeightStretched(item) is null)
        {
            item.Cross = item.Sizing.Held(cross - item.CrossMargins);
            item.Result = _boxes.LayOutItem(item.Box, _inside, new ItemSize(item.Main, new GivenHeight(item.Cross, IsDefinite: true)));
        }
    }

    /// <summary>Gives each item its place (sections 9.5 and 9.6).</summary>
    private void Place()
    {
        var (main, across) = _isColumn ? (Height, _inside.Width) : (_inside.Width, Height);
        var alignment = ContentAlignment.Of(_style.Flex.JustifyContent);

        // A column has no left: what goes there is where blocks start.
        alignment = _isColumn && alignment.Placing is ContentPlacing.Left or ContentPlacing.Right ? alignment with { Placing = ContentPlacing.Start } : alignment;

        foreach (var line in _lines)
        {
            var start = _isFromCrossEnd ? across - line.Start - line.Cross : line.Start;
            PlaceAlong(ItemsOf(line), main, alignment);

            foreach (var item in ItemsOf(line))
            {
                var place = start + AcrossOf(item, line);
                (item.Left, item.Top) = _isColumn ? (place, item.Top) : (item.Left, place);
            }
        }

        FindBaselines();
    }

    private void PlaceAlong(ReadOnlySpan<FlexItem> items, LayoutUnit length, ContentAlignment alignment)
    {
        var (free, autos) = (length.Count - ((long)_mainGap.Count * Math.Max(items.Length - 1, 0)), 0);

        foreach (var item in items)
        {
            free -= item.Main.Count + (long)item.MainMargins.Count;
            var (isBeforeAuto, isAfterAuto) = MainAutosOf(item);
            autos += (isBeforeAuto ? 1 : 0) + (isAfterAuto ? 1 : 0);
        }

        var room = new LayoutUnit(int.CreateSaturating(free));
        var isShared = free > 0 && autos > 0;
        var spacing = isShared ? default : Spacing.Of(alignment, room, Math.Max(items.Length, 1), _isReversed, _isFromMainEnd);
        var (end, met) = (LayoutUnit.Zero, 0);

        for (var index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var margins = item.Sizing.Margins;
            var (isBeforeAuto, isAfterAuto) = MainAutosOf(item);
            met += isBeforeAuto ? 1 : 0;
            var place = end + spacing.Of(index) + Shared() + (_isColumn ? (_isFromMainEnd ? margins.Bottom : margins.Top) : _isFromMainEnd ? margins.Right : margins.Left);
            met += isAfterAuto ? 1 : 0;
            end += item.OuterMain + _mainGap;
            place = _isFromMainEnd ? length - place - item.Main : place;
            (item.Left, item.Top) = _isColumn ? (item.Left, place) : (place, item.Top);
        }

        LayoutUnit Shared() => isShared ? new LayoutUnit(int.CreateSaturating(free * met / autos)) : LayoutUnit.Zero;
    }

    /// <summary>Gives whether the margins before an item and after it are <c>auto</c>, from where the items are put.</summary>
    private (bool Before, bool After) MainAutosOf(FlexItem item)
    {
        var (top, right, bottom, left) = item.Sizing.AutoMargins;
        var (before, after) = _isColumn ? (top, bottom) : (left, right);

        return _isFromMainEnd ? (after, before) : (before, after);
    }

    /// <summary>Gives where the border of an item starts in its line, from the top or the left of that (section 9.6).</summary>
    private LayoutUnit AcrossOf(FlexItem item, in FlexLine line)
    {
        var margins = item.Sizing.Margins;
        var (top, right, bottom, left) = item.Sizing.AutoMargins;
        var (isBeforeAuto, isAfterAuto) = _isColumn ? (left, right) : (top, bottom);
        var before = _isColumn ? margins.Left : margins.Top;
        var free = line.Cross - item.OuterCross;
        var isEndFirst = _isColumn && _inside.IsRightToLeft;

        if (isBeforeAuto || isAfterAuto)
        {
            // One that goes out of its line does on the side where lines end.
            return free <= LayoutUnit.Zero ? before + (isEndFirst ? free : LayoutUnit.Zero)
                : before + (isBeforeAuto ? new LayoutUnit(isAfterAuto ? free.Count / 2 : free.Count) : LayoutUnit.Zero);
        }

        if (StandOf(item) is { } stand)
        {
            var isFirst = item.Alignment.Place == ItemAlignment.Baseline;
            var group = isFirst ? line.FirstLines : line.LastLines;

            return group.Above - stand + (isFirst == _isFromCrossEnd ? line.Cross - group.Height : LayoutUnit.Zero);
        }

        return before + StaticSides.Shift(SideOf(item.Alignment, item.Box, free), free);
    }

    /// <summary>Gives the side of its line that an item, or what is absolutely positioned, goes to.</summary>
    private StaticSide SideOf(SelfAlignment alignment, Box box, LayoutUnit free)
    {
        var isEndFirst = _isColumn && _inside.IsRightToLeft;
        var isOwnEndFirst = _isColumn && box.Style.IsRightToLeft;

        if (alignment.IsSafe && free < LayoutUnit.Zero)
        {
            return StaticSides.Of(isEndFirst);
        }

        return alignment.Place switch
        {
            ItemAlignment.Center => StaticSide.Middle,

            // An item stands on its letters: this is what is absolutely positioned, which has none to stand with.
            ItemAlignment.Baseline when !_isColumn => StaticSide.Before,
            ItemAlignment.FlexEnd => StaticSides.Of(!_isFromCrossEnd),
            ItemAlignment.Start => StaticSides.Of(isEndFirst),
            ItemAlignment.End => StaticSides.Of(!isEndFirst),
            ItemAlignment.SelfStart => StaticSides.Of(isOwnEndFirst),
            ItemAlignment.SelfEnd or ItemAlignment.LastBaseline => StaticSides.Of(!isOwnEndFirst),
            _ => StaticSides.Of(_isFromCrossEnd),
        };
    }

    /// <summary>Gives where a box that is absolutely positioned would be, were it the only item (section 4.1).</summary>
    /// <param name="box">The box.</param>
    /// <returns>The side of what the flexible box holds that it goes to, across then down.</returns>
    internal (StaticSide Across, StaticSide Down) SidesOf(Box box)
    {
        var along = ContentAlignment.Of(_style.Flex.JustifyContent).Placing switch
        {
            ContentPlacing.Center or ContentPlacing.Around or ContentPlacing.Evenly => StaticSide.Middle,
            ContentPlacing.FlexEnd => StaticSides.Of(!_isFromMainEnd),
            ContentPlacing.Start => StaticSides.Of(_isFromMainEnd != _isReversed),
            ContentPlacing.End => StaticSides.Of(_isFromMainEnd == _isReversed),
            ContentPlacing.Left => StaticSide.Before,
            ContentPlacing.Right => StaticSides.Of(!_isColumn),
            _ => StaticSides.Of(_isFromMainEnd),
        };
        var across = SideOf(SelfAlignment.Of(box.Style, _style), box, LayoutUnit.Zero);

        return _isColumn ? (across, along) : (along, across);
    }

    /// <summary>Finds the lines the flexible box stands on. The first is where blocks and lines start, whatever way the items go.</summary>
    private void FindBaselines()
    {
        if (_items.Count == 0)
        {
            return;
        }

        if (StandIn(_lines[_isWrapReversed ? ^1 : 0], ItemAlignment.Baseline, _isReversed) is { } first)
        {
            FirstLine = first.Result.Fragment.FirstLine?.Down(first.Top) ?? new FirstLine(first.Top, first.Top + first.Result.Fragment.Height);
        }

        if (StandIn(_lines[_isWrapReversed ? 0 : ^1], ItemAlignment.LastBaseline, !_isReversed) is { } last)
        {
            LastBaseline = last.Top + (Baselines.LastOf(last.Result.Fragment) ?? last.Result.Fragment.Height);
        }
    }

    /// <summary>Gives the item of a line that the flexible box stands on: one of those that stand together where the line has some, the one at its end otherwise.</summary>
    private FlexItem? StandIn(in FlexLine line, ItemAlignment together, bool isLast)
    {
        var items = ItemsOf(line);

        foreach (var item in items)
        {
            if (item.Alignment.Place == together && StandOf(item) is not null)
            {
                return item;
            }
        }

        return items.IsEmpty ? null : items[isLast ? ^1 : 0];
    }
}
