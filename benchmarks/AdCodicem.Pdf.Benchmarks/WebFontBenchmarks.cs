using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>What decoding a web font into the font it was made from costs, before a face of it is opened.</summary>
[MemoryDiagnoser]
public class WebFontBenchmarks
{
    private byte[] _font = [];

    /// <summary>The font: WOFF 1.0, WOFF 2.0 with its glyphs transformed, and WOFF 2.0 around CFF outlines, which are only decompressed.</summary>
    [Params("NotoSans-Latin.woff", "NotoSans-Latin.woff2", "NotoSansCJKjp-Sample.woff2")]
    public string Font { get; set; } = string.Empty;

    [GlobalSetup]
    public void Setup() => _font = File.ReadAllBytes(Path.Combine(Corpus.Root, "..", "fonts", Font));

    [Benchmark]
    public long Decode() => WebFontSource.Open(PdfFileSource.FromMemory(_font), PdfLimitGuard.Default, new PdfDiagnostics())!.Length;
}
