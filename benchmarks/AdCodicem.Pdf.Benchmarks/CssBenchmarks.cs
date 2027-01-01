using System.Text;
using AdCodicem.Pdf.Html.Css;
using AngleSharp.Html.Parser;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what reading a stylesheet costs: its tokens alone, which allocate nothing, then its rules and declarations; then what finding the rules of a document's elements does.</summary>
/// <remarks>
/// The stylesheet is the one of a source of the corpus, the largest it has, alone as most templates have it, and a hundred times over, the
/// size of a framework's.
/// </remarks>
[MemoryDiagnoser]
public class CssBenchmarks
{
    private static readonly CssSource Source = new("report-fr.html");
    private readonly List<CssMatch> _matches = [];
    private string _text = string.Empty;
    private ElementTree _tree = null!;
    private CssRuleIndex _index = null!;
    private CssSelectorMatcher _matcher = null!;

    /// <summary>Gets or sets how many times over the stylesheet is.</summary>
    [Params(1, 100)]
    public int Copies { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        var html = File.ReadAllText(Path.Combine(Corpus.Root, "sources", "report-fr.html"));
        var start = html.IndexOf("<style>", StringComparison.Ordinal) + "<style>".Length;
        var style = html[start..html.IndexOf("</style>", StringComparison.Ordinal)];
        _text = new StringBuilder().Insert(0, style, Copies).ToString();

        using var tokens = CssTokenList.Read(_text);
        Console.WriteLine($"// {_text.Length} characters, {tokens.Count} tokens");

        var names = new CssNames();
        var selectors = new CssSelectors(names);
        _tree = ElementTree.Read(new HtmlParser().ParseDocument(html), names);
        _index = new CssRuleIndex(selectors, _tree);
        var parser = new CssSelectorParser(selectors, new CssNamespaces(), SilentCssReport.Instance);
        var list = new List<int>();
        using var sheet = CssParser.ParseStylesheet(_text, Source, SilentCssReport.Instance);

        var count = 0;

        for (var i = 0; i < sheet.Count; i++)
        {
            if (sheet[i].Kind == CssNodeKind.QualifiedRule && parser.TryParse(sheet, sheet.ValueOf(sheet[i]), list))
            {
                list.ForEach(selector => _index.Add(selector, i));
                count += list.Count;
            }
        }

        _matcher = new CssSelectorMatcher(_tree, selectors, int.MaxValue, SilentCssReport.Instance);
        Console.WriteLine($"// {_tree.Count} elements, {count} selectors, {Match()} matches");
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
}
