namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a box is laid out in (CSS 2.2, section 10.1).</summary>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height, which shares are of; null where it is what its content takes.</param>
/// <param name="IsRightToLeft">Whether its lines start on the right.</param>
/// <param name="Sides">What a share of a padding in it is of, where that is not its width: in a cell, the width of its table, without what is before the first column and after the last; in the table, that of what its box is in.</param>
/// <param name="Ends">What a share of a padding above or below is of, where that is not the same: in a cell, the whole width inside its table, as in browsers.</param>
internal readonly record struct ContainingBlock(LayoutUnit Width, LayoutUnit? Height, bool IsRightToLeft = false, LayoutUnit? Sides = null, LayoutUnit? Ends = null);
