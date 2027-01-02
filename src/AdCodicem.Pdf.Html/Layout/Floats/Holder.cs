using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A box that something out of the flow is in, as the page that it starts on has it. What is left of that for the next page is drawn there as if this one were there too: in its turn, and cut as it cuts.</summary>
/// <param name="around">What the box is in; null for the outermost.</param>
/// <param name="box">The box.</param>
/// <param name="left">Where its border starts, before its style moves it.</param>
/// <param name="width">How wide it is.</param>
/// <param name="shift">How far its style moves it.</param>
internal sealed class Holder(Holder? around, Box box, LayoutUnit left, LayoutUnit width, (LayoutUnit Left, LayoutUnit Top) shift)
{
    /// <summary>Gets what the box is in.</summary>
    internal Holder? Around { get; } = around;

    /// <summary>Gets the box.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gets where its border starts.</summary>
    internal LayoutUnit Left { get; } = left;

    /// <summary>Gets how wide it is.</summary>
    internal LayoutUnit Width { get; } = width;

    /// <summary>Gets how far its style moves it.</summary>
    internal (LayoutUnit Left, LayoutUnit Top) Shift { get; } = shift;

    /// <summary>Gets whether it cuts what is above and under it.</summary>
    internal bool IsCutting => CutsDown(Box);

    /// <summary>Gets whether what is in it is drawn in another way than what is around it.</summary>
    internal bool IsSeen => StackingOrder.IsPositioned(Box.Style) || Box is BlockBox { IsClipped: true };

    /// <summary>Gives whether a box cuts what is above and under it.</summary>
    /// <param name="box">The box.</param>
    /// <returns>Whether it does.</returns>
    internal static bool CutsDown(Box box) => box is BlockBox { IsClipped: true } && box.Style.Box.OverflowY != Keyword.Visible;
}
