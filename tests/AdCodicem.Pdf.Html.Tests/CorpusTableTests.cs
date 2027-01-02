using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Tables of real documents, made as long as they are ever met. They are measured alone: the memory counted is the process's.</summary>
[Collection(nameof(HeldMemoryTests))]
public class CorpusTableTests(ITestOutputHelper output)
{
    private const int Pages = 1000;

    /// <summary>The pages what is held is looked at on, the last one short of the end.</summary>
    private static readonly int[] s_places = [10, 100, 500, 995];

    /// <summary>The measures of a report, over and over: what is held is the rows that are not written yet, and what the columns come to.</summary>
    [Fact]
    public async Task A_thousand_page_table_holds_memory_flat()
    {
        var html = await File.ReadAllTextAsync(Path.Combine(Corpus.Root, "sources", "report-fr.html"), TestContext.Current.CancellationToken);
        var rows = Between("<tbody>", "</tbody>");
        var source = HtmlSource.FromSections(Between("<head>", "</head>"), Tables());

        var length = (await RenderAsync(new HeldStream())).Length;
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var held = (await RenderAsync(new HeldStream([.. s_places.Select(page => length * page / Pages)]))).Held.Select(bytes => bytes - before).ToList();
        output.WriteLine(string.Join(", ", held));

        held.Should().HaveCount(4);
        held[1].Should().BeLessThan(held[0]);
        held[2].Should().BeLessThan(held[0] * 3 / 4);
        held[3].Should().BeLessThan(4_000_000);

        IEnumerable<string> Tables()
        {
            yield return $"<table>{string.Concat(Enumerable.Repeat(rows, 2_664))}</table>";
        }

        string Between(string start, string end)
        {
            var from = html.IndexOf(start, StringComparison.Ordinal) + start.Length;
            return html[from..html.IndexOf(end, from, StringComparison.Ordinal)];
        }

        async Task<HeldStream> RenderAsync(HeldStream stream)
        {
            var result = await new PdfRenderer().RenderAsync(source, stream, cancellationToken: TestContext.Current.CancellationToken);
            result.PageCount.Should().Be(Pages);

            return stream;
        }
    }
}
