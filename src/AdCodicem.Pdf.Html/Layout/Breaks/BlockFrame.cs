using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A block being laid out, in those around it and on the page they have come to, if there are pages. It is kept until the page ends, which may be in any block there.</summary>
/// <remarks>Heights are from the top of the page. What is to move down for a marker is not in them (<see cref="PageRun.Shift"/>).</remarks>
internal sealed class BlockFrame
{
    private readonly BlockFrame? _parent;

    /// <summary>What the block around had above this one.</summary>
    private readonly BlockFlow _around;

    /// <summary>Which of the blocks around this one is.</summary>
    private readonly int _index;

    /// <summary>Where the page before stopped in the block; null where it starts here.</summary>
    private readonly BreakToken? _from;

    /// <summary>Where the block would be, if no margin were above it.</summary>
    private readonly LayoutUnit _at;

    /// <summary>What the blocks around put above it on each of their pages: what is above that is there once.</summary>
    private readonly LayoutUnit _repeated;

    /// <summary>The margins above, but for its own.</summary>
    private readonly MarginStrut _above;

    /// <summary>Whether the margins above come to nothing, a page having ended there where nothing asked for it (CSS Fragmentation 3, section 5.2).</summary>
    private readonly bool _isCut;

    /// <summary>Where it has to end.</summary>
    private readonly LayoutUnit _end;

    /// <summary>The name of its pages.</summary>
    private readonly string _page;

    /// <summary>What <see cref="PageRun.Shift"/> was before it: what is in it moves nothing above.</summary>
    private readonly LayoutUnit _shiftAbove;

    /// <summary>How far down the blocks it is the first of are at least, which are to be under floats.</summary>
    private readonly LayoutUnit _clearAround;

    /// <summary>Whether nothing is between its top and that of the block in the flow that contains the absolutely positioned boxes in it, whatever the margins.</summary>
    private readonly bool _isAtTopOfContainer;

    /// <summary>How many times all that waited had got its place when it started.</summary>
    private readonly int _settledBefore;

    /// <summary>The page it is on, or those around are where no page ends in it; null where nothing around is on one.</summary>
    private readonly PageRun? _pageAround;

    /// <summary>Whether the page had something when it started.</summary>
    private readonly bool _hasContentAbove;

    /// <summary>Whether its top is that of a block around whose own is where floats end, whatever the margins.</summary>
    private readonly bool _isApartAround;

    /// <summary>How far down it is at least, as it is to be under floats; and whether what it is under was not at its place, so that margins do not go across.</summary>
    private LayoutUnit _clear = LayoutUnit.Min;
    private bool _isApart;

    /// <summary>How many boxes above it waited for their place when it started.</summary>
    private readonly int _waitingBefore;

    /// <summary>How many boxes out of the flow were met above it on the page.</summary>
    private readonly int _metBefore;

    /// <summary>How far down it is for floats to leave it room.</summary>
    private LayoutUnit _down;

    /// <summary>What the next page is to know of it; null until that is asked for.</summary>
    private Holder? _holder;

    private FloatContext? _floats;
    private List<(Meeting Met, AbsoluteBox Box)>? _absolutes;

    private BoxSizing _sizing;
    private LayoutUnit _width;
    private LayoutUnit _left;
    private LayoutUnit? _given;

    /// <summary>What <c>box-decoration-break: clone</c> puts above and below what of the block is on a page that it does not start, or end, on.</summary>
    private LayoutUnit _clonedTop;
    private LayoutUnit _clonedBottom;

    /// <summary>What it puts above on the pages after the one it starts on, and what the blocks around do.</summary>
    private LayoutUnit _clonedAfter;
    private readonly LayoutUnit _repeatedAfter;

    /// <summary>The first of the blocks that start where it does, once the place before them is taken note of; null until then.</summary>
    private BlockFrame? _toldBefore;

    /// <summary>What is asked of the place between two blocks that others, which are out of the flow, are between; null where none is.</summary>
    private BreakValue? _askedAhead;

    private BlockFrame(Box box, PageRun? page, BlockFrame? parent, in BlockFlow around, int index, BreakToken? from, LayoutUnit at, MarginStrut above, bool isCut, LayoutUnit end)
    {
        (Box, Page, _parent, _around, _index, _from, _at, _above, _end) = (box, page, parent, around, index, from, at, above, end);
        _shiftAbove = page?.Shift ?? LayoutUnit.Zero;
        _pageAround = page ?? parent?._pageAround;
        Context = parent is null || !IsInFlow ? this : parent.Context;
        Container = parent is null || IsPositioned ? this : parent.Container;
        _isAtTopOfContainer = Container == this ? IsPositioned && IsInFlow : around.IsOpen && parent!._isAtTopOfContainer;
        _metBefore = page?.Met ?? 0;
        _settledBefore = parent?.Floats?.Settled ?? 0;
        _hasContentAbove = page is { HasContent: true };
        _waitingBefore = parent?.Floats?.Waiting.Count ?? 0;
        _clearAround = parent is not null && around.IsOpen ? LayoutUnit.Longer(parent._clearAround, parent._clear) : LayoutUnit.Min;
        _isApartAround = parent is not null && around.IsOpen && (parent._isApart || parent._isApartAround);
        _repeated = parent is null ? LayoutUnit.Zero : parent._repeated + parent._clonedTop;
        _repeatedAfter = parent is null ? LayoutUnit.Zero : parent._repeatedAfter + parent._clonedAfter;
        _isCut = from is null ? isCut : page is { IsForced: false };
        Avoided = (parent?.Avoided ?? 0) + (box.Style.Page.BreakInside is Keyword.Avoid or Keyword.AvoidPage ? 1 : 0);
        _page = BoxOpening.NameOf(box) ?? parent?._page ?? string.Empty;
        Last = (from?.Place as NoMore)?.Last;
        Marker = from?.Marker;
        Children = from is null ? page is not null && box is BlockBox { Blocks: { } children } ? new ChildReader(children) : null : from.Children;
    }

    /// <summary>Gets the block.</summary>
    internal Box Box { get; }

    /// <summary>Gets the block whose formatting context this one is in, or itself where it starts one.</summary>
    internal BlockFrame Context { get; }

    /// <summary>Gets the block that contains the absolutely positioned boxes in this one: the closest that is positioned, or what is laid out with nothing around it.</summary>
    internal BlockFrame Container { get; }

    /// <summary>Gets the floats of its formatting context; null where there is none yet.</summary>
    internal FloatContext? Floats => Context._floats;

    /// <summary>Gets what it is laid out in, and what is in it is.</summary>
    internal ContainingBlock Inside { get; set; }

    /// <summary>Gets its margins, those that floats take from the block around in; null where they take nothing.</summary>
    internal BoxEdges? Margins { get; set; }

    /// <summary>Gets where its border starts.</summary>
    internal LayoutUnit Left { get; private set; }

    /// <summary>Gets where what it holds starts.</summary>
    internal LayoutUnit ContentLeft => Left + Edges.Left;

    /// <summary>Gets the size that what contains it gives it, where it is absolutely positioned; null where it is not, or takes that of its own.</summary>
    internal AbsoluteSize? Given { get; init; }

    /// <summary>Gets whether it is the cell of a table: how high it is, which the boxes it contains are placed by, its row has yet to say.</summary>
    internal bool IsCell { get; init; }

    /// <summary>Gets whether it is the root of the document.</summary>
    internal bool IsDocument { get; init; }

    /// <summary>Gets where the page ends for what is in it.</summary>
    internal LayoutUnit End => _end - _clonedBottom;

    /// <summary>Gets or sets the item of its text after the last float that was on a page before.</summary>
    internal int AboveUntil { get; set; }

    /// <summary>Gets the page; null where there is none.</summary>
    internal PageRun? Page { get; }

    /// <summary>Gets whether the page is over: that of those around too, for one that is laid out whole, which the floats that wait above it for their place may find no room on.</summary>
    internal bool IsPageOver => _pageAround is { IsOver: true };

    /// <summary>Gets what reads the blocks in it; null where there is none, or no page.</summary>
    internal ChildReader? Children { get; }

    /// <summary>Gets the height there is for lines on a page that has nothing else of the block, nor of those around.</summary>
    internal LayoutUnit RoomForLines => Room - _clonedBottom - _clonedAfter;

    /// <summary>Gets the height there is for the block on a page that has nothing else, nor is the one where those around start.</summary>
    internal LayoutUnit Room => _end - _repeatedAfter + (Page is { } page ? page.Most - page.Height : LayoutUnit.Zero);

    /// <summary>Gets the border and the padding, those that are above what it holds here.</summary>
    internal BoxEdges Edges { get; private set; }

    /// <summary>Gets whether the margins of its first blocks go out of it.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Gets what the last block in it asks of the place under it; null where there is none, or a page has ended since.</summary>
    internal BoxEnding? Last { get; private set; }

    /// <summary>Gets where what it holds goes on from.</summary>
    internal ContentPlace? Place => _from is not null ? _from.Place : Box is BlockBox block ? StartOf(block) : null;

    /// <summary>Gets or sets the place after all it holds; null until all is on a page.</summary>
    internal ContentPlace? EndOfContent { get; set; }

    /// <summary>Gets whether the marker of the list item is to be put.</summary>
    internal bool HasMarkerLeft => _from?.HasMarkerLeft ?? true;

    /// <summary>Gets or sets the marker, which stands beside the first line: as the page the block starts on has it, were it put on another. Null where there is none left.</summary>
    internal Fragment? Marker { get; set; }

    /// <summary>Gives whether it is put on a page whole, or cut: the root is the page's.</summary>
    /// <param name="sizing">The sizes its style gives it. One cut to a height that a page has room for is whole too: what it hides would take pages that show nothing.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsWhole(in BoxSizing sizing) =>
        Page is not null
        && _parent is not null
        && (BoxOpening.IsWhole(Box) || (_from is null && Box is BlockBox { IsClipped: true } && Box.Style.Box.OverflowY != Keyword.Visible && sizing.MostHeight <= Room));

    /// <summary>Gets how many blocks ask that no page ends here: itself, and those around.</summary>
    internal int Avoided { get; }

    /// <summary>Gets what is asked of a place in it where a page may end.</summary>
    private BreakRank Rank => Avoided > 0 ? BreakRank.Avoided : BreakRank.Allowed;

    /// <summary>Gets its own margin above.</summary>
    private MarginStrut Margin => _from is null ? MarginStrut.Of(_sizing.Margins.Top) : default;

    /// <summary>Starts a block on no page.</summary>
    /// <param name="box">The block.</param>
    /// <returns>The block under way.</returns>
    /// <param name="margins">Its margins, where floats take from the block around; null where they take nothing.</param>
    /// <param name="given">The size that what contains it gives it; null where it takes its own.</param>
    /// <param name="isDocument">Whether it is the root of the document.</param>
    /// <param name="isCell">Whether it is the cell of a table.</param>
    internal static BlockFrame Alone(Box box, BoxEdges? margins = null, AbsoluteSize? given = null, bool isDocument = false, bool isCell = false) =>
        new(box, page: null, parent: null, default, index: 0, from: null, default, default, isCut: false, LayoutUnit.Max) { Margins = margins, Given = given, IsDocument = isDocument, IsCell = isCell };

    /// <summary>Starts the root of a document on a page, or goes on with it.</summary>
    /// <param name="box">The root.</param>
    /// <param name="page">The page.</param>
    /// <param name="height">The height of its area.</param>
    /// <param name="from">Where the page before stopped; null for the first.</param>
    /// <param name="given">The size that what contains it gives it; null where it takes its own.</param>
    /// <param name="isDocument">Whether it is that of the document, and not what is out of the flow.</param>
    /// <param name="isCell">Whether it is the cell of a table.</param>
    /// <returns>The root under way.</returns>
    internal static BlockFrame OfRoot(Box box, PageRun page, LayoutUnit height, BreakToken? from, AbsoluteSize? given, bool isDocument, bool isCell = false) =>
        new(box, page, parent: null, default, index: 0, from, LayoutUnit.Zero, default, isCut: !page.IsForced, height) { IsDocument = isDocument, Given = given, IsCell = isCell };

    /// <summary>Starts a block in this one, which is on a page, or goes on with it.</summary>
    /// <param name="child">The block.</param>
    /// <param name="flow">What is above it.</param>
    /// <param name="index">Which it is.</param>
    /// <param name="from">Where the page before stopped in it; null where it starts.</param>
    /// <returns>The block under way.</returns>
    internal BlockFrame In(Box child, in BlockFlow flow, int index, BreakToken? from)
    {
        // Where nothing is above it here, its margins are also those of this block.
        return flow.IsOpen
            ? new BlockFrame(child, Page!, this, flow, index, from, _at + Edges.Top, _above.With(Margin).With(flow.Before), _isCut, _end - _clonedBottom)
            : new BlockFrame(child, Page!, this, flow, index, from, TopOf(flow.Before) + Edges.Top + flow.Above, flow.Pending, isCut: false, _end - _clonedBottom);
    }

    /// <summary>Starts the same block where no page ends in it. Its floats, and what it does not contain, are for the blocks around all the same.</summary>
    /// <returns>The block under way.</returns>
    internal BlockFrame Whole() =>
        new(Box, page: null, _parent, _around, _index, from: null, _at, _above, _isCut, LayoutUnit.Max) { Margins = Margins, _clear = _clear, _isApart = _isApart, _down = _down };

    /// <summary>Gives the block its margins, which its place depends on.</summary>
    /// <param name="sizing">Its border, its padding and its margins.</param>
    internal void Size(in BoxSizing sizing) => _sizing = sizing;

    /// <summary>Gives the block the sizes that do not depend on what it holds, and puts its border and its padding on the page.</summary>
    /// <param name="sizing">Its border, its padding and its margins.</param>
    /// <param name="width">Its width.</param>
    /// <param name="left">Where its border starts.</param>
    /// <param name="given">Its height, where the style gives it.</param>
    /// <returns>Whether there is room on the page for what is above its content.</returns>
    internal bool TryStart(in BoxSizing sizing, LayoutUnit width, LayoutUnit left, LayoutUnit? given)
    {
        (_sizing, _width, _left, _given) = (sizing, width, left, given);
        Left = (_parent?.ContentLeft ?? LayoutUnit.Zero) + left;
        var edges = sizing.Edges;

        if (Page is null)
        {
            (Edges, IsOpen) = (edges, IsInFlow && edges.Top == LayoutUnit.Zero);

            return true;
        }

        // Those of each page are let go where no page has room for them and for something between (section 4.4).
        if (Box.Style.Border.BoxDecorationBreak == Keyword.Clone && edges.Down + LayoutUnit.Pixel <= Room)
        {
            (_clonedTop, _clonedBottom, _clonedAfter) = (_from is null ? LayoutUnit.Zero : edges.Top, edges.Bottom, edges.Top);
        }

        var isCloned = Box.Style.Border.BoxDecorationBreak == Keyword.Clone;
        var above = _from is null ? edges.Top : isCloned ? _clonedTop : LayoutUnit.Longer(edges.Top - _from.Done, LayoutUnit.Zero);
        Edges = edges with { Top = above };
        IsOpen = _from is null ? IsInFlow && above == LayoutUnit.Zero : _isCut && (isCloned || above == LayoutUnit.Zero);

        var top = TopOf(default);

        if (_from is null)
        {
            Arrive(top);
        }

        if (above == LayoutUnit.Zero || (_from is not null && isCloned))
        {
            return true;
        }

        var flow = new BlockFlow(Edges, isOpen: false);

        if (top + above > _end - _clonedBottom)
        {
            TakeHanded(ref flow, isOver: true);

            // One that goes on may start under the end of a page lower than the one before: the page ends in it.
            if (_end > top || _from is not null)
            {
                _clonedBottom = LayoutUnit.Zero;
                Offer(flow, Place ?? new NoMore(given ?? edges.Down, Last: null), BreakRank.Edge);
            }

            Page.Stop();

            return false;
        }

        return true;
    }

    /// <summary>Puts a block whole on the page, or cuts it where no page has room for it.</summary>
    /// <param name="whole">The block.</param>
    /// <returns>The block; nothing where the page is over.</returns>
    internal BlockResult PlaceWhole(BlockResult whole)
    {
        var page = Page!;

        // Of the name its first block asks for, as the place above it is.
        whole = whole with
        {
            Ending = new BoxEnding(
                BoxOpening.Applies(Box) ? BreakValues.Of(Box.Style.Page.BreakAfter, page.IsRightToLeft) : BreakValue.Auto,
                BoxOpening.Of(Box, page.IsRightToLeft).Page ?? _page),
        };
        var top = LayoutUnit.Longer(Floor, _at + (_isCut ? LayoutUnit.Zero : _above.With(whole.Before).Sum)) + _down;
        whole = whole with { Down = _down, ClearedTop = ClearedTopWith(whole.Before, top) };
        Arrive(top);

        if (whole.Fragment.FirstLine is { } line)
        {
            _parent!.Settle(_around, top + line.Top, line.Baseline - line.Top, top);
        }

        var room = RoomUnder(top);

        if (whole.Fragment.Height <= room)
        {
            page.HasContent |= whole.Fragment.Height > LayoutUnit.Zero;

            return whole;
        }

        if (room > LayoutUnit.Zero)
        {
            _parent!.OfferCut(_around, whole, LayoutUnit.Zero, room, new NextChild(_index + 1), page.Number);
        }
        else if (page.End is null)
        {
            // Floats that were above it got their place from within it, where no page ends.
            page.Offer(new BreakPoint(_parent!, _around, new NextChild(_index), _shiftAbove, BreakRank.Edge, _metBefore));
        }

        page.Stop();

        return default;
    }

    /// <summary>Puts on the page more of what the page before cut.</summary>
    /// <param name="rest">What is left of it.</param>
    /// <param name="flow">What the block has, which is nothing.</param>
    /// <returns>Whether that is all of it.</returns>
    internal bool TryAdd(RestOf rest, ref BlockFlow flow)
    {
        var (whole, shown) = (rest.Whole with { Before = default, Down = default, ClearedTop = null }, rest.Shown);
        var top = TopOf(default);

        var left = LayoutUnit.Longer(whole.Fragment.Height - shown, LayoutUnit.Zero);
        var shiftAbove = Page!.Shift;

        // No line stands on what is under the end of it all, as the baseline of a line lower than its letters is.
        if (CutFragment.LineIn(whole.Fragment, shown, left) is { } line)
        {
            Settle(flow, top + Edges.Top + line.Top, line.Baseline - line.Top, top);
        }

        var room = RoomUnder(top + Edges.Top + _clonedBottom);

        if (left > room)
        {
            if (room <= LayoutUnit.Zero)
            {
                // Nothing of it is here for a marker to move: the page has the padding above it, of which the next has less.
                Page.Shift = shiftAbove;
            }

            OfferCut(flow, whole, shown, LayoutUnit.Longer(room, LayoutUnit.Zero), rest.Then, rest.FirstPage);
            Page!.Stop();

            return false;
        }

        flow.Add(whole with { Fragment = new CutFragment(whole.Fragment, shown, left), Shift = default, Down = default, ClearedTop = null }, clearedTop: null);
        Page!.HasContent = true;
        Last = whole.Ending;

        return true;
    }

    /// <summary>Puts a line on the page.</summary>
    /// <param name="line">The line, from the top of the content.</param>
    /// <param name="start">Where it starts.</param>
    /// <param name="flow">What the block has above it.</param>
    /// <returns>Whether there is room for it.</returns>
    internal bool TryAdd(in PlacedLine line, InlinePlace start, ref BlockFlow flow)
    {
        var page = Page!;
        var top = TopOf(flow.Before);

        // Where the block has nothing of its own above the line, the next page has all of it.
        if (_from is null && _parent is not null && HasNothingIn(flow))
        {
            Arrive(top);
        }
        else if (page.HasContent ? page is { HasRests: true, End: null } : top + Edges.Top > _repeated + _clonedTop)
        {
            Offer(flow, flow.Count == 0 && Place is NextLine first ? first : LineFrom(start), BreakRank.Edge, flow.Count);
        }

        top += Edges.Top + line.Top;

        if (flow.FirstLine is null)
        {
            var (from, baseline) = line.Line.FirstLine!.Value;
            Settle(flow, top + from, baseline - from, TopOf(flow.Before));
        }

        if (top + line.Line.Height + page.Shift > _end - _clonedBottom)
        {
            return false;
        }

        flow.Add(line);
        page.HasContent = true;

        return true;
    }

    /// <summary>Ends the page before a line there is no room for.</summary>
    /// <param name="line">The line.</param>
    /// <param name="flow">What the block has above it.</param>
    /// <param name="beside">That and the floats that are with the line, which are there if it is cut.</param>
    /// <param name="place">Where the line starts, those left aside.</param>
    /// <param name="space">What has the absolutely positioned boxes of the line, which are there only if it is.</param>
    /// <param name="more">How many lines there are from that one, as far as <c>widows</c> asks.</param>
    internal void StopBefore(in PlacedLine line, in BlockFlow flow, in BlockFlow beside, NextLine place, LineSpace space, int more)
    {
        OfferLines(flow, more);
        var room = RoomUnder(TopOf(flow.Before) + Edges.Top + line.Top + _clonedBottom);

        if (room > LayoutUnit.Zero)
        {
            space.Contain();
            OfferCut(beside, new BlockResult(line.Line, line.Left, default, default, IsPassedThrough: false, default) { Down = line.Top - flow.End }, LayoutUnit.Zero, room, LineFrom(line.Line.Next), Page!.Number);
        }

        if (Page!.End is null)
        {
            // Its floats are all there is on the page, and a marker takes what they leave.
            Offer(beside, place, BreakRank.Edge);
        }

        Page.Stop();
    }

    /// <summary>Takes note of the best place to end the page between the lines of the block, and of the last, were <c>orphans</c> and <c>widows</c> left aside.</summary>
    /// <param name="flow">The lines that are on the page.</param>
    /// <param name="more">How many come after, as far as <c>widows</c> asks.</param>
    internal void OfferLines(in BlockFlow flow, int more)
    {
        var (orphans, widows) = (Box.Style.Text.Orphans, Box.Style.Text.Widows);
        var last = more > 0 ? flow.Count : flow.Count - 1;
        var best = Math.Min(last, flow.Count - (widows - more));
        var isBest = best >= orphans;

        if (isBest)
        {
            Offer(flow.UpTo(best), PlaceAfter(flow, best), Rank, best);
        }

        if (last >= 1 && !(isBest && last == best))
        {
            Offer(flow.UpTo(last), PlaceAfter(flow, last), Rank + 1, last);
        }
    }

    /// <summary>Gives where the line after one starts: the first may be what is left of one the page before cut.</summary>
    private ContentPlace PlaceAfter(in BlockFlow flow, int count) => count == 1 && _from?.Place is RestOf rest ? rest.Then : LineFrom(flow.PlaceAfter(count));

    /// <summary>Gives where a line starts, with the floats after it that were on a page before this one: beside them the lines may end sooner, and not come to all of them here.</summary>
    /// <param name="start">Where it starts.</param>
    /// <returns>The place.</returns>
    internal NextLine LineFrom(InlinePlace start)
    {
        var count = 0;

        if (((BlockBox)Box).Content is InlineContent { Items: var items })
        {
            for (var index = start.Item; index < AboveUntil; index++)
            {
                count += items[index] is InlineAside { Box.Placing: BoxPlacing.Float } ? 1 : 0;
            }
        }

        return new NextLine(start, count, Absolutes: 0);
    }

    /// <summary>Takes note of what the last block put in it asks of the place under it.</summary>
    /// <param name="child">The block: one that is out of the flow asks nothing, and what the one before asks still holds.</param>
    /// <param name="ending">What it asks.</param>
    internal void EndsWith(Box child, in BoxEnding ending) => Last = BoxOpening.Applies(child) ? ending : Last;

    /// <summary>Ends the page between two blocks where it is asked for, or takes note that it may end there (sections 4.3 and 4.4).</summary>
    /// <param name="next">The block that comes next.</param>
    /// <param name="flow">What the block has above.</param>
    /// <param name="index">Which the next one is.</param>
    /// <returns>Whether the page is over.</returns>
    internal bool EndsBefore(Box next, in BlockFlow flow, int index)
    {
        var page = Page!;

        // What is out of the flow is between no two blocks: a break they ask for is before the next that is in it. But no page ends before what is between two
        // that ask that none does.
        var isInFlow = BoxOpening.Applies(next);
        var asked = (isInFlow ? null : _askedAhead) ?? AskedBefore(next, index);
        _askedAhead = isInFlow ? null : asked;

        if (asked >= BreakValue.Page && (isInFlow || IsFloatUnderBreak(next)))
        {
            page.StopAt(PointAt(flow, new NextChild(index), BreakRank.Allowed), asked);

            return true;
        }

        // Floats one after the other are in a row for the most part, which stays whole: where one has no room is known once it is met.
        if (page.HasContent && !(IsAfterFloat && next.Placing == BoxPlacing.Float))
        {
            // Between floats and the first block beside them is no place to end a page, unless there is no other.
            Offer(flow, new NextChild(index), flow.Count == 0 ? BreakRank.Edge : asked == BreakValue.Avoid ? BreakRank.Avoided : Rank);
        }

        return false;
    }

    /// <summary>Gives whether a float comes after a block that asks for a break under it: it is then on the next page, and not with what it was written after.</summary>
    private bool IsFloatUnderBreak(Box next) => next.Placing == BoxPlacing.Float && Last is { Break: >= BreakValue.Page };

    /// <summary>Gets or sets whether the last put in it is a float.</summary>
    internal bool IsAfterFloat { get; set; }

    /// <summary>Gives what is asked of the place between the last block in the flow and the next, which is that of a block or comes after it.</summary>
    private BreakValue AskedBefore(Box next, int index)
    {
        if (Last is not { } last)
        {
            return BreakValue.Auto;
        }

        while (!BoxOpening.Applies(next))
        {
            if (!Children!.TryRead(++index, out var after))
            {
                return last.Break;
            }

            next = after;
        }

        var opening = BoxOpening.Of(next, Page!.IsRightToLeft);
        var asked = BreakValues.Combine(last.Break, opening.Break);

        return asked < BreakValue.Page && (opening.Page ?? _page) != last.Page ? BreakValue.Page : asked;
    }

    /// <summary>Ends the block, once it has all it holds.</summary>
    /// <param name="flow">What it has.</param>
    /// <param name="layout">What lays out the boxes it contains that are absolutely positioned.</param>
    /// <returns>The block; nothing where the page is over before it.</returns>
    internal BlockResult Finish(BlockFlow flow, BlockLayout layout)
    {
        if (Context == this && Floats?.Space.Bottom is { } lowest)
        {
            // One that starts a formatting context is as high as its floats (CSS 2.2, section 10.6.7).
            flow.Hold(lowest - TopOf(flow.Before) - Edges.Top);
        }

        var before = flow;

        if (Page is not null && _from is null)
        {
            // Before its marker moves anything: what is above it is not moved.
            Arrive(TopOf(flow.Before));
        }

        if (Page is not null && Marker?.FirstLine is { Baseline: var rise })
        {
            // A marker with no line to stand on has one of its own, which those of the list items around stand on.
            Settle(flow, TopOf(flow.Before) + Edges.Top, rise, TopOf(flow.Before));
        }

        var shift = Page?.Shift ?? LayoutUnit.Zero;

        if (Marker is not null)
        {
            var down = AddMarker(ref flow);
            Page?.Shift -= down;
        }

        // The margins of the last block go out of this one where nothing is between them and its own. A height that is not what it holds is between them: they are
        // no part of it, and go nowhere (CSS 2.2, section 8.3.1).
        var left = (_from?.Place as NoMore)?.Height;
        var edge = left is { } rest ? LayoutUnit.Shorter(_sizing.Edges.Bottom, rest) : _sizing.Edges.Bottom;
        var isOpenBelow = left is null && IsInFlow && edge == LayoutUnit.Zero;
        var taken = Edges.Top - _clonedTop + flow.HeightWith(isOpenBelow) + edge;
        var height = left ?? _sizing.HeightWith(_given, taken, _from?.Done ?? LayoutUnit.Zero);

        if (Page is { } page)
        {
            var top = TopOf(flow.Before);
            var room = _end - page.Shift - top;

            if (left is null && _clonedTop + height > room)
            {
                // The margin of the last block comes to an end where the page does (section 5.2): the next has what is after it.
                var end = Edges.Top - _clonedTop + flow.End;
                var least = _sizing.HeightWith(_given, end + edge, _from?.Done ?? LayoutUnit.Zero);
                height = LayoutUnit.Shorter(height, LayoutUnit.Longer(least, room - _clonedTop + (least - end)));
            }

            // With no height it has room wherever the margins put it: they come to an end where the page does.
            if (height > LayoutUnit.Zero && _clonedTop + height > room)
            {
                // Were there no room but for the markers that move it down, the page ends here all the same: they are on it, and not on the next.
                if (top < _end || page.HasContent || _from is not null)
                {
                    // Between what it holds and its end, where there is something between them, is a place like others: class C of section 4.1.
                    var isGap = (height > taken || left > edge) && room - _clonedBottom > Edges.Top + flow.End;

                    // A marker with no line to stand on is there as a line is: it has no room.
                    var isCut = Marker is not null && before.FirstLine is null && room < Edges.Top + Marker.Height;
                    _clonedBottom = isGap && !isCut ? _clonedBottom : LayoutUnit.Zero;
                    page.Shift = shift;
                    Offer(before, new NoMore(height, Last), isCut ? BreakRank.Cut : isGap ? Rank : BreakRank.Edge);
                }

                page.Stop();

                return default;
            }

            page.HasContent |= height > LayoutUnit.Zero;
        }

        var (above, after) = (Margin.With(flow.Before), MarginStrut.Of(_sizing.Margins.Bottom));
        var (border, padding) = EdgesOf(height, height);

        // No marker around stands on a line that is cut away.
        var line = Box is BlockBox { Kind: BlockKind.Table } ? LineOfRows(flow) : flow.FirstLine;
        line = Box is BlockBox { IsClipped: true } && line is { Baseline: var baseline } && baseline > height ? null : line;

        var isPassedThrough = _from is null && flow.IsOpen && height == LayoutUnit.Zero;
        var fragment = Hold(flow, layout, _clonedTop + height, border, padding, line, int.MaxValue, isOver: true);

        if (isPassedThrough && Floats is { Waiting.Count: > 0 })
        {
            Floats.EndsUnsettled(fragment);
        }

        return new BlockResult(
            fragment,
            _left,
            above,
            isOpenBelow && _given is null && height == taken ? after.With(flow.After) : after,
            isPassedThrough,
            Page is null ? default : Ending)
        {
            Shift = _sizing.Shift,
            Down = _down,
            ClearedTop = ClearedTopWith(flow.Before, TopOf(flow.Before)),
        };
    }

    /// <summary>Gives the first line of a table: what is beside it stands on that of its rows, and not on a caption.</summary>
    private static FirstLine? LineOfRows(in BlockFlow flow)
    {
        foreach (var child in flow.Children)
        {
            if (child.Fragment is BoxFragment { Box: BlockBox { Content: TableGrid } })
            {
                return child.Fragment.FirstLine?.Down(child.Top);
            }
        }

        return null;
    }

    /// <summary>Ends the block where the page does, and all those around it.</summary>
    /// <param name="point">Where it ends.</param>
    /// <param name="layout">What lays out the absolutely positioned boxes on it.</param>
    /// <returns>What of the root is on the page, and where the next goes on from.</returns>
    internal static (PlacedFragment Root, BreakToken Next) Break(in BreakPoint point, BlockLayout layout)
    {
        var (frame, flow, place, shift, _, met) = point;

        while (true)
        {
            var (result, token) = frame.BreakHere(flow, place, ref shift, layout, met);

            if (frame._parent is not { } parent)
            {
                return (new PlacedFragment(result.Left + result.Shift.Left, frame.TopOf(flow.Before) + result.Shift.Top, result.Fragment), token);
            }

            (flow, place) = (frame._around, new InChild(token, frame._index + 1));
            parent.AddTo(ref flow, result);
            frame = parent;
        }
    }

    /// <summary>Gives where the top of the block is.</summary>
    /// <param name="before">The margins that go out of it, above.</param>
    /// <returns>Where it is, from the top of the page.</returns>
    internal LayoutUnit TopOf(MarginStrut before) => (_isApart || _isApartAround ? Floor : LayoutUnit.Longer(Floor, NaturalTopOf(before))) + _down;

    /// <summary>Gives where it is, were no float to move it.</summary>
    private LayoutUnit NaturalTopOf(MarginStrut before) => _isCut ? _at : _at + _above.With(Margin).With(before).Sum;

    /// <summary>Gets how far down it is at least, for what is to be under floats.</summary>
    private LayoutUnit Floor => LayoutUnit.Longer(_clear, _clearAround);

    /// <summary>Gets whether <c>clear</c> has it lower than its margins do, those of what is in it left out.</summary>
    internal bool IsPutUnderFloats => ClearedTopWith(default, LayoutUnit.Zero) is not null;

    private LayoutUnit? ClearedTopWith(MarginStrut before, LayoutUnit top) =>
        _isApart || _clear > (_isApartAround ? _clearAround : LayoutUnit.Longer(_clearAround, NaturalTopOf(before))) ? top - _down : null;

    /// <summary>Puts a block that has ended in this one.</summary>
    /// <param name="flow">What this one has.</param>
    /// <param name="block">The block.</param>
    /// <returns>Where its top is, from that of the page.</returns>
    internal LayoutUnit AddTo(ref BlockFlow flow, in BlockResult block)
    {
        var top = flow.Add(block, block.ClearedTop is { } cleared ? cleared - TopOf(flow.Before) - Edges.Top : null);

        return TopOf(flow.Before) + Edges.Top + top;
    }

    /// <summary>Has the block be under floats, as its style asks.</summary>
    /// <param name="top">Where the lowest of them ends.</param>
    /// <param name="isApart">Whether the block around settled where they are, so that its margins and those of this block do not touch.</param>
    internal void Clear(LayoutUnit top, bool isApart) => (_clear, _isApart) = (top, isApart);

    /// <summary>Moves the block down to where floats leave it room.</summary>
    /// <param name="top">The place.</param>
    internal void MoveTo(LayoutUnit top) => _down = top - TopOf(default);

    /// <summary>Gives the floats of its formatting context, which there are from now on.</summary>
    internal FloatContext StartFloats() => Context._floats ??= new FloatContext();

    /// <summary>Takes note of an absolutely positioned box, whose place in the flow is known.</summary>
    /// <param name="box">The box.</param>
    /// <param name="met">Where it was met, which is in the block.</param>
    internal void Contain(AbsoluteBox box, Meeting met) => (Container._absolutes ??= []).Add((met, box));

    /// <summary>Has an absolutely positioned box at the top of the block, which depends on margins that are still to come, wait for it, or only for the block that contains it where that one is at the same place.</summary>
    /// <param name="box">The box.</param>
    /// <param name="met">Where it was met, which is in the block.</param>
    internal void Wait(AbsoluteBox box, Meeting met)
    {
        if (_isAtTopOfContainer)
        {
            box.Top = null;
            Contain(box, met);
        }
        else
        {
            StartFloats().Wait(new WaitingAbsolute(met, box));
        }
    }

    /// <summary>Takes note of what is left of a float for the next page.</summary>
    /// <param name="rest">What is left.</param>
    /// <param name="met">Where the float was met, which is in the block.</param>
    internal void Leave(FloatRest rest, Meeting met) => Floats!.Rests.Add((met, rest.In is null ? rest with { In = met.From.AsHolder() } : rest));

    /// <summary>Leaves a float whole to the next page, for want of room on this one.</summary>
    /// <param name="rest">The float.</param>
    /// <param name="met">Where it was met, which is in the block.</param>
    /// <param name="top">Where it would start.</param>
    internal void PutOff(FloatRest rest, Meeting met, LayoutUnit top)
    {
        Leave(rest, met);
        Floats!.PutOff(top, LayoutUnit.Longer(End - Page!.Shift - top, LayoutUnit.Zero));
    }

    /// <summary>
    /// Gives whether a float that has no room is left to the next page alone, those above it staying. One beside the first of them goes with it, as one column does with
    /// the other, and so do all those of a block that is to stay whole, where there is a place to end the page above.
    /// </summary>
    /// <param name="top">Where it would start.</param>
    internal bool IsPutOffAlone(LayoutUnit top) =>
        Floats!.IsPuttingOff || (Page!.FloatUnderEnd < top && !(Page.End is { Rank: < BreakRank.CutAtTop, Frame.Avoided: var avoided } && avoided < Avoided));

    /// <summary>Gives whether the page may end above a float that has no room: under something. One that has only margins above it would leave a page with nothing.</summary>
    /// <param name="box">The float: where the page is not to end there, as under a title, one that may be cut is.</param>
    internal bool IsPutOffWithOthers(Box box) =>
        Page is { End: { Rank: var rank }, HasContentAtEnd: true } && (rank < BreakRank.FewLines || BoxOpening.IsWhole(box) || box.Style.Page.BreakInside is Keyword.Avoid or Keyword.AvoidPage);

    /// <summary>Gives what the next page is to know of the block, and of those around it in its formatting context, for what is left of its floats.</summary>
    private Holder AsHolder()
    {
        var frame = this;
        Stack<BlockFrame> inside = [];

        for (; frame._holder is null && frame.Context != frame; frame = frame._parent!)
        {
            inside.Push(frame);
        }

        var holder = frame._holder ??= new Holder(around: null, frame.Box, frame.Left, frame._width, frame._sizing.Shift);

        while (inside.TryPop(out var next))
        {
            holder = next._holder = new Holder(holder, next.Box, next.Left, next._width, next._sizing.Shift);
        }

        return holder;
    }

    /// <summary>Gives the blocks that go on from the page before, this one and those in it, which what is left of their floats is to be put in.</summary>
    /// <returns>The blocks. Those that a marker may still move are left out, unless they cut what is in them: what is left is where the page starts.</returns>
    internal HashSet<Box> GoingOn()
    {
        HashSet<Box> boxes = new(ReferenceEqualityComparer.Instance);
        var isMoved = false;

        for (var at = _from; at is not null; at = (at.Place as InChild)?.Child)
        {
            isMoved |= at.Marker is not null;

            if (!isMoved || at == _from || Holder.CutsDown(at.Box))
            {
                boxes.Add(at.Box);
            }
        }

        return boxes;
    }

    /// <summary>Takes what the page before left of the floats that are in the block.</summary>
    /// <param name="flow">What the block has, which is nothing.</param>
    /// <param name="isOver">Whether the page ends before what is in the block: it has what is for those in it too.</param>
    internal void TakeHanded(ref BlockFlow flow, bool isOver)
    {
        if (_from is null || Floats is not { Handed: { Count: > 0 } handed })
        {
            return;
        }

        var (left, top) = (LayoutUnit.Zero - Left, LayoutUnit.Zero - TopOf(default));

        foreach (var rest in isOver ? handed.Values.SelectMany(static rests => rests) : handed.GetValueOrDefault(Box) ?? [])
        {
            switch (rest)
            {
                case HandedPart { Aside: var aside }:
                    flow.Add(aside.Moved(left, top));
                    break;
                case HandedBox { Absolute: var box }:
                    Contain(box, Meet(line: -1));
                    break;
            }
        }

        if (isOver)
        {
            handed.Clear();
        }
        else
        {
            handed.Remove(Box);
        }
    }

    /// <summary>Takes note of where something out of the flow is met.</summary>
    /// <param name="line">How many lines of the block are above the one it is with; less than nothing where it is with none.</param>
    /// <returns>Where.</returns>
    internal Meeting Meet(int line) => new(this, line, Container.Page is { } page ? page.Met++ : 0);

    /// <summary>Gets what the page before left of the floats, where the block starts a formatting context.</summary>
    internal FloatRest[] RestsAbove => _from?.Floats ?? [];

    /// <summary>Gets whether floats that started in the block have a rest for the next page.</summary>
    internal bool HasFloatsLeft => Context == this && _floats is { HasRests: true };

    /// <summary>Gives whether what has no room may go on the next page: there is a place to end this one at, before it.</summary>
    internal bool CanPutOff(in BlockFlow flow) => Page!.End is not null || flow.Count > 0;

    /// <summary>Ends the page after all that is in the flow of the block: the rest of its floats is on the next.</summary>
    /// <param name="flow">What the block has.</param>
    internal void StopForFloats(in BlockFlow flow)
    {
        Offer(flow, EndOfContent ?? Place!, Rank);
        Page!.Stop();
    }

    /// <summary>Ends the page after floats that are with a line and have room where that one has not, or after all the lines where the last floats have none.</summary>
    /// <param name="flow">What the block has, the first in.</param>
    /// <param name="place">Where the next line starts, and what of it is on the page.</param>
    /// <param name="isLast">Whether there is no next line.</param>
    internal void StopAmongFloats(in BlockFlow flow, NextLine place, bool isLast)
    {
        Offer(flow, place, isLast && flow.Count > 0 ? Rank : BreakRank.Edge);
        Page!.Stop();
    }

    /// <summary>Gets whether it is to have at their place floats that wait for theirs: it contains boxes that these do not.</summary>
    private bool IsWaitedFor
    {
        get
        {
            if (Container != this || Floats is not { Waiting: { Count: > 0 } waiting } floats)
            {
                return false;
            }

            // Those that started to wait before it did are not in it.
            for (var index = floats.Settled == _settledBefore ? _waitingBefore : 0; index < waiting.Count; index++)
            {
                if (waiting[index] is WaitingFloat one && one.Met.From.Container == this && one.LayOut().Fragment.Fragment is BoxFragment { Unplaced.Count: > 0 })
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Gives whether nothing would be between what is above the block and what is under it, were it to end here.</summary>
    /// <param name="flow">What it has.</param>
    internal bool IsPassedThrough(in BlockFlow flow) =>
        flow.IsOpen && IsInFlow && !IsWaitedFor && Marker is null && _from is null && _sizing.Edges.Bottom == LayoutUnit.Zero && _sizing.HeightWith(_given, flow.HeightWith(isOpenBelow: true), LayoutUnit.Zero) == LayoutUnit.Zero;

    /// <summary>Gives whether a page is to end before a block.</summary>
    /// <param name="next">The block.</param>
    /// <param name="index">Which it is.</param>
    internal bool IsAskedBefore(Box next, int index) => Page is not null && (BoxOpening.Applies(next) ? (_askedAhead ?? AskedBefore(next, index)) >= BreakValue.Page : IsFloatUnderBreak(next));

    /// <summary>Makes the fragment of the block, with the boxes it contains that are absolutely positioned.</summary>
    private BoxFragment Hold(BlockFlow flow, BlockLayout layout, LayoutUnit height, BoxEdges border, BoxEdges padding, FirstLine? line, int met, bool isOver) =>
        Hold(flow, layout, height, border, padding, line, met, isOver, out _);

    /// <summary>Makes it, and gives the boxes that are left to the page it ends on.</summary>
    private BoxFragment Hold(BlockFlow flow, BlockLayout layout, LayoutUnit height, BoxEdges border, BoxEdges padding, FirstLine? line, int met, bool isOver, out FromEnd? fromEnd)
    {
        fromEnd = _from?.FromEnd;
        IReadOnlyList<AbsoluteBox> unplaced = [];

        if (Container == this && (_absolutes is not null || (isOver && _from?.FromEnd is not null)))
        {
            var all = (_absolutes ?? []).TakeWhile(one => one.Met.Order < met).Select(one => one.Box.Moved(LayoutUnit.Zero - Left, LayoutUnit.Zero - TopOf(flow.Before))).ToList();

            if (!IsCell && (IsPositioned || IsDocument))
            {
                // The page contains those that nothing in it does.
                var (rim, start) = RimOf(flow, border, isOver);
                var (left, top) = IsPositioned ? (rim.Left, rim.Top) : (LayoutUnit.Zero - Left, LayoutUnit.Zero - TopOf(flow.Before));

                // How much of it, under its border, the pages before have.
                var done = IsPositioned && _from is { Done: var above } ? above - start + rim.Top : LayoutUnit.Zero;
                var within = IsPositioned
                    ? new ContainingBlock(_width - rim.Across, _given is { } given ? given - _sizing.Border.Down : done + height - rim.Down, Box.Style.IsRightToLeft)
                    : Around with { Height = Around.Height ?? height };

                // What goes out of a block that is cut there shows on no page.
                var goesOn = !isOver || !Holder.CutsDown(Box);

                foreach (var box in isOver ? FromEnd.In(_from?.FromEnd).Concat(all) : all)
                {
                    if (IsLeftToEnd(box, isOver))
                    {
                        fromEnd = new FromEnd(box, fromEnd);
                        continue;
                    }

                    flow.Add(layout.LayOutAbsolute(box, left, top, within, done, goesOn ? Page : null, Page is { } page ? page.Height - page.Shift - TopOf(flow.Before) : LayoutUnit.Max));
                }
            }
            else
            {
                unplaced = all;
            }
        }

        return new BoxFragment(Box, _width, height, border, padding, flow.Children, line, flow.Asides, hasStart: _from is null, hasEnd: isOver) { Unplaced = unplaced };
    }

    /// <summary>Gives what is between the edge of the block and where the absolutely positioned boxes it contains are placed from: its border, that of its rows for a table, or, for rows, what is between their cells and those around; and what it is above on the page it starts on.</summary>
    private (BoxEdges Rim, LayoutUnit Start) RimOf(in BlockFlow flow, in BoxEdges border, bool isOver)
    {
        if (Box is BlockBox { Kind: BlockKind.Table })
        {
            // As in browsers, whether or not it has captions.
            foreach (var child in flow.Children)
            {
                if (child.Fragment is BoxFragment { Box: BlockBox { Content: TableGrid } } rows)
                {
                    return (rows.Border, LayoutUnit.Of(rows.BoxStyle.Border.BorderTopWidth));
                }
            }

            return (border, LayoutUnit.Zero);
        }

        var (first, last) = Box is BlockBox { Content: TableBand own }
            ? (own, own)
            : (BandOf((Box as BlockBox)?.Blocks?.FirstInFlow), BandOf(flow.Children is [.., { Fragment: BoxFragment { Box: var under } }] ? under : null));

        return first is not { Grid.Spacing: var spacing }
            ? (border, _sizing.Border.Top)
            : (new BoxEdges(_from is null ? spacing.Down : LayoutUnit.Zero, spacing.Across, isOver && last?.End == first.Grid.Rows.Count ? spacing.Down : LayoutUnit.Zero, spacing.Across), spacing.Down);

        static TableBand? BandOf(Box? box) => box is BlockBox { Content: TableBand band } ? band : null;
    }

    /// <summary>Gives whether a box is placed from the end of the block, and that one is not known: it is on a page to come.</summary>
    private bool IsLeftToEnd(AbsoluteBox box, bool isOver) =>
        !isOver && IsPositioned && _given is null && box.Box.Style.Box is { Top: KeywordValue, Bottom: not KeywordValue };

    /// <summary>Gets what it is laid out in.</summary>
    internal ContainingBlock Around { get; set; }

    private bool IsPositioned => Box.Style.Box.Position is not KeywordValue { Keyword: Keyword.Static };

    private bool IsInFlow => Box is BlockBox { Kind: not (BlockKind.Root or BlockKind.Table) };

    private BoxEnding Ending =>
        new(
            BoxOpening.Applies(Box) ? BreakValues.Combine(BreakValues.Of(Box.Style.Page.BreakAfter, Page!.IsRightToLeft), Last?.Break ?? BreakValue.Auto) : BreakValue.Auto,
            Last?.Page ?? _page);

    private static ContentPlace StartOf(BlockBox block) => block.Content switch
    {
        InlineContent => new NextLine(default, Floats: 0, Absolutes: 0),
        BlockChildren or TableGrid => new NextChild(0),
        TableBand => throw new InvalidOperationException("Rows are put on a page whole."),
        null => throw new InvalidOperationException("A block holds something, were it no block."),
    };

    private (BlockResult Result, BreakToken Next) BreakHere(BlockFlow flow, ContentPlace place, ref LayoutUnit shift, BlockLayout layout, int met)
    {
        var top = TopOf(flow.Before);

        // It goes with the line it stands on, on the next page where that one is there.
        var hasMarkerLeft = HasMarkerLeft && (Marker is null || (flow.FirstLine is null && place is not NoMore));

        if (Marker is not null && !hasMarkerLeft)
        {
            shift -= AddMarker(ref flow);
        }

        // What is left of the page is a part of the block (section 5.3), as far as its height goes.
        var done = _from?.Done ?? LayoutUnit.Zero;
        var room = LayoutUnit.Longer(_end - shift - top - _clonedTop - _clonedBottom, LayoutUnit.Zero);
        var height = (place as NoMore)?.Height;
        var shown = LayoutUnit.Shorter(height ?? _sizing.HeightWith(_given, room, done), room);
        var (border, padding) = EdgesOf(shown, height);

        if (_clonedBottom > LayoutUnit.Zero)
        {
            (border, padding) = (border with { Bottom = _sizing.Border.Bottom }, padding with { Bottom = _sizing.Padding.Bottom });
        }

        var fragment = Hold(flow, layout, _clonedTop + shown + _clonedBottom, border, padding, flow.FirstLine, met, isOver: false, out var fromEnd);
        place = place is NoMore rest ? rest with { Height = rest.Height - shown } : place;

        return (
            new BlockResult(fragment, _left, Margin.With(flow.Before), After: default, IsPassedThrough: false, Ending: default)
            {
                Shift = _sizing.Shift,
                Down = _down,
                ClearedTop = ClearedTopWith(flow.Before, top),
            },
            new BreakToken(
                Box,
                place,
                done + shown,
                Children,
                hasMarkerLeft,
                hasMarkerLeft ? Marker : null,
                _from?.FirstPage ?? Page!.Number,
                Context != this ? [] : _floats?.RestsBefore(met) ?? RestsAbove)
            { FromEnd = fromEnd });
    }

    /// <summary>Gives the border and the padding that show on the page.</summary>
    /// <param name="shown">How much of the block does, without what is cloned.</param>
    /// <param name="height">The height left of it; null where it is not known, its end being on another page.</param>
    private (BoxEdges Border, BoxEdges Padding) EdgesOf(LayoutUnit shown, LayoutUnit? height)
    {
        var (border, padding) = (_sizing.Border, _sizing.Padding);

        if (_from is null && height == shown)
        {
            return (border, padding);
        }

        var done = _from?.Done ?? LayoutUnit.Zero;
        var (top, under) = _clonedTop > LayoutUnit.Zero
            ? (border.Top, padding.Top)
            : (Common(LayoutUnit.Zero - done, border.Top), Common(border.Top - done, padding.Top));
        var (bottom, over) = height is { } end
            ? (Common(end - border.Bottom, border.Bottom), Common(end - border.Bottom - padding.Bottom, padding.Bottom))
            : default;

        return (border with { Top = top, Bottom = bottom }, padding with { Top = under, Bottom = over });

        // What the page has of a length that starts somewhere, from where the page before stopped.
        LayoutUnit Common(LayoutUnit start, LayoutUnit length) =>
            LayoutUnit.Longer(LayoutUnit.Shorter(start + length, shown) - LayoutUnit.Longer(start, LayoutUnit.Zero), LayoutUnit.Zero);
    }

    /// <summary>Puts the marker beside the border, where a reader looks for it, whatever the padding is (CSS Lists 3, section 3.5, which leaves the place open).</summary>
    private LayoutUnit AddMarker(ref BlockFlow flow) => flow.AddMarker(Marker!, Box.Style.IsRightToLeft ? _width : LayoutUnit.Zero - Marker!.Width);

    /// <summary>Gives how far down the markers of the list items around may move a float: the first line, which says how far, comes after it.</summary>
    /// <param name="hasLine">Whether the block has a line already.</param>
    /// <returns>How far at most.</returns>
    internal LayoutUnit MostShift(bool hasLine)
    {
        var most = LayoutUnit.Zero;

        for (var frame = this; frame is not null && !hasLine; frame = frame._parent)
        {
            most = LayoutUnit.Longer(most, frame.Marker?.FirstLine?.Baseline ?? LayoutUnit.Zero);
            hasLine = frame._around.FirstLine is not null;
        }

        return most;
    }

    /// <summary>Finds how far down the markers of the list items around move their first line, which is this one, and what comes after it.</summary>
    /// <param name="flow">What the block has above the line, or above the block the line is in.</param>
    /// <param name="line">Where the line is.</param>
    /// <param name="ascent">How high it is above its baseline.</param>
    /// <param name="top">Where the block is, or the block the line is in, where nothing but margins is between the two.</param>
    private void Settle(in BlockFlow flow, LayoutUnit line, LayoutUnit ascent, LayoutUnit top)
    {
        var shift = LayoutUnit.Zero;
        var around = flow;

        for (var frame = this; around.FirstLine is null; frame = frame._parent)
        {
            top = around.IsOpen ? top : frame.TopOf(around.Before);

            if (frame.Marker?.FirstLine is { Baseline: var rise })
            {
                shift = LayoutUnit.Longer(shift, BlockFlow.DownFor(rise, ascent, line - top - frame.Edges.Top));
            }

            if (frame._parent is null)
            {
                break;
            }

            around = frame._around;
        }

        Page!.Shift += shift;
    }

    /// <summary>Takes note that the page may end before the block, where only margins, borders and padding are above it: what comes first has no room under them.</summary>
    /// <param name="top">Where the block is.</param>
    private void Arrive(LayoutUnit top)
    {
        if (Page!.HasContent ? Page is { HasRests: true, End: null } : top > _repeated)
        {
            // The first block in another starts where that one does, which its margins move too: the page ends before them all. Where those around were told already,
            // it is of the same place, offered anew for what was in them since: blocks deep in one another would each go through all of those around.
            var first = this;

            while (first is { _parent: { _from: null, _parent: not null } around } && around.HasNothingIn(first._around) && (first._around.IsOpen || around.TopOf(first._around.Before) == top))
            {
                first = around._toldBefore ?? around;

                if (around._toldBefore is not null)
                {
                    break;
                }
            }

            for (var frame = this; frame != first; frame = frame._parent!)
            {
                if (frame._toldBefore == first)
                {
                    break;
                }

                frame._toldBefore = first;
            }

            first._toldBefore = first;

            // What waits above it for its place has none yet. What is in it goes on the next page with it.
            if (first._parent is { } holder && !(Floats is { Waiting.Count: > 0, Settled: var settled } && settled == first._settledBefore && first._waitingBefore > 0))
            {
                Page.Offer(new BreakPoint(holder, first._around, new NextChild(first._index), first._shiftAbove, BreakRank.Edge, first._metBefore));
            }
        }
    }

    /// <summary>Takes note that the page may end after floats that have just got their place, before what comes first in the flow.</summary>
    /// <param name="content">Which of them is the first with something that shows; null where none is, or the page had something before.</param>
    internal void OfferUnderFloats(int? content)
    {
        if (Page is null)
        {
            return;
        }

        var first = this;

        while (first is { _from: null, _parent: { _from: null, _parent: not null } around } && first._around is { Count: 0, Asides.Count: 0 })
        {
            first = around;
        }

        // Those that are in it would go on the next page with it, and leave none of it here.
        if (first is { _from: null, _parent: { } holder } && (first._hasContentAbove || content < first._waitingBefore || first.TopOf(default) > first._repeated))
        {
            Page.Offer(new BreakPoint(holder, first._around, new NextChild(first._index), first._shiftAbove, holder.RankUnderFloats, first._metBefore));
        }
    }

    /// <summary>Takes note of it where what comes first is not under way.</summary>
    /// <param name="flow">What the block has.</param>
    /// <param name="index">Which of those in it comes next.</param>
    internal void OfferUnderFloats(in BlockFlow flow, int index)
    {
        if (Page is { HasContent: true } && flow.Count + flow.Asides.Count > 0)
        {
            Offer(flow, new NextChild(index), RankUnderFloats);
        }
    }

    /// <summary>Gets what is asked of the place between floats and what is beside them. Where one of them is on the next page, what comes after it may be too.</summary>
    private BreakRank RankUnderFloats => Floats is { IsPuttingOff: true } or { HasRests: true } ? Rank : BreakRank.Edge;

    /// <summary>Ends the page before a block that floats have put where the page has no room left: on the next it is under what is left of them, or beside.</summary>
    /// <param name="next">The block, which has its place.</param>
    /// <param name="flow">What this one has above it.</param>
    /// <param name="index">Which the next one is.</param>
    /// <returns>Whether the page is over.</returns>
    internal bool EndsAboveFloated(BlockFrame next, in BlockFlow flow, int index)
    {
        if (Page is not { HasContent: true } page || Floats is { Waiting.Count: > 0 } || !(next._down > LayoutUnit.Zero || next.IsPutUnderFloats))
        {
            return false;
        }

        var room = RoomUnder(next.TopOf(default));

        if (room >= LayoutUnit.Pixel)
        {
            return false;
        }

        if (room >= LayoutUnit.Zero && Floats is not { HasRests: true })
        {
            // One of no height ends this page where those floats do, and asks for none of its own. Any other is for the next.
            Offer(flow, new NextChild(index), Rank);

            return false;
        }

        Offer(flow, new NextChild(index), flow.Count == 0 ? RankUnderFloats : Rank);
        page.Stop();

        return true;
    }

    /// <summary>
    /// Gives what is left of the page for what may not be cut. A page that has nothing yet, or only floats it cannot end under, has room for something, were it lower than what the markers around move it
    /// by: each page has more of the document than the one before.
    /// </summary>
    /// <param name="top">What is taken.</param>
    /// <returns>What is left.</returns>
    private LayoutUnit RoomUnder(LayoutUnit top)
    {
        var room = _end - Page!.Shift - top;

        return Page is { HasContent: true, End: not null } || top >= _end ? room : LayoutUnit.Longer(room, LayoutUnit.Pixel);
    }

    /// <summary>Gives whether nothing of the block is above what comes next in it.</summary>
    private bool HasNothingIn(in BlockFlow flow) => Edges.Top == LayoutUnit.Zero && (flow.IsOpen || flow.Count == 0);

    /// <summary>Takes note of a place where the page may end.</summary>
    /// <param name="flow">What the block has above it.</param>
    /// <param name="place">What the next page goes on from.</param>
    /// <param name="rank">What it goes against.</param>
    /// <param name="lines">How many lines of the block are above it, where it has more.</param>
    private void Offer(in BlockFlow flow, ContentPlace place, BreakRank rank, int lines = int.MaxValue)
    {
        // What waits for its place has none above this one.
        if (Floats is not { Waiting.Count: > 0 })
        {
            Page!.Offer(PointAt(flow, place, rank, lines));
        }
    }

    private BreakPoint PointAt(in BlockFlow flow, ContentPlace place, BreakRank rank, int lines = int.MaxValue)
    {
        var met = Page!.Met;

        // What is with a line that is under it goes on the next page with that line.
        for (var index = (Floats?.Rests.Count ?? 0) - 1; index >= 0 && Floats!.Rests[index].Met is var one && one.From == this && one.Line >= lines; index--)
        {
            met = Math.Min(met, one.Order);
        }

        for (var index = (Container._absolutes?.Count ?? 0) - 1; index >= 0 && Container._absolutes![index].Met is var one && one.From == this && one.Line >= lines; index--)
        {
            met = Math.Min(met, one.Order);
        }

        return new BreakPoint(this, flow, place, Page.Shift, rank, met);
    }

    private void OfferCut(BlockFlow flow, in BlockResult whole, LayoutUnit shown, LayoutUnit room, ContentPlace then, int firstPage)
    {
        AddTo(ref flow, whole with { Fragment = new CutFragment(whole.Fragment, shown, room), After = default });

        var isPutOffInVain = whole.Fragment.Height > RoomForLines;
        Offer(flow, new RestOf(whole, shown + room, then, firstPage), isPutOffInVain ? BreakRank.CutAtTop : BreakRank.Cut);
    }
}

/// <summary>Where something out of the flow was met.</summary>
/// <param name="From">The block it is in.</param>
/// <param name="Line">How many lines of that block are above the one it is with; less than nothing where it is with none.</param>
/// <param name="Order">How many others were met before it on the page.</param>
internal readonly record struct Meeting(BlockFrame From, int Line, int Order);
