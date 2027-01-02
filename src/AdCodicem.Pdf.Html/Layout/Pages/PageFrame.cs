using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What is around the content of a page, in the order it is drawn in, each at its place on the sheet (CSS Paged Media 3, section 3.1).</summary>
/// <param name="Context">The style of the page, whose background is under all there is, and whose border is around the content.</param>
/// <param name="Under">The boxes of the margins that are under the content: those with a <c>z-index</c> less than nothing.</param>
/// <param name="Over">The others, over it.</param>
internal sealed record PageFrame(ComputedStyle Context, IReadOnlyList<MarginFragment> Under, IReadOnlyList<MarginFragment> Over);

/// <summary>A box of the margins of a page, laid out.</summary>
/// <param name="Box">Which: what is above the content is a header, what is under it a footer.</param>
/// <param name="Placed">The box, from the left and the top of the sheet, with what it holds.</param>
/// <param name="IsShared">Whether other pages may show the same, which the document then has once.</param>
internal readonly record struct MarginFragment(PageMarginBox Box, PlacedFragment Placed, bool IsShared);
