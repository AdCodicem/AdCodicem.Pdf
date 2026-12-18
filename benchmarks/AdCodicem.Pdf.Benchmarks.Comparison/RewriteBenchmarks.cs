using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Opens a document and saves it in full, changing nothing: what reading and writing every object costs, under any
/// optimization or normalization.
/// </summary>
/// <remarks>
/// PdfPig writes a document it read only by building a new one, page by page; its row says so.
/// </remarks>
[MemoryDiagnoser]
public class RewriteBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.Rewrite(_bytes, new CountingStream());

    [Benchmark(Description = "PdfPig (rebuilds page by page)")]
    public long PdfPig() => PdfPigScenarios.Rewrite(_bytes, new CountingStream());

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.Rewrite(_bytes, new CountingStream());

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.Rewrite(_bytes, new CountingStream());
}
