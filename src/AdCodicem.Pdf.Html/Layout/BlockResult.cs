namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A block laid out, and what its place depends on.</summary>
/// <param name="Fragment">The block.</param>
/// <param name="Left">Where its border starts, from the left of what it is in.</param>
/// <param name="Before">The margins above it: its own, and those from within that touch it.</param>
/// <param name="After">The margins below it. None of those from within where margins pass through it: these are all above.</param>
/// <param name="IsPassedThrough">Whether the margins above and below touch each other, nothing being between them.</param>
internal readonly record struct BlockResult(BoxFragment Fragment, LayoutUnit Left, MarginStrut Before, MarginStrut After, bool IsPassedThrough);
