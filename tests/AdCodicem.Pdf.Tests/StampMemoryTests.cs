using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a save of marks and of page geometry holds follows the heaviest page. In the <see cref="TimingCollection"/>: it measures the heap of the whole process.</summary>
[Collection(TimingCollection.Name)]
public sealed class StampMemoryTests
{
    /// <summary>What the save may hold at a checkpoint over what it held after a tenth of it, on the journal's 1,000 pages: some numbers for each page.</summary>
    private const long Held = 1024 * 1024;

    [Theory]
    [InlineData("watermark")]
    [InlineData("footer")]
    [InlineData("drawing")]
    [InlineData("faded drawing")]
    [InlineData("code")]
    [InlineData("code of each page")]
    [InlineData("letterhead")]
    [InlineData("fitted")]
    public void Marking_or_fitting_a_thousand_pages_holds_memory_flat(string edit)
    {
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Corpus.PathOf("documents/stress/reportlab-journal-1000-pages.pdf"));
        using var letterhead = new PdfReader().Open(Corpus.PathOf("documents/report/chromium-letterhead-fr.pdf"));
        var stamper = new PdfStamper();

        switch (edit)
        {
            case "watermark":
                stamper.Stamp(document, PdfStamp.Watermark("COPY"));
                break;
            case "footer":
                stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("Page {page} of {pages}")).Build());
                break;
            case "drawing" or "faded drawing":
                // As many shapes as a small code has, others on each page.
                stamper.Stamp(document, PdfStamp.CreateBuilder().Faded(edit == "drawing" ? 1 : 0.5).Drawing(60, 60, (canvas, page) =>
                {
                    for (var i = 0; i < 200; i++)
                    {
                        _ = canvas.Content.Rectangle(i % 20 * 3, i / 20 * 3, 1 + ((page.Number + i) % 3), 3);
                    }

                    _ = canvas.Content.Fill();
                }).Build());
                break;
            case "code":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Barcode(Pdf417.Create("CASE-24-118"), 90).Build());
                break;
            case "code of each page":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Barcode(page => Pdf417.Create($"CASE-24-118 {page.Number}"), 90, 60).Build());
                break;
            case "letterhead":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().Build());
                break;
            default:
                document.Pages.FitTo(PdfPageSize.A4);
                break;
        }

        var options = new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite };
        using var measured = new CheckpointStream(long.MaxValue, []);
        _ = document.Save(measured, options, cancellationToken: token);
        var length = measured.Length;
        using var output = new CheckpointStream(length, [10, 25, 50, 75, 90, 100]);

        _ = document.Save(output, options, cancellationToken: token);

        TestContext.Current.TestOutputHelper?.WriteLine($"{length:N0} B written; the retained heap at each checkpoint: {string.Join(", ", output.Checkpoints.Select(held => $"{held:N0}"))}.");
        (output.Checkpoints.Max() - output.Checkpoints[0]).Should().BeLessThan(Held);
    }
}
