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

        ours[..BeforeTables].Select((page, index) => MarginsOf(page, index, ours.Length)).Should().Equal(
            expected[..BeforeTables].Select((page, index) => MarginsOf(page, index, expected.Length).Replace($" sur {expected.Length}", $" sur {ours.Length}", StringComparison.Ordinal)));
        MarginsOf(ours[^1], ours.Length - 1, ours.Length).Should().Be(MarginsOf(expected[^1], expected.Length - 1, expected.Length).Replace($"page {expected.Length} sur {expected.Length}", $"page {ours.Length} sur {ours.Length}", StringComparison.Ordinal));
        ours[BeforeTables..^1].Select((page, index) => MarginsOf(page, index + BeforeTables, ours.Length)).Should().AllSatisfy(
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

        // How many pages there are is one form for all of them.
        FormsOf(pages, "/Footer").Should().HaveCount(pages.Count).And.Subject.Distinct().Should().ContainSingle();

        static List<int> FormsOf(IReadOnlyList<PikepdfArtifactPage> some, string subtype = "/Header") => [.. some.SelectMany(page => page.Artifacts).Where(artifact => artifact.Subtype == subtype).SelectMany(artifact => artifact.Forms)];
    }

    /// <summary>The number is drawn once the last page is, and is read in its place on each.</summary>
    [Fact]
    public async Task Page_totals_are_filled_late_in_one_pass()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        int[] counts = [1, 9, 10, 99, 100, 999, 1_000];
        List<string> asked = ["layout"];

        foreach (var count in counts)
        {
            var html = $"<!DOCTYPE html><style>@page {{ @bottom-right {{ font-family: 'Noto Sans'; content: 'page ' counter(page) ' sur ' counter(pages) }} }} p {{ font-family: 'Noto Sans' }} p + p {{ break-before: page }}</style>{string.Concat(Enumerable.Repeat("<p>Texte", count))}";
            var (path, result) = await RenderAsync($"totals-{count}", html);

            (result.PageCount, result.LayoutPasses, result.Report.IsEmpty).Should().Be((count, 1, true));
            asked.Add(referee.Map(path));
        }

        var documents = JsonSerializer.Deserialize<Layout[][]>(await PyMuPdfReferee.AskAsync(referee, Report, ["layout", referee.Map(Report)], [.. asked]), JsonSerializerOptions.Web)!;

        foreach (var (pages, count) in documents.Zip(counts))
        {
            pages.Select(TextOf).Should().Equal(Enumerable.Range(1, count).Select(page => $"Texte page {page} sur {count}"));
        }
    }

    /// <summary>Two invoices in one document, each numbered on its own, as a run of them is.</summary>
    [Fact]
    public async Task Each_invoice_of_a_document_has_its_own_number_of_pages()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        int[] invoices = [2, 11];
        const string Style = "<style>@page { @bottom-right { font-family: 'Noto Sans'; content: 'page ' counter(page) ' sur ' counter(-adcp-group-pages) } } @page :nth(1 of invoice) { counter-reset: page } p { font-family: 'Noto Sans' } p + p { break-before: page } .invoice { page: invoice; break-before: page }</style>";
        var (path, result) = await RenderAsync("invoices", $"<!DOCTYPE html>{Style}{string.Concat(invoices.Select(pages => $"<div class=invoice>{string.Concat(Enumerable.Repeat("<p>Facture", pages))}</div>"))}");

        var shown = JsonSerializer.Deserialize<Layout[][]>(await PyMuPdfReferee.AskAsync(referee, Report, ["layout", referee.Map(Report)], ["layout", referee.Map(path)]), JsonSerializerOptions.Web)!.Single();

        (result.LayoutPasses, result.Report.IsEmpty).Should().Be((1, true));
        shown.Select(TextOf).Should().Equal(invoices.SelectMany(pages => Enumerable.Range(1, pages).Select(page => $"Facture page {page} sur {pages}")));
    }

    /// <summary>Two digits take more pages than one, in a text that has them often enough: the third time is the one that changes nothing.</summary>
    [Fact]
    public async Task A_text_that_grows_with_the_number_of_pages_settles_in_the_third_pass()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var html = $"<!DOCTYPE html><style>@page {{ size: 300px 300px; margin: 50px }} body {{ margin: 0; font: 20px/40px 'Noto Sans' }} span::before {{ content: counter(pages) ' ' }}</style><p>{string.Concat(Enumerable.Repeat("<span></span>", 600))}";
        var (path, result) = await RenderAsync("growing", html);

        var pages = JsonSerializer.Deserialize<Layout[][]>(await PyMuPdfReferee.AskAsync(referee, Report, ["layout", referee.Map(Report)], ["layout", referee.Map(path)]), JsonSerializerOptions.Web)!.Single();

        (result.LayoutPasses, result.Report.IsEmpty).Should().Be((3, true));
        pages.SelectMany(page => page.Words).Select(word => word.Text).Should().HaveCount(600).And.AllBe($"{pages.Length}");
    }

    /// <summary>What is on it is laid out on the sheet as its size has it, which is then turned.</summary>
    [Fact]
    public async Task A_page_is_turned_as_its_rule_says()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Html = "<!DOCTYPE html><style>@page { size: A5 } @page l { page-orientation: rotate-left } @page r { size: A4 landscape; page-orientation: rotate-right } div { page: l } p { page: r }</style>One<div>Two</div><p>Three</p>";
        var (path, _) = await RenderAsync("turned", Html);

        var (pages, warnings) = await new PikepdfReferee(referee).ArtifactsAsync(path);

        warnings.Should().BeEmpty();
        pages.Select(page => (Math.Round(page.Box[2]), Math.Round(page.Box[3]), page.Rotate)).Should().Equal((420, 595, 0), (420, 595, 270), (842, 595, 90));
    }

    private static string TextOf(Layout page) => string.Join(' ', page.Words.OrderBy(word => word.Box[1]).ThenBy(word => word.Box[0]).Select(word => word.Text));

    private Task<string> RenderAsync(string name) => PathOf(RenderAsync(name, HtmlSource.FromFile(Path.Combine(Corpus.Root, "sources", "paged-report-fr.html"))));

    private static async Task<string> PathOf(Task<(string Path, PdfRenderResult Result)> rendered) => (await rendered).Path;

    private Task<(string Path, PdfRenderResult Result)> RenderAsync(string name, string html) => RenderAsync(name, HtmlSource.FromText(html));

    private async Task<(string Path, PdfRenderResult Result)> RenderAsync(string name, HtmlSource source)
    {
        var path = output.PathOf($"paged-media-{name}.pdf");
        await using var stream = File.Create(path);

        // The one font the corpus's rendering was made with.
        var fonts = new PdfFontRegistry(registry => registry.AddFont(TestFonts.PathOf(TestFonts.NotoSans)));
        var result = await new PdfRenderer(fonts).RenderAsync(source, stream, cancellationToken: TestContext.Current.CancellationToken);

        return (path, result);
    }

    /// <summary>Gives the words at the top and those at the foot of a page, from the left.</summary>
    private static string MarginsOf(Layout page, int index, int count)
    {
        var (top, foot) = (WordsOf(word => word.Box[3] < Top), WordsOf(word => word.Box[1] > page.Size[1] - Foot));
        foot.Should().EndWith($"page {index + 1} sur {count}");

        return $"{top} | {foot}";

        string WordsOf(Func<Word, bool> isThere) => string.Join(' ', page.Words.Where(isThere).OrderBy(word => word.Box[0]).Select(word => word.Text));
    }

    private sealed record Layout(double[] Size, Word[] Words);

    private sealed record Word(string Text, double[] Box);
}
