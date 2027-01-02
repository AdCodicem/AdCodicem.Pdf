using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Real documents, made as long as they are ever met, and what the engine holds of them as it writes them. They are measured alone: the memory counted is the process's.</summary>
[Collection(nameof(HeldMemoryTests))]
public class CorpusHtmlTests(ITestOutputHelper output)
{
    /// <summary>The pages each part of the report takes.</summary>
    private const int PagesEach = 6;

    private const int Parts = 167;

    /// <summary>A header that takes the title of each part, which runs, and the number of each page.</summary>
    private const string Margins = "<style>@page { @top-left { content: element(title) } @top-right { content: string(title) } @bottom-right { content: counter(page) } } h2 { string-set: title content() } h2::before { content: 'H'; position: running(title) }</style>";

    /// <summary>The pages what is held is looked at on, the last one short of the end.</summary>
    private static readonly int[] s_places = [10, 100, 500, 995];

    /// <summary>What is held at 10, 100, 500 and 1,000 pages, past what was before. A page of the parsed document takes some twenty kilobytes, which those written have let go of.</summary>
    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "")]
    [InlineData(true, Margins)]
    [InlineData(false, Margins)]
    public async Task Generating_a_thousand_pages_holds_memory_flat(bool inSections, string margins)
    {
        const long Budget = 4_000_000;
        const long Growth = 500_000;
        var report = LongReport.Read();
        HtmlSource source = inSections ? HtmlSource.FromSections(report.Head + margins, report.Parts(Parts)) : HtmlSource.FromText(report.Whole(Parts).Replace("</head>", margins + "</head>", StringComparison.Ordinal));

        // Each page takes as much of the file as another, near enough, and the same render gives the same file.
        var length = (await RenderAsync(source, new HeldStream())).Length;
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var held = (await RenderAsync(source, new HeldStream([.. s_places.Select(page => length * page / (PagesEach * Parts))]))).Held.Select(bytes => bytes - before).ToList();
        GC.KeepAlive(source);
        output.WriteLine(string.Join(", ", held));

        held.Should().HaveCount(4);
        held[3].Should().BeLessThan(Budget);

        if (inSections)
        {
            held.Should().AllSatisfy(bytes => bytes.Should().BeLessThan(Budget));
            (held[3] - held[1]).Should().BeLessThan(Growth);
        }
        else
        {
            // What is not written yet is the document, which goes as its pages do.
            held[0].Should().BeLessThan(40_000_000);
            held[1].Should().BeLessThan(held[0]);
            held[2].Should().BeLessThan(held[0] * 3 / 4);
        }

        static async Task<HeldStream> RenderAsync(HtmlSource source, HeldStream stream)
        {
            var result = await new PdfRenderer().RenderAsync(source, stream, cancellationToken: TestContext.Current.CancellationToken);
            result.PageCount.Should().Be(PagesEach * Parts);

            return stream;
        }
    }
}
