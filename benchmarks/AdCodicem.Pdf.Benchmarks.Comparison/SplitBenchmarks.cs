using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Writes every other page of a document — the first, the third, and on — into a new one: an extraction as long as half
/// the document, whatever its length.
/// </summary>
/// <remarks>
/// AdCodicem.Pdf carries what leads into the pages kept — outline, named destinations, form fields, structure —; iText's
/// copy carries the pages, their annotations and, into a tagged document, their structure; PDFsharp and PdfPig the pages
/// and their resources.
/// </remarks>
[MemoryDiagnoser]
public class SplitBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public long AdCodicem() => AdCodicemScenarios.Split(_bytes, new CountingStream());

    [Benchmark(Description = "PdfPig")]
    public long PdfPig() => PdfPigScenarios.Split(_bytes, new CountingStream());

    [Benchmark(Description = "PDFsharp")]
    public long PdfSharp() => PdfSharpScenarios.Split(_bytes, new CountingStream());

    [Benchmark(Description = "iText")]
    public long IText() => ITextScenarios.Split(_bytes, new CountingStream());
}
