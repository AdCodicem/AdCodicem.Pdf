using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Reads the rules of a stylesheet, and writes them as the cascade takes them, one a line.</summary>
internal static class CssRules
{
    /// <summary>What answers the conditions of the tests: an A4 page at 300 dpi, an engine that applies <c>color</c> alone, to any value but <c>nothing</c>.</summary>
    internal static CssConditions Conditions { get; } = new(new CssMediaQueries(new CssMedia(793.7, 1122.5, 300)), new ColorSupport());

    /// <summary>Gives the rules of a stylesheet that imports nothing.</summary>
    internal static string[] Of(string css, CssFindings? findings = null)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(css, new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        new CssRuleReader(tree, Conditions, rules.Layers.None, rules, findings ?? new CssFindings()).ReadOn(TestContext.Current.CancellationToken).Should().BeNull();
        return Write(rules);
    }

    /// <summary>Writes rules: the selectors of those around each, a declaration after the other, and the rank of its layer where there are several.</summary>
    internal static string[] Write(CssRuleSet rules)
    {
        rules.Layers.Rank();
        return [.. rules.Styles.Select(rule => Write(rule) + (rules.Layers.None.First is not null ? $" {rule.Layer.Rank}" : string.Empty))];
    }

    private static string Write(CssStyleRule rule)
    {
        var tree = rule.Selectors.Tree;
        var text = new StringBuilder();

        for (var selectors = rule.Selectors; selectors is not null; selectors = selectors.Parent)
        {
            text.Insert(0, $"{TextOf(tree, selectors.Values.Position, selectors.Values.End).Trim()} / ");
        }

        text.Length -= 3;
        text.Append(" {");

        foreach (var index in rule.Declarations)
        {
            text.Append(CultureInfo.InvariantCulture, $" {tree.Tokens.ValueOf(tree.NameOf(tree[index]))}: {TextOf(tree, tree[index].ValueStart, tree[index].ValueEnd)};");
        }

        return text.Append(" }").ToString();
    }

    private static string TextOf(CssSyntaxTree tree, int start, int end) => end > start ? tree.Tokens.Text[tree.Tokens[start].Start..tree.Tokens[end - 1].End] : string.Empty;

    private sealed class ColorSupport : ICssSupport
    {
        public bool SupportsDeclaration(CssSyntaxTree tree, in CssNode declaration) =>
            (tree.Tokens.ValueIsKeyword(tree.NameOf(declaration), "color") && !tree.Tokens.ValueIsKeyword(tree.ValueOf(declaration).Current, "nothing")) || tree.Tokens.IsCustomPropertyName(tree.NameOf(declaration));

        public bool SupportsSelector(CssComponentValues selector, CssNamespaces namespaces) => CssSelectorParser.Supports(selector, namespaces, PdfRenderLimits.Default.MaxSelectorDepth);
    }
}
