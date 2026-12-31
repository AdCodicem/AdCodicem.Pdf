using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document generated holds its heaviest page, whatever the number of its pages. Alone, since the heap of the whole process is what is measured.</summary>
[Collection(TimingCollection.Name)]
public sealed class GenerationMemoryTests
{
    /// <summary>
    /// How much the retained heap may grow from 10 pages to 1,000: 20 KB on 2026-12-29, the number and the offset kept of each
    /// object written, in lists that double. The pages repeat one text: what a font keeps of each character drawn does not grow here.
    /// </summary>
    private const long Flatness = 40 * 1024;

    /// <summary>How many documents are generated before one that grew too much is believed.</summary>
    private const int Attempts = 3;

    /// <summary>The most the document may hold at any checkpoint: 50 KB on 2026-12-29.</summary>
    private const long Ceiling = 128 * 1024;

    /// <summary>
    /// The most a document that embeds the font it draws with may hold at any checkpoint: 1,042 KB on 2026-12-29. The font's program,
    /// open until the document is finished, is 411 KB of it, and the parts of a page's text, whose memory is kept for the next page, some 500 KB.
    /// </summary>
    private const long EmbeddingCeiling = 1536 * 1024;

    private static readonly string Text = string.Concat(Enumerable.Repeat("Les prestations réalisées au cours du mois sont facturées à l’échéance prévue au contrat. ", 60));
    private static readonly PdfRectangle Area = new(72, 72, 523, 770);

    [Fact]
    public void Generating_a_thousand_pages_holds_memory_flat() =>
        ShouldHoldFlat(new PdfGenerator(), PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.TimesRoman).OfSize(9).Build(), Ceiling);

    [Fact]
    public void Generating_a_thousand_pages_with_a_font_embedded_holds_memory_flat() =>
        ShouldHoldFlat(new PdfGenerator(PdfGenerationOptions.Default, new PdfFontRegistry()), PdfTextStyle.CreateBuilder().InFamily(PdfFontFamily.SansSerif).OfSize(9).Build(), EmbeddingCeiling);

    /// <summary>A caller may keep a document it disposed of, and what it drew on: neither keeps what the page and the stream's share grew to.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_document_disposed_of_keeps_nothing_it_grew_to(bool isUnderWay)
    {
        const int Rectangles = 200_000;
        var token = TestContext.Current.CancellationToken;
        var given = new TaskCompletionSource();
        var document = new PdfGenerator(options => options.StoreUncompressed()).Begin(new Waiting(given.Task));
        var before = CheckpointStream.Retained();
        var content = document.AddPage(PdfPageSize.A4).Content;

        for (var i = 0; i < Rectangles; i++)
        {
            content.Rectangle(i, 0, 1, 1);
        }

        content.Fill();
        var held = CheckpointStream.Retained();
        var pending = isUnderWay ? document.AddPageAsync(PdfPageSize.A4, token).AsTask() : null;

        document.Dispose();
        given.SetResult();

        if (pending is not null)
        {
            await FluentActions.Awaiting(() => pending).Should().ThrowAsync<ObjectDisposedException>();
        }

        var left = CheckpointStream.Retained();
        (left - before).Should().BeLessThan(Rectangles);
        (held - left).Should().BeGreaterThan(10 * Rectangles, "the page was held until then: a fall of the process's memory can only add to it (#307)");
        GC.KeepAlive(document);
        GC.KeepAlive(content);
    }

    private static void ShouldHoldFlat(PdfGenerator generator, PdfTextStyle style, long ceiling)
    {
        _ = Generate(generator, 20, style);
        var growth = long.MaxValue;

        // The other threads of the process take or give back 8 KB at a time between two measures, three times over on a loaded machine: they can add
        // to one document's growth, where what a document keeps is in the growth of each.
        for (var attempt = 0; attempt < Attempts && growth >= Flatness; attempt++)
        {
            var before = CheckpointStream.Retained();
            var retained = Generate(generator, 1000, style);

            retained.Should().HaveCount(3, "the document passed 10, 100 and 1,000 pages");
            retained.Should().AllSatisfy(held => (held - before).Should().BeLessThan(ceiling));
            growth = long.Min(growth, retained[2] - retained[0]);
        }

        growth.Should().BeLessThan(Flatness);
    }

    /// <summary>Generates a document; gives the heap retained once 10, 100 and 1,000 pages are drawn.</summary>
    private static List<long> Generate(PdfGenerator generator, int pages, PdfTextStyle style)
    {
        var retained = new List<long>();
        var document = generator.Begin(Stream.Null);

        for (var number = 1; number <= pages; number++)
        {
            var page = document.AddPage(PdfPageSize.A4);
            page.DrawText($"Page {number}", 72, 790, style);
            page.DrawText(Text, Area, style).Remaining.Length.Should().Be(0);

            if (number is 10 or 100 or 1000)
            {
                retained.Add(CheckpointStream.Retained());
            }
        }

        document.Finish().Diagnostics.Should().NotContain(said => said.Diagnostic.Code == PdfDiagnosticCode.TextCodePointNotCovered);
        return retained;
    }

    /// <summary>A stream that takes what it is given once <paramref name="turn"/> comes, and keeps none of it.</summary>
    private sealed class Waiting(Task turn) : MemoryStream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) => await turn;
    }
}
