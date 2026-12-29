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

        StampedPage.OperatorsOf(page.Prefix).Should().Be("q BDC q Tf BT Td TJ ET Q EMC cm q q");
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
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("BDC q Tf BT Td TJ ET Q EMC");
    }

    [Fact]
    public void The_save_says_what_moved_content_left_open()
    {
        using var document = Open("/Contents 4 0 R", "q 0 0 10 10 re f");
        document.Pages.FitTo(Target);

        using var output = new MemoryStream();
        document.Save(output).Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentBalanced);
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

    private static PdfDocument Open(string entries, string content, string box = "[0 0 100 200]") => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox {box} >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R {entries} >>")
        .Stream(4, "", content)
        .BuildClassic(1));

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite) => new PdfReader().Open(Bytes(document, mode));
}
