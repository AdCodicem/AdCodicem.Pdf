namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a box is laid out in (CSS 2.2, section 10.1).</summary>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height, which shares are of; null where it is what its content takes.</param>
/// <param name="IsRightToLeft">Whether its lines start on the right.</param>
internal readonly record struct ContainingBlock(LayoutUnit Width, LayoutUnit? Height, bool IsRightToLeft = false);
