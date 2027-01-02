using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>
/// Gives the sheet of each page of a document, or of a section of it, and the boxes of its margins, as its <c>@page</c> rules and the options have them. It is
/// for one thread. The page asked for first is the one whose area the lengths of the margins are shares of (CSS Paged Media 3, section 7.1).
/// </summary>
internal sealed class DocumentPages
{
    private readonly PageRuleTable _rules;
    private readonly StyleEnvironment _environment;
    private readonly IFontMeasures _fonts;
    private readonly bool _isQuirky;
    private readonly ComputedStyle _root;
    private readonly PageStyles _styles;
    private readonly PageSheetReader _reader;

    /// <summary>The sheets by the styles they were read from, so that what is wrong with one is said once however many pages have it. It keeps no style alive.</summary>
    private readonly ConditionalWeakTable<ComputedStyle, PageSheet> _sheets = [];

    /// <summary>The styles of the pages that are still held, so that the margins of one are those of the sheet it was laid out on, however late they are asked for.</summary>
    private readonly ConditionalWeakTable<PageTraits, PageStyle> _pages = [];

    private PageMarginStyles? _margins;

    /// <summary>Gets ready to give pages.</summary>
    /// <param name="rules">The rules of the pages.</param>
    /// <param name="environment">What the styles are computed with, those of the elements registered.</param>
    /// <param name="fonts">The measures of the fonts.</param>
    /// <param name="options">The options, whose sheet and margins are those of a page no rule says otherwise of.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    /// <param name="root">The style of the root of the document, which pages inherit from.</param>
    internal DocumentPages(PageRuleTable rules, StyleEnvironment environment, IFontMeasures fonts, PdfRenderOptions options, bool isQuirky, ComputedStyle root)
    {
        (_rules, _environment, _fonts, _isQuirky, _root) = (rules, environment, fonts, isQuirky, root);
        var sheet = new StylePage(fonts, options.PageSize.Width * CssMedia.PixelsPerPoint, options.PageSize.Height * CssMedia.PixelsPerPoint);
        _styles = new PageStyles(rules, environment, sheet, options.Margins, isQuirky);
        _reader = new PageSheetReader(options.PageSize, options.Margins, environment.Findings);
    }

    /// <summary>Gives the sheet of a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Its sheet, and where its content goes.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal PageSheet Of(PageTraits page)
    {
        var style = StyleOf(page);

        if (!_sheets.TryGetValue(style.Context, out var sheet))
        {
            _sheets.Add(style.Context, sheet = _reader.Of(style));
        }

        _margins ??= new PageMarginStyles(_rules, _environment, new StylePage(_fonts, sheet.Content.Width, sheet.Content.Height), _isQuirky);

        return sheet;
    }

    /// <summary>Gives the style of a page, and those of the boxes of its margins.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The styles, those of the boxes clockwise from the top left.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal (ComputedStyle Context, List<PageMarginStyle> Boxes) StylesOf(PageTraits page)
    {
        Of(page);
        var style = StyleOf(page);

        return (style.Context, _margins!.Of(style));
    }

    /// <summary>Gives the boxes of the margins of a page, where they are on its sheet.</summary>
    /// <param name="page">The page.</param>
    /// <param name="contents">Measures what they hold.</param>
    /// <returns>The boxes, clockwise from the top left.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal List<PlacedMarginBox> MarginBoxesOf(PageTraits page, IPageMarginContents contents)
    {
        var sheet = Of(page);

        return PageMarginLayout.Place(sheet, _margins!.Of(StyleOf(page)), contents);
    }

    private PageStyle StyleOf(PageTraits page)
    {
        if (!_pages.TryGetValue(page, out var style))
        {
            _pages.Add(page, style = _styles.Of(page, _root));
        }

        return style;
    }
}
