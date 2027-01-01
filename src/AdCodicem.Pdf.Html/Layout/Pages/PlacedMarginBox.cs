using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A box of the margins of a page at its place.</summary>
/// <param name="Box">Which.</param>
/// <param name="Style">Its style.</param>
/// <param name="BorderBox">What its border is around, and the border.</param>
/// <param name="Border">Its border.</param>
/// <param name="Padding">Its padding.</param>
internal sealed record PlacedMarginBox(PageMarginBox Box, ComputedStyle Style, PageArea BorderBox, EdgeLengths Border, EdgeLengths Padding)
{
    /// <summary>Gets where what it holds goes.</summary>
    internal PageArea Content => BorderBox.Within(Border + Padding);
}
