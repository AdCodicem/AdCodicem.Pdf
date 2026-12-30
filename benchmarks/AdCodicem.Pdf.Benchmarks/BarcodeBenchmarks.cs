using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What encoding a code and drawing it cost: the code's own objects to encode it, and nothing for a bar to draw it.</summary>
// Each symbology's slice adds its own here.
[MemoryDiagnoser]
public class BarcodeBenchmarks
{
    private static readonly LinearBarcodeStyle Bars = LinearBarcodeStyle.CreateBuilder().HideText().Build();

    private readonly string _number = "ABC-000123";
    private readonly string _article = "4006381333931";
    private readonly string _digits = new('7', 250);
    private readonly Code128 _short = Code128.Create("ABC-000123");
    private readonly Code128 _long = Code128.Create(new string('7', 250));
    private readonly Ean13 _product = Ean13.Create("4006381333931");
    private readonly PdfGenerator _generator = new();

    /// <summary>Encodes a Bates number, which changes sets once.</summary>
    [Benchmark]
    public Code128 EncodeCode128() => Code128.Create(_number);

    /// <summary>Encodes the longest text a Code 128 holds.</summary>
    [Benchmark]
    public Code128 EncodeLongestCode128() => Code128.Create(_digits);

    /// <summary>Encodes an EAN-13 whose check digit is given.</summary>
    [Benchmark]
    public Ean13 EncodeEan13() => Ean13.Create(_article);

    /// <summary>Begins a document of a page and finishes it: what those below have beside their codes.</summary>
    [Benchmark(Baseline = true)]
    public long EmptyPage() => Draw(static (_, _) => { });

    /// <summary>Draws a hundred codes of 34 bars on a page.</summary>
    [Benchmark]
    public long DrawHundredShort() => Draw((page, place) => page.DrawBarcode(_short, 10, place * 8, 200, 7, Bars));

    /// <summary>Draws a hundred codes of 385 bars on a page.</summary>
    [Benchmark]
    public long DrawHundredLong() => Draw((page, place) => page.DrawBarcode(_long, 10, place * 8, 500, 7, Bars));

    /// <summary>Draws a hundred EAN-13 on a page, their bars alone.</summary>
    [Benchmark]
    public long DrawHundredEan13() => Draw((page, place) => page.DrawBarcode(_product, 10, place * 8, 106, 60, Bars));

    /// <summary>Draws a hundred EAN-13 on a page, their digits under their bars: the text and its font beside the bars.</summary>
    [Benchmark]
    public long DrawHundredEan13WithDigits() => Draw((page, place) => page.DrawBarcode(_product, 10, place * 8, 106, 60));

    private long Draw(Action<IPdfPageWriter, int> draw)
    {
        using var document = _generator.Begin(Stream.Null);
        var page = document.AddPage(PdfPageSize.A4);

        for (var place = 0; place < 100; place++)
        {
            draw(page, place);
        }

        return document.Finish().Entries.Count;
    }
}
