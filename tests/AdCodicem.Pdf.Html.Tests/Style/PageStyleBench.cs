using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Styles the pages of a document, on the A4 sheet and the margins of 2 cm of the options unless others are given.</summary>
internal sealed class PageStyleBench
{
    private readonly DocumentBench _document;
    private readonly PdfRenderOptions _options;
    private readonly PageStyles _pages;

    /// <summary>Reads the stylesheets of a document whose root has some declarations of its own.</summary>
    internal PageStyleBench(string css, string root = "", PdfRenderOptions? options = null)
    {
        _options = options ?? PdfRenderOptions.Default;
        _document = new DocumentBench($"<!DOCTYPE html><html style='{root}'>", _options, css);
        var sheet = new StylePage(new AssumedFontMeasures(), _options.PageSize.Width * CssMedia.PixelsPerPoint, _options.PageSize.Height * CssMedia.PixelsPerPoint);
        _pages = new PageStyles(_document.Rules.Pages, _document.Values.Environment, sheet, _options.Margins, isQuirky: false);
        Pages = new DocumentPages(_document.Rules.Pages, _document.Values.Environment, new AssumedFontMeasures(), _options, isQuirky: false, Root);
    }

    /// <summary>Gets a page of no name, the first of the document, on the right.</summary>
    internal static PageTraits First { get; } = new(string.Empty, Number: 1, PageSide.Right, IsBlank: false, []);

    /// <summary>Gets what the pagination asks for its pages.</summary>
    internal DocumentPages Pages { get; }

    internal CssFindings Findings => _document.Findings;

    internal StyleBench Values => _document.Values;

    internal ComputedStyle Root => _document["html"];

    internal PageStyle Of(PageTraits page) => _pages.Of(page, Root);

    /// <summary>Gives what a property of the page itself computes to.</summary>
    internal string ValueOf(string property, PageTraits? page = null) => Of(page ?? First).Context.ValueOf(property);

    internal PageSheet SheetOf(PageTraits? page = null) => new PageSheetReader(_options.PageSize, _options.Margins, Findings).Of(Of(page ?? First));

    /// <summary>Gives the boxes of the margins of a page, whose lengths are shares of the area of the first.</summary>
    internal List<PageMarginStyle> MarginsOf(PageTraits? page = null)
    {
        var area = SheetOf().Content;
        var styles = new PageMarginStyles(_document.Rules.Pages, Values.Environment, new StylePage(new AssumedFontMeasures(), area.Width, area.Height), isQuirky: false);

        return styles.Of(Of(page ?? First));
    }
}
