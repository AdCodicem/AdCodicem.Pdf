using System.Net;
using System.Text;
using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The longest document of the remote corpus, set again by the engine. It is measured alone: the memory counted is the process's.</summary>
/// <remarks>It has a container of its own, for the one document that is not on every machine.</remarks>
[Collection(nameof(CorpusHtmlTests))]
[CollectionDefinition(nameof(CorpusHtmlTests), DisableParallelization = true)]
public class CorpusHtmlTests(RefereeOutput output, ITestOutputHelper log)
{
    private const string UsCode = "remote/govinfo/us-code-2023-title42.pdf";

    /// <summary>Each page of the code is a section, whose paragraphs are the lines <c>pdftotext</c> leaves between two that are empty. What is held does not follow how many came before.</summary>
    [Fact]
    public async Task The_us_code_sets_in_flat_memory()
    {
        const long Budget = 16_000_000;
        const long Growth = 2_000_000;
        Assert.SkipUnless(Corpus.Paths.Contains(UsCode), $"{UsCode} is a remote document this machine did not fetch");
        await using var referee = new RefereeContainer(output);
        await referee.InitializeAsync();
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // Read from a file, a page at a time: a text of a hundred megabytes, and the buffers it was made in, would be counted with what the engine holds.
        var text = output.PathOf("us-code.txt");
        var (exitCode, _, errors) = await referee.RunAsync("pdftotext", "-enc", "UTF-8", referee.Map(Corpus.PathOf(UsCode)), referee.Map(text));
        exitCode.Should().Be(0, errors);
        var source = HtmlSource.FromSections("<!DOCTYPE html><html lang=en><title>United States Code, title 42</title><style>p { margin: 0 0 6pt } body { font: 9pt serif }</style>", PagesIn(text).Select(SectionOf));

        var whole = new HeldStream();
        var pages = (await new PdfRenderer().RenderAsync(source, whole, cancellationToken: TestContext.Current.CancellationToken)).PageCount;
        pages.Should().BeGreaterThan(9_000);

        var before = GC.GetTotalMemory(forceFullCollection: true);
        var measured = new HeldStream(whole.Length * 1_000 / pages, whole.Length * 9_000 / pages);
        await new PdfRenderer().RenderAsync(source, measured, cancellationToken: TestContext.Current.CancellationToken);

        var held = measured.Held.Select(bytes => bytes - before).ToList();
        log.WriteLine($"{pages} pages; held at 1,000 and 9,000: {string.Join(", ", held)}");
        held.Should().HaveCount(2).And.AllSatisfy(bytes => bytes.Should().BeLessThan(Budget));
        (held[1] - held[0]).Should().BeLessThan(Growth);
    }

    /// <summary>Gives the text of each page, which a form feed ends.</summary>
    private static IEnumerable<string> PagesIn(string path)
    {
        var page = new StringBuilder();

        foreach (var line in File.ReadLines(path))
        {
            var start = 0;

            for (var end = line.IndexOf('\f', StringComparison.Ordinal); end >= 0; end = line.IndexOf('\f', start))
            {
                yield return page.Append(line, start, end - start).ToString();
                page.Clear();
                start = end + 1;
            }

            page.Append(line, start, line.Length - start).Append('\n');
        }
    }

    /// <summary>Starts each on a page, so that the document has as many as the code.</summary>
    private static string SectionOf(string page) => string.Concat(page.Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select((paragraph, index) =>
        $"<p{(index == 0 ? " style='break-before: page'" : string.Empty)}>{WebUtility.HtmlEncode(paragraph)}</p>"));
}
