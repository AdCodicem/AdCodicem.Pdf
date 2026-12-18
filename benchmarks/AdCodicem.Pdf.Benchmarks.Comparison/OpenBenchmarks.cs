using AdCodicem.Pdf.Benchmarks.Comparison.Libraries;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks.Comparison;

/// <summary>
/// Opens a document and asks how many pages it has: what every library must do before anything else, and
/// where a reader that loads the whole file pays for it.
/// </summary>
/// <remarks>
/// Each library opens the same bytes from memory and answers through its own page-count API: AdCodicem.Pdf through
/// <c>Pages.Count</c>, which lists the pages the page tree holds rather than trusting its root's <c>/Count</c>.
/// </remarks>
[MemoryDiagnoser]
public class OpenBenchmarks
{
    private byte[] _bytes = [];

    [ParamsSource(nameof(Documents))]
    public string Document { get; set; } = "";

    public static IEnumerable<string> Documents => ComparisonDocuments.Names;

    [GlobalSetup]
    public void Setup() => _bytes = ComparisonDocuments.Load(Document);

    [Benchmark(Baseline = true, Description = "AdCodicem.Pdf")]
    public int AdCodicem() => AdCodicemScenarios.PageCount(_bytes);

    [Benchmark(Description = "PdfPig")]
    public int PdfPig() => PdfPigScenarios.PageCount(_bytes);

    [Benchmark(Description = "PDFsharp")]
    public int PdfSharp() => PdfSharpScenarios.PageCount(_bytes);

    [Benchmark(Description = "iText")]
    public int IText() => ITextScenarios.PageCount(_bytes);
}
