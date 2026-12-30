using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M09's slice 10, what a page fitted to a size shows that it did not: an annotation in the part cropped away, which no clip hides (#1334).
/// </summary>
public class PageRevealTests
{
    /// <summary>A page of 600 by 800 that shows neither its lower quarter nor its upper one. Fitted to a square, it has 100 points of margin at both.</summary>
    private const string Cropped = "/MediaBox [0 0 600 800] /CropBox [0 200 600 600]";

    private static readonly PdfPageSize Square = new(600, 600);

    [Theory]
    [InlineData("[100 630 200 680]", true, "the page the issue describes: 100 points of margin show above the crop")]
    [InlineData("[100 120 200 180]", true, "and below it")]
    [InlineData("[200 680 100 630]", true, "its corners in another order")]
    [InlineData("[100 600 200 680]", true, "it only touches what was shown")]
    [InlineData("[100 590 200 680]", false, "a part of it was shown")]
    [InlineData("[100 300 200 400]", false, "it was shown")]
    [InlineData("[100 710 200 790]", false, "it is past the margin")]
    [InlineData("[100 700 200 790]", false, "it only touches the margin")]
    [InlineData("[100 690 200 790]", true, "a part of it is in the margin")]
    [InlineData("[100 630 100 680]", false, "it covers nothing")]
    [InlineData("[100 630 200]", false, "it is no rectangle")]
    public void An_annotation_cropped_away_that_the_page_fitted_shows_is_told(string rectangle, bool expected, string because) =>
        Shows(Cropped, $"/Subtype /Stamp /Rect {rectangle}").Should().Be(expected, because);

    [Theory]
    [InlineData("/F 2", false, "hidden")]
    [InlineData("/F 6", false, "hidden, though it asks to print")]
    [InlineData("/F 32", false, "neither shown nor printed")]
    [InlineData("/F 36", true, "printed alone")]
    [InlineData("/F 4", true, "printed and shown")]
    [InlineData("/Subtype /Popup", false, "a viewer places the window of a comment")]
    [InlineData("/Subtype /Link", true, "it is followed where it is clicked")]
    public void An_annotation_no_reader_sees_is_not_told(string entries, bool expected, string because) =>
        Shows(Cropped, $"/Rect [100 630 200 680] {entries}").Should().Be(expected, because);

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_turned_page_shows_the_part_on_the_same_sides(int degrees)
    {
        var page = $"{Cropped} /Rotate {degrees}";

        Shows(page, "/Rect [100 630 200 680]").Should().BeTrue();
        Shows(page, "/Rect [100 120 200 180]").Should().BeTrue();
        Shows(page, "/Rect [100 710 200 790]").Should().BeFalse();
        Shows(page, "/Rect [100 300 200 400]").Should().BeFalse();
    }

    /// <summary>Hung from its upper left corner, a note goes to the right on an upright page, and up, left or down in the coordinates of one turned.</summary>
    [Theory]
    [InlineData(0, "[100 560 200 610]", false)]
    [InlineData(90, "[100 560 200 610]", true)]
    [InlineData(90, "[100 530 200 590]", false)]
    [InlineData(180, "[100 540 200 605]", true)]
    [InlineData(180, "[100 590 200 640]", true)]
    [InlineData(270, "[100 650 200 690]", false)]
    [InlineData(270, "[100 705 130 720]", true)]
    public void An_annotation_that_stays_upright_is_looked_for_where_a_viewer_draws_it(int degrees, string rectangle, bool expected) =>
        Shows($"{Cropped} /Rotate {degrees}", $"/F 16 /Rect {rectangle}").Should().Be(expected);

    [Fact]
    public void A_page_with_a_user_unit_shows_the_part_in_its_own_units()
    {
        const string Page = "/MediaBox [0 0 300 400] /CropBox [0 100 300 300] /UserUnit 2";

        Shows(Page, "/Rect [50 315 100 340]").Should().BeTrue();
        Shows(Page, "/Rect [50 355 100 395]").Should().BeFalse();
    }

    [Fact]
    public void A_scaled_page_shows_the_part_its_margin_covers()
    {
        // Half as large, 200 high in 300: the margin above is 50 points, which were 100.
        Shows(Cropped, "/Rect [100 690 200 699]", new PdfPageSize(300, 300)).Should().BeTrue();
        Shows(Cropped, "/Rect [100 701 200 710]", new PdfPageSize(300, 300)).Should().BeFalse();
    }

    [Theory]
    [InlineData("/MediaBox [0 0 600 800]", "/Rect [100 810 200 850]", 600, 1000, true, "outside the media box, it was not shown either")]
    [InlineData(Cropped, "/Rect [100 630 200 680]", 600, 400, false, "the size is the part shown")]
    public void A_page_is_told_to_show_more_where_it_has_margins(string page, string annotation, double width, double height, bool expected, string because) =>
        Shows(page, annotation, new PdfPageSize(width, height)).Should().Be(expected, because);

    [Fact]
    public void A_page_that_stays_in_its_place_shows_the_part_above_it()
    {
        // Nothing moves: the page is given room alone.
        using var document = Open("/MediaBox [0 0 600 800] /CropBox [0 0 600 600]");
        var change = PageGeometry.Fitted(
            document.Pages[(PdfPageIndex)0], new PdfPageSize(600, 700), PdfPageFitOptions.Default with { Scale = PdfPageFitScale.OnlyShrink, VerticalAlignment = PdfVerticalAlignment.Bottom });

        change.Matrix.Should().Be(PageMatrix.Identity);
        change.Reveal!.Shows(Annotation("/Rect [100 630 200 680]")).Should().BeTrue();
    }

    [Fact]
    public void An_annotation_that_touches_what_the_page_showed_is_not_told_for_a_rounding()
    {
        var before = new PdfRectangle(45, 144, 289, 397);
        var beside = new PdfRectangle(45 - 1e-12, 100, 300, 420);

        new PageReveal(before, beside, PdfPageRotation.None).Shows(Annotation("/Rect [33 285 45 290]")).Should().BeFalse("it is beside what is shown");
        new PageReveal(before with { }, new PdfRectangle(0, 0, 300, 420), PdfPageRotation.None)
            .Shows(Annotation("/Rect [33 285 45.0000001 290]")).Should().BeTrue("a hair of it alone was shown");
        new PageReveal(before, new PdfRectangle(45, 144, 300, 420), PdfPageRotation.None).Shows(Annotation("/Rect [100 397 200 397.0000001]")).Should().BeFalse("a hair is not shown");
    }

    private static bool Shows(string page, string annotation) => Shows(page, annotation, Square);

    private static bool Shows(string page, string annotation, PdfPageSize size)
    {
        using var document = Open(page);
        return PageGeometry.Fitted(document.Pages[(PdfPageIndex)0], size, PdfPageFitOptions.Default).Reveal?.Shows(Annotation(annotation)) ?? false;
    }

    private static PdfDictionary Annotation(string entries) =>
        (PdfDictionary)new PdfObjectParser(Encoding.ASCII.GetBytes($"<< {entries} >>")).ParseObject();

    private static PdfDocument Open(string page) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R {page} >>")
        .BuildClassic(1));
}
