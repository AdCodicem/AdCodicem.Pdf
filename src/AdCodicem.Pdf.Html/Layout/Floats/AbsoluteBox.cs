using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>An absolutely positioned box, and where it would be in the flow (CSS 2.2, section 10.3.7): where its style gives no place, it goes there.</summary>
/// <param name="box">The box.</param>
/// <param name="left">Where the room it would have starts, from the left.</param>
/// <param name="right">Where that room ends.</param>
/// <param name="across">The side of it that the box goes to.</param>
internal sealed class AbsoluteBox(Box box, LayoutUnit left, LayoutUnit right, StaticSide across)
{
    /// <summary>Gets the box.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gets where the room it would have starts, from the left.</summary>
    internal LayoutUnit Left { get; } = left;

    /// <summary>Gets where that room ends.</summary>
    internal LayoutUnit Right { get; } = right;

    /// <summary>Gets the side of that room the box goes to: that where lines start, or the one the items of a flexible box are put at.</summary>
    internal StaticSide Across { get; } = across;

    /// <summary>Gets or sets where it would be from the top; null where that is the top of what contains it, wherever that one is.</summary>
    internal LayoutUnit? Top { get; set; }

    /// <summary>Gets how high the room it would have is, where it does not go to the top of that.</summary>
    internal LayoutUnit Height { get; init; }

    /// <summary>Gets whether it goes to the top of that room, as it does in a flow, or elsewhere in it.</summary>
    internal StaticSide Down { get; init; }

    /// <summary>Gives it from another point.</summary>
    /// <param name="left">How far right the old point is from the new.</param>
    /// <param name="top">How far down.</param>
    /// <returns>The box.</returns>
    internal AbsoluteBox Moved(LayoutUnit left, LayoutUnit top) => new(Box, Left + left, Right + left, Across) { Top = Top + top, Height = Height, Down = Down };
}
