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
        _repeated = parent is null ? LayoutUnit.Zero : parent._repeated + parent._clonedTop;
        _repeatedAfter = parent is null ? LayoutUnit.Zero : parent._repeatedAfter + parent._clonedAfter;
        _isCut = from is null ? isCut : page is { IsForced: false };
        Avoided = (parent?.Avoided ?? 0) + (box.Style.Page.BreakInside is Keyword.Avoid or Keyword.AvoidPage ? 1 : 0);
        _page = BoxOpening.NameOf(box) ?? parent?._page ?? string.Empty;
        Last = (from?.Place as NoMore)?.Last;
        Marker = from?.Marker;
        Children = from is null ? page is not null && box is BlockBox { Content: BlockChildren children } ? new ChildReader(children) : null : from.Children;
    }

    /// <summary>Gets the block.</summary>
    internal Box Box { get; }

    /// <summary>Gets the page; null where there is none.</summary>
    internal PageRun? Page { get; }

    /// <summary>Gets what reads the blocks in it; null where there is none, or no page.</summary>
    internal ChildReader? Children { get; }

    /// <summary>Gets the height there is for lines on a page that has nothing else of the block, nor of those around.</summary>
    internal LayoutUnit RoomForLines => Room - _clonedBottom - _clonedAfter;

    /// <summary>Gets the height there is for the block on a page that has nothing else, nor is the one where those around start.</summary>
    private LayoutUnit Room => _end - _repeatedAfter;

    /// <summary>Gets the border and the padding, those that are above what it holds here.</summary>
    internal BoxEdges Edges { get; private set; }

    /// <summary>Gets whether the margins of its first blocks go out of it.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Gets what the last block in it asks of the place under it; null where there is none, or a page has ended since.</summary>
    internal BoxEnding? Last { get; private set; }

    /// <summary>Gets where what it holds goes on from.</summary>
    internal ContentPlace? Place => _from is not null ? _from.Place : Box is BlockBox block ? StartOf(block) : null;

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
    internal static BlockFrame Alone(Box box) => new(box, page: null, parent: null, default, index: 0, from: null, default, default, isCut: false, LayoutUnit.Max);

    /// <summary>Starts the root of a document on a page, or goes on with it.</summary>
    /// <param name="box">The root.</param>
    /// <param name="page">The page.</param>
    /// <param name="height">The height of its area.</param>
    /// <param name="from">Where the page before stopped; null for the first.</param>
    /// <returns>The root under way.</returns>
    internal static BlockFrame OfRoot(Box box, PageRun page, LayoutUnit height, BreakToken? from) =>
        new(box, page, parent: null, default, index: 0, from, LayoutUnit.Zero, default, isCut: !page.IsForced, height);

    /// <summary>Starts a block in this one, or goes on with it.</summary>
    /// <param name="child">The block.</param>
    /// <param name="flow">What is above it.</param>
    /// <param name="index">Which it is.</param>
    /// <param name="from">Where the page before stopped in it; null where it starts.</param>
    /// <returns>The block under way.</returns>
    internal BlockFrame In(Box child, in BlockFlow flow, int index, BreakToken? from)
    {
        if (Page is null)
        {
            return Alone(child);
        }

        // Where nothing is above it here, its margins are also those of this block.
        return flow.IsOpen
            ? new BlockFrame(child, Page, this, flow, index, from, _at + Edges.Top, _above.With(Margin).With(flow.Before), _isCut, _end - _clonedBottom)
            : new BlockFrame(child, Page, this, flow, index, from, TopOf(flow.Before) + Edges.Top + flow.End, flow.After, isCut: false, _end - _clonedBottom);
    }

    /// <summary>Gives the block the sizes that do not depend on what it holds, and puts its border and its padding on the page.</summary>
    /// <param name="sizing">Its border, its padding and its margins.</param>
    /// <param name="width">Its width.</param>
    /// <param name="left">Where its border starts.</param>
    /// <param name="given">Its height, where the style gives it.</param>
    /// <returns>Whether there is room on the page for what is above its content.</returns>
    internal bool TryStart(in BoxSizing sizing, LayoutUnit width, LayoutUnit left, LayoutUnit? given)
    {
        (_sizing, _width, _left, _given) = (sizing, width, left, given);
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
        var top = _at + (_isCut ? LayoutUnit.Zero : _above.With(whole.Before).Sum);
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

        page.Stop();

        return default;
    }

    /// <summary>Puts on the page more of what the page before cut.</summary>
    /// <param name="rest">What is left of it.</param>
    /// <param name="flow">What the block has, which is nothing.</param>
    /// <returns>Whether that is all of it.</returns>
    internal bool TryAdd(RestOf rest, ref BlockFlow flow)
    {
        var (whole, shown) = (rest.Whole with { Before = default }, rest.Shown);
        var top = TopOf(default);

        var left = whole.Fragment.Height - shown;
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

        flow.Add(whole with { Fragment = new CutFragment(whole.Fragment, shown, left) });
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
        else if (!page.HasContent && top + Edges.Top > _repeated + _clonedTop)
        {
            Offer(flow, new NextLine(start), BreakRank.Edge);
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
    /// <param name="more">How many lines there are from that one, as far as <c>widows</c> asks.</param>
    internal void StopBefore(in PlacedLine line, in BlockFlow flow, int more)
    {
        OfferLines(flow, more);
        var room = RoomUnder(TopOf(flow.Before) + Edges.Top + line.Top + _clonedBottom);

        if (room > LayoutUnit.Zero)
        {
            OfferCut(flow, new BlockResult(line.Line, line.Left, default, default, IsPassedThrough: false, default), LayoutUnit.Zero, room, new NextLine(line.Line.Next), Page!.Number);
        }

        Page!.Stop();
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
            Offer(flow.UpTo(best), PlaceAfter(flow, best), Rank);
        }

        if (last >= 1 && !(isBest && last == best))
        {
            Offer(flow.UpTo(last), PlaceAfter(flow, last), Rank + 1);
        }
    }

    /// <summary>Gives where the line after one starts: the first may be what is left of one the page before cut.</summary>
    private ContentPlace PlaceAfter(in BlockFlow flow, int count) => count == 1 && _from?.Place is RestOf rest ? rest.Then : new NextLine(flow.PlaceAfter(count));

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

        if (isInFlow && asked >= BreakValue.Page)
        {
            page.StopAt(new BreakPoint(this, flow, new NextChild(index), page.Shift, BreakRank.Allowed), asked);

            return true;
        }

        if (page.HasContent)
        {
            Offer(flow, new NextChild(index), asked == BreakValue.Avoid ? BreakRank.Avoided : Rank);
        }

        return false;
    }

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
    /// <returns>The block; nothing where the page is over before it.</returns>
    internal BlockResult Finish(BlockFlow flow)
    {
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
        var line = Box is BlockBox { IsClipped: true } && flow.FirstLine is { Baseline: var baseline } && baseline > height ? null : flow.FirstLine;

        return new BlockResult(
            new BoxFragment(Box, _width, _clonedTop + height, border, padding, flow.Children, line, hasStart: _from is null, hasEnd: true),
            _left,
            above,
            isOpenBelow && _given is null && height == taken ? after.With(flow.After) : after,
            IsPassedThrough: _from is null && flow.IsOpen && height == LayoutUnit.Zero,
            Page is null ? default : Ending);
    }

    /// <summary>Ends the block where the page does, and all those around it.</summary>
    /// <param name="point">Where it ends.</param>
    /// <returns>What of the root is on the page, and where the next goes on from.</returns>
    internal static (PlacedFragment Root, BreakToken Next) Break(in BreakPoint point)
    {
        var (frame, flow, place, shift, _) = point;

        while (true)
        {
            var (result, token) = frame.BreakHere(flow, place, ref shift);

            if (frame._parent is not { } parent)
            {
                return (new PlacedFragment(result.Left, frame.TopOf(flow.Before), result.Fragment), token);
            }

            (flow, place) = (frame._around, new InChild(token, frame._index + 1));
            flow.Add(result);
            frame = parent;
        }
    }

    /// <summary>Gives where the top of the block is.</summary>
    /// <param name="before">The margins that go out of it, above.</param>
    /// <returns>Where it is, from the top of the page.</returns>
    internal LayoutUnit TopOf(MarginStrut before) => _isCut ? _at : _at + _above.With(Margin).With(before).Sum;

    private bool IsInFlow => Box is BlockBox { Kind: not BlockKind.Root };

    private BoxEnding Ending =>
        new(
            BoxOpening.Applies(Box) ? BreakValues.Combine(BreakValues.Of(Box.Style.Page.BreakAfter, Page!.IsRightToLeft), Last?.Break ?? BreakValue.Auto) : BreakValue.Auto,
            Last?.Page ?? _page);

    private static ContentPlace StartOf(BlockBox block) => block.Content switch
    {
        InlineContent => new NextLine(default),
        BlockChildren => new NextChild(0),
        null => throw new InvalidOperationException("A block holds something, were it no block."),
    };

    private (BlockResult Result, BreakToken Next) BreakHere(BlockFlow flow, ContentPlace place, ref LayoutUnit shift)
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

        var fragment = new BoxFragment(Box, _width, _clonedTop + shown + _clonedBottom, border, padding, flow.Children, flow.FirstLine, hasStart: _from is null, hasEnd: false);
        place = place is NoMore rest ? rest with { Height = rest.Height - shown } : place;
        LetGoBefore(place);

        return (
            new BlockResult(fragment, _left, Margin.With(flow.Before), After: default, IsPassedThrough: false, Ending: default),
            new BreakToken(Box, place, done + shown, Children, hasMarkerLeft, hasMarkerLeft ? Marker : null, _from?.FirstPage ?? Page!.Number));
    }

    private void LetGoBefore(ContentPlace place)
    {
        switch (place)
        {
            case NextChild next:
                Children?.LetGoBefore(next.Index);
                break;
            case InChild inside:
                Children?.LetGoBefore(inside.Next);
                break;
            case RestOf rest:
                LetGoBefore(rest.Then);
                break;
            case NextLine or NoMore:
                break;
        }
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
        if (!Page!.HasContent && top > _repeated)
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

            if (first._parent is { } holder)
            {
                Page.Offer(new BreakPoint(holder, first._around, new NextChild(first._index), first._shiftAbove, BreakRank.Edge));
            }
        }
    }

    /// <summary>
    /// Gives what is left of the page for what may not be cut. A page that has nothing yet has room for something, were it lower than what the markers around move it
    /// by: each page has more of the document than the one before.
    /// </summary>
    /// <param name="top">What is taken.</param>
    /// <returns>What is left.</returns>
    private LayoutUnit RoomUnder(LayoutUnit top)
    {
        var room = _end - Page!.Shift - top;

        return Page.HasContent || top >= _end ? room : LayoutUnit.Longer(room, LayoutUnit.Pixel);
    }

    /// <summary>Gives whether nothing of the block is above what comes next in it.</summary>
    private bool HasNothingIn(in BlockFlow flow) => Edges.Top == LayoutUnit.Zero && (flow.IsOpen || flow.Count == 0);

    private void Offer(in BlockFlow flow, ContentPlace place, BreakRank rank) => Page!.Offer(new BreakPoint(this, flow, place, Page.Shift, rank));

    private void OfferCut(BlockFlow flow, in BlockResult whole, LayoutUnit shown, LayoutUnit room, ContentPlace then, int firstPage)
    {
        flow.Add(whole with { Fragment = new CutFragment(whole.Fragment, shown, room), After = default });

        var isPutOffInVain = whole.Fragment.Height > RoomForLines;
        Offer(flow, new RestOf(whole, shown + room, then, firstPage), isPutOffInVain ? BreakRank.CutAtTop : BreakRank.Cut);
    }
}
