namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A block laid out, and what its place depends on. A line cut between two pages is as a block is.</summary>
/// <param name="Fragment">The block.</param>
/// <param name="Left">Where its border starts, from the left of what it is in.</param>
/// <param name="Before">The margins above it: its own, and those from within that touch it.</param>
/// <param name="After">The margins below it. None of those from within where margins pass through it: these are all above.</param>
/// <param name="IsPassedThrough">Whether the margins above and below touch each other, nothing being between them.</param>
/// <param name="Ending">What it asks of the place under it; nothing where there is no page.</param>
internal readonly record struct BlockResult(Fragment Fragment, LayoutUnit Left, MarginStrut Before, MarginStrut After, bool IsPassedThrough, BoxEnding Ending)
{
    /// <summary>Gets how far it is from where the flow has it, which goes on as if it were there (CSS 2.2, section 9.4.3).</summary>
    internal (LayoutUnit Left, LayoutUnit Top) Shift { get; init; }

    /// <summary>Gets how far down floats have it from where its margins do, where it has no room beside them.</summary>
    internal LayoutUnit Down { get; init; }

    /// <summary>Gets where its top is on the page, where it is under floats as <c>clear</c> asks: no margin goes across that place (section 9.5.2). Null where it is not.</summary>
    internal LayoutUnit? ClearedTop { get; init; }
}
