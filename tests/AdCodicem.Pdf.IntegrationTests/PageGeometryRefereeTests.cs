using System.Text.Json;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M09's changes of geometry put to PyMuPDF: once pages are fitted to A4, or written as they are shown, every word, link, field and
/// area a highlight covers is where the page's own size, as MuPDF shows it, says it goes, within half a point.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PageGeometryRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>How far, in points, a word may be from where it goes.</summary>
    private const double Tolerance = 0.5;

    public static TheoryData<string> Fitted => GeometryOutput.Fitted;

    public static TheoryData<string> Turned => GeometryOutput.Turned;

    [Theory]
    [MemberData(nameof(Fitted))]
    public async Task Fitting_to_a4_moves_words_links_and_fields_together(string file)
    {
        var (before, after) = await LayoutsAsync(file, GeometryOutput.Write(output, file, "fit-pymupdf", pages => pages.FitTo(PdfPageSize.A4)));

        after.Should().OnlyContain(page => GeometryOutput.IsA4(page.Size[0], page.Size[1]));
        Misplaced(before, after).Should().BeEmpty(file);
    }

    [Theory]
    [MemberData(nameof(Turned))]
    public async Task Pages_written_as_they_are_shown_keep_words_links_and_fields_in_place(string file)
    {
        // An update, where the rendering referee is given a rewrite.
        var (before, after) = await LayoutsAsync(file, GeometryOutput.Write(output, file, "flat-pymupdf", pages => pages.FlattenRotation(), PdfSaveMode.Incremental));

        after.SelectMany(page => page.Size).Should().Equal(before.SelectMany(page => page.Size), (now, was) => Math.Abs(now - was) < 0.01);
        Misplaced(before, after).Should().BeEmpty(file);
    }

    /// <summary>The converter gives its links the NoRotate flag, which MuPDF ignores: each stays on its text (#1383).</summary>
    [Fact]
    public async Task Links_that_ask_to_stay_upright_keep_their_text_on_pages_written_as_they_are_shown()
    {
        const string File = "vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf";
        var turned = GeometryOutput.Write(output, File, "turned-pymupdf", Turn);
        var flat = GeometryOutput.Write(output, File, "turned-flat-pymupdf", pages =>
        {
            Turn(pages);
            pages.FlattenRotation();
        });

        var (before, after) = await LayoutsAsync(File, flat, turned);

        before.Sum(page => page.Links.Length).Should().Be(55);
        Misplaced(before, after).Should().BeEmpty();

        static void Turn(IPdfPageCollection pages)
        {
            for (var index = 0; index < pages.Count; index++)
            {
                pages.Rotate(PdfPageIndex.Create(index), PdfPageRotation.Clockwise90);
            }
        }
    }

    /// <summary>Gives the layouts of <paramref name="from"/>, <paramref name="file"/> itself where none is given, and of what was written from it.</summary>
    private async Task<(Layout[] Before, Layout[] After)> LayoutsAsync(string file, string written, string? from = null)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var stdout = await PyMuPdfReferee.AskAsync(referee, file, ["layout", referee.Map(file)], ["layout", referee.Map(from ?? file), referee.Map(written)]);
        var documents = JsonSerializer.Deserialize<Layout[][]>(stdout, JsonSerializerOptions.Web)!;
        return (documents[0], documents[1]);
    }

    private static List<string> Misplaced(Layout[] before, Layout[] after)
    {
        after.Should().HaveSameCount(before);
        var faults = new List<string>();

        for (var page = 0; page < before.Length; page++)
        {
            var (from, to) = (before[page], after[page]);
            var place = GeometryOutput.Placement(from.Size[0], from.Size[1], to.Size[0], to.Size[1]);

            if (!from.Words.Select(word => word.Text).SequenceEqual(to.Words.Select(word => word.Text)))
            {
                faults.Add(GeometryOutput.Line($"page {page}: {from.Words.Length} words, then {to.Words.Length} or others"));
                continue;
            }

            Compare("word", [.. from.Words.Select(word => word.Box)], [.. to.Words.Select(word => word.Box)]);
            Compare("link", from.Links, to.Links);
            Compare("field", from.Fields, to.Fields);
            Compare("marked area", from.Areas, to.Areas);

            void Compare(string what, double[][] boxes, double[][] moved)
            {
                if (boxes.Length != moved.Length)
                {
                    faults.Add(GeometryOutput.Line($"page {page}: {boxes.Length} {what}s, then {moved.Length}"));
                    return;
                }

                foreach (var (box, now) in boxes.Zip(moved))
                {
                    var (left, top) = place(box[0], box[1]);
                    var (right, bottom) = place(box[2], box[3]);

                    if (now.Zip([left, top, right, bottom]).Any(pair => Math.Abs(pair.First - pair.Second) > Tolerance))
                    {
                        faults.Add(GeometryOutput.Line($"page {page}: a {what} at {now[0]}, {now[1]} rather than {left}, {top}"));
                    }
                }
            }
        }

        return faults;
    }

    private sealed record Layout(double[] Size, Word[] Words, double[][] Links, double[][] Fields, double[][] Areas);

    private sealed record Word(string Text, double[] Box);
}
