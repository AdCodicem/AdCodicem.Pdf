using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The <c>@page</c> rules of the stylesheets, in the order of the cascade (CSS Paged Media 3, section 4.4), a rule being there once for each of its selectors.</summary>
internal sealed class PageRuleTable
{
    private const string UnknownRule = "An at-rule of @page was dropped: it is not supported there.";
    private const string NoBlock = "An at-rule was dropped: @page and the rules of its margins have a block.";
    private const string NotMarginRule = "A rule was dropped: @page holds declarations and the rules of its margins alone.";
    private const string NotDeclaration = "A rule was dropped: those of the margins of @page hold declarations alone.";

    /// <summary>The rules, from the weakest to the strongest of normal declarations.</summary>
    private readonly PageRule[] _rules;

    private readonly PageRuleBody[] _bodies;

    private PageRuleTable(PageRule[] rules, PageRuleBody[] bodies) => (_rules, _bodies) = (rules, bodies);

    /// <summary>Gets what the rules declare, in the order they are written in.</summary>
    internal IReadOnlyList<PageRuleBody> Bodies => _bodies;

    /// <summary>Gets how many there are, a rule counting once for each of its selectors.</summary>
    internal int Count => _rules.Length;

    /// <summary>Gets a rule.</summary>
    /// <param name="index">Its index, from the weakest.</param>
    /// <returns>The rule.</returns>
    internal PageRule this[int index] => _rules[index];

    /// <summary>Reads the rules.</summary>
    /// <param name="sheets">The stylesheets, whose layers are ranked; they may be disposed of then.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    /// <param name="report">Receives what is not supported.</param>
    /// <param name="known">How many of the rules that are not of style, the first, were read before for another part, and have nothing to tell again.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rules.</returns>
    internal static PageRuleTable Read(CssRuleSet sheets, bool isQuirky, ICssReport report, int known, CancellationToken cancellationToken)
    {
        List<PageRule> rules = [];
        List<PageRuleBody> bodies = [];
        List<CssPageSelector> selectors = [];
        var reader = new BlockReader(known > 0 ? SilentCssReport.Instance : report, isQuirky);

        for (var index = 0; index < sheets.Descriptors.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (sheet, number, layer) = sheets.Descriptors[index];

            if (index == known && known > 0)
            {
                reader = new BlockReader(report, isQuirky);
            }

            var node = sheet[number];

            if (!sheet.Tokens.ValueIsKeyword(sheet.NameOf(node), "page"))
            {
                continue;
            }

            if (!node.HasBlock)
            {
                reader.Report(sheet, node, PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, NoBlock);
                continue;
            }

            if (!CssPageSelectorParser.TryParse(sheet, sheet.ValueOf(node), reader.Findings, selectors))
            {
                continue;
            }

            var (context, boxes) = reader.Read(sheet, number);
            var place = CssPlace.Of(sheet, node);

            foreach (var selector in selectors)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rules.Add(new PageRule(selector, bodies.Count));
            }

            bodies.Add(new PageRuleBody(context, boxes, CascadeLevels.OfLayer(layer.Rank), place));
        }

        // A stable sort: of two rules as strong as each other, the one that comes later is the stronger.
        return new PageRuleTable([.. rules.OrderBy(rule => bodies[rule.Body].Level.Layer).ThenBy(rule => rule.Selector.Specificity)], [.. bodies]);
    }

    /// <summary>Reads what is between the braces of <c>@page</c>.</summary>
    private sealed class BlockReader(ICssReport report, bool isQuirky)
    {
        private readonly DeclarationReader _ofPage = new(report, isQuirky, isOfPage: true);
        private readonly DeclarationReader _ofBox = new(report, isQuirky);
        private readonly List<StyleDeclaration> _declarations = [];
        private readonly List<StyleDeclaration>?[] _boxes = new List<StyleDeclaration>?[PageMarginBoxes.Count];

        internal ICssReport Findings => report;

        internal (DeclarationBlock Context, IReadOnlyList<PageMarginRule> Boxes) Read(CssSyntaxTree sheet, int rule)
        {
            _declarations.Clear();
            Array.Clear(_boxes);
            _ofPage.Read(sheet, sheet.ItemsOf(rule), _declarations);

            foreach (var index in sheet.ItemsOf(rule))
            {
                ref readonly var node = ref sheet[index];

                switch (node.Kind)
                {
                    case CssNodeKind.AtRule:
                        ReadBox(sheet, index, node);
                        break;
                    case CssNodeKind.QualifiedRule:
                        Report(sheet, node, PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, NotMarginRule);
                        break;
                    case CssNodeKind.Declaration:
                        break;
                }
            }

            List<PageMarginRule> boxes = [];

            for (var box = 0; box < _boxes.Length; box++)
            {
                if (_boxes[box] is { Count: > 0 } declarations)
                {
                    boxes.Add(new PageMarginRule((PageMarginBox)box, DeclarationBlock.Of(declarations)));
                }
            }

            return (DeclarationBlock.Of(_declarations), boxes);
        }

        internal void Report(CssSyntaxTree sheet, in CssNode node, PdfDiagnosticSeverity severity, PdfDiagnosticCode code, string message)
        {
            var (line, column) = sheet.PositionOf(node);
            report.Report(severity, code, message, sheet.Source, line, column);
        }

        /// <summary>Reads a rule of a margin, which adds to those of the same box before it.</summary>
        private void ReadBox(CssSyntaxTree sheet, int index, in CssNode node)
        {
            if (PageMarginBoxes.Find(sheet.Tokens, sheet.NameOf(node)) is not { } box)
            {
                Report(sheet, node, PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssAtRuleUnsupported, UnknownRule);
                return;
            }

            if (!node.HasBlock)
            {
                Report(sheet, node, PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssSyntaxError, NoBlock);
                return;
            }

            _ofBox.Read(sheet, sheet.ItemsOf(index), _boxes[(int)box] ??= []);

            foreach (var inner in sheet.ItemsOf(index))
            {
                ref readonly var item = ref sheet[inner];

                if (item.Kind != CssNodeKind.Declaration)
                {
                    Report(
                        sheet,
                        item,
                        item.Kind == CssNodeKind.AtRule ? PdfDiagnosticSeverity.Warning : PdfDiagnosticSeverity.Information,
                        item.Kind == CssNodeKind.AtRule ? PdfDiagnosticCode.CssAtRuleUnsupported : PdfDiagnosticCode.CssSyntaxError,
                        item.Kind == CssNodeKind.AtRule ? UnknownRule : NotDeclaration);
                }
            }
        }
    }
}
