namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A place in what a block holds, which the next page goes on from.</summary>
internal closed record ContentPlace;

/// <summary>Before a block.</summary>
/// <param name="Index">Which, as <see cref="ChildReader"/> has it.</param>
internal sealed record NextChild(int Index) : ContentPlace;

/// <summary>In a block.</summary>
/// <param name="Child">The place in it.</param>
/// <param name="Next">Which comes after it.</param>
internal sealed record InChild(BreakToken Child, int Next) : ContentPlace;

/// <summary>Before a line.</summary>
/// <param name="Place">Where it starts.</param>
/// <param name="Asides">How many of the boxes out of the flow that come after that place are on a page before.</param>
internal sealed record NextLine(InlinePlace Place, int Asides) : ContentPlace;

/// <summary>In something that is cut where it may not be, since no page has room for it.</summary>
/// <param name="Whole">That thing.</param>
/// <param name="Shown">How much of it the pages before have.</param>
/// <param name="Then">What comes after it.</param>
/// <param name="FirstPage">The number of the page it starts on.</param>
internal sealed record RestOf(BlockResult Whole, LayoutUnit Shown, ContentPlace Then, int FirstPage) : ContentPlace;

/// <summary>After all of it: the block is higher than what it holds, or its padding and its border are left.</summary>
/// <param name="Height">The height left.</param>
/// <param name="Last">What the last block in it asks of the place under it; null where there is none.</param>
internal sealed record NoMore(LayoutUnit Height, BoxEnding? Last) : ContentPlace;

/// <summary>Where a content put in lines has come to.</summary>
/// <param name="Text">Where the next line starts in the text.</param>
/// <param name="Lines">How many lines are before it.</param>
/// <param name="Hyphens">How many of those just before it, one after the other, end with a hyphen.</param>
internal readonly record struct InlinePlace(int Text, int Lines, int Hyphens);
