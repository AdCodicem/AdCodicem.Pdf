using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Documents split by bookmark, each part's outline read by pdf.js, its pages by qpdf and its text by pdftotext.</summary>
public partial class CorpusSplitTests
{
    private const string Word9 = "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf";
    private const string InDesign = "vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf";

    [Theory]
    [InlineData(Word9)]
    [InlineData(InDesign)]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf")]
    [InlineData("vendor/opf-format-corpus/pdfmaker7-powerpoint-va-cancer-database-course.pdf")]
    [InlineData("vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf")]
    [InlineData("vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf")]
    public async Task Splitting_by_top_level_bookmark_yields_one_part_per_exhibit(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var parts = Split(file, PdfSplitStrategy.ByOutline(), "outline");
        var answers = await new PdfJsReferee(viewer).AnswerAsync("outline", [Corpus.PathOf(file), .. parts.Select(part => part.Path)]);
        var exhibits = Exhibits(answers[0]);
        var firsts = exhibits.Select(exhibit => exhibit[0].Page!.Value).Distinct().Order().ToList();

        // The pages before the first bookmark, where there are some, are a part of their own.
        parts.Select(part => (int)part.Part.Pages[0]).Should().Equal(firsts[0] == 0 ? firsts : [0, .. firsts]);
        parts.SelectMany(part => part.Part.Pages).Select(page => (int)page).Should().Equal(Enumerable.Range(0, Corpus.Get(file).Expect.Pages!.Value));

        for (var at = 0; at < parts.Count; at++)
        {
            var (part, path) = parts[at];
            var pages = part.Pages.Select(page => (int)page).ToList();
            var expected = exhibits.Where(exhibit => pages.Contains(exhibit[0].Page!.Value)).SelectMany(exhibit => exhibit).Select(item => item with { Page = item.Page - pages[0], Uri = null }).ToList();
            var read = Exhibits(answers[at + 1]).SelectMany(exhibit => exhibit).ToList();
            read.Should().HaveCount(expected.Count, part.Title);

            foreach (var (item, own) in read.Zip(expected))
            {
                if (own.Page is { } page && (page < 0 || page >= pages.Count))
                {
                    var held = parts.Single(other => other.Part.Pages.Contains((PdfPageIndex)(page + pages[0]))).Part.FileName;
                    item.Uri.Should().StartWith(held + "#", "the bookmark leads to another part");
                    (item with { Uri = null, Page = page }).Should().Be(own);
                }
                else
                {
                    (item with { Uri = null }).Should().Be(own);
                }
            }

            var (_, count, _) = await referee.RunAsync("qpdf", "--show-npages", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}");
            count.Trim().Should().Be(pages.Count.ToString(CultureInfo.InvariantCulture));
            var (_, source, _) = await referee.RunAsync("pdftotext", "-f", Number(pages[0]), "-l", Number(pages[^1]), RefereeContainer.PathInContainer(file), "-");
            var (_, text, _) = await referee.RunAsync("pdftotext", $"{RefereeOutput.MountPoint}/{Path.GetFileName(path)}", "-");
            text.Should().Be(source, $"{part.Title} reads as the pages it was made of");
        }

        static string Number(int page) => (page + 1).ToString(CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(Word9, 1, 1, 0)]
    [InlineData(InDesign, 0, 1, 0)]
    [InlineData("vendor/fr-licence-ouverte/pdfmaker-acrobat-cerfa-12156-form.pdf", 0, 1, 1)]
    [InlineData("vendor/pdf-association/handwritten-utf16le-strings.pdf", 0, 1, 0)]
    public void Degenerate_outlines_split_predictably(string file, int front, int joined, int reordered)
    {
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var plan = new PdfSplitter(split => split.SplitByOutline()).Analyze(document, cancellationToken: TestContext.Current.CancellationToken);

        plan.Report.Count(PdfOperationCode.SplitFrontMatter).Should().Be(front);
        plan.Report.Count(PdfOperationCode.SplitBoundariesJoined).Should().Be(joined);
        plan.Report.Count(PdfOperationCode.SplitBoundariesReordered).Should().Be(reordered);
        plan.Parts.SelectMany(part => part.Pages).Select(page => (int)page).Should().Equal(Enumerable.Range(0, document.Pages.Count), "every page once, in order");
        plan.Parts.Should().OnlyContain(part => part.Pages.Count > 0);

        if (file == Word9)
        {
            plan.Parts[0].Pages.Should().HaveCount(2, "two pages come before the first bookmark");
            plan.Parts.Should().ContainSingle(part => part.Pages[0] == (PdfPageIndex)58);
        }
    }

    /// <summary>Gives the bookmarks pdf.js lists, each top one with those below it.</summary>
    private static List<List<Bookmark>> Exhibits(JsonElement answer)
    {
        var exhibits = new List<List<Bookmark>>();

        foreach (var item in answer.GetProperty("outline").EnumerateArray())
        {
            var bookmark = new Bookmark(
                item.GetProperty("title").GetString()!,
                item.GetProperty("depth").GetInt32(),
                item.GetProperty("page").ValueKind == JsonValueKind.Null ? null : item.GetProperty("page").GetInt32(),
                item.GetProperty("color").GetRawText(),
                item.GetProperty("open").ValueKind == JsonValueKind.True,
                item.GetProperty("uri").GetString());

            if (bookmark.Depth == 0)
            {
                exhibits.Add([]);
            }

            exhibits[^1].Add(bookmark);
        }

        return exhibits;
    }

    private sealed record Bookmark(string Title, int Depth, int? Page, string Color, bool Open, string? Uri);
}
