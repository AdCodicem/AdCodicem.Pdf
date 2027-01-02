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
internal sealed class BlockLayout(IInlineLayout lines, CancellationToken cancellationToken)
{
    /// <summary>The boxes laid out between two checks of the token.</summary>
    private const int BoxesPerCheck = 4096;

    private int _laidOut;

    /// <summary>Lays out the root of a document.</summary>
    /// <param name="root">The box.</param>
    /// <param name="page">The area of the page.</param>
    /// <returns>The root, from the left and the top of that area.</returns>
    internal PlacedFragment LayOut(Box root, in ContainingBlock page)
    {
        var result = LayOutOnOwnStack(BlockFrame.Alone(root), page, fits: false);

        return new PlacedFragment(result.Left, result.Before.Sum, result.Fragment);
    }

    /// <summary>Lays out what of the root of a document goes on one page.</summary>
    /// <param name="root">The box.</param>
    /// <param name="width">The width of the area of the page.</param>
    /// <param name="height">Its height, one pixel at least: each page then has something more of the document, or a margin less than the one before.</param>
    /// <param name="page">The page, which has where it ends once this returns.</param>
    /// <param name="from">Where the page before stopped; null for the first.</param>
    /// <param name="stack">Where it is laid out, which the pages have in common.</param>
    /// <returns>
    /// What is on the page, from the left and the top of that area; null where the margin above the document takes it all. And where the next goes on from; null where
    /// the document starts on it, or, if the page is not over, where this is the last.
    /// </returns>
    internal (PlacedFragment? Root, BreakToken? Next) LayOutPage(Box root, LayoutUnit width, LayoutUnit height, PageRun page, BreakToken? from, StackThread stack)
    {
        if (from is null && page.IsForced && new BoxSizing(root, width, height).Margins.Top >= height)
        {
            page.Stop();

            return (null, null);
        }

        var frame = BlockFrame.OfRoot(root, page, height, from);
        var around = new ContainingBlock(width, height, IsRightToLeft: false);
        var result = stack.Call(() => LayOutHere(frame, around, fits: false));

        return page.IsOver
            ? BlockFrame.Break(page.End ?? throw new InvalidOperationException("A page that is over ends somewhere."))
            : (new PlacedFragment(result.Left, frame.TopOf(result.Before), result.Fragment), null);
    }

    /// <summary>Lays out a box that is in a line: as wide as what it holds, unless it asks for a width.</summary>
    /// <param name="box">The box.</param>
    /// <param name="around">The block whose lines it is in.</param>
    /// <returns>The box, from the left and the top of its margins, which touch no other; and the size these take with it.</returns>
    internal (PlacedFragment Fragment, LayoutUnit Width, LayoutUnit Height) LayOutInLine(Box box, in ContainingBlock around)
    {
        if (box is PageTotalBox { Total: var total })
        {
            var reserved = LayOutAlone(total.Reserved, around with { Width = SizesOf(total.Reserved, height: null).Most });

            return (new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero, new PageTotalFragment(total, reserved)), reserved.Width, reserved.Height);
        }

        var margins = new BoxSizing(box, around.Width, around.Height).Margins;
        var fragment = LayOut(BlockFrame.Alone(box), around, fits: true).Fragment;

        return (new PlacedFragment(margins.Left, margins.Top, fragment), fragment.Width + margins.Across, fragment.Height + margins.Down);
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
    internal IntrinsicSizes ContributionOf(Box box, LayoutUnit? height) => new BoxSizing(box, width: null, height).ContributionOf(this);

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
            case null:
                return default;

            case InlineContent content:
                return lines.Measure(content, height, this);

            case BlockChildren children:
                var sizes = default(IntrinsicSizes);

                foreach (var child in children)
                {
                    Check();
                    var (least, most) = ContributionOf(child, height);
                    sizes = new IntrinsicSizes(LayoutUnit.Longer(sizes.Least, least), LayoutUnit.Longer(sizes.Most, most));
                }

                return sizes;
        }
    }

    private BlockResult LayOut(BlockFrame frame, in ContainingBlock around, bool fits) => OwnStack.IsNeeded ? LayOutOnOwnStack(frame, around, fits) : LayOutHere(frame, around, fits);

    private BlockResult LayOutOnOwnStack(BlockFrame frame, ContainingBlock around, bool fits) => OwnStack.Call(() => LayOutHere(frame, around, fits));

    /// <summary>Lays out a block: what of it is on the page, where there is one.</summary>
    /// <returns>The block; nothing where the page is over before its end.</returns>
    private BlockResult LayOutHere(BlockFrame frame, in ContainingBlock around, bool fits)
    {
        Check();
        var box = frame.Box;

        var sizing = new BoxSizing(box, around.Width, around.Height);

        if (frame.IsWhole(sizing))
        {
            return frame.PlaceWhole(LayOut(BlockFrame.Alone(box), around, fits));
        }

        var (edges, margins) = (sizing.Edges, sizing.Margins);
        var width = sizing.WidthIn(LayoutUnit.Longer(around.Width - margins.Across, edges.Across), fits || box is ReplacedBox, this);
        var given = sizing.HeightFor(width);

        if (!frame.TryStart(sizing, width, LeftOf(box.Style, margins, width, around), given))
        {
            return default;
        }

        // What an anonymous block holds is as if the block were not there (CSS 2.2, section 9.2.1.1).
        var inside = new ContainingBlock(width - edges.Across, box is BlockBox { Kind: BlockKind.Anonymous } ? around.Height : given - edges.Down, box.Style.IsRightToLeft);

        if (frame.HasMarkerLeft && box is BlockBox { Marker: { } marker })
        {
            frame.Marker ??= LayOut(BlockFrame.Alone(marker), inside, fits: true).Fragment;
        }

        var flow = new BlockFlow(frame.Edges, frame.IsOpen);

        switch ((box as BlockBox)?.Content)
        {
            case null:
                break;

            case InlineContent content:
                AddLines(frame, content, inside, ref flow);
                break;

            case BlockChildren children when frame.Page is null:
                // One at a time, each let go by this loop once it is laid out: what is kept of them is what the flow has come to (BlockChildren).
                foreach (var child in children)
                {
                    flow.Add(LayOut(BlockFrame.Alone(child), inside, fits: false));
                }

                break;

            case BlockChildren:
                AddBlocks(frame, inside, ref flow);
                break;
        }

        return frame.Page is { IsOver: true } ? default : frame.Finish(flow);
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
                var rest = LayOut(frame.In(under.Child.Box, flow, under.Next - 1, under.Child), inside, fits: false);

                if (page.IsOver)
                {
                    return;
                }

                flow.Add(rest);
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
            if (flow.Count > 0 && frame.EndsBefore(child, flow, index))
            {
                return;
            }

            var block = LayOut(frame.In(child, flow, index, from: null), inside, fits: false);

            if (page.IsOver)
            {
                return;
            }

            flow.Add(block);
            frame.EndsWith(child, block.Ending);
        }
    }

    /// <summary>Puts lines in a block: all of them, or from where the page before stopped to where this one does.</summary>
    private void AddLines(BlockFrame frame, InlineContent content, in ContainingBlock inside, ref BlockFlow flow)
    {
        InlinePlace start;

        switch (frame.Place)
        {
            case NextLine next:
                start = next.Place;
                break;

            case RestOf { Then: NextLine next } cut:
                if (!frame.TryAdd(cut, ref flow))
                {
                    return;
                }

                start = next.Place;
                break;

            default:
                return;
        }

        var under = flow.End;
        using var made = lines.LayOut(content, start, inside, this).GetEnumerator();

        while (made.MoveNext())
        {
            Check();
            var line = made.Current with { Top = made.Current.Top + under };

            if (frame.Page is null)
            {
                flow.Add(line);
            }
            else if (frame.TryAdd(line, start, ref flow))
            {
                start = line.Line.Next;
            }
            else
            {
                frame.StopBefore(line, flow, CountFrom(line, made, frame, under));

                return;
            }
        }

        if (frame.Page is not null)
        {
            frame.OfferLines(flow, more: 0);
        }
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
                (true, true) => new LayoutUnit(left.Count / 2),
                (true, false) => left,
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
