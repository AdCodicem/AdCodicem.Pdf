using System.Globalization;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Lays out documents whose styles are in their <c>style</c> attributes, those of their parts in <c>data-before</c> and <c>data-after</c>, on a page of 800 by 1000 CSS pixels.</summary>
internal sealed class LayoutBench : IBoxStyles
{
    /// <summary>What comes before the body a test gives.</summary>
    internal const string Start = "<!doctype html><html><body style=\"margin: 0; line-height: 20px\">";

    private readonly Dictionary<IElement, string> _sheets = [];
    private readonly Dictionary<IElement, string> _languages = [];
    private readonly StyleBench _styles = new();
    private readonly RenderFindings _limits = new(100);
    private readonly LimitGuard _guard;

    internal LayoutBench(PdfRenderOptions? options = null) => _guard = new LimitGuard(options ?? PdfRenderOptions.Default, _limits);

    internal IReadOnlyList<PdfRenderFinding> Limits => _limits.ToReport().Findings;

    /// <summary>Gets the area of the page.</summary>
    internal static ContainingBlock Page => new(LayoutUnit.Of(800), LayoutUnit.Of(1000));

    internal static IElement Parse(string html) => new HtmlParser().ParseDocument(html).DocumentElement;

    /// <summary>Gets what cancels the build of boxes.</summary>
    internal CancellationToken Cancellation { get; init; }

    internal Box? Build(IElement root) => new BoxBuilder(this, new GeneratedContent(_guard, _ => new HtmlLocation("test", 1, 1)), Cancellation).Build(root);

    /// <summary>Gives the box of a body, in that of its document.</summary>
    internal BlockBox BodyOf(string body) => (BlockBox)((BlockChildren)((BlockBox)Build(Parse(Start + body))!).Content.Value!).Single();

    internal static PlacedFragment LayOut(Box root, IInlineLayout? lines = null) => new BlockLayout(lines ?? new PlainLines(), CancellationToken.None).LayOut(root, Page);

    /// <summary>Gives the language as <c>lang</c> has it: what else says one is the selectors' to read.</summary>
    public string LanguageOf(IElement element) =>
        _languages[element] = element.GetAttribute("lang") ?? (element.ParentElement is { } parent ? _languages.GetValueOrDefault(parent, string.Empty) : string.Empty);

    /// <summary>Gives the border of each box of an element in the body, in the order of the document.</summary>
    internal List<BoxPlace> PlacesIn(string html)
    {
        var root = Parse(html);
        var places = new List<BoxPlace>();
        ReadSheets(root.Owner!);

        if (Build(root) is { } box)
        {
            Gather(LayOut(box), 0, 0, places);
        }

        var order = root.Owner!.All.Index().ToDictionary(element => element.Item, element => element.Index);

        return [.. places.Where(place => place.Element is not (IHtmlHtmlElement or IHtmlBodyElement)).OrderBy(place => order[place.Element])];
    }

    /// <summary>Writes the places in a body as a test reads them: <c>a 0 10 800 20</c>, the left, the top, the width and the height, in CSS pixels.</summary>
    internal static string Say(string body) => string.Join(", ", new LayoutBench().PlacesIn(Start + body));

    /// <summary>Reads the style elements, for documents written by others: each declaration is that of the rule that is the most specific, then the last.</summary>
    private void ReadSheets(IDocument document)
    {
        var names = new CssNames();
        var selectors = new CssSelectors(names);
        var nested = new CssNestedSelectors(new CssSelectorParser(selectors, new CssNamespaces(), 32, SilentCssReport.Instance));
        var elements = ElementTree.Read(document, names);
        var matcher = new CssSelectorMatcher(elements, selectors, int.MaxValue, SilentCssReport.Instance);
        List<(CssSpecificity Specificity, int Index, string Declarations)> rules = [];

        foreach (var style in document.QuerySelectorAll("style"))
        {
            using var tree = CssParser.ParseStylesheet(style.TextContent, new CssSource("sheet"), SilentCssReport.Instance);

            for (var node = 0; node < tree.Count; node++)
            {
                if (tree[node].Kind == CssNodeKind.QualifiedRule && nested.TryRead(new CssRuleSelectors(tree, node, null), out var read))
                {
                    var text = style.TextContent[tree.Tokens[tree[node].Start].Start..];
                    text = text[(text.IndexOf('{', StringComparison.Ordinal) + 1)..];
                    text = text[..text.IndexOf('}', StringComparison.Ordinal)];
                    rules.AddRange(selectors.ListAt(read.Selectors).ToArray().Select(index => (selectors[index].Specificity, index, text)));
                }
            }
        }

        var sorted = rules.OrderBy(rule => rule.Specificity).ToList();

        foreach (var (element, item) in document.All.Index())
        {
            _sheets[item] = string.Join(';', sorted.Where(rule => selectors[rule.Index].PseudoElement == CssPseudoElement.None && matcher.Matches(rule.Index, element)).Select(rule => rule.Declarations));
        }
    }

    public ComputedStyle StyleOf(IElement element, ComputedStyle? parent) => _styles.Resolve($"{UsualOf(element.LocalName)}; {_sheets.GetValueOrDefault(element)}; {element.GetAttribute("style")}", parent);

    public ComputedStyle? StyleOf(IElement element, CssPseudoElement part, ComputedStyle own) =>
        element.GetAttribute(part == CssPseudoElement.Before ? "data-before" : "data-after") is { } declarations ? _styles.Resolve(declarations, own) : null;

    public ComputedStyle AnonymousIn(ComputedStyle parent) => _styles.Resolve("display: block", parent);

    /// <summary>Gives what a browser has of its own for an element, as far as boxes go.</summary>
    private static string UsualOf(string name) => name switch
    {
        "html" => "display: block; line-height: 1.25",
        "body" => "display: block; margin: 8px",
        "blockquote" => "display: block; margin: 1em 40px",
        "ul" or "ol" => "display: block; margin: 1em 0; padding-left: 40px",
        "table" => "display: table",
        "img" => "display: inline-block",
        "title" or "meta" or "link" => "display: none",
        "div" or "section" => "display: block",
        "p" => "display: block; margin: 1em 0",
        "li" => "display: list-item",
        "pre" => "display: block; white-space: pre; margin: 1em 0",
        "head" or "script" or "style" => "display: none",
        _ => "",
    };

    private static void Gather(PlacedFragment placed, double left, double top, List<BoxPlace> places)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);

        if (placed.Fragment is BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source: { Part: CssPseudoElement.None, Element: { } element } } } box)
        {
            places.Add(new BoxPlace(element, left, top, box.Width.Pixels, box.Height.Pixels));
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, top, places);
        }
    }
}

/// <summary>Where the border of an element is, in CSS pixels.</summary>
internal sealed record BoxPlace(IElement Element, double Left, double Top, double Width, double Height)
{
    /// <summary>Gets the element's <c>id</c>, or its tag where it has none.</summary>
    internal string Name => Element.Id is { Length: > 0 } id ? id : Element.LocalName;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name} {Left:0.##} {Top:0.##} {Width:0.##} {Height:0.##}");
}
