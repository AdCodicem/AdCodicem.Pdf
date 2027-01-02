using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

internal static class DocumentPagesExtensions
{
    /// <summary>Gives the boxes of the margins of a page where they are on its sheet, from what something else says they hold.</summary>
    internal static List<PlacedMarginBox> MarginBoxesOf(this DocumentPages pages, PageTraits page, IPageMarginContents contents) =>
        PageMarginLayout.Place(pages.Of(page), pages.StylesOf(page).Boxes, contents);
}
