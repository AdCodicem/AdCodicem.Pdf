using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what the values of a framework's stylesheet cost to read, and the styles of a document's elements to compute from them.</summary>
/// <remarks>The stylesheet is Bootstrap's, over the document of the corpus that has the most elements.</remarks>
[MemoryDiagnoser]
public class StyleBenchmarks
{
    private static readonly CascadeLevel Author = new(CascadeOrigin.Author, 1);
    private readonly List<StyleDeclaration> _read = [];
    private CssSyntaxTree _sheet = null!;
    private CascadedDeclaration[][] _elements = [];
    private int[] _parents = [];

    /// <summary>Finds the declarations of each element.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var sources = Path.Combine(Corpus.Root, "sources");
        var names = new CssNames();
        var selectors = new CssSelectors(names);
        var tree = ElementTree.Read(new HtmlParser().ParseDocument(File.ReadAllText(Path.Combine(sources, "report-fr.html"))), names);
        var index = new CssRuleIndex(selectors, tree.IsQuirky);
        var parser = new CssSelectorParser(selectors, new CssNamespaces(), PdfRenderLimits.Default.MaxSelectorDepth, SilentCssReport.Instance);
        var reader = new DeclarationReader(SilentCssReport.Instance);
        var source = new CssSource("bootstrap.css");
        _sheet = CssParser.ParseStylesheet(File.ReadAllText(Path.Combine(sources, "third-party", "bootstrap", "bootstrap.css")), source, SilentCssReport.Instance);
        var rules = new Dictionary<int, List<StyleDeclaration>>();
        var list = new List<int>();

        for (var node = 0; node < _sheet.Count; node++)
        {
            if (_sheet[node].Kind == CssNodeKind.QualifiedRule && parser.TryParse(_sheet, _sheet.ValueOf(_sheet[node]), list))
            {
                var rule = node;
                list.ForEach(selector => index.Add(selector, rule));
                reader.Read(_sheet, _sheet.ItemsOf(node), rules[node] = []);
            }
        }

        var matcher = new CssSelectorMatcher(tree, selectors, int.MaxValue, SilentCssReport.Instance);
        var matches = new List<CssMatch>();
        _elements = new CascadedDeclaration[tree.Count][];
        _parents = [.. Enumerable.Range(0, tree.Count).Select(element => tree[element].Parent)];

        for (var element = 0; element < tree.Count; element++)
        {
            matches.Clear();
            index.Match(matcher, element, matches);
            _elements[element] =
            [
                .. matches.Where(match => match.PseudoElement == CssPseudoElement.None).OrderBy(match => match.Specificity).ThenBy(match => match.Rule)
                    .SelectMany(match => rules[match.Rule]).Select(declaration => new CascadedDeclaration(declaration, Author)),
            ];
        }

        Console.WriteLine($"// {rules.Count} rules, {ReadValues()} declarations; {tree.Count} elements, {_elements.Sum(element => element.Length)} declarations of them");
    }

    /// <summary>Gives the stylesheet back.</summary>
    [GlobalCleanup]
    public void Cleanup() => _sheet.Dispose();

    /// <summary>Reads the values of the stylesheet's declarations.</summary>
    /// <returns>How many there are, one for each property they set.</returns>
    [Benchmark]
    public int ReadValues()
    {
        var reader = new DeclarationReader(SilentCssReport.Instance);
        _read.Clear();

        for (var node = 0; node < _sheet.Count; node++)
        {
            if (_sheet[node].Kind == CssNodeKind.QualifiedRule)
            {
                reader.Read(_sheet, _sheet.ItemsOf(node), _read);
            }
        }

        return _read.Count;
    }

    /// <summary>Computes the style of every element.</summary>
    /// <returns>The last one.</returns>
    [Benchmark]
    public object Compute()
    {
        var options = PdfRenderOptions.Default;
        var resolver = new StyleResolver(new StyleEnvironment(new LimitGuard(options, new RenderFindings(0)), SilentCssReport.Instance), new AssumedMeasures(), 800, 1000);
        var styles = new ComputedStyle[_elements.Length];

        for (var element = 0; element < styles.Length; element++)
        {
            styles[element] = resolver.Resolve(_elements[element], _parents[element] < 0 ? null : styles[_parents[element]]);
        }

        return styles[^1];
    }

    private sealed class AssumedMeasures : IFontMeasures
    {
        public FontRatios RatiosOf(FontGroup font, CssSteps steps) => FontRatios.Assumed;
    }
}
