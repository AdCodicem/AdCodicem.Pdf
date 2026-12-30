using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What a barcode costs to encode, and to draw on a page.</summary>
/// <remarks>Encoding allocates the code alone. Drawing is measured with the document it lies in, an empty one being the first of the drawings.</remarks>
// Each symbology's slice adds its own codes.
[MemoryDiagnoser]
public class BarcodeBenchmarks
{
    private readonly string _number = "ABC-000123";
    private readonly string _address = "https://example.com/i/2026-118";
    private readonly string _largest = new('e', 2953);
    private readonly PdfGenerator _generator = new();
    private QrCode _link = null!;
    private QrCode _large = null!;

    /// <summary>Encodes what is drawn.</summary>
    [GlobalSetup]
    public void Setup() => (_link, _large) = (EncodeQrCode(), EncodeLargestQrCode());

    /// <summary>Encodes a Bates number.</summary>
    [Benchmark]
    public Code128 EncodeCode128() => Code128.Create(_number);

    /// <summary>Encodes a link: version 3.</summary>
    [Benchmark]
    public QrCode EncodeQrCode() => QrCode.Create(_address);

    /// <summary>Encodes as many bytes as a code holds: version 40.</summary>
    [Benchmark]
    public QrCode EncodeLargestQrCode() => QrCode.Create(_largest, options => options.CorrectLow());

    /// <summary>Writes a page with nothing on it.</summary>
    [Benchmark]
    public void DrawNothing() => Draw(_ => { });

    /// <summary>Writes a page with a link.</summary>
    [Benchmark]
    public void DrawQrCode() => Draw(page => page.DrawBarcode(_link, 40, 40, 80));

    /// <summary>Writes a page with the largest code.</summary>
    [Benchmark]
    public void DrawLargestQrCode() => Draw(page => page.DrawBarcode(_large, 40, 40, 400));

    private void Draw(Action<IPdfPageWriter> draw)
    {
        using var document = _generator.Begin(Stream.Null);
        draw(document.AddPage(PdfPageSize.A4));
        document.Finish();
    }
}
