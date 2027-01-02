using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A page laid out, to be painted and let go.</summary>
/// <param name="Traits">What it is.</param>
/// <param name="Sheet">Its sheet.</param>
/// <param name="Root">What of the document is on it, from the left and the top of the content of the sheet; null where nothing is: a break left it blank, or the margin above the document takes it.</param>
/// <param name="Fixed">What is at the same place of each page, in the order of the document.</param>
internal sealed record LaidOutPage(PageTraits Traits, PageSheet Sheet, PlacedFragment? Root, IReadOnlyList<FixedPart> Fixed);
