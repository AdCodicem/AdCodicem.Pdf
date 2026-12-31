using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Pages whose geometry changed, drawn by MuPDF before and after, within the cross-engine threshold M09 fixes: at 150 dpi, at most 1 % of
/// the pixels differ, and no region of touching ones holds more than 144, a square of 2 mm.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public partial class MuPdfRenderRefereeTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    private const double MostDiffering = 0.01;
    private const int LargestRegion = 144;

    public static TheoryData<string> Turned => GeometryOutput.Turned;

    [Theory]
    [MemberData(nameof(Turned))]
    public async Task Flattening_rotation_changes_no_pixel(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var ours = GeometryOutput.Write(output, file, "flat-render", pages => pages.FlattenRotation());

        using (var written = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(ours, cancellationToken: TestContext.Current.CancellationToken))
        {
            written.Pages.Should().OnlyContain(page => page.Rotate == PdfPageRotation.None);
        }

        // qpdf's own flattening, a second implementation, is held to on the page's content: it turns a note no viewer turns.
        var qpdf = output.PathOf($"flat-qpdf-{file.Replace('/', '_')}");
        var (exitCode, _, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", "flatten", referee.Map(file), referee.Map(qpdf));
        exitCode.Should().Be(0, stderr);

        var pages = await CompareAsync(file, $"flat-{Path.GetFileName(file)}", (file, ours, 1, true), (qpdf, ours, 1, false));
        Differing(pages[0]).Should().BeEmpty($"{file} is shown as before");
        Differing(pages[1]).Should().BeEmpty($"{file} is shown as qpdf writes it");
    }

    [Fact]
    public async Task A_page_fitted_to_half_its_size_is_drawn_whole_its_gradients_with_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string File = "documents/report/chromium-activity-report-cover-fr.pdf";
        var fitted = GeometryOutput.Write(output, File, "fit-render", pages =>
            pages.FitTo(new PdfPageSize(pages[(PdfPageIndex)0].MediaBox.Width / 2, pages[(PdfPageIndex)0].MediaBox.Height / 2)));

        var pages = await CompareAsync(File, "fit", (File, fitted, 0.5, true));
        Differing(pages[0]).Should().BeEmpty();
        pages[0].Should().OnlyContain(page => !page.Blank);
    }

    /// <summary>The comparison tells pages apart: a page turned by a half is not the page.</summary>
    [Fact]
    public async Task A_page_turned_is_told_from_the_page()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string File = "documents/report/chromium-activity-report-cover-fr.pdf";
        var turned = GeometryOutput.Write(output, File, "turned-render", pages => pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise180));

        Differing((await CompareAsync(File, "turned", (File, turned, 1, true)))[0]).Should().ContainSingle();
    }

    private async Task<Difference[][]> CompareAsync(string file, string name, params (string Before, string After, double Scale, bool Annotated)[] pairs)
    {
        var list = output.PathOf($"compare-{name}.txt");
        await File.WriteAllLinesAsync(
            list, pairs.Select(pair => GeometryOutput.Line($"{referee.Map(pair.Before)}\t{referee.Map(pair.After)}\t{pair.Scale}\t{(pair.Annotated ? 1 : 0)}")), TestContext.Current.CancellationToken);
        var stdout = await PyMuPdfReferee.AskAsync(referee, file, ["layout", referee.Map(file)], ["compare", referee.Map(list)]);
        var compared = JsonSerializer.Deserialize<Difference[]?[]>(stdout, JsonSerializerOptions.Web)!;
        compared.Should().NotContainNulls("the pages are as many, of the same size");
        return compared!;
    }

    private static List<string> Differing(Difference[] pages) =>
        [.. pages.Index().Where(page => page.Item.Share > MostDiffering || page.Item.Region > LargestRegion).Select(page => GeometryOutput.Line($"page {page.Index}: {page.Item.Share:P2}, {page.Item.Region} pixels together"))];

    private sealed record Difference(double Share, int Region, bool Blank);
}
