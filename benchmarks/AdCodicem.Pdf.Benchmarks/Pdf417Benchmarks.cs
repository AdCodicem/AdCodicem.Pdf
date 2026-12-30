using AdCodicem.Pdf.Barcodes;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What a PDF417 costs to encode, which allocates the code alone: a record of a line, and the most a code holds.</summary>
[MemoryDiagnoser]
public class Pdf417Benchmarks
{
    private readonly string _record = "INV-2026-118;2027-01-31;1234.50;EUR;Café de la Gare";

    private readonly string _letters = new('A', 1850);
    private readonly string _digits = new('7', 2710);
    private readonly Pdf417Options _strong = Pdf417Options.CreateBuilder().CorrectAtLevel(8).Build();

    /// <summary>A line of text and digits.</summary>
    [Benchmark(Baseline = true)]
    public int Line() => Pdf417.Create(_record).Rows;

    /// <summary>The same, with 512 codewords of correction.</summary>
    [Benchmark]
    public int LineAtTheHighestLevel() => Pdf417.Create(_record, _strong).Rows;

    /// <summary>The most letters.</summary>
    [Benchmark]
    public int MostLetters() => Pdf417.Create(_letters).Rows;

    /// <summary>The most digits, whose groups are tried at every length.</summary>
    [Benchmark]
    public int MostDigits() => Pdf417.Create(_digits).Rows;
}
