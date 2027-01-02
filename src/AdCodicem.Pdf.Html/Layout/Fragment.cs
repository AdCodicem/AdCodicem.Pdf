using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What the layout made of a box or of a line: a size, and what is in it, each at its place. Immutable, and all that painting reads.</summary>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="children">What is in it, in the order of the document.</param>
/// <param name="firstLine">Where its first line is, from its top; null where it has no line.</param>
/// <param name="reach">How far up and down it goes, from its top, with what goes out of it.</param>
/// <param name="layers">What beside its children is in it and is not drawn with the blocks and the lines.</param>
internal closed class Fragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine, (LayoutUnit Top, LayoutUnit Bottom) reach, FragmentLayers layers = FragmentLayers.None)
{
    /// <summary>Makes one that goes as far up and down as what is in it does.</summary>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <param name="children">What is in it, in the order of the document.</param>
    /// <param name="firstLine">Where its first line is, from its top; null where it has no line.</param>
    /// <param name="isClosed">Whether nothing in it shows above it or below.</param>
    internal Fragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine, bool isClosed)
        : this(width, height, children, firstLine, ReachOf(height, isClosed ? [] : children))
    {
    }

    /// <summary>Gets its width, its border included.</summary>
    internal LayoutUnit Width { get; } = width;

    /// <summary>Gets its height, its border included.</summary>
    internal LayoutUnit Height { get; } = height;

    /// <summary>Gets what is in it, in the order of the document.</summary>
    internal IReadOnlyList<PlacedFragment> Children { get; } = children;

    /// <summary>Gets where its first line is, from its top; null where it has no line.</summary>
    internal FirstLine? FirstLine { get; } = firstLine;

    /// <summary>Gets how far up and down it goes, from its top, with what goes out of it.</summary>
    internal (LayoutUnit Top, LayoutUnit Bottom) Reach { get; private protected set; } = reach;

    /// <summary>Gets what in it, as deep as it is, is not drawn with the blocks and the lines. It may have some that is not there any more.</summary>
    internal FragmentLayers Layers { get; private protected set; } = layers | LayersOf(children);

    /// <summary>Gets the style of the box it is of; null for a line and for a text.</summary>
    internal virtual ComputedStyle? BoxStyle => null;

    /// <summary>Gets where the box it is of starts among those of the document (<see cref="Box.Order"/>).</summary>
    internal virtual int Order => 0;

    /// <summary>Gets whether it is drawn over what is in the flow around it, or under (CSS 2.2, appendix E).</summary>
    internal bool IsPositioned => BoxStyle is { } style && StackingOrder.IsPositioned(style);

    /// <summary>Finds again how far up and down it goes, and what is in it, once what is out of the flow in it is at its place.</summary>
    internal virtual void Settle() => Layers = LayersOf(Children);

    /// <summary>Gives what in some fragments is not drawn with the blocks and the lines.</summary>
    /// <param name="children">The fragments.</param>
    /// <returns>What there is.</returns>
    private protected static FragmentLayers LayersOf(IReadOnlyList<PlacedFragment> children)
    {
        var layers = FragmentLayers.None;

        for (var index = 0; index < children.Count; index++)
        {
            var child = children[index].Fragment;
            layers |= child.Layers | (child.IsPositioned ? FragmentLayers.Positioned : FragmentLayers.None);
        }

        return layers;
    }

    /// <summary>Gives how far up and down something goes with what is in it.</summary>
    /// <param name="height">Its height.</param>
    /// <param name="children">What is in it.</param>
    /// <returns>Both, from its top.</returns>
    internal static (LayoutUnit Top, LayoutUnit Bottom) ReachOf(LayoutUnit height, IReadOnlyList<PlacedFragment> children)
    {
        var (top, bottom) = (LayoutUnit.Zero, height);

        for (var index = 0; index < children.Count; index++)
        {
            var child = children[index];
            (top, bottom) = (LayoutUnit.Shorter(top, child.Top + child.Fragment.Reach.Top), LayoutUnit.Longer(bottom, child.Top + child.Fragment.Reach.Bottom));
        }

        return (top, bottom);
    }
}

/// <summary>What is drawn apart from the blocks and the lines around it (CSS 2.2, appendix E).</summary>
[Flags]
internal enum FragmentLayers
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Floats, over the blocks and under the lines.</summary>
    Floats = 1,

    /// <summary>What is positioned, over the lines, or under the blocks where its <c>z-index</c> says so.</summary>
    Positioned = 2,
}

/// <summary>Where the first line of a fragment is.</summary>
/// <param name="Top">Where its top is.</param>
/// <param name="Baseline">Where its letters stand.</param>
internal readonly record struct FirstLine(LayoutUnit Top, LayoutUnit Baseline)
{
    /// <summary>Gives it from a top that is higher.</summary>
    /// <param name="down">How much higher.</param>
    /// <returns>The line.</returns>
    internal FirstLine Down(LayoutUnit down) => new(Top + down, Baseline + down);
}

/// <summary>A box laid out, or the part of it that is on one page: its border and its padding are then those that show there.</summary>
/// <param name="box">The box.</param>
/// <param name="width">Its width, its border included.</param>
/// <param name="height">Its height, its border included.</param>
/// <param name="border">Its border.</param>
/// <param name="padding">Its padding.</param>
/// <param name="children">What is in it, the marker of a list item first where it is beside it.</param>
/// <param name="firstLine">Where its first line is, from its top; null where it has no line.</param>
/// <param name="asides">What is painted with it and is out of the flow.</param>
/// <param name="hasStart">Whether no page before has a part of it.</param>
/// <param name="hasEnd">Whether no page after has one.</param>
internal sealed class BoxFragment(
    Box box, LayoutUnit width, LayoutUnit height, BoxEdges border, BoxEdges padding, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine, IReadOnlyList<Aside> asides, bool hasStart, bool hasEnd)
    : Fragment(width, height, children, firstLine, ReachOf(box, height, children, asides), LayersOf(asides))
{
    /// <summary>Gets the box.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gives it higher, what it holds moved down in it: a cell is as high as its row.</summary>
    /// <param name="to">How high it is to be.</param>
    /// <param name="down">How far down what it holds goes.</param>
    /// <returns>The box.</returns>
    internal BoxFragment Stretched(LayoutUnit to, LayoutUnit down) => to == Height && down == LayoutUnit.Zero
        ? this
        : new BoxFragment(Box, Width, to, Border, Padding, [.. Children.Select(child => child with { Top = child.Top + down })], FirstLine?.Down(down), [.. Asides.Select(aside => aside.Down(down))], HasStart, HasEnd)
        {
            Unplaced = [.. Unplaced.Select(box => box.Moved(LayoutUnit.Zero, down))],
        };

    /// <summary>Gets its border.</summary>
    internal BoxEdges Border { get; } = border;

    /// <summary>Gets its padding.</summary>
    internal BoxEdges Padding { get; } = padding;

    /// <summary>Gets whether no page before has a part of it.</summary>
    internal bool HasStart { get; } = hasStart;

    /// <summary>Gets whether no page after has a part of it.</summary>
    internal bool HasEnd { get; } = hasEnd;

    /// <summary>Gets whether it shows nothing of the box: it is there for what the pages before left of what is in that one.</summary>
    internal bool IsStandIn => !HasStart && !HasEnd && Height == LayoutUnit.Zero;

    /// <summary>Gets what is painted with it and is out of the flow: its floats, then the boxes it is the containing block of, each in the order of the document.</summary>
    internal IReadOnlyList<Aside> Asides { get; private set; } = asides;

    /// <summary>Gets the absolutely positioned boxes in it that what contains it is to place, from the left and the top of its border.</summary>
    internal IReadOnlyList<AbsoluteBox> Unplaced { get; init; } = [];

    /// <inheritdoc/>
    internal override ComputedStyle BoxStyle => Box.Style;

    /// <inheritdoc/>
    internal override int Order => Box.Order;

    /// <summary>Adds what the pages before left of boxes that are in it. How far it goes is to be found again (<see cref="Settle"/>).</summary>
    /// <param name="asides">What they left.</param>
    internal void Add(IEnumerable<Aside> asides) => Asides = [.. Asides, .. asides];

    /// <inheritdoc/>
    internal override void Settle()
    {
        base.Settle();
        (Reach, Layers) = (ReachOf(Box, Height, Children, Asides), Layers | LayersOf(Asides));
    }

    private static FragmentLayers LayersOf(IReadOnlyList<Aside> asides)
    {
        var layers = FragmentLayers.None;

        for (var index = 0; index < asides.Count; index++)
        {
            layers |= asides[index] switch
            {
                { IsFloat: false } => FragmentLayers.Positioned,
                { Placed.Fragment: { IsPositioned: var isPositioned, Layers: var within } } => within | (isPositioned ? FragmentLayers.Positioned : FragmentLayers.Floats),
                _ => FragmentLayers.None,
            };
        }

        return layers;
    }

    private static (LayoutUnit Top, LayoutUnit Bottom) ReachOf(Box box, LayoutUnit height, IReadOnlyList<PlacedFragment> children, IReadOnlyList<Aside> asides)
    {
        if (box is BlockBox { IsClipped: true } && box.Style.Box.OverflowY != Keyword.Visible)
        {
            return (LayoutUnit.Zero, height);
        }

        var (top, bottom) = ReachOf(height, children);

        for (var index = 0; index < asides.Count; index++)
        {
            if (asides[index].Placed is { } aside)
            {
                (top, bottom) = (LayoutUnit.Shorter(top, aside.Top + aside.Fragment.Reach.Top), LayoutUnit.Longer(bottom, aside.Top + aside.Fragment.Reach.Bottom));
            }
        }

        return (top, bottom);
    }
}

/// <summary>A line.</summary>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="children">The boxes in it.</param>
/// <param name="baseline">Where its letters stand, from its top: the marker of a list item stands there too.</param>
/// <param name="next">Where the next line starts.</param>
/// <param name="reach">How far up and down it goes, from its top, with what goes out of it.</param>
internal sealed class LineFragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, LayoutUnit baseline, InlinePlace next, (LayoutUnit Top, LayoutUnit Bottom) reach)
    : Fragment(width, height, children, new FirstLine(LayoutUnit.Zero, baseline), reach)
{
    /// <summary>Makes one that goes as far up and down as what is in it does.</summary>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    /// <param name="children">The boxes in it.</param>
    /// <param name="baseline">Where its letters stand, from its top.</param>
    /// <param name="next">Where the next line starts.</param>
    internal LineFragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, LayoutUnit baseline, InlinePlace next)
        : this(width, height, children, baseline, next, ReachOf(height, children))
    {
    }

    /// <summary>Gets where the next line starts.</summary>
    internal InlinePlace Next { get; } = next;
}

/// <summary>What one page shows of something that no page has room for: the rest is cut, above and below.</summary>
/// <param name="whole">That thing.</param>
/// <param name="from">How much of it is above.</param>
/// <param name="height">How much of it shows.</param>
internal sealed class CutFragment(Fragment whole, LayoutUnit from, LayoutUnit height)
    : Fragment(whole.Width, height, [new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero - from, whole)], LineIn(whole, from, height), isClosed: true)
{
    /// <summary>Gets the thing that is cut.</summary>
    internal Fragment Whole { get; } = whole;

    /// <summary>Gets how much of it is above.</summary>
    internal LayoutUnit From { get; } = from;

    /// <summary>Gets whether its start shows.</summary>
    internal bool HasStart { get; } = from == LayoutUnit.Zero;

    /// <summary>Gets whether its end shows.</summary>
    internal bool HasEnd { get; } = from + height >= whole.Height;

    /// <inheritdoc/>
    internal override ComputedStyle? BoxStyle => Children[0].Fragment.BoxStyle;

    /// <inheritdoc/>
    internal override int Order => Children[0].Fragment.Order;

    /// <summary>Gives the first line, on the one page that has where its letters stand: what of it shows there.</summary>
    /// <param name="whole">The thing that is cut.</param>
    /// <param name="from">How much of it is above.</param>
    /// <param name="height">How much of it shows.</param>
    /// <returns>The line; null where it is on another page, or there is none.</returns>
    internal static FirstLine? LineIn(Fragment whole, LayoutUnit from, LayoutUnit height) =>
        whole.FirstLine is { } line && line.Baseline >= from && line.Baseline < from + height ? new FirstLine(LayoutUnit.Longer(line.Top - from, LayoutUnit.Zero), line.Baseline - from) : null;
}

/// <summary>A fragment at its place.</summary>
/// <param name="Left">Where its left edge is, from that of the border of what it is in.</param>
/// <param name="Top">Where its top edge is, from that of the border of what it is in.</param>
/// <param name="Fragment">The fragment.</param>
internal readonly record struct PlacedFragment(LayoutUnit Left, LayoutUnit Top, Fragment Fragment);
