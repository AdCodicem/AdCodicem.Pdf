using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>An absolutely positioned box, and where it would be in the flow (CSS 2.2, section 10.3.7): where its style gives no place, it goes there.</summary>
/// <param name="box">The box.</param>
/// <param name="left">Where it would be from the left, where lines start there.</param>
/// <param name="right">Where it would end, where they start on the right.</param>
/// <param name="isRightToLeft">Whether they do.</param>
internal sealed class AbsoluteBox(Box box, LayoutUnit left, LayoutUnit right, bool isRightToLeft)
{
    /// <summary>Gets the box.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gets where it would be from the left.</summary>
    internal LayoutUnit Left { get; private set; } = left;

    /// <summary>Gets where it would end.</summary>
    internal LayoutUnit Right { get; private set; } = right;

    /// <summary>Gets whether lines start on the right there.</summary>
    internal bool IsRightToLeft { get; } = isRightToLeft;

    /// <summary>Gets or sets where it would be from the top; null where that is the top of what contains it, wherever that one is.</summary>
    internal LayoutUnit? Top { get; set; }

    /// <summary>Puts it under the line it is in, as a block is.</summary>
    /// <param name="left">Where the block that has the line starts.</param>
    /// <param name="right">Where that one ends.</param>
    /// <param name="top">Where the line ends.</param>
    internal void GoUnder(LayoutUnit left, LayoutUnit right, LayoutUnit top) => (Left, Right, Top) = (left, right, top);

    /// <summary>Gives it from another point.</summary>
    /// <param name="left">How far right the old point is from the new.</param>
    /// <param name="top">How far down.</param>
    /// <returns>The box.</returns>
    internal AbsoluteBox Moved(LayoutUnit left, LayoutUnit top) => new(Box, Left + left, Right + left, IsRightToLeft) { Top = Top + top };
}
