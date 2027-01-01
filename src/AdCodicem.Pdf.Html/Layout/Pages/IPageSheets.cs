using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Gives the sheets that pages are laid out on.</summary>
internal interface IPageSheets
{
    /// <summary>Gives the sheet of a page, before the page is laid out.</summary>
    /// <param name="page">What the page is.</param>
    /// <returns>Its sheet, whose content is one pixel wide and high at least.</returns>
    PageSheet Of(PageTraits page);
}
