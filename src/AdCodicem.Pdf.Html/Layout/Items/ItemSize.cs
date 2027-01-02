namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The size that a flexible box or a grid gives an item of its own, in place of what the style of the item asks for.</summary>
/// <param name="Width">Its width, the border in.</param>
/// <param name="Height">Where its height comes from.</param>
internal sealed record ItemSize(LayoutUnit Width, ItemHeight Height);
