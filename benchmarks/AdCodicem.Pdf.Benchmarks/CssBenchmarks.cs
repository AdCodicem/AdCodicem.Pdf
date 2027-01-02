using System.Text;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Html.Css;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what reading a stylesheet costs: its tokens alone, which allocate nothing, then its rules and declarations, then its selectors; then what finding the rules of a document's elements does.</summary>
/// <remarks>
/// The stylesheet is the one of a source of the corpus, the largest it has, with its own document, as most templates have it; or Bootstrap's, over the body of
/// that document a hundred times, its tables given the classes of Bootstrap's.
/// </remarks>
[MemoryDiagnoser]
public class CssBenchmarks
{
    private const string Report = "report-fr.html";
    private const string Bootstrap = "bootstrap.css";
    private static readonly CssSource Source = new(Report);
    private readonly List<CssMatch> _matches = [];
    private readonly List<int> _list = [];
    private string _text = string.Empty;
    private ElementTree _tree = null!;
    private CssRuleIndex _index = null!;
    private CssSelectorMatcher _matcher = null!;
    private CssSyntaxTree _sheet = null!;

    /// <summary>Gets or sets the stylesheet.</summary>
    [Params(Report, Bootstrap)]
    public string Sheet { get; set; } = Report;

    [GlobalSetup]
    public void Setup()
    {
        var sources = Path.Combine(Corpus.Root, "sources");
        var html = File.ReadAllText(Path.Combine(sources, Report));
        _text = Between("<style>", "</style>");

        if (Sheet == Bootstrap)
        {
            _text = File.ReadAllText(Path.Combine(sources, "third-party", "bootstrap", Bootstrap));
            html = new StringBuilder("<!DOCTYPE html>").Insert("<!DOCTYPE html>".Length, Between("<body>", "</body>").Replace("<table", "<table class='table table-striped'", StringComparison.Ordinal), 100).ToString();
        }

        using var tokens = CssTokenList.Read(_text);
        Console.WriteLine($"// {_text.Length} characters, {tokens.Count} tokens");

        var names = new CssNames();
        var selectors = new CssSelectors(names);
        _tree = ElementTree.Read(new HtmlParser().ParseDocument(html), names);
        _index = new CssRuleIndex(selectors, _tree.IsQuirky);
        _sheet = CssParser.ParseStylesheet(_text, Source, SilentCssReport.Instance);
        var count = Index(selectors, _index);

        _matcher = new CssSelectorMatcher(_tree, selectors, int.MaxValue, SilentCssReport.Instance);
        Console.WriteLine($"// {_tree.Count} elements, {count} selectors, {Match()} matches");

        string Between(string start, string end)
        {
            var from = html.IndexOf(start, StringComparison.Ordinal) + start.Length;
            return html[from..html.IndexOf(end, from, StringComparison.Ordinal)];
        }
    }

    /// <summary>Reads the tokens, and keeps none.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public int Tokenize()
    {
        var tokenizer = new CssTokenizer(_text);
        var count = 0;

        while (tokenizer.Read().Kind != CssTokenKind.EndOfText)
        {
            count++;
        }

        return count;
    }

    /// <summary>Reads the rules and the declarations.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public int Parse()
    {
        using var tree = CssParser.ParseStylesheet(_text, Source, SilentCssReport.Instance);

        return tree.Count;
    }

    /// <summary>Reads the selectors of the rules, and puts them in an index: what of a stylesheet stays for as long as its document is rendered.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public int Index()
    {
        var selectors = new CssSelectors(new CssNames());

        return Index(selectors, new CssRuleIndex(selectors, isQuirky: false));
    }

    /// <summary>Finds the rules of every element of the document the stylesheet is from.</summary>
    /// <returns>How many there are.</returns>
    [Benchmark]
    public int Match()
    {
        var count = 0;

        for (var i = 0; i < _tree.Count; i++)
        {
            _matches.Clear();
            _index.Match(_matcher, i, _matches);
            count += _matches.Count;
        }

        return count;
    }

    private int Index(CssSelectors selectors, CssRuleIndex index)
    {
        var parser = new CssSelectorParser(selectors, new CssNamespaces(), PdfRenderLimits.Default.MaxSelectorDepth, SilentCssReport.Instance);
        var count = 0;

        for (var rule = 0; rule < _sheet.Count; rule++)
        {
            if (_sheet[rule].Kind == CssNodeKind.QualifiedRule && parser.TryParse(_sheet, _sheet.ValueOf(_sheet[rule]), _list))
            {
                foreach (var selector in _list)
                {
                    index.Add(selector, rule);
                }

                count += _list.Count;
            }
        }

        return count;
    }
}
