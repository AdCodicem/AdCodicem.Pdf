using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Lays out blocks one under the other (CSS 2.2, sections 9.4.1 and 10), on a page with no end.</summary>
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
        var result = LayOutOnOwnStack(root, page, fits: false);

        return new PlacedFragment(result.Left, result.Before.Sum, result.Fragment);
    }

    /// <summary>Lays out a box that is in a line: as wide as what it holds, unless it asks for a width.</summary>
    /// <param name="box">The box.</param>
    /// <param name="around">The block whose lines it is in.</param>
    /// <returns>The box, from the left and the top of its margins, which touch no other; and the size these take with it.</returns>
    internal (PlacedFragment Fragment, LayoutUnit Width, LayoutUnit Height) LayOutInLine(Box box, in ContainingBlock around)
    {
        var margins = new BoxSizing(box, around.Width, around.Height).Margins;
        var fragment = LayOut(box, around, fits: true).Fragment;

        return (new PlacedFragment(margins.Left, margins.Top, fragment), fragment.Width + margins.Across, fragment.Height + margins.Down);
    }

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

    private BlockResult LayOut(Box box, in ContainingBlock around, bool fits) => OwnStack.IsNeeded ? LayOutOnOwnStack(box, around, fits) : LayOutHere(box, around, fits);

    private BlockResult LayOutOnOwnStack(Box box, ContainingBlock around, bool fits) => OwnStack.Call(() => LayOutHere(box, around, fits));

    private BlockResult LayOutHere(Box box, in ContainingBlock around, bool fits)
    {
        Check();
        var sizing = new BoxSizing(box, around.Width, around.Height);
        var (edges, margins) = (sizing.Edges, sizing.Margins);
        var width = sizing.WidthIn(LayoutUnit.Longer(around.Width - margins.Across, edges.Across), fits || box is ReplacedBox, this);
        var left = LeftOf(box.Style, margins, width, around);
        var given = sizing.HeightFor(width);

        // What an anonymous block holds is as if the block were not there (CSS 2.2, section 9.2.1.1).
        var inside = new ContainingBlock(width - edges.Across, box is BlockBox { Kind: BlockKind.Anonymous } ? around.Height : given - edges.Down, box.Style.IsRightToLeft);
        var flow = new BlockFlow(edges, isOpen: box is BlockBox { Kind: not BlockKind.Root } && edges.Top == LayoutUnit.Zero);

        switch ((box as BlockBox)?.Content)
        {
            case null:
                break;

            case InlineContent content:
                flow.Add(lines.LayOut(content, inside, this));
                break;

            case BlockChildren children:
                // One at a time, each let go by this loop once it is laid out: what is kept of them is what the flow has come to (BlockChildren).
                foreach (var child in children)
                {
                    flow.Add(LayOut(child, inside, fits: false));
                }

                break;
        }

        if (box is BlockBox { Marker: { } marker })
        {
            // It is beside the border, where a reader looks for it, whatever the padding is (CSS Lists 3, section 3.5, which leaves the place open).
            var placed = LayOut(marker, inside, fits: true).Fragment;
            flow.AddMarker(placed, box.Style.IsRightToLeft ? width : LayoutUnit.Zero - placed.Width);
        }

        // The margins of the last block go out of this one where nothing is between them and its own. A height that is not what it holds is between them: they are
        // no part of it, and go nowhere (CSS 2.2, section 8.3.1).
        var isOpenBelow = box is BlockBox { Kind: not BlockKind.Root } && edges.Bottom == LayoutUnit.Zero;
        var taken = flow.HeightWith(isOpenBelow) + edges.Down;
        var height = sizing.HeightWith(given, taken);
        var fragment = new BoxFragment(box, width, height, sizing.Border, sizing.Padding, flow.Children, flow.FirstLine);
        var (before, after) = (MarginStrut.Of(margins.Top), MarginStrut.Of(margins.Bottom));

        return new BlockResult(
            fragment,
            left,
            before.With(flow.Before),
            isOpenBelow && given is null && height == taken ? after.With(flow.After) : after,
            IsPassedThrough: flow.IsOpen && height == LayoutUnit.Zero);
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
