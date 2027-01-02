using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Computes the style of every element of a document, with the stylesheets in it, on a page of 800 by 1000 CSS pixels.</summary>
internal sealed class DocumentBench
{
    private readonly List<ComputedStyle> _styles = [];
    private readonly List<IReadOnlyList<PartStyle>> _parts = [];

    internal DocumentBench(string html, params string[] stylesheets)
        : this(html, PdfRenderOptions.Default, stylesheets)
    {
    }

    internal DocumentBench(string html, PdfRenderOptions options, params string[] stylesheets)
    {
        Values = new StyleBench(options: options);
        var document = new HtmlParser().ParseDocument(html);
        Tree = ElementTree.Read(document, new CssNames());

        using var sheets = new CssRuleSet(new CssLayers());

        foreach (var (css, index) in stylesheets.Select((css, index) => (css, index)))
        {
            Read(css, $"option {index + 1}", sheets);
        }

        foreach (var style in document.QuerySelectorAll("style"))
        {
            Read(style.TextContent, "document", sheets);
        }

        Rules = new DocumentRules(Tree.Names, Tree.IsQuirky, sheets, PdfRenderLimits.Default.MaxSelectorDepth, Values.Findings, TestContext.Current.CancellationToken);
        Styles = new DocumentStyles(
            Tree,
            Rules,
            new StyleAttributes(Tree.IsQuirky, Values.Findings),
            index => new CssSource($"element {index}"),
            "document",
            Values.Environment,
            new StylePage(new AssumedFontMeasures(), 800, 1000));

        for (var element = 0; element < Tree.Count; element++)
        {
            var (style, parts) = Styles.Of(element, Tree[element].Parent is >= 0 and var parent ? _styles[parent] : null);
            _styles.Add(style);
            _parts.Add(parts);
        }
    }

    internal ElementTree Tree { get; }

    internal DocumentRules Rules { get; }

    internal DocumentStyles Styles { get; }

    /// <summary>Gets what reads and reports values.</summary>
    internal StyleBench Values { get; }

    internal CssFindings Findings => Values.Findings;

    internal int Count => _styles.Count;

    /// <summary>Gets the style of an element, or of a part of it where that is there.</summary>
    internal ComputedStyle? this[int element, CssPseudoElement part = CssPseudoElement.None] => part == CssPseudoElement.None
        ? _styles[element]
        : _parts[element].Where(found => found.Part == part).Select(found => found.Style).SingleOrDefault();

    /// <summary>Gets the style of the one element a selector of AngleSharp finds.</summary>
    internal ComputedStyle this[string selector] => _styles[IndexOf(selector)];

    /// <summary>Gives what a property of the element with an id computes to.</summary>
    internal string ValueOf(string id, string property) => this[$"#{id}"].ValueOf(property);

    internal int IndexOf(string selector)
    {
        var found = Tree[0].Source.Owner!.QuerySelector(selector);

        for (var index = 0; index < Tree.Count; index++)
        {
            if (ReferenceEquals(Tree[index].Source, found))
            {
                return index;
            }
        }

        throw new InvalidOperationException($"Nothing is {selector}.");
    }

    private void Read(string css, string name, CssRuleSet sheets)
    {
        var tree = CssParser.ParseStylesheet(css, new CssSource(name), Findings);
        sheets.Keep(tree);
        var conditions = new CssConditions(new CssMediaQueries(CssMedia.Of(PdfRenderOptions.Default)), new DeclaredCssSupport(PdfRenderLimits.Default.MaxSelectorDepth));
        var reader = new CssRuleReader(tree, conditions, sheets.Layers.None, sheets, Findings);

        while (reader.ReadOn(TestContext.Current.CancellationToken) is not null)
        {
        }
    }
}
