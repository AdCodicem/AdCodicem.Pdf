using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures M09's imposition (#1314) on the corpus's largest document, 1,000 pages: its plan, its sheets, four pages on each, and
/// the same pages extracted, which copies them without drawing them. <c>ImpositionMemoryTests</c> holds what a write retains; this measures
/// its time and what it allocates.
/// </summary>
[MemoryDiagnoser]
public class ImpositionBenchmarks
{
    private readonly PdfImposer _imposer = new(options => options.AsGrid(2, 2));
    private PdfDocument _document = null!;
    private IPdfImpositionPlan _plan = null!;
    private PdfPageIndex[] _pages = null!;

    [GlobalSetup]
    public void Setup()
    {
        _document = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));
        _plan = _imposer.Analyze(_document);
        _pages = [.. Enumerable.Range(0, _document.Pages.Count).Select(page => (PdfPageIndex)page)];
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    [Benchmark(Baseline = true)]
    public long ExtractEveryPage() => _document.Pages.Extract(Stream.Null, _pages).BytesWritten;

    [Benchmark]
    public int Analyze() => _imposer.Analyze(_document).Sheets.Count;

    [Benchmark]
    public int ImposeFourPagesASheet() => _imposer.Write(_plan, Stream.Null).Entries.Count;
}
