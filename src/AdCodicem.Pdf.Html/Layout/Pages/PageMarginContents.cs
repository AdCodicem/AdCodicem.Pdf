using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What a box of the margins of a page holds, to be put in lines: a text, or a running element.</summary>
internal union PageMarginContent(InlineContent, RunningElement);

/// <summary>Finds what the boxes of the margins of each page hold: their strings, the counters of the pages, what the document gives them and quotes (CSS GCPM 3, section 1; CSS Paged Media 3, section 6).</summary>
/// <param name="styles">The styles of the document.</param>
/// <param name="counters">Its counter styles.</param>
/// <param name="guard">Gives the limit, and says that it is reached.</param>
/// <param name="locate">Gives the place of an element.</param>
/// <param name="totals">What keeps room for how many pages there are.</param>
/// <param name="root">The root of the document, which what is in the margins is said to be of.</param>
internal sealed class PageMarginContents(IBoxStyles styles, CounterStyles counters, LimitGuard guard, Func<IElement, HtmlLocation> locate, PageTotals totals, BoxSource root)
{
    private readonly RunningContent _running = new();
    private readonly InlineContentBuilder _lines = new();
    private PageCounters? _pageCounters;
    private GeneratedContent? _generated;

    private GeneratedContent Generated => _generated ??= new GeneratedContent(styles, counters, guard, locate, new CounterScopes()) { Running = _running, Totals = totals };

    /// <summary>Finds what the margins of a page hold. Each page is asked for once, in their order, the blank ones too: the counters follow them.</summary>
    /// <param name="page">What of the document is on the page; null where nothing is.</param>
    /// <param name="context">The style of the page.</param>
    /// <param name="boxes">The boxes of its margins.</param>
    /// <returns>What each holds, in their order. The count of the pages is not known yet: a <see cref="PageTotalBox"/> is where it goes.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal List<PageMarginContent> Of(PlacedFragment? page, ComputedStyle context, IReadOnlyList<PageMarginStyle> boxes)
    {
        Generated.StartPage(context, root.Element);
        _running.Read(page, TextOf);
        List<PageMarginContent> contents = [];

        foreach (var (_, style) in boxes)
        {
            Generated.Count(style, root.Element, 0);
            contents.Add(Of(style));
        }

        return contents;
    }

    /// <summary>Lays out how many pages there are, once the last was asked for.</summary>
    /// <param name="total">The room kept for it, and how many there are.</param>
    /// <returns>The number.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal FilledTotal Fill(EndedTotal total) => totals.Fill(total, Generated);

    private string TextOf(FunctionValue counter) => Generated.TextOfPage(counter, root.Element);

    private PageMarginContent Of(ComputedStyle style)
    {
        // What comes after a slash is said for who does not see the page.
        var content = style.Content.Content is ListValue { Separator: ListSeparator.Slash, Items: [var shown, ..] } ? shown : style.Content.Content;

        if (content is FunctionValue { Name: Keyword.Element, Arguments: var asked })
        {
            if (Generated.TakeName(GeneratedContent.NameIn(asked), root.Element) && _running.ElementOf(asked) is { } element && Generated.TakeAgain(element.Length, element.Box.Source.Element))
            {
                return element.HasPageCounters ? element with { Box = (_pageCounters ??= new PageCounters(TextOf, box => totals.Reserve(box, Generated))).In(element.Box) } : element;
            }
        }
        else
        {
            Generated.Write(style, root, root.Language, 0, _lines);
        }

        return _lines.Finish(style, DecoratedStyle.In(style, outer: null), style.Box.UnicodeBidi, isFirst: true);
    }
}
