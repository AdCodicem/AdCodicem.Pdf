using AdCodicem.Pdf.Html.Css;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>A document, and the selectors asked of it.</summary>
internal sealed class SelectorBed
{
    private readonly CssNames _names = new();
    private readonly CssSelectorParser _parser;

    internal SelectorBed(string html, int maxSteps = 50_000_000, int maxDepth = 32)
    {
        Document = new HtmlParser().ParseDocument(html);
        Tree = ElementTree.Read(Document, _names);
        Selectors = new CssSelectors(_names);
        MaxSteps = maxSteps;
        _parser = new CssSelectorParser(Selectors, Namespaces, maxDepth, Findings);
    }

    internal AngleSharp.Html.Dom.IHtmlDocument Document { get; }

    internal ElementTree Tree { get; }

    internal CssSelectors Selectors { get; }

    internal CssNamespaces Namespaces { get; } = new();

    internal CssFindings Findings { get; } = new();

    internal int MaxSteps { get; }

    internal int NumberOf(string name) => _names.NumberOf(name);

    /// <summary>Parses a list, and gives the indexes of its selectors, or null where it is none, with one parser for all as a stylesheet has.</summary>
    internal List<int>? Parse(string selector)
    {
        using var tree = CssParser.ParseStylesheet(selector + "{}", new CssSource("a.css"), Findings);
        var list = new List<int>();

        return _parser.TryParse(tree, tree.ValueOf(tree[0]), list) ? list : null;
    }

    /// <summary>Gives the selectors of a rule as they are written, nested in another where there is one.</summary>
    internal CssRuleSelectors Rule(string selector, CssRuleSelectors? around = null) =>
        new(CssParser.ParseStylesheet(selector + "{}", new CssSource("a.css"), Findings), node: 0, around);

    /// <summary>Reads the selectors of rules, each nested in the one before, and gives the indexes of the last's, or null where it is dropped.</summary>
    internal List<int>? Nest(params IEnumerable<string> selectors) =>
        new CssNestedSelectors(_parser).TryRead(selectors.Aggregate(default(CssRuleSelectors), (around, selector) => Rule(selector, around))!, out var read)
            ? [.. Selectors.ListAt(read.Selectors)]
            : null;

    internal CssSelectorParser Parser => _parser;

    internal CssSelectorMatcher Matcher() => new(Tree, Selectors, MaxSteps, Findings);

    /// <summary>Gives the indexes of the elements a list matches, in order.</summary>
    internal List<int> Match(string selector)
    {
        return Match(Parse(selector) ?? throw new ArgumentException(selector));
    }

    /// <summary>Gives the indexes of the elements selectors match, in order.</summary>
    internal List<int> Match(List<int> list)
    {
        var matcher = Matcher();

        return [.. Enumerable.Range(0, Tree.Count).Where(element => list.Exists(index => matcher.Matches(index, element)))];
    }

    /// <summary>Gives the ids of the elements a list matches, in order, or the name of one without.</summary>
    internal string Ids(string selector) => Ids(Match(selector));

    /// <summary>Gives the ids of elements, or the name of one without.</summary>
    internal string Ids(List<int> elements) =>
        string.Join(' ', elements.Select(index => Tree[index].Source.GetAttribute("id") ?? Tree[index].Source.LocalName));
}
