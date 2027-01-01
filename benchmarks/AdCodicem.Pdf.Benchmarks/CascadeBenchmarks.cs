using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.TestSupport;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what a stylesheet costs a document, from its text to the style of every element: Bootstrap's, over the report of the corpus with its body repeated,
/// so that the elements alike share their styles as the rows of a long table do; and what that sharing is worth, beside a document where no element has the style
/// of another.
/// </summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "BenchmarkDotNet disposes of nothing; the process ends.")]
public class CascadeBenchmarks
{
    private string _css = string.Empty;
    private ElementTree _tree = null!;
    private ElementTree _section = null!;
    private ElementTree _alike = null!;
    private ElementTree _apart = null!;
    private DocumentRules _rules = null!;

    /// <summary>How many times the body of the report is there.</summary>
    [Params(1, 100)]
    public int Repeated { get; set; }

    /// <summary>Reads the document.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var sources = Path.Combine(Corpus.Root, "sources");
        _css = File.ReadAllText(Path.Combine(sources, "third-party", "bootstrap", "bootstrap.css"));
        var document = new HtmlParser().ParseDocument(File.ReadAllText(Path.Combine(sources, "report-fr.html")));
        document.Body!.InnerHtml = string.Concat(Enumerable.Repeat(document.Body.InnerHtml, Repeated));
        _tree = ElementTree.Read(document, new CssNames());
        var names = new CssNames();
        _rules = ReadRules(names, isQuirky: false);
        _section = ElementTree.Read(new HtmlParser().ParseDocument("<!DOCTYPE html><p>a"), names);
        _alike = ElementTree.Read(document, names);

        // Another document, for a tree reads the attributes of its own.
        var apart = (IHtmlDocument)document.Clone();

        foreach (var (index, element) in apart.All.Index())
        {
            element.SetAttribute("style", string.Create(CultureInfo.InvariantCulture, $"width: {index}px"));
        }

        _apart = ElementTree.Read(apart, names);
        var computed = StylesOf(_alike, _rules).ToHashSet<ComputedStyle>(ReferenceEqualityComparer.Instance).Count;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"// {_alike.Count} elements, {computed} styles: {1 - ((double)computed / _alike.Count):P1} of the elements share one"));
    }

    /// <summary>Parses the stylesheet, matches its rules and computes the style of every element.</summary>
    /// <returns>The last one.</returns>
    [Benchmark]
    public object Cascade() => StyleOf(_tree, ReadRules(_tree.Names, _tree.IsQuirky));

    /// <summary>Matches rules that are read and computes the style of every element, most of which have that of another.</summary>
    /// <returns>The last one.</returns>
    [Benchmark]
    public object Shared() => StyleOf(_alike, _rules);

    /// <summary>Does the same where each has a width of its own, so that none is shared.</summary>
    /// <returns>The last one.</returns>
    [Benchmark]
    public object NotShared() => StyleOf(_apart, _rules);

    /// <summary>Computes the style of a section of one paragraph, with the rules its head has: what each section more costs.</summary>
    /// <returns>That of the last element.</returns>
    [Benchmark]
    public object Section() => StyleOf(_section, _rules);

    private DocumentRules ReadRules(CssNames names, bool isQuirky)
    {
        using var sheets = new CssRuleSet(new CssLayers());
        var sheet = CssParser.ParseStylesheet(_css, new CssSource("bootstrap.css"), SilentCssReport.Instance);
        sheets.Keep(sheet);
        var conditions = new CssConditions(new CssMediaQueries(CssMedia.Of(PdfRenderOptions.Default)), new DeclaredCssSupport(PdfRenderLimits.Default.MaxSelectorDepth));
        var reader = new CssRuleReader(sheet, conditions, sheets.Layers.None, sheets, SilentCssReport.Instance);

        while (reader.ReadOn(CancellationToken.None) is not null)
        {
        }

        return new DocumentRules(names, isQuirky, sheets, PdfRenderLimits.Default.MaxSelectorDepth, SilentCssReport.Instance, CancellationToken.None);
    }

    private static ComputedStyle StyleOf(ElementTree tree, DocumentRules rules) => StylesOf(tree, rules)[^1];

    private static ComputedStyle[] StylesOf(ElementTree tree, DocumentRules rules)
    {
        var documents = new DocumentStyles(
            tree,
            rules,
            new StyleAttributes(tree.IsQuirky, SilentCssReport.Instance),
            _ => new CssSource("document"),
            "document",
            new StyleEnvironment(new LimitGuard(PdfRenderOptions.Default, new RenderFindings(0)), SilentCssReport.Instance),
            new StylePage(new AssumedMeasures(), 800, 1000));
        var styles = new ComputedStyle[tree.Count];

        for (var element = 0; element < styles.Length; element++)
        {
            styles[element] = documents.Of(element, tree[element].Parent is >= 0 and var parent ? styles[parent] : null).Style;
        }

        return styles;
    }

    private sealed class AssumedMeasures : IFontMeasures
    {
        public FontRatios RatiosOf(FontGroup font, CssSteps steps) => FontRatios.Assumed;
    }
}
