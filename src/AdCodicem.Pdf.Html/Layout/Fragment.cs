using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What the layout made of a box or of a line: a size, and what is in it, each at its place. Immutable, and all that painting reads.</summary>
/// <param name="width">Its width.</param>
/// <param name="height">Its height.</param>
/// <param name="children">What is in it, in the order of the document.</param>
internal closed class Fragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children)
{
    /// <summary>Gets its width, its border included.</summary>
    internal LayoutUnit Width { get; } = width;

    /// <summary>Gets its height, its border included.</summary>
    internal LayoutUnit Height { get; } = height;

    /// <summary>Gets what is in it, in the order of the document.</summary>
    internal IReadOnlyList<PlacedFragment> Children { get; } = children;
}

/// <summary>A box laid out.</summary>
/// <param name="box">The box.</param>
/// <param name="width">Its width, its border included.</param>
/// <param name="height">Its height, its border included.</param>
/// <param name="border">Its border.</param>
/// <param name="padding">Its padding.</param>
/// <param name="children">What is in it.</param>
internal sealed class BoxFragment(Box box, LayoutUnit width, LayoutUnit height, BoxEdges border, BoxEdges padding, IReadOnlyList<PlacedFragment> children)
    : Fragment(width, height, children)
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
internal sealed class LineFragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children) : Fragment(width, height, children);

/// <summary>A fragment at its place.</summary>
/// <param name="Left">Where its left edge is, from that of the border of what it is in.</param>
/// <param name="Top">Where its top edge is, from that of the border of what it is in.</param>
/// <param name="Fragment">The fragment.</param>
internal readonly record struct PlacedFragment(LayoutUnit Left, LayoutUnit Top, Fragment Fragment);
