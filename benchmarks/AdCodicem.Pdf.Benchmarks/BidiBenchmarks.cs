using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Html.Text;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Measures what the direction of each character of a text costs, and the order a line is drawn in, and that they allocate nothing.</summary>
[MemoryDiagnoser]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The runner calls Cleanup, not Dispose.")]
public class BidiBenchmarks
{
    private const int Length = 100_000;

    private readonly BidiLine _line = new();
    private string _text = string.Empty;
    private byte[] _levels = [];

    /// <summary>Gets or sets what the text is.</summary>
    [Params("French", "Hebrew", "Arabic", "Brackets", "Isolates")]
    public string Kind { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup()
    {
        _text = SampleTexts.Repeat(Kind, Length);
        _levels = new byte[Length];
        BidiLevels.Resolve(_text, BidiDirection.FromText, _levels, out _);
    }

    [GlobalCleanup]
    public void Cleanup() => _line.Dispose();

    /// <summary>Finds the levels of a paragraph of 100,000 characters.</summary>
    /// <returns>The level of the paragraph.</returns>
    [Benchmark(OperationsPerInvoke = Length)]
    public int Resolve()
    {
        BidiLevels.Resolve(_text, BidiDirection.FromText, _levels, out var level);
        return level;
    }

    /// <summary>Puts it in order, each character apart, as lines of 80.</summary>
    /// <returns>Where the first of each line is drawn, added up.</returns>
    [Benchmark(OperationsPerInvoke = Length)]
    public int Order()
    {
        var count = 0;

        for (var start = 0; start < Length; start += 80)
        {
            count += _line.Order(_levels.AsSpan(start, 80))[0];
        }

        return count;
    }
}
