using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what finding the resources a page uses costs an extraction (#1111), against the same extraction with every
/// resource kept: every page of a document extracted alone, which reads each page's content and nothing twice; and every page
/// of it into one document, where nothing the pages share is left out, so that the scan is all cost.
/// </summary>
/// <remarks>
/// The documents: forty pages that share one resource dictionary (FOP), three that share LibreOffice's, a thousand that each
/// give their own (ReportLab), whose content is most of what is read.
/// </remarks>
[MemoryDiagnoser]
public class PruningBenchmarks
{
    private PdfDocument _document = null!;
    private PdfPageIndex[] _all = null!;
    private PdfSaveOptions _options = null!;

    [Params("vendor/lu-legilux/fop22-legilux-memorial-seal-renewed-timestamps.pdf", "documents/report/libreoffice-report-fr.pdf", "documents/stress/reportlab-journal-1000-pages.pdf")]
    public string File { get; set; } = "";

    [Params(false, true)]
    public bool Prune { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _document = new PdfReader().Open(Path.Combine(Corpus.Root, File));
        _all = [.. Enumerable.Range(0, _document.Pages.Count).Select(page => (PdfPageIndex)page)];
        _options = new PdfSaveOptions { PruneResources = Prune, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
    }

    [GlobalCleanup]
    public void Cleanup() => _document.Dispose();

    /// <summary>Extracts at most forty pages, each alone; gives what they weigh together.</summary>
    [Benchmark]
    public long ExtractPagesAlone()
    {
        var written = 0L;

        foreach (var page in _all.AsSpan(0, Math.Min(_all.Length, 40)))
        {
            written += _document.Pages.Extract(Stream.Null, [page], _options).BytesWritten;
        }

        return written;
    }

    [Benchmark]
    public long ExtractEveryPageTogether() => _document.Pages.Extract(Stream.Null, _all, _options).BytesWritten;
}
