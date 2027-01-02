using System.Text.Json;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The paged report of the corpus rendered: what each page shows in its margins is what WeasyPrint shows there in the corpus's rendering of the same source,
/// which <see cref="WeasyPrintRefereeTests"/> holds to WeasyPrint itself; MuPDF reads the two, and pikepdf says what the pages are.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusPagedMediaTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const string Report = "documents/report/weasyprint-paged-report-fr.pdf";

    /// <summary>How many pages come before those a table is on: the two tables are laid out as blocks until there is a layout of tables, over more pages than they need.</summary>
    private const int BeforeTables = 13;

    /// <summary>The margins at the top and at the foot of the sheets hold no text of the document within these, in points.</summary>
    private const double Top = 60, Foot = 50;

    [Fact]
    public async Task Running_headers_follow_the_section()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = await RenderAsync("running-headers");

        var stdout = await PyMuPdfReferee.AskAsync(referee, Report, ["layout", referee.Map(Report)], ["layout", referee.Map(path), referee.Map(Report)]);
        var documents = JsonSerializer.Deserialize<Layout[][]>(stdout, JsonSerializerOptions.Web)!;
        var (ours, expected) = (documents[0], documents[1]);

        // How many pages there are is not known where the margins are laid out: its place is empty until the late counters fill it.
        ours[..BeforeTables].Select((page, index) => MarginsOf(page, index)).Should().Equal(expected[..BeforeTables].Select((page, index) => MarginsOf(page, index)));
        MarginsOf(ours[^1], ours.Length - 1).Should().Be(MarginsOf(expected[^1], expected.Length - 1).Replace($"page {expected.Length}", $"page {ours.Length}", StringComparison.Ordinal));
        ours[BeforeTables..^1].Select((page, index) => MarginsOf(page, index + BeforeTables)).Should().AllSatisfy(
            margins => margins.Should().StartWith("Annexe A – Tableau des mesures Établissement public Codicem — annexes | page "));
    }

    /// <summary>The header is an artifact of pagination on each page, as is the foot, and what runs is one form for all the pages it is alike on.</summary>
    [Fact]
    public async Task Named_pages_and_groups_are_honored()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var (pages, warnings) = await new PikepdfReferee(referee).ArtifactsAsync(await RenderAsync("named-pages"));

        warnings.Should().BeEmpty();
        var (portrait, landscape) = (pages.Take(11).ToList(), pages.Skip(11).ToList());
        portrait.Should().AllSatisfy(page => (Math.Round(page.Box[2]), Math.Round(page.Box[3]), page.Rotate).Should().Be((595, 842, 0)));
        landscape.Should().AllSatisfy(page => (Math.Round(page.Box[2]), Math.Round(page.Box[3]), page.Rotate).Should().Be((842, 595, 0)));
        pages.Should().AllSatisfy(page =>
        {
            page.Artifacts.Should().OnlyContain(artifact => artifact.Type == "/Pagination");
            page.Artifacts.Should().Contain(artifact => artifact.Subtype == "/Header" && artifact.Attached.Contains("/Top"));
            page.Artifacts.Should().Contain(artifact => artifact.Subtype == "/Footer" && artifact.Attached.Contains("/Bottom"));
        });

        // The two blank pages have no running element, and the annexes one of their own.
        var (first, annexes) = (FormsOf(portrait), FormsOf(landscape));
        first.Should().HaveCount(9);
        first.Distinct().Should().ContainSingle();
        annexes.Should().HaveCount(landscape.Count);
        annexes.Distinct().Should().ContainSingle().Which.Should().NotBe(first[0]);

        static List<int> FormsOf(List<PikepdfArtifactPage> some) => [.. some.SelectMany(page => page.Artifacts).SelectMany(artifact => artifact.Forms)];
    }

    /// <summary>What is on it is laid out on the sheet as its size has it, which is then turned.</summary>
    [Fact]
    public async Task A_page_is_turned_as_its_rule_says()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Html = "<!DOCTYPE html><style>@page { size: A5 } @page l { page-orientation: rotate-left } @page r { size: A4 landscape; page-orientation: rotate-right } div { page: l } p { page: r }</style>One<div>Two</div><p>Three</p>";
        var path = output.PathOf("paged-media-turned.pdf");

        await using (var stream = File.Create(path))
        {
            _ = await new PdfRenderer().RenderAsync(HtmlSource.FromText(Html), stream, cancellationToken: TestContext.Current.CancellationToken);
        }

        var (pages, warnings) = await new PikepdfReferee(referee).ArtifactsAsync(path);

        warnings.Should().BeEmpty();
        pages.Select(page => (Math.Round(page.Box[2]), Math.Round(page.Box[3]), page.Rotate)).Should().Equal((420, 595, 0), (420, 595, 270), (842, 595, 90));
    }

    private async Task<string> RenderAsync(string name)
    {
        var path = output.PathOf($"paged-media-{name}.pdf");
        await using var stream = File.Create(path);

        // The one font the corpus's rendering was made with.
        var fonts = new PdfFontRegistry(registry => registry.AddFont(TestFonts.PathOf(TestFonts.NotoSans)));
        _ = await new PdfRenderer(fonts).RenderAsync(HtmlSource.FromFile(Path.Combine(Corpus.Root, "sources", "paged-report-fr.html")), stream, cancellationToken: TestContext.Current.CancellationToken);

        return path;
    }

    /// <summary>Gives the words at the top and those at the foot of a page, from the left, but how many pages there are.</summary>
    private static string MarginsOf(Layout page, int index)
    {
        var (top, foot) = (WordsOf(word => word.Box[3] < Top), WordsOf(word => word.Box[1] > page.Size[1] - Foot));
        var end = foot.LastIndexOf(" sur", StringComparison.Ordinal);
        foot[..end].Should().EndWith($"page {index + 1}");

        return $"{top} | {foot[..end]}";

        string WordsOf(Func<Word, bool> isThere) => string.Join(' ', page.Words.Where(isThere).OrderBy(word => word.Box[0]).Select(word => word.Text));
    }

    private sealed record Layout(double[] Size, Word[] Words);

    private sealed record Word(string Text, double[] Box);
}
