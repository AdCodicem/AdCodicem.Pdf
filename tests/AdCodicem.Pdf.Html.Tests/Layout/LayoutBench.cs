using System.Globalization;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AdCodicem.Pdf.Html.Tests.Style;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Lays out documents whose styles are in their <c>style</c> attributes, those of their parts in <c>data-before</c>, <c>data-after</c> and <c>data-marker</c>, or in <c>style</c> elements, on a page of 800 by 1000 CSS pixels.</summary>
internal sealed class LayoutBench : IBoxStyles
{
    /// <summary>What comes before the body a test gives.</summary>
    internal const string Start = "<!doctype html><html><body style=\"margin: 0; line-height: 20px\">";

    private readonly Dictionary<(IElement, CssPseudoElement), string> _sheets = [];
    private readonly Dictionary<IElement, string> _languages = [];
    private readonly StyleBench _styles = new();
    private readonly Dictionary<IElement, int> _places = [];
    private ElementTree? _directed;
    private readonly RenderFindings _limits = new(100);
    private readonly LimitGuard _guard;
    private CounterStyles _counters = new([]);
    private IElement? _root;

    internal LayoutBench(PdfRenderOptions? options = null) => _guard = new LimitGuard(options ?? PdfRenderOptions.Default, _limits);

    internal IReadOnlyList<PdfRenderFinding> Limits => _limits.ToReport().Findings;

    /// <summary>Gets the area of the page.</summary>
    internal static ContainingBlock Page => new(LayoutUnit.Of(800), LayoutUnit.Of(1000));

    internal static IElement Parse(string html) => new HtmlParser().ParseDocument(html).DocumentElement;

    /// <summary>Gets what cancels the build of boxes.</summary>
    internal CancellationToken Cancellation { get; init; }

    internal CssFindings Findings { get; } = new();

    internal Box? Build(IElement root, TableBuilder? tables = null)
    {
        _root = root;
        ReadSheets(root.Owner!);
        _directed = ElementTree.Read(root.Owner!, new CssNames());

        foreach (var (place, element) in root.Owner!.All.Index())
        {
            _places[element] = place;
        }

        var generated = new GeneratedContent(this, _counters, _guard, _ => new HtmlLocation("test", 1, 1), new CounterScopes());
        var builder = tables is null ? new BoxBuilder(this, generated, Cancellation) : new BoxBuilder(this, generated, Cancellation) { Tables = tables };
        var box = builder.Build(root);
        Fixed = builder.Fixed;

        return box;
    }

    /// <summary>Gets the boxes that stay at one place of each page, of the last document.</summary>
    internal IReadOnlyList<FixedBox> Fixed { get; private set; } = [];

    /// <summary>Makes the boxes of a document as those of a section.</summary>
    internal void BuildSection(IElement root, SectionBlocks sections)
    {
        _root = root;
        ReadSheets(root.Owner!);
        new BoxBuilder(this, Generated(), Cancellation).BuildSection(root, root.Owner!.Body!, sections, static _ => true);
    }

    /// <summary>Gives what finds the content of the margins of the last document.</summary>
    internal PageMarginContents MarginContents() => MarginContents(Totals());

    /// <summary>Gives what finds the content of the margins of the last document.</summary>
    internal PageMarginContents MarginContents(PageTotals totals)
    {
        return new PageMarginContents(this, _counters, _guard, Locate, totals, new BoxSource(_root!, LanguageOf(_root!)));

        static HtmlLocation Locate(IElement element) => new("test", 1, 1);
    }

    /// <summary>Gives what writes the counters of the last document.</summary>
    internal GeneratedContent Generated() => new(this, _counters, _guard, _ => new HtmlLocation("test", 1, 1), new CounterScopes());

    /// <summary>Gives what keeps room for how many pages there are, in the margins of the last document.</summary>
    internal PageTotals Totals()
    {
        return new PageTotals(digits: 4, new BlockLayout(new PlainLines(), Cancellation), this, new BoxSource(_root!, LanguageOf(_root!)), _limits, Locate);

        static HtmlLocation Locate(IElement element) => new("test", 1, 1);
    }

    /// <summary>Gives a style of no element, as that of a page or of a box of its margins.</summary>
    internal ComputedStyle StyleOf(string declarations, ComputedStyle? parent = null) => _styles.Resolve(declarations, parent);

    /// <summary>Gives the box of a body, in that of its document.</summary>
    internal BlockBox BodyOf(string body, TableBuilder? tables = null) => (BlockBox)((BlockChildren)((BlockBox)Build(Parse(Start + body), tables)!).Content.Value!).Single();

    internal static PlacedFragment LayOut(Box root, IInlineLayout? lines = null) => new BlockLayout(lines ?? new PlainLines(), CancellationToken.None).LayOut(root, Page);

    /// <summary>Gives the language as <c>lang</c> has it: what else says one is the selectors' to read.</summary>
    public string LanguageOf(IElement element) =>
        _languages[element] = element.GetAttribute("lang") ?? (element.ParentElement is { } parent ? _languages.GetValueOrDefault(parent, string.Empty) : string.Empty);

    /// <summary>Gives the border of each box of an element in the body, in the order of the document.</summary>
    /// <param name="html">The document.</param>
    /// <param name="lines">What puts text in lines; what the tests have for it where there is none.</param>
    internal List<BoxPlace> PlacesIn(string html, IInlineLayout? lines = null)
    {
        var root = Parse(html);
        var places = new List<BoxPlace>();

        if (Build(root) is { } box)
        {
            Gather(LayOut(box, lines), 0, 0, places);

            foreach (var one in Fixed)
            {
                Gather(new BlockLayout(lines ?? new PlainLines(), CancellationToken.None).LayOutFixed(one.Box, Page), 0, 0, places);
            }
        }

        var order = root.Owner!.All.Index().ToDictionary(element => element.Item, element => element.Index);

        return [.. places.Where(place => place.Element is not (IHtmlHtmlElement or IHtmlBodyElement)).OrderBy(place => order[place.Element])];
    }

    /// <summary>Writes the places in a body as a test reads them: <c>a 0 10 800 20</c>, the left, the top, the width and the height, in CSS pixels.</summary>
    internal static string Say(string body) => string.Join(", ", new LayoutBench().PlacesIn(Start + body));

    /// <summary>Reads the style elements, for documents written by others: each declaration is that of the rule that is the most specific, then the last.</summary>
    private void ReadSheets(IDocument document)
    {
        var sheets = document.QuerySelectorAll("style");

        if (sheets.Length == 0)
        {
            return;
        }

        using var all = new CssRuleSet(new CssLayers());
        var names = new CssNames();
        var selectors = new CssSelectors(names);
        var nested = new CssNestedSelectors(new CssSelectorParser(selectors, new CssNamespaces(), 32, SilentCssReport.Instance));
        var elements = ElementTree.Read(document, names);
        var matcher = new CssSelectorMatcher(elements, selectors, int.MaxValue, SilentCssReport.Instance);
        List<(CssSpecificity Specificity, int Index, string Declarations)> rules = [];

        foreach (var style in sheets)
        {
            var tree = CssParser.ParseStylesheet(style.TextContent, new CssSource("sheet"), SilentCssReport.Instance);
            all.Keep(tree);
            new CssRuleReader(tree, CssRules.Conditions, all.Layers.None, all, SilentCssReport.Instance).ReadOn(CancellationToken.None);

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
            foreach (var part in sorted.Where(rule => matcher.Matches(rule.Index, element)).GroupBy(rule => selectors[rule.Index].PseudoElement))
            {
                _sheets[(item, part.Key)] = string.Join(';', part.Select(rule => rule.Declarations));
            }
        }

        all.Layers.Rank();
        _counters = new CounterStyles(CounterStyles.Read(all, known: 0, Findings, TestContext.Current.CancellationToken));
    }

    public ComputedStyle StyleOf(IElement element, ComputedStyle? parent) => _styles.Resolve($"{UsualOf(element)}; {DirectionOf(element)}; {_sheets.GetValueOrDefault((element, CssPseudoElement.None))}; {element.GetAttribute("style")}", parent);

    public ComputedStyle? StyleOf(IElement element, CssPseudoElement part, ComputedStyle own)
    {
        string?[] declarations =
        [
            (part, element.LocalName) switch
            {
                (CssPseudoElement.Marker, _) => "unicode-bidi: isolate; font-variant-numeric: tabular-nums; white-space: pre; text-transform: none",
                (CssPseudoElement.Before, "q") => "content: open-quote",
                (CssPseudoElement.After, "q") => "content: close-quote",
                _ => null,
            },
            _sheets.GetValueOrDefault((element, part)),
            element.GetAttribute(part switch
            {
                CssPseudoElement.Before => "data-before",
                CssPseudoElement.After => "data-after",
                CssPseudoElement.Marker => "data-marker",
                _ => "data-part-marker",
            }),
        ];

        return declarations is [null, null, null] ? null : _styles.Resolve(string.Join(';', declarations), own);
    }

    public ComputedStyle AnonymousIn(ComputedStyle parent) => _styles.Resolve("display: block", parent);

    /// <summary>Gives what a browser has of its own for an element, as far as boxes go.</summary>
    private static string UsualOf(IElement element) => element.LocalName switch
    {
        "html" => "display: block; line-height: 1.25",
        "body" => "display: block; margin: 8px",
        "blockquote" => "display: block; margin: 1em 40px",
        "ol" => $"display: block; margin: {MarginOf(element)} 0; padding-inline-start: 40px; list-style-type: {TypeOf(element)}; counter-reset: list-item {NumberIn(element, "start", 1) - 1}",
        "ul" => $"display: block; margin: {MarginOf(element)} 0; padding-inline-start: 40px; list-style-type: {DepthOf(element) switch { 0 => "disc", 1 => "circle", _ => "square" }}; counter-reset: list-item",
        "table" => "display: table; box-sizing: border-box; border-spacing: 2px; border-collapse: separate; text-indent: 0",
        "caption" => "display: table-caption; text-align: center",
        "colgroup" => "display: table-column-group",
        "col" => "display: table-column",
        "thead" => "display: table-header-group; vertical-align: middle",
        "tbody" => "display: table-row-group; vertical-align: middle",
        "tfoot" => "display: table-footer-group; vertical-align: middle",
        "tr" => "display: table-row; vertical-align: inherit",
        "td" or "th" => "display: table-cell; vertical-align: inherit; padding: 1px",
        "img" => "display: inline-block",
        "title" or "meta" or "link" => "display: none",
        "div" or "section" => "display: block",
        "p" => "display: block; margin: 1em 0",
        "li" => "display: list-item" + (element.HasAttribute("value") ? $"; counter-set: list-item {NumberIn(element, "value", 0)}" : ""),
        "pre" => "display: block; white-space: pre; margin: 1em 0",
        "head" or "script" or "style" => "display: none",
        _ => "",
    };

    /// <summary>Gives what it has of its own for the direction an element says its text has.</summary>
    private string DirectionOf(IElement element)
    {
        if (!element.HasAttribute("dir") && element.LocalName is not ("bdi" or "bdo"))
        {
            return string.Empty;
        }

        var kind = element.LocalName == "bdo" ? "isolate-override" : element.LocalName == "pre" && element.GetAttribute("dir") == "auto" ? "plaintext" : "isolate";

        return $"unicode-bidi: {kind}; direction: {(_directed!.Directions.IsRightToLeft(_places[element]) ? "rtl" : "ltr")}";
    }

    private static int DepthOf(IElement list) => list.Ancestors<IElement>().Count(one => one.LocalName is "ul" or "ol");

    private static string MarginOf(IElement list) => DepthOf(list) > 0 ? "0" : "1em";

    private static int NumberIn(IElement element, string name, int otherwise) => int.TryParse(element.GetAttribute(name), CultureInfo.InvariantCulture, out var number) ? number : otherwise;

    private static string TypeOf(IElement list) => list.GetAttribute("type") switch
    {
        "a" => "lower-alpha",
        "A" => "upper-alpha",
        "i" => "lower-roman",
        "I" => "upper-roman",
        _ => "decimal",
    };

    private static void Gather(PlacedFragment placed, double left, double top, List<BoxPlace> places)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);

        if (placed.Fragment is BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source: { Part: CssPseudoElement.None, Element: { } element } } } box
            && !places.Exists(place => place.Element == element))
        {
            // A table has several boxes, the one around it and its captions first: that is where a browser says it is.
            places.Add(new BoxPlace(element, left, top, box.Width.Pixels, box.Height.Pixels));
        }

        foreach (var child in placed.Fragment.Children)
        {
            Gather(child, left, top, places);
        }

        foreach (var aside in (placed.Fragment as BoxFragment)?.Asides ?? [])
        {
            if (aside.Placed is { } there)
            {
                Gather(there, left, top, places);
            }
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
