using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Pages both marked and given another geometry: the content moves, the marks are drawn on the page as it is then, in whatever order the calls came.</summary>
public sealed class StampedGeometryTests
{
    private static readonly PdfPageSize Target = new(200, 400);
    private static readonly PdfStamp Over = PdfStamp.CreateBuilder().Line("COPY").Build();
    private static readonly PdfStamp Under = PdfStamp.CreateBuilder().Line("COPY").Under().Build();
    private static readonly PdfStamper Stamper = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void The_content_moves_after_the_marks_under_it_and_before_the_states_it_restores(PdfSaveMode mode)
    {
        using var document = Open("/Contents 4 0 R", "Q Q 0 0 10 10 re f");
        Stamper.Stamp(document, Under);
        document.Pages.FitTo(Target);

        using var saved = Reopened(document, mode);
        var page = StampedPage.Of(saved);

        StampedPage.OperatorsOf(page.Prefix).Should().Be("q BDC q cm Do Q EMC cm q q");
        page.Prefix.Should().EndWith("\n2 0 0 2 0 0 cm\nq\nq\n");
        page.Suffix.Should().Be("\nQ\n");
    }

    [Fact]
    public void A_mark_is_placed_on_the_page_as_its_geometry_leaves_it_whatever_the_order_of_the_calls()
    {
        using var first = Open("/Contents 4 0 R", "0 0 10 10 re f");
        first.Pages.FitTo(Target);
        Stamper.Stamp(first, Over);
        using var second = Open("/Contents 4 0 R", "0 0 10 10 re f");
        Stamper.Stamp(second, Over);
        second.Pages.FitTo(Target);
        using var plain = Open("/Contents 4 0 R", "0 0 10 10 re f", "[0 0 200 400]");
        Stamper.Stamp(plain, Over);

        var bytes = Bytes(first);
        bytes.Should().Equal(Bytes(second));
        using var saved = new PdfReader().Open(bytes);
        using var reference = Reopened(plain);
        StampedPage.Of(saved).Suffix.Should().Be(StampedPage.Of(reference).Suffix, "the mark is where it is on a page that always had this size");
    }

    [Fact]
    public void Several_changes_are_one_matrix_before_the_content()
    {
        using var document = Open("/Contents 4 0 R", "0 0 10 10 re f");

        document.Pages.FitTo(Target);
        document.Pages.FitTo(new PdfPageSize(100, 200));
        document.Pages.FitTo(Target);

        using var saved = Reopened(document);
        StampedPage.Of(saved).Prefix.Should().Be("q\n2 0 0 2 0 0 cm\n");
    }

    [Fact]
    public void A_page_without_content_is_given_none_by_its_geometry()
    {
        using var document = Open("", "");
        document.Pages.FitTo(Target);

        using var saved = Reopened(document);
        saved.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Contents).Should().BeFalse();
        saved.Pages[(PdfPageIndex)0].MediaBox.Should().Be(new PdfRectangle(0, 0, 200, 400));
    }

    [Fact]
    public void A_page_without_content_is_given_its_marks_alone()
    {
        using var document = Open("", "");
        document.Pages.FitTo(Target);
        Stamper.Stamp(document, Over);

        using var saved = Reopened(document);
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("BDC q cm Do Q EMC");
    }

    [Fact]
    public void The_save_says_what_moved_content_left_open()
    {
        using var document = Open("/Contents 4 0 R", "q 0 0 10 10 re f");
        document.Pages.FitTo(Target);

        using var output = new MemoryStream();
        var entry = document.Save(output).Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ContentBalanced);
        entry.Message.Should().StartWith("The content of the page at index 0 restores 0 graphics states");
    }

    [Theory]
    [InlineData("/Artifact << /Type /Pagination /BBox [1 2 3 4] >> BDC EMC", true)]
    [InlineData("/Artifact << /Type /Pagination /BBox [1 2 3 4] >> BDC EMC (cut", true)]
    [InlineData("/Artifact << /Type /Pagination >> BDC EMC", false)]
    public void The_box_moved_content_gives_an_artifact_is_reported(string content, bool isReported)
    {
        using var document = Open("/Contents 4 0 R", content);
        document.Pages.FitTo(Target);

        BoxesOf(document).Should().HaveCount(isReported ? 1 : 0).And.OnlyContain(entry => entry.PageIndex == (PdfPageIndex)0);
    }

    [Fact]
    public void The_box_of_an_artifact_is_reported_for_the_change_that_moves_its_page_alone()
    {
        const string Boxed = "/Artifact << /BBox [1 2 3 4] >> BDC EMC";
        using var stamped = Open("/Contents 4 0 R", Boxed);
        Stamper.Stamp(stamped, Over);
        BoxesOf(stamped).Should().BeEmpty("the page stays where it was");

        using var larger = Open("/Contents 4 0 R", Boxed);
        larger.Pages.FitTo(new PdfPageSize(100, 300), fit => fit.OnlyShrink().AlignBottom());
        BoxesOf(larger).Should().BeEmpty("the page has room above it, and stays where it was");

        using var moved = Open("/Contents 4 0 R", Boxed);
        moved.Pages.FitTo(Target);
        using var saved = Reopened(moved);
        Stamper.Stamp(saved, Over);
        BoxesOf(saved).Should().BeEmpty("the save that moved it said so");
        saved.Pages.FitTo(new PdfPageSize(50, 100));
        BoxesOf(saved).Should().ContainSingle("it moves again");
        saved.Pages.FitTo(new PdfPageSize(100, 200));
        BoxesOf(saved).Should().BeEmpty("it is back where its content puts it");
    }

    [Theory]
    [InlineData(PageContentScan.MostOpen + 1, 1 << 30)]
    [InlineData(100, 1_000)]
    public void The_box_of_an_artifact_is_reported_where_what_the_content_leaves_open_is_past_a_bound(int open, int limit)
    {
        using var document = Open("/Contents 4 0 R", $"/Artifact << /BBox [1 2 3 4] >> BDC EMC {string.Concat(Enumerable.Repeat("q ", open))}", limit: limit);
        document.Pages.FitTo(Target);

        BoxesOf(document).Should().ContainSingle();
    }

    [Theory]
    [InlineData("/Artifact << /BBox [1 2 3 4] >> BDC EMC", "q Q", "q Q", 3)]
    [InlineData("q Q", "/Artifact << /BBox [1 2 3 4] >> BDC EMC", "q Q", 3)]
    [InlineData("q Q", "q Q", "/Artifact << /BBox [1 2 3 4] >> BDC EMC", 1)]
    [InlineData("/Artifact << /BBox [1 2", "3 4] >> BDC EMC", "q Q", 3, "the list is cut between the two")]
    [InlineData("/Artifact << /BBox [1 2 3 4] >>", "BDC EMC", "q Q", 3, "the operator comes in the next")]
    [InlineData("q Q", "q Q", "q Q", 0)]
    public void The_box_of_an_artifact_is_reported_for_each_page_whichever_of_its_streams_gives_it(string shared, string own, string last, int pages, string because = "")
    {
        // The first two pages name the stream they share beside one of their own; the third, the first page's two before another.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 100 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 8 0 R] >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Contents [6 0 R 7 0 R 9 0 R] >>")
            .Stream(6, "", shared)
            .Stream(7, "", own)
            .Stream(8, "", own)
            .Stream(9, "", last)
            .BuildClassic(1));
        document.Pages.FitTo(Target);

        BoxesOf(document).Select(entry => entry.PageIndex!.Value.Value).Should().Equal(Enumerable.Range(3 - pages, pages), because);
    }

    [Fact]
    public void A_copy_of_the_pages_that_would_lack_their_geometry_is_refused()
    {
        using var document = Open("/Contents 4 0 R", "0 0 10 10 re f");
        document.Pages.FitTo(Target);

        document.Invoking(source => source.ThrowIfMarked()).Should().Throw<InvalidOperationException>().WithMessage("*geometry changed*");
    }

    [Fact]
    public void Parts_with_nothing_in_common_draw_nothing()
    {
        var transform = PageTransform.None
            .Then(new PageMatrix(2, 0, 0, 2, 0, 0), new PdfRectangle(0, 0, 10, 10))
            .Then(PageMatrix.Identity, new PdfRectangle(40, 40, 60, 60));

        transform.Clip.Should().Be(new PdfRectangle(0, 0, 0, 0));
    }

    [Fact]
    public void A_part_is_kept_in_the_coordinates_of_the_content()
    {
        var doubled = new PageMatrix(2, 0, 0, 2, 0, 0);

        PageTransform.None.Then(doubled).Then(PageMatrix.Identity, new PdfRectangle(10, 10, 60, 60)).Clip.Should().Be(new PdfRectangle(5, 5, 30, 30));
        PageTransform.None.Then(doubled, new PdfRectangle(0, 0, 20, 20)).Then(PageMatrix.Identity, new PdfRectangle(10, 10, 60, 60)).Clip.Should().Be(new PdfRectangle(5, 5, 20, 20));
        PageTransform.None.Then(doubled, new PdfRectangle(0, 0, 20, 20)).Then(doubled).Should().Be(new PageTransform(new PageMatrix(4, 0, 0, 4, 0, 0), new PdfRectangle(0, 0, 20, 20)));
    }

    private static PdfDocument Open(string entries, string content, string box = "[0 0 100 200]", int limit = 1 << 30) => new PdfReader(
        new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox {box} >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R {entries} >>")
        .Stream(4, "", content)
        .BuildClassic(1));

    private static IEnumerable<PdfOperationEntry> BoxesOf(PdfDocument document)
    {
        using var output = new MemoryStream();
        return document.Save(output).Report.Entries.Where(entry => entry.Code == PdfOperationCode.AnnotationNotTransformed);
    }

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite) => new PdfReader().Open(Bytes(document, mode));
}
