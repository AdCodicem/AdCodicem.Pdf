using System.Text;
using AdCodicem.Pdf.Html.Css;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what reading a stylesheet costs: its tokens alone, which allocate nothing, then its rules and declarations.</summary>
/// <remarks>
/// The stylesheet is the one of a source of the corpus, the largest it has, alone as most templates have it, and a hundred times over, the
/// size of a framework's.
/// </remarks>
[MemoryDiagnoser]
public class CssBenchmarks
{
    private static readonly CssSource Source = new("report-fr.html");
    private string _text = string.Empty;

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
}
