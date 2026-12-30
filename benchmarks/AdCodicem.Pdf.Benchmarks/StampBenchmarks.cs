using AdCodicem.Pdf.Documents;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures the marks and the page geometry of M09 on the corpus's largest document, 1,000 pages: a watermark, written once and drawn on every
/// page, a footer laid out on each, a drawing for each page, a Bates number, a footer with it, and every page fitted to A4, each in the save given; the same save with none
/// of them is the baseline.
/// <see cref="StampPageBenchmarks"/> measures the pages a stamp draws, and <see cref="ImpositionBenchmarks"/> imposition;
/// <c>StampMemoryTests</c> and <c>CorpusBatesTests</c> hold what these saves retain.
/// </summary>
[MemoryDiagnoser]
public class StampBenchmarks
{
    private static readonly string s_journal = Path.Combine(Corpus.Root, "documents", "stress", "reportlab-journal-1000-pages.pdf");
    private readonly PdfStamper _stamper = new();
    private readonly PdfStamp _watermark = PdfStamp.Watermark("COPY");
    private readonly PdfHeaderFooter _footer = PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("Page {page} of {pages}")).Build();
    private readonly PdfStamp _drawing = PdfStamp.CreateBuilder().Drawing(60, 60, DrawGrid).AtBottomRight().Build();
    private readonly PdfBatesNumbering _numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build();

    [Params(PdfSaveMode.FullRewrite, PdfSaveMode.Incremental)]
    public PdfSaveMode Mode { get; set; }

    [Benchmark(Baseline = true)]
    public long Save() => Saved(static document => document.SetInfo(new()));

    [Benchmark]
    public long Watermark() => Saved(document => _stamper.Stamp(document, _watermark));

    [Benchmark]
    public long Footer() => Saved(document => _stamper.Stamp(document, _footer));

    [Benchmark]
    public long DrawingForEachPage() => Saved(document => _stamper.Stamp(document, _drawing));

    [Benchmark]
    public long BatesNumbers() => Saved(document => _ = _stamper.Number(document, _numbering, PdfBatesNumber.First));

    [Benchmark]
    public long FooterAndBatesNumbers() => Saved(document =>
    {
        _stamper.Stamp(document, _footer);
        _ = _stamper.Number(document, _numbering, PdfBatesNumber.First);
    });

    [Benchmark]
    public long FitToA4() => Saved(static document => document.Pages.FitTo(PdfPageSize.A4));

    /// <summary>Two hundred rectangles, as a small code has, others on each page.</summary>
    private static void DrawGrid(IPdfCanvas canvas, PdfMarkPage page)
    {
        for (var i = 0; i < 200; i++)
        {
            _ = canvas.Content.Rectangle(i % 20 * 3, i / 20 * 3, 1 + ((page.Number + i) % 3), 3);
        }

        _ = canvas.Content.Fill();
    }

    private long Saved(Action<PdfDocument> edit)
    {
        using var document = new PdfReader().Open(s_journal);
        edit(document);
        return document.Save(Stream.Null, new PdfSaveOptions { Mode = Mode }).BytesWritten;
    }
}
