using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures M09's marks (#1322) on the corpus's largest document, 1,000 pages: its rewrite as it is, then with a footer on each page, with a
/// Bates number, and with both. <c>CorpusBatesTests</c> holds what a save retains; this measures its time and what it allocates.
/// </summary>
[MemoryDiagnoser]
public class StampBenchmarks
{
    private readonly PdfStamper _stamper = new();
    private readonly PdfHeaderFooter _footer = PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{page} / {pages}")).Build();
    private readonly PdfBatesNumbering _numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build();
    private readonly PdfReader _reader = new();
    private byte[] _file = null!;

    [GlobalSetup]
    public void Setup() => _file = File.ReadAllBytes(Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf"));

    [Benchmark(Baseline = true)]
    public long Rewrite() => Save(static (_, _) => { });

    [Benchmark]
    public long Footer() => Save(static (self, document) => self._stamper.Stamp(document, self._footer));

    [Benchmark]
    public long BatesNumbers() => Save(static (self, document) => _ = self._stamper.Number(document, self._numbering, PdfBatesNumber.First));

    [Benchmark]
    public long FooterAndBatesNumbers() => Save(static (self, document) =>
    {
        self._stamper.Stamp(document, self._footer);
        _ = self._stamper.Number(document, self._numbering, PdfBatesNumber.First);
    });

    private long Save(Action<StampBenchmarks, PdfDocument> mark)
    {
        using var document = _reader.Open(_file);
        mark(this, document);
        return document.Save(Stream.Null).BytesWritten;
    }
}
