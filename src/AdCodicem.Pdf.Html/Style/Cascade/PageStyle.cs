namespace AdCodicem.Pdf.Html.Style;

/// <summary>The style of a page.</summary>
/// <param name="Context">That of the page itself, which the boxes of its margins inherit from.</param>
/// <param name="Rules">The rules that are its own, by the indexes of what they declare, from the weakest to the strongest.</param>
/// <param name="Place">Where the strongest rule that says something of its sizes is: the sheet, the margins, the border, the padding or the content; null where none does.</param>
internal sealed record PageStyle(ComputedStyle Context, IReadOnlyList<int> Rules, CssPlace? Place);

/// <summary>The style of a box of the margins of a page, which has one.</summary>
/// <param name="Box">Which.</param>
/// <param name="Style">Its style.</param>
internal readonly record struct PageMarginStyle(PageMarginBox Box, ComputedStyle Style);
