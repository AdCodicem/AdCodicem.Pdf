using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures the pages a stamp draws of other documents (#1320) on the corpus's largest document, 1,000 pages, rewritten: a letterhead under every
/// page, written once, and a page of its own on each, which is brought by itself; the same document rewritten without either is the baseline.
/// </summary>
[MemoryDiagnoser]
public class StampPageBenchmarks
{
    private static readonly string s_journal = Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf");
    private readonly PdfStamper _stamper = new();
    private readonly PdfSaveOptions _saving = new() { Mode = PdfSaveMode.FullRewrite };
    private PdfDocument _letterhead = null!;
    private PdfDocument _other = null!;

    [GlobalSetup]
    public void Setup()
    {
        _letterhead = new PdfReader().Open(Path.Combine(Corpus.Root, "documents", "report", "chromium-letterhead-fr.pdf"));
        _other = new PdfReader().Open(s_journal);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _letterhead.Dispose();
        _other.Dispose();
    }

    [Benchmark(Baseline = true)]
    public long Rewrite() => Saved(static _ => { });

    [Benchmark]
    public long LetterheadUnderEveryPage() => Saved(document => _stamper.Stamp(document, PdfStamp.CreateBuilder().Page(_letterhead).Under().Build()));

    [Benchmark]
    public long APageOfItsOwnOnEachPage() => Saved(document =>
    {
        for (var page = 0; page < document.Pages.Count; page++)
        {
            _stamper.Stamp(document, PdfStamp.CreateBuilder().Page(_other, (PdfPageIndex)page).OnPages((PdfPageIndex)page).Build());
        }
    });

    private long Saved(Action<PdfDocument> edit)
    {
        using var document = new PdfReader().Open(s_journal);
        edit(document);
        return document.Save(Stream.Null, _saving).BytesWritten;
    }
}
