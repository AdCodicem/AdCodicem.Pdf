using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What finding the places of words costs, nothing allocated, and what a language costs once, to load or to read from the application's text.</summary>
[MemoryDiagnoser]
public class HyphenationBenchmarks
{
    private readonly PdfHyphenator _hyphenator = new();
    private readonly int[] _positions = new int[64];
    private readonly string _patterns = File.ReadAllText(Path.Combine(Corpus.Root, "..", "..", "tools", "AdCodicem.Pdf.HyphenationPatterns", "source", "hyph-fr.tex"));

    /// <summary>Gets the languages measured: the smallest patterns but one, those with regions, and the largest.</summary>
    [Params("fr", "en-AU", "de")]
    public string Language { get; set; } = "fr";

    private PdfLanguage Tag { get; set; }

    /// <summary>Loads the patterns, which the first word of a language does.</summary>
    [GlobalSetup]
    public void Load()
    {
        Tag = PdfLanguage.Create(Language);
        _ = Word();
    }

    /// <summary>Finds the places of a word of 15 letters.</summary>
    [Benchmark]
    public int Word() => _hyphenator.Hyphenate("responsabilités", Tag, _positions);

    /// <summary>Finds the places of a word whose accents are written apart.</summary>
    [Benchmark]
    public int WordWithMarks() => _hyphenator.Hyphenate("de\u0301veloppe\u0301", Tag, _positions);

    /// <summary>Builds a hyphenator and loads a language with its first word.</summary>
    [Benchmark]
    public int FirstWord() => new PdfHyphenator().Hyphenate("responsabilités", Tag, _positions);

    /// <summary>Reads the patterns of French from their text, as those an application gives are.</summary>
    [Benchmark]
    public PdfHyphenationPatterns ReadPatterns() => new((PdfLanguage)"fr", _patterns);
}
