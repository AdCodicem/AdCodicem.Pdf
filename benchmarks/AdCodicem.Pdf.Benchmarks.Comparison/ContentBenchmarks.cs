using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Opens a document and decodes the content of every page: the work under any extraction, stamping or
/// rendering, and the measure of what a library holds while it walks a long document.
/// </summary>
/// <remarks>
/// AdCodicem.Pdf, PDFsharp and iText return each page's decoded content streams, and nothing more. PdfPig
/// has no call that stops there: its pages come parsed into operations and letters, which is more work, and
/// its row is reported beside the others for what it is rather than as a like-for-like figure.
/// </remarks>
[MemoryDiagnoser]
public class ContentBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.DecodeContent(_bytes);

    [Benchmark(Description = "PdfPig (parses operations and letters)")]
    public long PdfPig() => PdfPigScenarios.DecodeContent(_bytes);

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.DecodeContent(_bytes);

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.DecodeContent(_bytes);
}
