using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's slice 10, the pages: their boxes set, cropped, fitted to a size, brought to the origin and out of a user unit.</summary>
public class PageGeometryTests
{
    private static readonly PdfPageSize Target = new(300, 400);

    // ---- Fitting ----

    [Fact]
    public void A_page_is_scaled_alike_in_both_directions_and_centered_on_the_size()
    {
        using var document = Page("/MediaBox [0 0 100 200] /TrimBox [10 10 90 190]");

        document.Pages.FitTo(Target);

        var page = Reopened(document);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 300, 400));
        page.CropBox.Should().Be(page.MediaBox);
        page.TrimBox.Should().Be(new PdfRectangle(70, 20, 230, 380), "the page is twice as large, 50 points from the left");
        Prefix(page).Should().Be("q\n2 0 0 2 50 0 cm\n0 0 100 200 re W n\n");
    }

    [Fact]
    public void A_page_of_the_size_is_moved_without_a_clip()
    {
        using var document = Page("/MediaBox [10 20 310 420]");

        document.Pages.FitTo(Target);

        Prefix(Reopened(document)).Should().Be("q\n1 0 0 1 -10 -20 cm\n");
    }

    [Theory]
    [InlineData(PdfPageFitScale.ShrinkOrGrow, "2 0 0 2 50 0 cm")]
    [InlineData(PdfPageFitScale.OnlyShrink, "1 0 0 1 100 100 cm")]
    [InlineData(PdfPageFitScale.FillPage, "3 0 0 3 0 -100 cm")]
    public void The_scale_shrinks_or_grows_only_shrinks_or_fills(PdfPageFitScale scale, string expected)
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.FitTo(Target, new PdfPageFitOptions { Scale = scale });

        Prefix(Reopened(document)).Should().Contain(expected);
    }

    [Fact]
    public void A_page_that_fills_the_size_is_cut_at_its_margins()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.FitTo(Target, fit => fit.KeepMargins(50).FillPage());

        // 200 by 300 is left, which the page covers twice as large, 400 high: 50 points are cut at its top and its bottom.
        Prefix(Reopened(document)).Should().Be("q\n2 0 0 2 50 0 cm\n0 25 100 150 re W n\n");
    }

    [Theory]
    [InlineData(PdfHorizontalAlignment.Left, PdfVerticalAlignment.Top, "1 0 0 1 10 190 cm")]
    [InlineData(PdfHorizontalAlignment.Right, PdfVerticalAlignment.Bottom, "1 0 0 1 190 10 cm")]
    [InlineData(PdfHorizontalAlignment.Center, PdfVerticalAlignment.Middle, "1 0 0 1 100 100 cm")]
    public void A_page_stands_where_it_is_aligned_within_the_margins(PdfHorizontalAlignment across, PdfVerticalAlignment up, string expected)
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.FitTo(
            Target, new PdfPageFitOptions { Margin = 10, Scale = PdfPageFitScale.OnlyShrink, HorizontalAlignment = across, VerticalAlignment = up });

        Prefix(Reopened(document)).Should().Contain(expected);
    }

    [Theory]
    [InlineData("/MediaBox [0 0 200 100]", 400, 300, "2 0 0 2 0 50 cm")]
    [InlineData("/MediaBox [0 0 100 200] /Rotate 90", 300, 400, "2 0 0 2 50 0 cm")]
    [InlineData("/MediaBox [0 0 200 100] /Rotate 90", 400, 300, "2 0 0 2 0 50 cm")]
    [InlineData("/MediaBox [0 0 200 100] /Rotate 180", 400, 300, "2 0 0 2 0 50 cm")]
    [InlineData("/MediaBox [0 0 100 100]", 300, 400, "3 0 0 3 0 50 cm")]
    public void The_size_follows_the_page_as_its_reader_sees_it(string page, double width, double height, string expected)
    {
        using var document = Page(page);
        var rotation = document.Pages[(PdfPageIndex)0].Rotate;

        document.Pages.FitTo(Target);

        var fitted = Reopened(document);
        fitted.MediaBox.Should().Be(new PdfRectangle(0, 0, width, height));
        fitted.Rotate.Should().Be(rotation);
        Prefix(fitted).Should().Contain(expected);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void An_alignment_is_the_readers_on_a_turned_page(int degrees)
    {
        using var document = Page($"/MediaBox [0 0 100 200] /Rotate {degrees}");

        document.Pages.FitTo(Target, fit => fit.OnlyShrink().AlignLeft().AlignTop());

        var page = Reopened(document);
        var display = PageMatrix.ToDisplay(page.MediaBox, page.Rotate, 1);
        var placed = display.Apply(Transformed(page, new PdfRectangle(0, 0, 100, 200)));
        placed.Left.Should().Be(0);
        placed.Top.Should().Be(display.Apply(page.MediaBox).Top);
    }

    [Fact]
    public void A_page_with_a_user_unit_is_fitted_from_its_size_on_paper()
    {
        using var document = Page("/MediaBox [0 0 100 200] /UserUnit 2");

        document.Pages.FitTo(Target, fit => fit.OnlyShrink());

        var page = Reopened(document);
        page.UserUnit.Should().Be(1);
        page.Dictionary.ContainsKey(PdfName.UserUnit).Should().BeFalse();
        Prefix(page).Should().Contain("2 0 0 2 50 0 cm", "100 units of 2 points are 200 points");
    }

    [Fact]
    public void What_a_crop_box_hid_stays_hidden_on_the_size()
    {
        using var document = Page("/MediaBox [0 0 1000 1000] /CropBox [100 100 200 300]");

        document.Pages.FitTo(Target);

        Prefix(Reopened(document)).Should().Be("q\n2 0 0 2 -150 -200 cm\n100 100 100 200 re W n\n");
    }

    [Fact]
    public void A_page_that_stays_in_its_place_on_a_larger_size_hides_what_it_hid()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.FitTo(Target, fit => fit.OnlyShrink().AlignLeft().AlignBottom());

        Prefix(Reopened(document)).Should().Be("q\n0 0 100 200 re W n\n");
    }

    [Fact]
    public void Two_fits_draw_the_page_through_both()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.FitTo(Target);
        document.Pages.FitTo(new PdfPageSize(150, 200));

        var page = Reopened(document);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 150, 200));
        Transformed(page, new PdfRectangle(0, 0, 100, 200)).Should().Be(new PdfRectangle(25, 0, 125, 200));
    }

    [Fact]
    public void Margins_that_leave_nothing_of_the_size_are_refused()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        Refusal<ArgumentException>(() => document.Pages.FitTo(Target, fit => fit.KeepMargins(150))).ParamName.Should().Be("options");
        document.Changes.Should().BeNull("nothing changed");
    }

    [Fact]
    public void A_page_too_large_to_be_scaled_is_refused_before_anything_changes()
    {
        using var document = Pages("/MediaBox [0 0 100 200]", "/MediaBox [0 0 1e30 1e30]".Replace("1e30", "1" + new string('0', 30), StringComparison.Ordinal));

        Refusal<InvalidOperationException>(() => document.Pages.FitTo(Target)).Message.Should().Contain("The page at index 1");
        document.Changes.Should().BeNull("nothing changed");
    }

    // ---- Cropping ----

    [Fact]
    public void A_crop_writes_the_crop_box_alone()
    {
        using var document = Page("/MediaBox [0 0 100 200] /TrimBox [0 0 100 200]");

        document.Pages.Crop(PdfCropArea.Rectangle(new PdfRectangle(10, 20, 60, 120)));

        var page = Reopened(document);
        page.CropBox.Should().Be(new PdfRectangle(10, 20, 60, 120));
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
        page.Dictionary.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>("the page's content stays its own");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void Margins_are_taken_from_the_sides_the_reader_sees(int degrees)
    {
        using var document = Page($"/MediaBox [0 0 100 200] /Rotate {degrees}");

        document.Pages.Crop(PdfCropArea.Margins(left: 11, top: 8, right: 13, bottom: 24));

        var crop = Reopened(document).CropBox;

        // Read through the page's own map, so that the expectation is the reader's: 11 from the left, 8 from the top.
        var display = PageMatrix.ToDisplay(new PdfRectangle(0, 0, 100, 200), PdfPageRotation.Create(degrees), 1);
        var (seen, sheet) = (display.Apply(crop), display.Apply(new PdfRectangle(0, 0, 100, 200)));
        (seen.Left, seen.Bottom, sheet.Right - seen.Right, sheet.Top - seen.Top).Should().Be((11d, 24d, 13d, 8d));
    }

    [Fact]
    public void Margins_are_points_on_a_page_with_a_user_unit_and_start_from_what_is_visible()
    {
        using var document = Page("/MediaBox [0 0 100 200] /CropBox [10 10 90 190] /UserUnit 2");

        document.Pages.Crop(PdfCropArea.Margins(20));

        Reopened(document).CropBox.Should().Be(new PdfRectangle(20, 20, 80, 180));
    }

    [Fact]
    public void A_crop_past_the_media_box_is_cut_to_it_and_reported()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        document.Pages.Crop(PdfCropArea.Rectangle(new PdfRectangle(-10, 20, 60, 300)));

        var (page, report) = Saved(document);
        page.CropBox.Should().Be(new PdfRectangle(0, 20, 60, 200));
        report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(
            entry => entry.Code == PdfOperationCode.BoxClipped && entry.PageIndex == PdfPageIndex.Create(0) && entry.Message.Contains("/CropBox"));
    }

    [Fact]
    public void A_crop_that_leaves_nothing_of_a_page_is_refused_before_anything_changes()
    {
        using var document = Pages("/MediaBox [0 0 100 200]", "/MediaBox [0 0 20 20]");

        Refusal<ArgumentException>(() => document.Pages.Crop(PdfCropArea.Margins(10))).Message.Should().Contain("the page at index 1");
        Refusal<ArgumentException>(() => document.Pages.Crop(PdfCropArea.Rectangle(new PdfRectangle(30, 30, 40, 40)))).Message.Should().Contain("the page at index 1");
        document.Changes.Should().BeNull("nothing changed");
    }

    // ---- Boxes ----

    [Fact]
    public void Each_box_is_given_removed_or_kept()
    {
        using var document = Page("/MediaBox [0 0 100 200] /CropBox [1 1 99 199] /BleedBox [2 2 98 198] /TrimBox [3 3 97 197] /ArtBox [4 4 96 196]");

        document.Pages.SetBoxes(boxes => boxes.Media(new PdfRectangle(0, 0, 150, 250)).RemoveCrop().Trim(new PdfRectangle(5, 5, 95, 195)).RemoveArt());

        var (page, report) = Saved(document);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 150, 250));
        page.CropBox.Should().Be(page.MediaBox);
        page.BleedBox.Should().Be(new PdfRectangle(2, 2, 98, 198));
        page.TrimBox.Should().Be(new PdfRectangle(5, 5, 95, 195));
        page.Dictionary.ContainsKey(PdfName.ArtBox).Should().BeFalse();
        page.Dictionary.ContainsKey(PdfName.CropBox).Should().BeFalse();
        report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_crop_box_removed_does_not_give_the_page_the_one_of_its_node()
    {
        using var document = Page("/CropBox [5 5 50 50]", "/MediaBox [0 0 100 200] /CropBox [10 10 20 20]");

        document.Pages.SetBoxes(boxes => boxes.RemoveCrop());

        Reopened(document).CropBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
    }

    [Fact]
    public void A_box_kept_that_a_smaller_media_box_does_not_hold_is_cut_or_removed_and_reported()
    {
        using var document = Page("/MediaBox [0 0 100 200] /TrimBox [10 10 90 190] /ArtBox [80 80 90 90]");

        document.Pages.SetBoxes(boxes => boxes.Media(new PdfRectangle(0, 0, 50, 50)));

        var (page, report) = Saved(document);
        page.TrimBox.Should().Be(new PdfRectangle(10, 10, 50, 50));
        page.Dictionary.ContainsKey(PdfName.ArtBox).Should().BeFalse();
        report.Entries.Should().ContainSingle().Which.Message.Should().Contain("/TrimBox, /ArtBox");
    }

    [Fact]
    public void A_box_given_outside_the_media_box_is_refused_before_anything_changes()
    {
        using var document = Page("/MediaBox [0 0 100 200]");

        Refusal<ArgumentException>(() => document.Pages.SetBoxes(boxes => boxes.Trim(new PdfRectangle(200, 200, 300, 300)))).Message.Should().Contain("/TrimBox");
        document.Changes.Should().BeNull("nothing changed");
    }

    [Fact]
    public void A_page_with_no_media_box_is_given_the_one_readers_assume()
    {
        using var document = Page("");

        document.Pages.Crop(PdfCropArea.Margins(10));

        ((PdfArray)Reopened(document).Dictionary.GetRaw(PdfName.MediaBox)!).Should().HaveCount(4);
        Reopened(document).MediaBox.Should().Be(PdfRectangle.Letter);
    }

    [Fact]
    public void Keeping_every_box_changes_nothing()
    {
        using var document = Page("/MediaBox [100 200 0 0] /CropBox [10 10 5 5]");

        document.Pages.SetBoxes(PdfPageBoxChanges.Default);

        document.Changes.Should().BeNull("nothing changed");
    }

    // ---- The origin and the user unit ----

    [Fact]
    public void A_page_is_moved_to_the_origin_with_its_boxes()
    {
        using var document = Page("/MediaBox [110 230 10 30] /CropBox [20 40 100 200]");

        document.Pages.MoveOriginToZero();

        var page = Reopened(document);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 100, 200));
        page.CropBox.Should().Be(new PdfRectangle(10, 10, 90, 170));
        Prefix(page).Should().Be("q\n1 0 0 1 -10 -30 cm\n");
    }

    [Fact]
    public void A_box_at_the_origin_written_from_another_corner_is_put_in_order()
    {
        using var document = Page("/MediaBox [100 200 0 0]");

        document.Pages.MoveOriginToZero();

        var page = Reopened(document);
        ((PdfArray)page.Dictionary.GetRaw(PdfName.MediaBox)!).Select(corner => corner.AsNumber()).Should().Equal(0, 0, 100, 200);
        page.Dictionary.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>("the content does not move");
    }

    [Fact]
    public void A_user_unit_goes_into_the_page()
    {
        using var document = Page("/MediaBox [10 10 110 210] /TrimBox [20 20 100 200] /UserUnit 1.5");

        document.Pages.FoldUserUnit();

        var page = Reopened(document);
        page.UserUnit.Should().Be(1);
        page.MediaBox.Should().Be(new PdfRectangle(15, 15, 165, 315));
        page.TrimBox.Should().Be(new PdfRectangle(30, 30, 150, 300));
        Prefix(page).Should().Be("q\n1.5 0 0 1.5 0 0 cm\n");
    }

    [Fact]
    public void A_page_that_would_pass_the_longest_side_keeps_its_user_unit()
    {
        using var document = Pages("/MediaBox [0 0 100 200] /UserUnit 2", "/MediaBox [0 0 10000 10000] /UserUnit 2");

        Refusal<InvalidOperationException>(() => document.Pages.FoldUserUnit()).Message.Should().Contain("The page at index 1").And.Contain("Pages.Only");
        document.Changes.Should().BeNull("nothing changed");
    }

    [Theory]
    [InlineData("/MediaBox [0 0 100 200]")]
    [InlineData("/MediaBox [0 0 100 200] /CropBox [1 1 2 2]")]
    public void A_page_already_so_is_not_written(string page)
    {
        using var document = Page(page);

        document.Pages.MoveOriginToZero();
        document.Pages.FoldUserUnit();

        document.Changes.Should().BeNull("nothing changed");
    }

    [Fact]
    public void A_change_a_limit_stops_leaves_the_document_as_it_was()
    {
        using var document = Limited(1,
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Annots [<< /QuadPoints 5 0 R >>] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Annots [<< /QuadPoints 5 0 R >>] >>",
            "[1 2 3 4]");
        var fit = () => document.Pages.FitTo(PdfPageSize.A4);

        fit.Should().Throw<PdfLimitExceededException>();

        document.Changes.Should().BeNull("nothing changed");
        document.Pages[PdfPageIndex.Create(0)].MediaBox.Should().Be(new PdfRectangle(0, 0, 100, 100));
    }

    [Theory]
    [InlineData("/MediaBox [-HUGE 0 HUGE 50]")]
    [InlineData("/MediaBox [5 5 100 100] /UserUnit HUGE")]
    [InlineData("/MediaBox [0 0 600 800] /UserUnit 10000000000000000000000000000000000000")]
    public void A_page_past_what_a_double_holds_is_refused(string entries)
    {
        using var document = Page(entries.Replace("HUGE", "9" + new string('0', 307), StringComparison.Ordinal));
        Action[] changes = [() => document.Pages.FitTo(PdfPageSize.A4), () => document.Pages.Crop(PdfCropArea.Margins(1))];

        changes.Should().AllSatisfy(change => change.Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *is too large*"));
        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData("[-600 0 0 10]")]
    [InlineData("[0 0 600 10]")]
    [InlineData("[0 -600 10 0]")]
    [InlineData("[0 0 10 600]")]
    public void A_page_one_side_of_which_is_shown_past_what_a_reader_holds_is_refused(string box)
    {
        using var document = Page($"/MediaBox {box} /UserUnit 1{new string('0', 37)}");
        var crop = () => document.Pages.Crop(PdfCropArea.Margins(0));

        crop.Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *is too large*");
    }

    [Theory]
    [InlineData("[-HUGE 0 10 10]")]
    [InlineData("[0 -HUGE 10 10]")]
    public void An_origin_past_what_a_reader_holds_is_not_moved(string box)
    {
        using var document = Page($"/MediaBox {box.Replace("HUGE", "9" + new string('0', 307), StringComparison.Ordinal)}");
        var move = document.Pages.MoveOriginToZero;

        move.Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *is too large*");
        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData("/MediaBox [0 0 1 1] /UserUnit 10000", "/MediaBox [0 0 1 1] /UserUnit 10001")]
    [InlineData("/MediaBox [0 0 100000 100000] /UserUnit 0.0001", "/MediaBox [0 0 100000 100000] /UserUnit 0.00009")]
    public void A_page_is_scaled_from_a_ten_thousandth_to_ten_thousand_times(string farthest, string past)
    {
        using var document = Page(farthest);
        document.Pages.FoldUserUnit();
        document.Changes.Should().NotBeNull();

        using var refused = Page(past);
        var fold = refused.Pages.FoldUserUnit;
        fold.Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *is too large or too small*");
    }

    [Fact]
    public void A_page_scaled_below_what_a_double_holds_is_refused()
    {
        using var document = Page($"/MediaBox [0 0 0.{new string('0', 322)}5 10] /UserUnit 0.001");

        FluentActions.Invoking(document.Pages.FoldUserUnit).Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *too small*");
    }

    [Fact]
    public void A_box_scaled_below_what_a_double_holds_is_taken_away()
    {
        using var document = Page($"/MediaBox [0 0 100 100] /UserUnit 0.001 /TrimBox [0 0 0.{new string('0', 322)}5 10]");

        document.Pages.FoldUserUnit();

        document.Pages[PdfPageIndex.Create(0)].Dictionary.ContainsKey(PdfName.TrimBox).Should().BeFalse();
    }

    [Fact]
    public void Changes_that_together_scale_too_far_are_refused_at_the_last()
    {
        using var document = Page("/MediaBox [0 0 100000 100000]");
        document.Pages.FitTo(new PdfPageSize(100, 100));
        document.Pages.SetBoxes(boxes => boxes.Media(new PdfRectangle(0, 0, 10_000, 10_000)).RemoveCrop());
        var before = document.Pages[PdfPageIndex.Create(0)].MediaBox;

        var fit = () => document.Pages.FitTo(new PdfPageSize(100, 100));

        fit.Should().Throw<InvalidOperationException>().WithMessage("The page at index 0, of *is too large or too small*");
        document.Pages[PdfPageIndex.Create(0)].MediaBox.Should().Be(before);
    }

    [Theory]
    [InlineData("1 0 R", "the catalog")]
    [InlineData("8 0 R", "a value that is no dictionary")]
    [InlineData("<< /Type /Page >>", "a page written in the tree")]
    [InlineData("9 0 R", "a page that is a stream")]
    public void A_kid_that_is_no_page_object_is_not_changed(string kid, string because)
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /MediaBox [0 0 9 9] >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R {kid}] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(8, "(text)")
            .WithObject(9, "<< /Type /Page /Parent 2 0 R /Length 1 >>\nstream\nq\nendstream")
            .BuildClassic(1));
        var fit = () => document.Pages.FitTo(PdfPageSize.A4);

        document.Pages.Count.Should().Be(2, because);
        fit.Should().Throw<InvalidOperationException>().WithMessage("The page at index 1 is no page object*repair*");
        document.Changes?.Count.Should().Be(0);
        document.Pages.Only(PdfPageIndex.Create(0)).FitTo(PdfPageSize.A4);
        document.Pages[PdfPageIndex.Create(0)].MediaBox.Width.Should().Be(PdfPageSize.A4.Width);
    }

    // ---- The rotation ----

    [Theory]
    [InlineData(90, 200, 100, "0 -1 1 0 -20 110 cm", 10, 20, 180, 80)]
    [InlineData(180, 100, 200, "-1 0 0 -1 110 220 cm", 20, 20, 80, 190)]
    [InlineData(270, 200, 100, "0 1 -1 0 220 -10 cm", 20, 20, 190, 80)]
    public void A_page_shown_turned_is_written_as_it_is_seen(
        int degrees, double width, double height, string expected, double left, double bottom, double right, double top)
    {
        using var document = Page($"/Rotate {degrees}", "/MediaBox [10 20 110 220] /CropBox [30 30 90 200] /UserUnit 2");

        document.Pages.FlattenRotation();

        var page = Reopened(document);
        page.Rotate.Should().Be(PdfPageRotation.None);
        page.Dictionary.GetInteger(PdfName.Rotate).Should().Be(0, "it is written, or the page would have its node's");
        page.UserUnit.Should().Be(2);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, width, height));
        page.CropBox.Should().Be(new PdfRectangle(left, bottom, right, top));
        Prefix(page).Should().Be($"q\n{expected}\n");
    }

    /// <summary>As a device writes it for a node of its page tree: <c>epson-scan-indirect-rotate.pdf</c> does, whose number is 0.</summary>
    [Fact]
    public void A_rotation_held_by_an_object_of_its_own_is_followed()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /Rotate 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /MediaBox [0 0 100 200] >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "90");

        document.Pages.FlattenRotation();

        var page = Reopened(document);
        page.Rotate.Should().Be(PdfPageRotation.None);
        page.MediaBox.Should().Be(new PdfRectangle(0, 0, 200, 100));
    }

    [Fact]
    public void An_upright_page_is_not_written()
    {
        using var document = Page("/MediaBox [10 20 110 220] /Rotate 360");

        document.Pages.FlattenRotation();

        document.Changes.Should().BeNull("nothing changed");
    }

    // ---- The pages named ----

    [Fact]
    public void Only_the_pages_named_change_wherever_they_were_moved()
    {
        using var document = Pages("/MediaBox [0 0 100 100]", "/MediaBox [0 0 200 200]", "/MediaBox [0 0 300 300]");
        var named = document.Pages.Only(1, 1);

        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)2);
        named.Crop(PdfCropArea.Margins(10));

        document.Pages.Select(page => page.CropBox.Width).Should().Equal(100, 300, 180);
    }

    [Fact]
    public void A_page_named_then_removed_is_refused()
    {
        using var document = Pages("/MediaBox [0 0 100 100]", "/MediaBox [0 0 200 200]");
        var named = document.Pages.Only(1);

        document.Pages.RemoveAt((PdfPageIndex)1);

        Refusal<InvalidOperationException>(named.MoveOriginToZero).Message.Should().Contain("removed");
    }

    [Fact]
    public void A_page_written_in_its_nodes_array_is_refused()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [<< /Type /Page /MediaBox [0 0 100 100] >>] /Count 1 >>");

        Refusal<InvalidOperationException>(() => document.Pages.Crop(PdfCropArea.Margins(10))).Message.Should().Contain("The page at index 0");
    }

    [Fact]
    public void A_page_the_tree_lists_twice_changes_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /UserUnit 2 >>");

        document.Pages.FoldUserUnit();

        document.Pages[(PdfPageIndex)0].MediaBox.Width.Should().Be(200);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Contents null")]
    public void A_page_with_no_content_is_given_none(string contents)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /UserUnit 2 {contents} >>");

        document.Pages.FoldUserUnit();

        document.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents).AsArray().Should().BeNull();
    }

    // ---- Documents ----

    /// <summary>Opens a document of one page, with <paramref name="entries"/>, under a node with <paramref name="node"/>.</summary>
    private static PdfDocument Page(string node, string entries) => Open(
        "<< /Type /Catalog /Pages 2 0 R >>",
        $"<< /Type /Pages /Kids [3 0 R] /Count 1 {node} >>",
        $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R {entries} >>",
        "<< /Length 0 >>\nstream\n\nendstream");

    private static PdfDocument Page(string entries) => Page("", entries);

    private static PdfDocument Pages(params string[] entries) => Open([
        "<< /Type /Catalog /Pages 2 0 R >>",
        $"<< /Type /Pages /Kids [{string.Join(' ', entries.Select((_, at) => $"{at + 3} 0 R"))}] /Count {entries.Length} >>",
        .. entries.Select(page => $"<< /Type /Page /Parent 2 0 R {page} >>")]);

    private static PdfDocument Open(params string[] bodies) => Limited(PdfReaderLimits.Default.MaxGeometryCopies, bodies);

    private static PdfDocument Limited(int copies, params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var at = 0; at < bodies.Length; at++)
        {
            _ = builder.WithObject(at + 1, bodies[at]);
        }

        return new PdfReader(reader => reader.Limit(limits => limits.CapGeometryCopies(copies))).Open(builder.BuildClassic(rootNumber: 1));
    }

    private static PdfPage Reopened(PdfDocument document) => Saved(document).Page;

    private static (PdfPage Page, PdfOperationReport Report) Saved(PdfDocument document)
    {
        using var output = new MemoryStream();
        var result = document.Save(output);
        return (new PdfReader().Open(output.ToArray()).Pages[(PdfPageIndex)0], result.Report);
    }

    /// <summary>Gives the text of the stream before the page's own.</summary>
    private static string Prefix(PdfPage page) =>
        System.Text.Encoding.ASCII.GetString(((PdfArray)page.Dictionary.GetRaw(PdfName.Contents)!)[0].AsStream()!.Decode().Span);

    /// <summary>Gives where the page's content puts <paramref name="box"/>, through each matrix before it.</summary>
    private static PdfRectangle Transformed(PdfPage page, PdfRectangle box)
    {
        var matrix = PageMatrix.Identity;

        foreach (var stream in (PdfArray)page.Dictionary.GetRaw(PdfName.Contents)!)
        {
            foreach (var line in System.Text.Encoding.ASCII.GetString(stream.AsStream()!.Decode().Span).Split('\n').Where(line => line.EndsWith(" cm", StringComparison.Ordinal)))
            {
                var n = line.Split(' ')[..6].Select(number => double.Parse(number, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                matrix = new PageMatrix(n[0], n[1], n[2], n[3], n[4], n[5]).Then(matrix);
            }
        }

        return matrix.Apply(box);
    }

    private static T Refusal<T>(Action action)
        where T : Exception => action.Should().Throw<T>().Which;
}
