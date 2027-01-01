using AdCodicem.Pdf.Html.Css;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>A document, and the selectors asked of it.</summary>
internal sealed class SelectorBed
{
    private readonly CssNames _names = new();
    private readonly CssSelectorParser _parser;

    internal SelectorBed(string html, int maxSteps = 50_000_000)
    {
        Document = new HtmlParser().ParseDocument(html);
        Tree = ElementTree.Read(Document, _names);
        Selectors = new CssSelectors(_names);
        MaxSteps = maxSteps;
        _parser = new CssSelectorParser(Selectors, Namespaces, Findings);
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

    internal CssSelectorMatcher Matcher() => new(Tree, Selectors, MaxSteps, Findings);

    /// <summary>Gives the indexes of the elements a list matches, in order.</summary>
    internal List<int> Match(string selector)
    {
        var list = Parse(selector) ?? throw new ArgumentException(selector);
        var matcher = Matcher();

        return [.. Enumerable.Range(0, Tree.Count).Where(element => list.Exists(index => matcher.Matches(index, element)))];
    }

    /// <summary>Gives the ids of the elements a list matches, in order, or the name of one without.</summary>
    internal string Ids(string selector) =>
        string.Join(' ', Match(selector).Select(index => Tree[index].Source.GetAttribute("id") ?? Tree[index].Source.LocalName));
}
