using System.Text;
using AdCodicem.Pdf.Diagnostics;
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
    public void An_annotation_that_stays_upright_is_looked_for_where_a_viewer_draws_it(int degrees, string rectangle, bool expected)
    {
        Shows($"{Cropped} /Rotate {degrees}", $"/F 16 /Rect {rectangle}").Should().Be(expected);
        Shows($"{Cropped} /Rotate {degrees}", $"/Subtype /Text /Rect {rectangle}").Should().Be(expected, "a note does whatever its flags");
    }

    [Fact]
    public void A_link_is_looked_for_in_its_rectangle_whatever_its_flags()
    {
        Shows($"{Cropped} /Rotate 90", "/Subtype /Link /F 16 /Rect [100 560 200 610]").Should().BeFalse("only its rectangle hung upright would show");
        Shows($"{Cropped} /Rotate 90", "/Subtype /Square /F 16 /Rect [100 560 200 610]").Should().BeTrue();
    }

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
        using var document = Open("/MediaBox [0 0 600 800] /CropBox [0 0 600 600] /Annots [4 0 R]", "<< /Rect [100 630 200 680] >>");
        document.Pages.FitTo(new PdfPageSize(600, 700), fit => fit.OnlyShrink().AlignBottom());

        Revealed(document).Should().ContainSingle();
        PdfPage.Box(((PdfDictionary)document.GetObject(new PdfObjectId(4))!).GetRaw(PdfName.Get("Rect"))).Should().Be(new PdfRectangle(100, 630, 200, 680));
    }

    [Fact]
    public void Each_annotation_told_is_named_with_its_page()
    {
        using var document = Open(
            $"{Cropped} /Contents 6 0 R /Annots 5 0 R", "<< /Rect [100 630 200 680] >>", "[4 0 R << /Rect [300 630 400 680] >> 4 0 R null 7]", "<< /Length 3 >>\nstream\nq Q\nendstream");
        document.Pages.FitTo(Square);

        var entries = Revealed(document);
        entries.Select(entry => entry.ObjectId).Should().Equal(new PdfObjectId(4), null);
        entries.Should().OnlyContain(entry => entry.PageIndex == (PdfPageIndex)0 && entry.Part == null);
        entries[0].Message.Should().Be("An annotation the page's crop box left out shows, now that the page is fitted to a size: only the page's own content stays hidden.");
        PdfOperationCode.AnnotationRevealed.Value.Should().Be("geometry.annotation-revealed");
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("fit", 1)]
    [InlineData("fit fit", 1, "the second shows no more")]
    [InlineData("fit small", 1)]
    [InlineData("fit origin", 1)]
    [InlineData("fit wide", 1, "it still shows on a larger page")]
    [InlineData("fit hide", 0, "a crop hides it again")]
    [InlineData("fit hide fit", 1, "and it shows again")]
    [InlineData("open", 0, "whoever takes the crop box away asked for it")]
    [InlineData("open fit", 0, "it was shown before the page was fitted")]
    [InlineData("open hide fit", 1, "the crop was made here")]
    [InlineData("hide", 0)]
    [InlineData("fill", 0, "nothing past what it showed fits")]
    [InlineData("fill grow", 0, "whoever gives the page a larger box asked for it")]
    public void An_annotation_is_told_by_what_the_page_shows_when_it_is_saved(string changes, int entries, string because = "")
    {
        using var document = Open($"{Cropped} /Annots [4 0 R]", "<< /Rect [100 630 200 680] >>");

        foreach (var change in changes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            switch (change)
            {
                case "fit":
                    document.Pages.FitTo(Square);
                    break;
                case "small":
                    document.Pages.FitTo(new PdfPageSize(300, 300));
                    break;
                case "wide":
                    document.Pages.FitTo(new PdfPageSize(900, 600));
                    break;
                case "fill":
                    document.Pages.FitTo(new PdfPageSize(600, 400));
                    break;
                case "grow":
                    document.Pages.SetBoxes(boxes => boxes.Media(new PdfRectangle(0, 0, 600, 600)).RemoveCrop());
                    break;
                case "origin":
                    document.Pages.MoveOriginToZero();
                    break;
                case "open":
                    document.Pages.SetBoxes(boxes => boxes.RemoveCrop());
                    break;
                default:
                    document.Pages.Crop(PdfCropArea.Margins(0, 100, 0, 100));

                    if (changes.StartsWith("open", StringComparison.Ordinal))
                    {
                        document.Pages.Crop(PdfCropArea.Margins(0, 100, 0, 100));
                    }

                    break;
            }
        }

        Revealed(document).Should().HaveCount(entries, because);
    }

    [Fact]
    public void What_a_crop_leaves_is_where_the_page_was_fitted_and_not_where_the_file_has_it()
    {
        // Shown at first, then at half its size from 80 to 95 points up, where the crop hides it.
        using var document = Open($"{Cropped} /Annots [4 0 R]", "<< /Rect [100 260 200 290] >>");
        document.Pages.FitTo(new PdfPageSize(300, 300));
        Revealed(document).Should().BeEmpty();
        document.Pages.Crop(PdfCropArea.Margins(0, 0, 0, 130));
        document.Pages.FitTo(new PdfPageSize(300, 300));

        Revealed(document).Should().ContainSingle();
    }

    [Fact]
    public void A_change_refused_half_way_tells_nothing()
    {
        // The two pages, of two sizes, share points: written twice, they pass the limit.
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxGeometryCopies = 1 } }).Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R {Cropped} /Annots [<< /Rect [100 630 200 680] /QuadPoints 5 0 R >>] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [<< /Rect [10 10 20 20] /QuadPoints 5 0 R >>] >>")
            .WithObject(5, "[1 2 3 4 5 6 7 8]")
            .BuildClassic(1));

        document.Invoking(refusing => refusing.Pages.FitTo(Square)).Should().Throw<PdfLimitExceededException>();
        Revealed(document).Should().BeEmpty();
    }

    [Fact]
    public void A_page_saved_fitted_tells_nothing_the_next_time()
    {
        using var document = Open($"{Cropped} /Annots [4 0 R]", "<< /Rect [100 630 200 680] >>");
        document.Pages.FitTo(Square);
        using var output = new MemoryStream();
        document.Save(output);

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Pages.FitTo(new PdfPageSize(300, 300));
        Revealed(saved).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(5, 1)]
    public void Past_a_number_of_annotations_one_entry_counts_the_others(int past, int counts)
    {
        var annotations = string.Concat(Enumerable.Repeat("<< /Rect 4 0 R >>", RevealedAnnotations.Most + past));
        using var document = Open($"{Cropped} /Annots [{annotations}]", "[100 630 200 680]");
        document.Pages.FitTo(Square);

        var entries = Revealed(document);
        entries.Should().HaveCount(RevealedAnnotations.Most + counts);
        entries.Where(entry => entry.PageIndex is null).Select(entry => entry.Message).Should().Equal(
            Enumerable.Repeat($"{past} more annotation{(past == 1 ? "" : "s")} that crop boxes left out show, now that the pages are fitted to a size.", counts));
    }

    [Fact]
    public void Annotations_the_pages_share_are_looked_at_once()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 {Cropped} >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>")
            .WithObject(6, "[7 0 R << /Rect [100 630 200 680] >>]")
            .WithObject(7, "<< /Rect [100 630 200 680] >>")
            .BuildClassic(1));
        document.Pages.FitTo(Square);

        Revealed(document).Should().HaveCount(2).And.OnlyContain(entry => entry.PageIndex == (PdfPageIndex)0);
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
        using var document = Open($"{page} /Annots [4 0 R]", $"<< {annotation} >>");
        document.Pages.FitTo(size);
        return Revealed(document).Length == 1;
    }

    private static PdfOperationEntry[] Revealed(PdfDocument document)
    {
        using var output = new MemoryStream();
        return [.. document.Save(output).Report.Entries.Where(entry => entry.Code == PdfOperationCode.AnnotationRevealed)];
    }

    private static PdfDictionary Annotation(string entries) =>
        (PdfDictionary)new PdfObjectParser(Encoding.ASCII.GetBytes($"<< {entries} >>")).ParseObject();

    /// <summary>Opens a document of one page, object 3, and of the objects after it.</summary>
    private static PdfDocument Open(string page, params string[] bodies)
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R {page} >>");

        for (var at = 0; at < bodies.Length; at++)
        {
            file = file.WithObject(4 + at, bodies[at]);
        }

        return new PdfReader().Open(file.BuildClassic(1));
    }
}
