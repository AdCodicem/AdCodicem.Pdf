using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures M07's split of the corpus's largest document, the journal of a thousand pages, into parts of a page, of ten and
/// of a hundred: what a part costs beyond its own pages is what the first has over the last. Against it, the same parts taken
/// one by one with <c>Extract</c>, which reads every page of the document for each.
/// </summary>
[MemoryDiagnoser]
public class SplitBenchmarks
{
    private PdfDocument _document = null!;
    private PdfSplitter _splitter = null!;
    private IPdfSplitPlan _plan = null!;

    [Params(1, 10, 100)]
    public int PagesPerPart { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _document = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));
        _splitter = new PdfSplitter(new PdfSplitOptions { Strategy = PdfSplitStrategy.ByPageCount(PagesPerPart) });
        _plan = _splitter.Analyze(_document);
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    [Benchmark(Baseline = true)]
    public long ExtractEachPart()
    {
        var written = 0L;

        foreach (var part in _plan.Parts)
        {
            written += _document.Pages.Extract(Stream.Null, [.. part.Pages]).BytesWritten;
        }

        return written;
    }

    [Benchmark]
    public int Split() => _splitter.Write(_plan, PdfSplitOutput.To(_ => Stream.Null)).Parts.Count;
}
