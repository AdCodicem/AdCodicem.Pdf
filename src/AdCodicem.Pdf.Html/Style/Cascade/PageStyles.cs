using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives the style of each page of a document, or of a section of it: what the options say of every page, then the <c>@page</c> rules that are its own.</summary>
/// <remarks>
/// A page inherits from the root of the document (CSS Paged Media 3, section 6). <c>vw</c> and <c>vh</c> are shares of the sheet of the options, as browsers have
/// it: those of the first page's area, which everything else has, wait for the margins to be known.
/// </remarks>
internal sealed class PageStyles
{
    private const string TooCostly = "The @page rules are left out of a page and of those that follow: finding which are theirs took more steps than it may at this one.";

    private readonly PageRuleTable _rules;
    private readonly StyleEnvironment _environment;
    private readonly StyleResolver _resolver;
    private readonly DeclarationBlock _byDefault;
    private readonly SharedStyles _shared = new();

    /// <summary>What the pages with each style have, one for all of them: a document may hold a hundred thousand.</summary>
    private readonly ConditionalWeakTable<ComputedStyle, PageStyle> _known = [];

    private readonly List<(DeclarationBlock Block, CascadeLevel Level)> _blocks = [];
    private readonly List<CascadedDeclaration> _declarations = [];

    /// <summary>The last page each rule was taken for, by what it declares; pages are counted from 1.</summary>
    private readonly long[] _takenFor;

    private long _pages;
    private long _steps;
    private bool _isOver;

    /// <summary>Gets ready to style pages.</summary>
    /// <param name="rules">The rules.</param>
    /// <param name="environment">What the styles are computed with, those of the elements registered.</param>
    /// <param name="sheet">The fonts, and the sheet of the options.</param>
    /// <param name="margins">The margins of the options, in points.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    internal PageStyles(PageRuleTable rules, StyleEnvironment environment, StylePage sheet, PdfPageMargins margins, bool isQuirky)
    {
        (_rules, _environment, _takenFor) = (rules, environment, new long[rules.Bodies.Count]);
        _resolver = new StyleResolver(environment, sheet.Fonts, sheet.Width, sheet.Height, isQuirky);
        _byDefault = DeclarationBlock.Of(
        [
            Margin(PropertyId.MarginTop, margins.Top),
            Margin(PropertyId.MarginRight, margins.Right),
            Margin(PropertyId.MarginBottom, margins.Bottom),
            Margin(PropertyId.MarginLeft, margins.Left),
        ]);

        static StyleDeclaration Margin(PropertyId side, double points) => new PropertyDeclaration(side, LengthValue.Of(points * CssMedia.PixelsPerPoint), IsImportant: false);
    }

    /// <summary>Gives the style of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="root">The style of the root of the document.</param>
    /// <returns>Its style.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal PageStyle Of(PageTraits page, ComputedStyle root)
    {
        var matched = RulesOf(page);
        (CssPlace Place, CascadeLevel Level)? normal = null;
        (CssPlace Place, CascadeLevel Level)? important = null;
        _blocks.Clear();

        foreach (var index in matched)
        {
            var rule = _rules.Bodies[index];

            if (rule.Context is { Normal: [], Important: [] })
            {
                continue;
            }

            _blocks.Add((rule.Context, rule.Level));

            if (rule.IsOfSheet)
            {
                normal = (rule.Place, rule.Level);
            }

            // Of two layers, importance makes the first the stronger.
            if (rule.IsImportantOfSheet && (important is null || important.Value.Level == rule.Level))
            {
                important = (rule.Place, rule.Level);
            }
        }

        if (_shared.Find(root, _byDefault, DeclarationBlock.Empty, DeclarationBlock.Empty, matched) is not { } style)
        {
            PageCascade.Gather(_byDefault, _blocks, _declarations);
            _shared.Add(style = _resolver.Resolve(CollectionsMarshal.AsSpan(_declarations), root));
        }

        // A style comes from some rules, in some order, and from no others.
        if (!_known.TryGetValue(style, out var known))
        {
            _known.Add(style, known = new PageStyle(style, matched, (important ?? normal)?.Place));
        }

        return known;
    }

    /// <summary>
    /// Finds the rules that are a page's, each once, by the strongest of its selectors that are: a rule may have a hundred thousand, and what it declares is not to
    /// be taken as many times.
    /// </summary>
    private List<int> RulesOf(PageTraits page)
    {
        List<int> matched = [];
        _pages++;

        for (var index = _rules.Count - 1; index >= 0; index--)
        {
            var rule = _rules[index];
            ref var takenFor = ref _takenFor[rule.Body];

            if (takenFor == _pages)
            {
                // Passing by is a step too: a rule may have as many selectors as its text has room for.
                if (!TrySpend(1, rule))
                {
                    return [];
                }

                continue;
            }

            if (!TrySpend(rule.Steps + (rule.StepsPerGroup * page.Groups.Count), rule))
            {
                return [];
            }

            if (!page.Matches(rule.Selector))
            {
                continue;
            }

            // What a page takes is put in order for it, and is no less work than finding it.
            if (!TrySpend(_rules.Bodies[rule.Body].Weight, rule))
            {
                return [];
            }

            takenFor = _pages;
            matched.Add(rule.Body);
        }

        matched.Reverse();

        return matched;
    }

    /// <summary>Counts some steps before they are taken. Past the limit, which is reported once, a page has no rule rather than some of its own.</summary>
    private bool TrySpend(long steps, PageRule rule)
    {
        _steps += steps;

        if (_steps <= _environment.Limits.MaxSelectorMatchingSteps || _environment.Limits.MaxSelectorMatchingSteps == int.MaxValue)
        {
            return true;
        }

        if (!_isOver)
        {
            _isOver = true;
            _environment.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitSelectorCost, TooCostly, _rules.Bodies[rule.Body].Place);
        }

        return false;
    }
}
