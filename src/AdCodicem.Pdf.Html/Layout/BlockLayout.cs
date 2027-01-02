using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Lays out blocks one under the other (CSS 2.2, sections 9.4.1 and 10), on a page with no end or on as many pages as they take (CSS Fragmentation 3).</summary>
/// <remarks>
/// <para>
/// A block is laid out before it is known where it goes: its margins, and those that touch them from within, are given with it (<see cref="BlockResult"/>), and
/// the block around puts it at its place. So each is laid out once, whatever its margins do.
/// </para>
/// <para>
/// It recurses by the depth of boxes, on one thread of its own from the root on, whatever the caller's stack has left. To change threads where a stack
/// ends would start one for each of the boxes side by side there, as many as a document likes. Only boxes deeper than that thread has room for, some tens of
/// thousands of levels, go on on another (<see cref="OwnStack"/>): <see cref="PdfRenderLimits.MaxBoxDepth"/> has to be raised for it.
/// </para>
/// </remarks>
/// <param name="lines">What makes lines.</param>
/// <param name="cancellationToken">Checked as boxes are laid out.</param>
internal sealed partial class BlockLayout(IInlineLayout lines, CancellationToken cancellationToken)
{
    /// <summary>The boxes laid out between two checks of the token.</summary>
    private const int BoxesPerCheck = 4096;

    private long _laidOut;

    /// <summary>Gets how many boxes were laid out, each as many times as it was.</summary>
    internal long LaidOut => _laidOut;

    /// <summary>
    /// Gets how many boxes, out of the flow, are laid out again on pages that come after the one they start on. Each goes on over as many pages as it is high, beside
    /// any number of others: a document could ask for one times the other. Past it, what is left of them is left out.
    /// </summary>
    internal long MostAgain { get; init; } = long.MaxValue;

    /// <summary>Gets how many were.</summary>
    internal long LaidOutAgain { get; private set; }

    /// <summary>Gets whether they are as many as may be.</summary>
    internal bool IsOverAgain => LaidOutAgain > MostAgain;

    /// <summary>Lays out a fixed box for pages of one more sheet.</summary>
    /// <param name="box">The box.</param>
    /// <param name="area">The area of the page.</param>
    /// <returns>The box, from the left and the top of that area.</returns>
    internal PlacedFragment LayOutFixedAgain(Box box, in ContainingBlock area)
    {
        var before = _laidOut;
        var placed = LayOutFixed(box, area);
        LaidOutAgain += _laidOut - before;

        return placed;
    }

    /// <summary>Lays out the root of a document.</summary>
    /// <param name="root">The box.</param>
    /// <param name="page">The area of the page.</param>
    /// <returns>The root, from the left and the top of that area.</returns>
    internal PlacedFragment LayOut(Box root, in ContainingBlock page)
    {
        var result = LayOutOnOwnStack(BlockFrame.Alone(root, isDocument: true), page, fits: false);

        return new PlacedFragment(result.Left + result.Shift.Left, result.Before.Sum + result.Shift.Top, result.Fragment);
    }

    /// <summary>Lays out what of the root of a document goes on one page.</summary>
    /// <param name="root">The box.</param>
    /// <param name="width">The width of the area of the page.</param>
    /// <param name="page">The page, which has where it ends once this returns.</param>
    /// <param name="from">Where the page before stopped; null for the first.</param>
    /// <param name="stack">Where it is laid out, which the pages have in common.</param>
    /// <returns>
    /// What is on the page, from the left and the top of that area; null where the margin above the document takes it all. And where the next goes on from; null where
    /// the document starts on it, or, if the page is not over, where this is the last.
    /// </returns>
    internal (PlacedFragment? Root, BreakToken? Next) LayOutPage(Box root, LayoutUnit width, PageRun page, BreakToken? from, StackThread stack) =>
        LayOutPart(root, new ContainingBlock(width, page.Height), page, from, given: null, stack);

    /// <summary>Lays out what goes on one page of a box that is laid out with nothing around it: the root, or what is out of the flow and has no room there.</summary>
    /// <param name="root">The box.</param>
    /// <param name="around">What its lengths are shares of.</param>
    /// <param name="page">The page.</param>
    /// <param name="from">Where the page before stopped; null for the first.</param>
    /// <param name="given">The size it is given; null where its style alone says it.</param>
    /// <param name="stack">Where the root of the document is laid out; null for what is out of the flow, which is where it is asked for.</param>
    /// <param name="isCell">Whether it is the cell of a table.</param>
    /// <returns>As <see cref="LayOutPage"/>.</returns>
    private (PlacedFragment? Root, BreakToken? Next) LayOutPart(Box root, ContainingBlock around, PageRun page, BreakToken? from, AbsoluteSize? given, StackThread? stack = null, bool isCell = false)
    {
        if (from is null && page.IsForced && new BoxSizing(root, around.Width, around.Height).Margins.Top >= page.Height)
        {
            page.Stop();

            return (null, null);
        }

        var frame = BlockFrame.OfRoot(root, page, page.Height, from, given, isDocument: stack is not null, isCell);
        // What is out of the flow is laid out where the root is, on the same thread: a page has as much of it as a document likes.
        var result = stack is null ? LayOut(frame, around, fits: false) : stack.Call(() => LayOutHere(frame, around, fits: false));

        return page.IsOver
            ? BlockFrame.Break(page.End ?? throw new InvalidOperationException("A page that is over ends somewhere."), this)
            : (new PlacedFragment(result.Left + result.Shift.Left, frame.TopOf(result.Before) + result.Shift.Top, result.Fragment), null);
    }

    /// <summary>Lays out a box that is in a line: as wide as what it holds, unless it asks for a width.</summary>
    /// <param name="box">The box.</param>
    /// <param name="around">The block whose lines it is in.</param>
    /// <param name="given">The size that what contains it gives it; null where it takes its own.</param>
    /// <returns>The box, from the left and the top of its margins, which touch no other; and the size these take with it.</returns>
    internal OuterBox LayOutInLine(Box box, in ContainingBlock around, AbsoluteSize? given = null)
    {
        if (box is PageTotalBox { Total: var total })
        {
            var reserved = LayOutAlone(total.Reserved, around with { Width = SizesOf(total.Reserved, height: null).Most });

            return new OuterBox(new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero, new PageTotalFragment(total, reserved)), reserved.Width, reserved.Height);
        }

        var margins = new BoxSizing(box, around.Width, around.Height).Margins;
        var result = LayOut(BlockFrame.Alone(box, given: given), around, fits: given is null);
        var fragment = result.Fragment;
        HasUnplaced |= ((BoxFragment)fragment).Unplaced.Count > 0;

        return new OuterBox(new PlacedFragment(margins.Left + result.Shift.Left, margins.Top + result.Shift.Top, fragment), fragment.Width + margins.Across, fragment.Height + margins.Down);
    }

    /// <summary>Lays out a box by itself, as wide as what is around it.</summary>
    /// <param name="box">The box, whose margins are none.</param>
    /// <param name="around">What is around it.</param>
    /// <returns>The box.</returns>
    internal Fragment LayOutAlone(Box box, in ContainingBlock around) => LayOut(BlockFrame.Alone(box), around, fits: false).Fragment;

    /// <summary>Gives the widths a box takes in what is around it, its margins in, that depend on no width there (CSS Sizing 3, section 5).</summary>
    /// <param name="box">The box.</param>
    /// <param name="height">The height of the block it is in, which shares of a height are of; null where it is not known.</param>
    /// <returns>The widths.</returns>
    internal IntrinsicSizes ContributionOf(Box box, LayoutUnit? height)
    {
        var sizing = new BoxSizing(box, width: null, height);

        if (box is not BlockBox { Kind: BlockKind.Table } table)
        {
            return sizing.ContributionOf(this);
        }

        var margins = sizing.Margins.Across;

        return new IntrinsicSizes(WidthOfTable(table, LayoutUnit.Zero, around: null) + margins, WidthOfTable(table, LayoutUnit.Max, around: null) + margins);
    }

    /// <summary>Gives the widths of what a box holds.</summary>
    /// <param name="box">The box.</param>
    /// <param name="height">The height of what it holds, where the style gives it: what a width and a ratio come to is not known yet. Null where it is not known.</param>
    /// <returns>The widths.</returns>
    internal IntrinsicSizes SizesOf(Box box, LayoutUnit? height)
    {
        var times = 0;

        if (box.Sizes is { } known)
        {
            if (known.Height == height || known.Times == MeasuredContent.MostTimes)
            {
                return known.Sizes;
            }

            times = known.Times;
        }

        var sizes = OwnStack.IsNeeded ? MeasureOnOwnStack(box, height) : Measure(box, height);
        box.Sizes = new MeasuredContent(height, sizes, times + 1);

        return sizes;
    }

    // A lambda here alone, where what it captures is not made for each box.
    private IntrinsicSizes MeasureOnOwnStack(Box box, LayoutUnit? height) => OwnStack.Call(() => Measure(box, height));

    private IntrinsicSizes Measure(Box box, LayoutUnit? height)
    {
        if (box is PageTotalBox { Total: var total })
        {
            return SizesOf(total.Reserved, height);
        }

        if (box is not BlockBox block)
        {
            return default;
        }

        switch (block.Content)
        {
            // What a table holds is measured by it.
            case null or TableGrid or TableBand:
                return default;

            case InlineContent content:
                return lines.Measure(content, height, this);

            case BlockChildren children:
                return Measure(children, block.Style.IsRightToLeft, height);
        }
    }

    /// <summary>Measures blocks one under the other. Floats go side by side, and what starts a formatting context beside them.</summary>
    private IntrinsicSizes Measure(BlockChildren children, bool isRightToLeft, LayoutUnit? height)
    {
        var (least, most) = (LayoutUnit.Zero, LayoutUnit.Zero);
        var (left, right) = (LayoutUnit.Zero, LayoutUnit.Zero);

        foreach (var child in children)
        {
            Check();

            if (child.Placing == BoxPlacing.Absolute)
            {
                continue;
            }

            var own = ContributionOf(child, height);
            var clear = FloatSides.ClearOf(child.Style.Box.Clear, isRightToLeft);
            left = clear is Keyword.Left or Keyword.Both ? LayoutUnit.Zero : left;
            right = clear is Keyword.Right or Keyword.Both ? LayoutUnit.Zero : right;
            least = LayoutUnit.Longer(least, own.Least);

            if (child.Placing == BoxPlacing.Float)
            {
                (left, right) = FloatSides.IsRight(child, isRightToLeft) ? (left, right + own.Most) : (left + own.Most, right);
                most = LayoutUnit.Longer(most, left + right);
            }
            else
            {
                most = LayoutUnit.Longer(most, child is BlockBox { Kind: not (BlockKind.Root or BlockKind.Table) } ? own.Most : own.Most + left + right);
                (left, right) = (LayoutUnit.Zero, LayoutUnit.Zero);
            }
        }

        return new IntrinsicSizes(least, most);
    }

    private BlockResult PlaceWhole(BlockFrame frame, in ContainingBlock around, bool fits)
    {
        var whole = LayOut(frame.Whole(), around, fits);

        return frame.IsPageOver ? default : frame.PlaceWhole(whole);
    }

    private BlockResult LayOut(BlockFrame frame, in ContainingBlock around, bool fits) => OwnStack.IsNeeded ? LayOutOnOwnStack(frame, around, fits) : LayOutHere(frame, around, fits);

    private BlockResult LayOutOnOwnStack(BlockFrame frame, ContainingBlock around, bool fits) => OwnStack.Call(() => LayOutHere(frame, around, fits));

    /// <summary>Lays out a block: what of it is on the page, where there is one.</summary>
    /// <returns>The block; nothing where the page is over before its end.</returns>
    private BlockResult LayOutHere(BlockFrame frame, in ContainingBlock around, bool fits)
    {
        Check();
        var box = frame.Box;

        var sizing = new BoxSizing(box, around) { IsAroundRightToLeft = around.IsRightToLeft };
        frame.Around = around;

        if (frame.IsWhole(sizing))
        {
            return PlaceWhole(frame, around, fits);
        }

        var (edges, margins) = (sizing.Edges, frame.Margins ?? sizing.Margins);
        var available = LayoutUnit.Longer(frame.Given?.Width ?? around.Width - margins.Across, edges.Across);
        var width = WidthOf(box, sizing, available, around.Width, fits || box.Placing == BoxPlacing.Float);
        var asked = box is BlockBox { Content: TableGrid { Style: var style } } ? sizing.HeightAsked(style) : null;
        var given = box is BlockBox { Content: TableGrid { Rows.Count: 0 } } ? (asked ?? LayoutUnit.Zero) + edges.Down
            : box is BlockBox { Kind: BlockKind.Table } ? null
            : sizing.HeightFor(width) ?? sizing.Stretched(frame.Given?.Height);

        if (edges.Top > LayoutUnit.Zero && frame.Floats is { Waiting.Count: > 0 })
        {
            frame.Size(sizing);

            if (!Settle(frame, frame.TopOf(default)))
            {
                return default;
            }
        }

        if (!frame.TryStart(sizing, width, box.Placing == BoxPlacing.InFlow ? LeftOf(box.Style, margins, width, around) : margins.Left, given))
        {
            return default;
        }

        // What an anonymous block holds is as if the block were not there (CSS 2.2, section 9.2.1.1), and a table as if its captions were not.
        var inside = new ContainingBlock(width - edges.Across, box is BlockBox { Kind: BlockKind.Anonymous or BlockKind.Table } ? around.Height : given - edges.Down, box.Style.IsRightToLeft, box is BlockBox { Kind: BlockKind.Table } ? around.Width : null);

        frame.Inside = inside;

        if (frame.HasMarkerLeft && box is BlockBox { Marker: { } marker })
        {
            frame.Marker ??= LayOut(BlockFrame.Alone(marker), inside, fits: true).Fragment;
        }

        var flow = new BlockFlow(frame.Edges, frame.IsOpen);
        PlaceRests(frame);
        frame.TakeHanded(ref flow, isOver: false);

        if (asked is { } height && box is BlockBox { Content: TableGrid { Rows.Count: > 0 } grid })
        {
            Stretch(grid, inside.Width, height, isKept: frame.Page is null);
        }

        switch ((box as BlockBox)?.Content)
        {
            case null:
                break;

            case InlineContent content:
                AddLines(frame, content, inside, ref flow);
                break;

            case TableBand band:
                flow.Add(new BlockResult(LayOutBand(frame, band, inside.Width), LayoutUnit.Zero, default, default, IsPassedThrough: false, default), clearedTop: null);
                break;

            case BlockChildren or TableGrid when frame.Page is null:
                // One at a time, each let go by this loop once it is laid out: what is kept of them is what the flow has come to (BlockChildren).
                foreach (var child in ((BlockBox)box).Blocks!)
                {
                    if (!TryAdd(frame, child, index: 0, ref flow))
                    {
                        return default;
                    }
                }

                break;

            case BlockChildren or TableGrid:
                AddBlocks(frame, inside, ref flow);
                break;
        }

        if (frame.IsPageOver || (frame.Floats is { Waiting.Count: > 0 } && !frame.IsPassedThrough(flow) && !Settle(frame, frame.TopOf(flow.Before))))
        {
            return default;
        }

        if (frame.HasFloatsLeft)
        {
            frame.StopForFloats(flow);

            return default;
        }

        return frame.Finish(flow, this);
    }

    /// <summary>Puts blocks in a block, from where the page before stopped to where this one does.</summary>
    private void AddBlocks(BlockFrame frame, in ContainingBlock inside, ref BlockFlow flow)
    {
        var (page, children) = (frame.Page!, frame.Children!);
        int index;

        switch (frame.Place)
        {
            case NextChild next:
                index = next.Index;
                break;

            case InChild under:
                var start = frame.In(under.Child.Box, flow, under.Next - 1, under.Child);
                AvoidRests(frame, start);
                var rest = LayOut(start, inside, fits: false);

                if (page.IsOver)
                {
                    return;
                }

                frame.AddTo(ref flow, rest);
                frame.EndsWith(under.Child.Box, rest.Ending);
                index = under.Next;
                break;

            case RestOf { Then: NextChild next } cut:
                if (!frame.TryAdd(cut, ref flow))
                {
                    return;
                }

                index = next.Index;
                break;

            default:
                return;
        }

        for (; children.TryRead(index, out var child); index++)
        {
            if (flow.Count + flow.Asides.Count > 0)
            {
                // What waits is above the page's end.
                if (frame.Floats is { Waiting.Count: > 0 } && frame.IsAskedBefore(child, index) && !Settle(frame, frame.TopOf(flow.Before)))
                {
                    return;
                }

                if (frame.EndsBefore(child, flow, index))
                {
                    return;
                }
            }

            if (!TryAdd(frame, child, index, ref flow))
            {
                return;
            }

            frame.IsAfterFloat = child.Placing == BoxPlacing.Float;
        }

        frame.EndOfContent = new NextChild(index);
    }

    /// <summary>Puts a block in a block, under the last or beside it where it is out of the flow.</summary>
    /// <returns>Whether the page, if there is one, goes on.</returns>
    private bool TryAdd(BlockFrame frame, Box child, int index, ref BlockFlow flow)
    {
        if (child.Placing != BoxPlacing.InFlow)
        {
            return TryAddAside(frame, child, ref flow);
        }

        var isApart = false;
        LayoutUnit? cleared = null;

        if (frame.Floats is { } floats && FloatSides.ClearOf(child.Style.Box.Clear, frame.Inside.IsRightToLeft) is var sides and not Keyword.None)
        {
            if (floats.HasWaitingOn(sides))
            {
                // What is to be under floats that are where the block around starts is under the top of that one: no margin goes across.
                isApart = true;

                if (!Settle(frame, frame.TopOf(flow.Before)))
                {
                    return false;
                }

                frame.OfferUnderFloats(flow, index);
            }

            cleared = floats.Space.BottomOf(sides);
        }

        var next = StartIn(frame, child, index, flow, cleared, isApart);

        if (cleared is { } under && flow.IsOpen && frame.Floats is { Waiting.Count: > 0 })
        {
            next.Size(new BoxSizing(child, frame.Inside.Width, frame.Inside.Height));

            if (next.IsPutUnderFloats)
            {
                // Its margins are not those of the block around any more, and what waits is where that one starts.
                if (!Settle(frame, frame.TopOf(flow.Before)))
                {
                    return false;
                }

                frame.OfferUnderFloats(flow, index);
                next.Clear(under, isApart: true);
            }
        }

        if (frame.Floats is not null && next.Context == next)
        {
            next.Size(new BoxSizing(child, frame.Inside.Width, frame.Inside.Height));

            if (flow.IsOpen && !FitsWithItsMargins(next, frame))
            {
                // It is to go down: the floats are where the block around starts, and no margin of its own is between that and where they have it.
                next.Clear(LayoutUnit.Longer(frame.TopOf(flow.Before), cleared ?? LayoutUnit.Min), isApart: true);
            }

            if (!Settle(frame, next.TopOf(default)))
            {
                return false;
            }

            frame.OfferUnderFloats(flow, index);
            Avoid(next, frame);
        }

        if (frame.Floats is not null && frame.EndsAboveFloated(next, flow, index))
        {
            return false;
        }

        var block = LayOut(next, frame.Inside, fits: false);

        if (frame.IsPageOver)
        {
            return false;
        }

        var top = frame.AddTo(ref flow, block);
        frame.EndsWith(child, block.Ending);

        return flow.IsOpen || Settle(frame, top);
    }

    private static BlockFrame StartIn(BlockFrame frame, Box child, int index, in BlockFlow flow, LayoutUnit? cleared, bool isApart)
    {
        var next = frame.In(child, flow, index, from: null);

        if (cleared is { } bottom)
        {
            next.Clear(bottom, isApart);
        }

        return next;
    }

    /// <summary>Puts lines in a block: all of them, or from where the page before stopped to where this one does.</summary>
    private void AddLines(BlockFrame frame, InlineContent content, in ContainingBlock inside, ref BlockFlow flow)
    {
        NextLine from;

        switch (frame.Place)
        {
            case NextLine next:
                from = next;
                break;

            case RestOf { Then: NextLine next } cut:
                if (!frame.TryAdd(cut, ref flow))
                {
                    return;
                }

                from = next;
                break;

            default:
                return;
        }

        var start = from.Place;
        var under = flow.End;
        var space = new LineSpace(this, frame, content, flow, from);
        using var made = lines.LayOut(content, start, inside, space, this).GetEnumerator();

        while (made.MoveNext())
        {
            Check();
            var line = made.Current with { Top = made.Current.Top + under };
            space.Keep(line);

            if (frame.Page is null)
            {
                flow.Add(line);
            }
            else if (space.IsFull)
            {
                // It goes where its float does.
                space.Close();
                frame.OfferLines(flow, CountFrom(line, made, frame, under));
                frame.Page.Stop();

                return;
            }
            else if (frame.TryAdd(line, start, ref flow))
            {
                start = line.Line.Next;
            }
            else if (frame.CanPutOff(flow) || line.Top <= flow.End)
            {
                var (beside, place) = (flow, new NextLine(start, space.Floats, Absolutes: 0));
                space.AddTo(ref beside);
                space.Close();
                frame.StopBefore(line, flow, beside, place, space, CountFrom(line, made, frame, under));

                return;
            }
            else
            {
                // Floats have put it down: the next page has more room for it, and they are there no more.
                var place = new NextLine(start, space.Floats, Absolutes: 0);
                space.AddTo(ref flow);
                frame.StopAmongFloats(flow, place, isLast: false);

                return;
            }

            space.Contain();
            space.AddTo(ref flow);
        }

        var end = new NextLine(start, space.Floats, space.Absolutes);
        space.Contain();
        space.AddTo(ref flow);
        flow.Hold(under + space.Bottom);

        if (space.IsFull)
        {
            if (frame.Page is null)
            {
                // A float above the block had no room: the page is over, which the blocks around have.
                return;
            }

            frame.StopAmongFloats(flow, end, isLast: true);

            return;
        }

        if (frame.Page is not null)
        {
            frame.OfferLines(flow, more: 0);
        }

        frame.EndOfContent = end;
    }

    /// <summary>Counts the lines from one on, as far as <c>widows</c> asks. Where they fill a page they are enough, however many it asks for: no page has more.</summary>
    private int CountFrom(in PlacedLine first, IEnumerator<PlacedLine> made, BlockFrame frame, LayoutUnit under)
    {
        var widows = frame.Box.Style.Text.Widows;
        var count = 1;

        while (count < widows && made.MoveNext())
        {
            Check();
            count++;

            if (made.Current.Top + under + made.Current.Line.Height - first.Top > frame.RoomForLines)
            {
                return widows;
            }
        }

        return count;
    }

    /// <summary>Gives where the border of a block starts, from the left of what it is in (CSS 2.2, section 10.3.3): margins that are <c>auto</c> share what is left.</summary>
    private static LayoutUnit LeftOf(ComputedStyle style, in BoxEdges margins, LayoutUnit width, in ContainingBlock around)
    {
        var left = around.Width - width - margins.Across;
        var (isLeftAuto, isRightAuto) = (IsAuto(style.Box.MarginLeft), IsAuto(style.Box.MarginRight));

        if (left > LayoutUnit.Zero && (isLeftAuto || isRightAuto))
        {
            return (isLeftAuto, isRightAuto) switch
            {
                // What is there already is the room that floats beside it take.
                (true, true) => margins.Left + new LayoutUnit(left.Count / 2),
                (true, false) => margins.Left + left,
                _ => margins.Left,
            };
        }

        // Where the margins and the width come to another width than there is, the margin at the end gives way.
        return around.IsRightToLeft ? margins.Left + left : margins.Left;

        static bool IsAuto(StyleValue margin) => margin is KeywordValue;
    }

    private void Check()
    {
        if (++_laidOut % BoxesPerCheck == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
