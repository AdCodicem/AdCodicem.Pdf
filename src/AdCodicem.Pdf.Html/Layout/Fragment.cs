using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What the layout made of a box or of a line: a size, and what is in it, each at its place. Immutable, and all that painting reads.</summary>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="children">What is in it, in the order of the document.</param>
/// <param name="firstLine">Where its first line is, from its top; null where it has no line.</param>
internal closed class Fragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine)
{
    /// <summary>Gets its width, its border included.</summary>
    internal LayoutUnit Width { get; } = width;

    /// <summary>Gets its height, its border included.</summary>
    internal LayoutUnit Height { get; } = height;

    /// <summary>Gets what is in it, in the order of the document.</summary>
    internal IReadOnlyList<PlacedFragment> Children { get; } = children;

    /// <summary>Gets where its first line is, from its top; null where it has no line.</summary>
    internal FirstLine? FirstLine { get; } = firstLine;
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

/// <summary>A box laid out.</summary>
/// <param name="box">The box.</param>
/// <param name="width">Its width, its border included.</param>
/// <param name="height">Its height, its border included.</param>
/// <param name="border">Its border.</param>
/// <param name="padding">Its padding.</param>
/// <param name="children">What is in it, the marker of a list item first where it is beside it.</param>
/// <param name="firstLine">Where its first line is, from its top; null where it has no line.</param>
internal sealed class BoxFragment(Box box, LayoutUnit width, LayoutUnit height, BoxEdges border, BoxEdges padding, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine)
    : Fragment(width, height, children, firstLine)
{
    /// <summary>Gets the box.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gets its border.</summary>
    internal BoxEdges Border { get; } = border;

    /// <summary>Gets its padding.</summary>
    internal BoxEdges Padding { get; } = padding;
}

/// <summary>A line.</summary>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="children">The boxes in it.</param>
/// <param name="baseline">Where its letters stand, from its top: the marker of a list item stands there too.</param>
internal sealed class LineFragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, LayoutUnit baseline)
    : Fragment(width, height, children, new FirstLine(LayoutUnit.Zero, baseline));

/// <summary>A fragment at its place.</summary>
/// <param name="Left">Where its left edge is, from that of the border of what it is in.</param>
/// <param name="Top">Where its top edge is, from that of the border of what it is in.</param>
/// <param name="Fragment">The fragment.</param>
internal readonly record struct PlacedFragment(LayoutUnit Left, LayoutUnit Top, Fragment Fragment);
