using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives the style of the boxes of the margins of each page of a document, or of a section of it (CSS Paged Media 3, sections 5 and 6).</summary>
internal sealed class PageMarginStyles
{
    private readonly PageRuleTable _rules;
    private readonly StyleResolver _resolver;
    private readonly SharedStyles _shared = new();

    /// <summary>The rules of the page that have each box, by their indexes, and what they say of it.</summary>
    private readonly (List<int> Matched, List<(DeclarationBlock Block, CascadeLevel Level)> Blocks)[] _rulesOf =
        [.. Enumerable.Range(0, PageMarginBoxes.Count).Select(_ => (new List<int>(), new List<(DeclarationBlock Block, CascadeLevel Level)>()))];

    private readonly List<CascadedDeclaration> _declarations = [];

    /// <summary>Gets ready to style boxes.</summary>
    /// <param name="rules">The rules the pages were styled by.</param>
    /// <param name="environment">What the styles are computed with.</param>
    /// <param name="page">The fonts, and the first page's area.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    internal PageMarginStyles(PageRuleTable rules, StyleEnvironment environment, StylePage page, bool isQuirky) =>
        (_rules, _resolver) = (rules, new StyleResolver(environment, page.Fonts, page.Width, page.Height, isQuirky));

    /// <summary>Gives the style of the boxes a page has: those whose <c>content</c> is neither <c>none</c> nor <c>normal</c> (section 5.2).</summary>
    /// <param name="page">The style of the page.</param>
    /// <returns>The boxes, clockwise from the top left.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal List<PageMarginStyle> Of(PageStyle page)
    {
        foreach (var (matched, blocks) in _rulesOf)
        {
            matched.Clear();
            blocks.Clear();
        }

        foreach (var index in page.Rules)
        {
            var rule = _rules.Bodies[index];

            foreach (var (box, block) in rule.Boxes)
            {
                var (matched, blocks) = _rulesOf[(int)box];
                matched.Add(index);
                blocks.Add((block, rule.Level));
            }
        }

        List<PageMarginStyle> styles = [];

        for (var box = PageMarginBox.TopLeftCorner; box <= PageMarginBox.LeftTop; box++)
        {
            if (_rulesOf[(int)box].Matched.Count > 0 && StyleOf(box, page.Context) is { Content.Content: not KeywordValue { Keyword: Keyword.Normal or Keyword.None } } style)
            {
                styles.Add(new PageMarginStyle(box, style));
            }
        }

        return styles;
    }

    private ComputedStyle StyleOf(PageMarginBox box, ComputedStyle context)
    {
        var byDefault = PageMarginBoxes.DefaultOf(box);
        var (matched, blocks) = _rulesOf[(int)box];

        if (_shared.Find(context, byDefault, DeclarationBlock.Empty, DeclarationBlock.Empty, matched) is { } shared)
        {
            return shared;
        }

        PageCascade.Gather(byDefault, blocks, _declarations);
        var style = _resolver.Resolve(CollectionsMarshal.AsSpan(_declarations), context);
        _shared.Add(style);

        return style;
    }
}
