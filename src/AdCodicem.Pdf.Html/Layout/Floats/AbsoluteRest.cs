namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What of an absolutely positioned box is under the end of the page: the next has it, as far under its top as that is under this end.</summary>
/// <param name="Left">Where its border starts, from the left of the fragment it is painted with; then from that of the page.</param>
/// <param name="Top">Where what is left starts, from the top of that fragment; then from that of the page.</param>
/// <param name="What">The box, and what of it is left.</param>
internal sealed record AbsoluteRest(LayoutUnit Left, LayoutUnit Top, FloatRest What);
