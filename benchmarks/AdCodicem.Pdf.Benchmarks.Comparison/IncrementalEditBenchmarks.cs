using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// The edit of <see cref="EditBenchmarks"/> saved as an incremental update: the original bytes copied as they are, and
/// only what changed written after them — the save that keeps a signature.
/// </summary>
/// <remarks>
/// AdCodicem.Pdf and iText, in append mode, write one; PDFsharp and PdfPig cannot, and take no part.
/// </remarks>
[MemoryDiagnoser]
public class IncrementalEditBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.Edit(_bytes, new CountingStream(), incremental: true);

    [Benchmark(Description = "iText (append mode)")]
    public long IText() => ITextScenarios.Edit(_bytes, new CountingStream(), incremental: true);
}
