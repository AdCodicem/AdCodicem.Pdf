using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a line has of an inline box: its border and its padding are those that show there, the box being cut at the ends of the line unless its style says otherwise.</summary>
/// <param name="box">The box.</param>
/// <param name="width">Its width, its border included.</param>
/// <param name="height">Its height, its border included: that of its font, whatever the line is.</param>
/// <param name="border">Its border.</param>
/// <param name="padding">Its padding.</param>
/// <param name="children">What is in it.</param>
internal sealed class InlineBoxFragment(InlineBox box, LayoutUnit width, LayoutUnit height, BoxEdges border, BoxEdges padding, IReadOnlyList<PlacedFragment> children)
    : Fragment(width, height, children, firstLine: null, isClosed: false)
{
    /// <summary>Gets the box.</summary>
    internal InlineBox Box { get; } = box;

    /// <inheritdoc/>
    internal override ComputedStyle BoxStyle => Box.Style;

    /// <inheritdoc/>
    internal override int Order => Box.Order;

    /// <summary>Gets its border.</summary>
    internal BoxEdges Border { get; } = border;

    /// <summary>Gets its padding.</summary>
    internal BoxEdges Padding { get; } = padding;
}
