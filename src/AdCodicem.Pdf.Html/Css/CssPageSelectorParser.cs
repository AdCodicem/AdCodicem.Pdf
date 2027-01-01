using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>Parses the selectors of <c>@page</c>, which no white space parts within one (CSS Paged Media 3, section 4.3; CSS GCPM 4, section 3.1).</summary>
internal static class CssPageSelectorParser
{
    private const string NotSelector = "A selector of @page does not read as one.";
    private const string UnknownPseudoClass = "A selector of @page has a pseudo-class that is not supported.";

    /// <summary>Parses the list <c>@page</c> starts with.</summary>
    /// <param name="tree">The stylesheet.</param>
    /// <param name="values">The list: a part of the stylesheet's tokens. Where it is empty, the rule is every page's.</param>
    /// <param name="report">Receives why it is none.</param>
    /// <param name="selectors">Receives the selectors: one that asks for nothing where the list is empty.</param>
    /// <returns>Whether it is a list of selectors of pages.</returns>
    internal static bool TryParse(CssSyntaxTree tree, CssComponentValues values, ICssReport report, List<CssPageSelector> selectors)
    {
        selectors.Clear();
        values.PassWhiteSpace();

        if (values.IsEmpty)
        {
            selectors.Add(new CssPageSelector(string.Empty, CssPageSides.None, [], default));
            return true;
        }

        while (true)
        {
            values.PassWhiteSpace();
            var start = values.Position;

            if (TryRead(ref values, out var selector) is { } fault)
            {
                var (line, column) = tree.PositionOf(tree.Tokens[Math.Min(start, tree.Tokens.Count - 1)]);
                var isUnsupported = fault == UnknownPseudoClass;
                report.Report(
                    isUnsupported ? PdfDiagnosticSeverity.Warning : PdfDiagnosticSeverity.Information,
                    isUnsupported ? PdfDiagnosticCode.CssSelectorUnsupported : PdfDiagnosticCode.CssSyntaxError,
                    fault,
                    tree.Source,
                    line,
                    column);
                selectors.Clear();

                return false;
            }

            selectors.Add(selector);

            if (values.IsEmpty)
            {
                return true;
            }

            values.Pass();
        }
    }

    /// <summary>Reads a selector to a comma or the end.</summary>
    /// <returns>Why it is none, or null where it is one.</returns>
    private static string? TryRead(ref CssComponentValues values, out CssPageSelector selector)
    {
        var tokens = values.Tokens;
        var start = values.Position;
        var name = string.Empty;
        var sides = CssPageSides.None;
        var specificity = default(CssSpecificity);
        List<CssPagePlace> places = [];
        selector = new CssPageSelector(name, sides, places, specificity);

        if (values.Kind == CssTokenKind.Ident)
        {
            name = tokens.ValueOf(values.Current);
            specificity = CssSpecificity.Id;
            values.Pass();
        }

        while (values.Kind == CssTokenKind.Colon)
        {
            values.Pass();

            if (values.Kind == CssTokenKind.Function && tokens.ValueIsKeyword(values.Current, "nth"))
            {
                if (!TryReadPlace(values.Inside, out var place))
                {
                    return NotSelector;
                }

                places.Add(place);
                specificity += CssSpecificity.Class;
            }
            else if (values.Kind is not (CssTokenKind.Ident or CssTokenKind.Function))
            {
                return NotSelector;
            }
            else
            {
                var side = values.Kind == CssTokenKind.Function ? CssPageSides.None : SideOf(tokens, values.Current);

                if (side == CssPageSides.None)
                {
                    return UnknownPseudoClass;
                }

                sides |= side;
                specificity += side is CssPageSides.First or CssPageSides.Blank ? CssSpecificity.Class : CssSpecificity.Type;
            }

            values.Pass();
        }

        var isEmpty = values.Position == start;
        values.PassWhiteSpace();
        selector = new CssPageSelector(name, sides, places, specificity);

        return isEmpty || !(values.IsEmpty || values.Kind == CssTokenKind.Comma) ? NotSelector : null;
    }

    private static CssPageSides SideOf(CssTokenList tokens, in CssToken name) =>
        tokens.ValueIsKeyword(name, "first") ? CssPageSides.First
        : tokens.ValueIsKeyword(name, "left") ? CssPageSides.Left
        : tokens.ValueIsKeyword(name, "right") ? CssPageSides.Right
        : tokens.ValueIsKeyword(name, "blank") ? CssPageSides.Blank
        : CssPageSides.None;

    private static bool TryReadPlace(CssComponentValues values, out CssPagePlace place)
    {
        place = default;

        if (!CssNth.TryRead(ref values, out var nth))
        {
            return false;
        }

        values.PassWhiteSpace();
        var group = string.Empty;

        if (!values.IsEmpty)
        {
            if (values.Kind != CssTokenKind.Ident || !values.Tokens.ValueIsKeyword(values.Current, "of"))
            {
                return false;
            }

            values.Pass();
            values.PassWhiteSpace();

            if (values.Kind != CssTokenKind.Ident)
            {
                return false;
            }

            group = values.Tokens.ValueOf(values.Current);
            values.Pass();
            values.PassWhiteSpace();
        }

        place = new CssPagePlace(nth, group);

        return values.IsEmpty;
    }
}
