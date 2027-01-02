using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Gives the sheets that pages are laid out on.</summary>
internal interface IPageSheets
{
    /// <summary>Gives the sheet of a page, before the page is laid out.</summary>
    /// <param name="page">What the page is.</param>
    /// <param name="first">The element that what comes first on it is of: the rules of the pages may be those of its section.</param>
    /// <returns>Its sheet, whose content is one pixel wide and high at least.</returns>
    PageSheet Of(PageTraits page, IElement first);

    /// <summary>Lets go of what of the document is before an element, once the pages before it are laid out: none is asked for again.</summary>
    /// <param name="first">The element that what comes first on the next page is of.</param>
    void LetGoBefore(IElement first);
}
