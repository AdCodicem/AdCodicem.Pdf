using AdCodicem.Pdf.Html.Text;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what finding where the lines of a text may end costs, and that it allocates nothing.</summary>
[MemoryDiagnoser]
public class LineBreakBenchmarks
{
    private const int Length = 100_000;

    private string _text = string.Empty;
    private LineBreakKind[] _breaks = [];

    /// <summary>Gets or sets what the text is.</summary>
    [Params("French", "Japanese", "Arabic", "Marks", "Quotes")]
    public string Kind { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _text = SampleTexts.Repeat(Kind, Length);
        _breaks = new LineBreakKind[Length];
    }

    /// <summary>Finds them in a text of 100,000 characters.</summary>
    /// <returns>What is after the first.</returns>
    [Benchmark(OperationsPerInvoke = Length)]
    public int Find()
    {
        LineBreaks.Find(_text, [], _breaks);
        return (int)_breaks[0];
    }
}
