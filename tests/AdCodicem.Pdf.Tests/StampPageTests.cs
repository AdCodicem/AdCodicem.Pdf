using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>Pages of other documents and images in a stamp (M09, slice 6): where and at what size they are drawn, what a save writes of them, and what is refused.</summary>
public sealed class StampPageTests
{
    private static readonly PdfStamper Stamper = new();

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_under_the_content_and_one_over_it_are_written_once_for_all_the_pages(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(3));
        using var source = Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Under().Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, (PdfPageIndex)1).KnownAs("second").Build());

        var (saved, result) = OverlaidDocument.Save(document, mode);

        using (saved)
        {
            var pages = Enumerable.Range(0, 3).Select(index => StampedPage.Of(saved, index)).ToArray();
            pages.Should().OnlyContain(page => StampedPage.OperatorsOf(page.Prefix) == "q BDC q cm Do Q EMC" && StampedPage.OperatorsOf(page.Suffix) == "Q BDC q cm Do Q EMC");
            pages.Select(page => string.Join(' ', Forms(page).Select(form => form.Id.Number))).Distinct().Should().ContainSingle("the pages draw the same two forms");
            new[] { pages[0].Prefix, pages[0].Suffix }.Select(content => Brought(saved, DrawnShape.Of(content, pages[0].Resources).Single())).Should().Equal("% page 0\nq 0 0 1 1 re f Q", "% page 1\nq 0 0 1 1 re f Q");
            saved.Diagnostics.Should().BeEmpty();
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("true", 1, 50, 100)]
    [InlineData("wide", 0.5, 75, 125)]
    [InlineData("high", 2, 0, 50)]
    [InlineData("fit", 2, 0, 50)]
    public void A_page_is_drawn_at_the_size_asked_in_the_middle_of_the_visible_page(string kind, double scale, double x, double y)
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 900 900] /CropBox [100 200 300 500]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [10 10 110 110]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, SizeOf(kind)).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        // The square of 1 it draws is at the origin of its own units, 10 below its corner and before it.
        ShouldBe(Drawn(saved).Single(), 100 + x - (10 * scale), 200 + y - (10 * scale), scale, scale);
    }

    [Fact]
    public void Lines_pages_and_images_stand_one_above_the_other()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 50 40]"]));
        var image = ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72));
        var line = PdfTextStyle.CreateBuilder().OfSize(10).Build();
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Line("COPY", line).Image(PdfImageSource.FromStream(() => new MemoryStream(image)), PdfStampSize.High(20)).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        // 40 of the page, 12 of the line, 20 of the image, around the middle of a page 300 high.
        var drawn = Drawn(saved);
        drawn.Should().HaveCount(2);
        ShouldBe(drawn[0], 75, 146, 1, 1);
        ShouldBe(drawn[1], 80, 114, 40, 20);
        ShownText.Of(StampedPage.Of(saved).Suffix, saved.Pages[(PdfPageIndex)0].Resources!).Should().ContainSingle().Which.Y.Should().BeInRange(134, 146);
    }

    [Fact]
    public void A_page_with_no_content_or_too_small_to_be_drawn_shows_nothing()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(["/Contents null", "/MediaBox [0 0 1000000 1000000]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Page(source, (PdfPageIndex)1, PdfStampSize.Wide(0.0001)).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;

        Drawn(saved).Should().BeEmpty();
        saved.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_image_is_drawn_upright_with_the_files_own_bytes()
    {
        var file = ImageFiles.Jpeg(100, 50, 1, ImageFiles.Exif(6, (72, 1), (72, 1), 2));
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => new MemoryStream(file))).Build());

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (saved)
        {
            // The camera was turned: what is 100 wide in the file is 100 high.
            var shape = Drawn(saved).Should().ContainSingle().Subject;
            ((shape.Across.X, shape.Across.Y), shape.Origin, shape.Up).Should().Be(((75d, 100d), (75d, 200d), (125d, 200d)));
            var form = (PdfStream)saved.GetObject(shape.Forms[^1])!;
            ((PdfStream)form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("Im0"))!).GetRawBytes().ToArray().Should().Equal(file);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void What_a_stamp_could_not_take_is_in_the_report_of_the_save()
    {
        using var document = Open(ImposedDocument.Of(2));
        using var source = Open(ImposedDocument.Of(["", "/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] >>]"]));
        var image = PdfImageSource.FromStream(() => new MemoryStream(ImageFiles.Jpeg(10, 10, 1)));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, (PdfPageIndex)1).Image(image).Image(image, PdfStampSize.Wide(20)).Build());

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        saved.Dispose();

        result.Report.Entries.Select(entry => (entry.Code, entry.Part, entry.PageIndex)).Should().Equal(
            (PdfOperationCode.ImposedAnnotationsDropped, 1, (PdfPageIndex?)1),
            (PdfOperationCode.ImageResolutionAssumed, 1, null));
    }

    [Fact]
    public void What_the_content_of_a_page_drawn_leaves_open_is_said_of_that_page()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(["", "/Contents 60 0 R"], more: file => file.Stream(60, "", "q q BT")));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, (PdfPageIndex)1).Build());

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        saved.Dispose();

        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.ContentClosed)
            .And.Contain(entry => entry.Code == PdfOperationCode.ContentBalanced)
            .And.OnlyContain(entry => entry.Part == 1 && entry.PageIndex == (PdfPageIndex)1);
    }

    [Theory]
    [InlineData("true", 0.5)]
    [InlineData("wide", 0.25)]
    [InlineData("high", 1)]
    [InlineData("fit", 2)]
    public void A_size_is_on_paper_whatever_the_unit_of_the_page(string kind, double scale)
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 200 300] /UserUnit 2"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, SizeOf(kind)).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        ShouldBe(Drawn(saved).Single(), 100 - (50 * scale), 150 - (50 * scale), scale, scale);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stamp_refused_from_a_save_leaves_the_save_as_it_was(bool image)
    {
        using var document = Open(ImposedDocument.Of(3));
        using var source = Open(ImposedDocument.Of(1));
        using var cancel = new CancellationTokenSource();
        var opened = false;
        var stamp = image
            ? PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => { opened = true; return new MemoryStream(ImageFiles.Jpeg(10, 10, 1)); })).Build()
            : PdfStamp.CreateBuilder().Page(source).Build();
        Stamper.Draw(document, default, _ =>
        {
            FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<InvalidOperationException>();
            cancel.Cancel();
        });
        using var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, cancellationToken: cancel.Token)).Should().Throw<OperationCanceledException>();

        opened.Should().BeFalse();
    }

    [Fact]
    public void A_page_the_factory_of_an_image_removes_is_removed_with_its_mark()
    {
        using var document = Open(ImposedDocument.Of(2));
        var image = PdfImageSource.FromStream(() =>
        {
            document.Pages.RemoveAt((PdfPageIndex)0);
            return new MemoryStream(ImageFiles.Jpeg(10, 10, 1));
        });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(image).Build());

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            using var saved = OverlaidDocument.Save(document, mode).Written;

            saved.Pages.Count.Should().Be(1);
            Forms(StampedPage.Of(saved)).Should().ContainSingle();
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_page_without_end_is_marked_all_the_same_but_with_what_would_fill_it(PdfSaveMode mode)
    {
        var far = new string('9', 60);
        using var document = Open(ImposedDocument.Of([$"/MediaBox [0 0 {far} 300]", $"/MediaBox [0 0 200 {far}]", $"/MediaBox [0 0 {far} {far}]"]));
        using var source = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, PdfStampSize.FitPage).KnownAs("fitted").Build());

        using var saved = OverlaidDocument.Save(document, mode).Written;

        // The one fitted is as large as the side that ends lets it, and nothing where none does.
        Enumerable.Range(0, 3).Select(index => Drawn(saved, index).Count).Should().Equal(2, 2, 1);
        saved.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_stamp_refused_half_way_leaves_nothing_and_closes_its_images()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(1));
        var streams = new List<MemoryStream>();
        var image = PdfImageSource.FromStream(() =>
        {
            streams.Add(new MemoryStream(ImageFiles.Jpeg(10, 10, 1)));
            return streams[^1];
        });
        var stamp = PdfStamp.CreateBuilder().Page(source).Image(image).Image(PdfImageSource.FromStream(() => new MemoryStream("no image"u8.ToArray()))).Build();

        FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<PdfImageException>();

        streams.Should().ContainSingle().Which.CanRead.Should().BeFalse();
        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
        document.PendingReport.Entries.Should().BeEmpty();

        // The same page is brought whole after it.
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());
        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Brought(saved, Drawn(saved).Single()).Should().StartWith("% page 0");
    }

    [Fact]
    public void A_page_brought_before_an_image_refused_goes_back_with_it()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(1));
        var stamp = PdfStamp.CreateBuilder().Page(source).Image(PdfImageSource.FromStream(() => new MemoryStream("no image"u8.ToArray()))).Build();

        FluentActions.Invoking(() => Stamper.Stamp(document, stamp)).Should().Throw<PdfImageException>();

        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
    }

    [Fact]
    public void The_file_of_an_image_is_closed_with_the_document_stamped()
    {
        var stream = new MemoryStream(ImageFiles.Jpeg(10, 10, 1));
        var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Image(PdfImageSource.FromStream(() => stream)).Build());
        OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();
        stream.CanRead.Should().BeTrue("another save would read it");

        document.Dispose();

        stream.CanRead.Should().BeFalse();
    }

    /// <summary>The square of 1 the letterhead of 100 by 100 draws, in its corner, says where it is and how large.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_page_as_large_as_the_page_is_laid_out_for_each(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 200 300]", "/MediaBox [0 0 50 80]", "/MediaBox [0 0 300 500] /Rotate 90"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 50]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, PdfStampSize.FitPage).Build());

        using var saved = OverlaidDocument.Save(document, mode).Written;

        ShouldBe(Drawn(saved).Single(), 0, 100, 2, 2);
        ShouldBe(Drawn(saved, 1).Single(), 0, 27.5, 0.5, 0.5);

        // Shown 500 by 300: scaled by 5, 25 above its lower edge, which is the right one of the page as it lies.
        var turned = Drawn(saved, 2).Single();
        (turned.Origin, turned.Across, turned.Up).Should().Be(((275d, 0d), (275d, 5d), (270d, 0d)));
        Enumerable.Range(0, 3).Select(index => Drawn(saved, index).Single().Forms[^1]).Distinct().Should().ContainSingle("it is written once");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0.4)]
    public void What_is_beside_a_page_as_large_as_the_page_scales_the_stamp_down_with_it(double opacity)
    {
        var line = PdfTextStyle.CreateBuilder().OfSize(50).Build();
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]", "/MediaBox [0 0 200 200]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder()
            .Page(source, default, PdfStampSize.FitPage)
            .Line("I", line)
            .Rule(4)
            .Drawing(10, 10, canvas => canvas.Content.Rectangle(0, 0, 10, 10).Fill())
            .Line("{page}", line)
            .Faded(opacity)
            .Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        for (var i = 0; i < 2; i++)
        {
            // The page, a line of 60, a rule of 4 with 3 around it, a drawing of 10, a line of 60, from the top.
            var side = 100d * (i + 1);
            var scale = side / (side + 60 + 10 + 10 + 60);
            var shapes = Drawn(saved, i);
            shapes.Should().HaveCount(3).And.OnlyContain(shape => Math.Abs(shape.Opacity - opacity) < 1e-6);
            var left = (side / 2) - (side * scale / 2);
            ShouldBe(shapes[0], left, (60 + 10 + 3) * scale, side * scale, 4 * scale);
            ShouldBe(shapes[1], left, 140 * scale, side / 100 * scale, side / 100 * scale);
            ShouldBe(shapes[2], (side / 2) - (5 * scale), 60 * scale, 10 * scale, 10 * scale);
            var page = StampedPage.Of(saved, i);
            var lines = ShownText.Of(page.Suffix, page.Resources);
            lines.Select(shown => shown.Text).Should().Equal("I", (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            lines[0].Y.Should().BeInRange(80 * scale, 140 * scale);
            lines[1].Y.Should().BeInRange(0, 60 * scale);
        }
    }

    [Fact]
    public void A_frame_around_a_page_as_large_as_the_page_is_whole_on_it()
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]", "/MediaBox [0 0 200 200]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, PdfStampSize.FitPage).Framed(frame => frame.Padded(9)).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        for (var i = 0; i < 2; i++)
        {
            // 9 of padding and a line of 1 on each side; the line's middle is half of it within.
            var side = 100d * (i + 1);
            var scale = side / (side + 20);
            var shapes = Drawn(saved, i);
            shapes.Should().HaveCount(2);
            ShouldBe(shapes[0], 0.5 * scale, 0.5 * scale, (side + 19) * scale, (side + 19) * scale);
            ShouldBe(shapes[1], 10 * scale, 10 * scale, side / 100 * scale, side / 100 * scale);
        }
    }

    [Fact]
    public void A_faded_page_as_large_as_the_visible_page_is_one_object_with_what_is_beside_it()
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 900 900] /CropBox [100 100 300 200]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 200]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder()
            .Page(source, default, PdfStampSize.FitPage)
            .Drawing(100, 100, canvas => canvas.Content.Rectangle(0, 0, 100, 100).Fill())
            .Faded(0.4)
            .Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        // The page is halved to 50 by 100, and the stamp, then 100 by 200, halved to the visible part's 100.
        var shapes = Drawn(saved);
        shapes.Should().HaveCount(2).And.OnlyContain(shape => Math.Abs(shape.Opacity - 0.4) < 1e-6 && shape.IsWhole);
        ShouldBe(shapes[0], 187.5, 150, 0.25, 0.25);
        ShouldBe(shapes[1], 175, 100, 50, 50);
        shapes.Select(shape => (shape.Forms.Count, shape.Forms[0])).Distinct().Should().ContainSingle("drawn apart, what overlaps would show through").Which.Count.Should().Be(2);
    }

    [Fact]
    public void A_page_as_large_as_the_page_is_so_once_turned_with_its_stamp()
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 200 100]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 200]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, PdfStampSize.FitPage).Turned(90).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        var shape = Drawn(saved).Single();
        (shape.Origin, shape.Across, shape.Up).Should().Be(((200d, 0d), (200d, 1d), (199d, 0d)));
    }

    [Theory]
    [InlineData("fit")]
    [InlineData("high")]
    public void A_page_larger_than_the_room_its_place_leaves_is_scaled_down_to_it(string kind)
    {
        using var document = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]"]));
        using var source = Open(ImposedDocument.Of(["/MediaBox [0 0 100 100]"]));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source, default, SizeOf(kind)).AtTopRight(20, 10).Build());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        ShouldBe(Drawn(saved).Single(), 0, 10, 0.8, 0.8);
    }

    [Fact]
    public void A_stamp_known_as_another_on_its_page_is_refused_whatever_was_drawn_between_them_and_brings_nothing()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of(1));
        var opened = false;
        Stamper.Draw(document, default, _ => { });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
        Stamper.Draw(document, default, _ => { });
        var count = document.Changes!.Count;
        var second = PdfStamp.CreateBuilder().Page(source).Image(PdfImageSource.FromStream(() =>
        {
            opened = true;
            return new MemoryStream(ImageFiles.Jpeg(10, 10, 1));
        }));

        FluentActions.Invoking(() => Stamper.Stamp(document, second.Build())).Should().Throw<InvalidOperationException>().WithMessage("*KnownAs*");

        (opened, document.Changes.Count).Should().Be((false, count));
        FluentActions.Invoking(() => Stamper.Stamp(document, second.KnownAs("second").Build())).Should().NotThrow();
    }

    /// <summary>One stamp put twice, on another page each time, draws what each of the two calls brought.</summary>
    [Fact]
    public void A_stamp_put_on_again_draws_the_page_as_it_is_then()
    {
        using var document = Open(ImposedDocument.Of(2));
        using var source = Open(ImposedDocument.Of(2));
        var stamp = PdfStamp.CreateBuilder().Page(source).OnPages(^1).Build();
        Stamper.Stamp(document, stamp);
        document.Pages.InsertBlank((PdfPageIndex)2, new PdfRectangle(0, 0, 200, 300));
        source.Pages.RemoveAt((PdfPageIndex)0);
        Stamper.Stamp(document, stamp);

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        Brought(saved, Drawn(saved, 1).Single()).Should().StartWith("% page 0");
        Brought(saved, Drawn(saved, 2).Single()).Should().StartWith("% page 1");
    }

    [Fact]
    public void A_stamp_that_names_no_page_of_the_document_brings_nothing()
    {
        using var document = Open(ImposedDocument.Of([]));
        using var source = Open(ImposedDocument.Of(1));

        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());

        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
    }

    [Fact]
    public void A_page_that_cannot_be_drawn_is_refused_before_anything_changes()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var marked = Open(ImposedDocument.Of(1));
        Stamper.Stamp(marked, PdfStamp.CreateBuilder().Line("COPY").Build());
        var closed = Open(ImposedDocument.Of(1));
        closed.Dispose();
        using var source = Open(ImposedDocument.Of(1));

        Stamping(document).Should().Throw<ArgumentException>().WithParameterName("stamp").WithMessage("*second time*");
        Stamping(Substitute.For<IPdfDocument>()).Should().Throw<ArgumentException>().WithParameterName("stamp");
        Stamping(marked).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
        Stamping(closed).Should().Throw<ObjectDisposedException>();
        marked.Dispose();
        Stamping(marked).Should().Throw<ObjectDisposedException>("closed comes before marked");
        FluentActions.Invoking(() => Stamper.Stamp(closed, PdfStamp.CreateBuilder().Page(source, (PdfPageIndex)1).Build())).Should().Throw<ObjectDisposedException>("the document stamped comes before what it is stamped with");
        Stamping(source, 1).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("stamp").WithMessage("*index 1 of a document of 1*");
        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();

        Action Stamping(IPdfDocument from, int page = 0) => () => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(from, (PdfPageIndex)page).Build());
    }

    [Theory]
    [InlineData("/UserUnit 100000000000000000000")]
    [InlineData("/UserUnit 0.000000001")]
    [InlineData("/MediaBox [0 0 10000000000000 100]")]
    [InlineData("/MediaBox [0 0 100 10000000000000]")]
    public void A_page_of_a_size_no_page_has_is_refused(string entries)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var source = Open(ImposedDocument.Of([entries]));

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build()))
            .Should().Throw<InvalidOperationException>().WithMessage("*no page has such a size*");

        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
    }

    [Fact]
    public void An_encrypted_document_is_neither_drawn_nor_drawn_on()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var encrypted = new PdfReader(reading => reading.AcceptEncrypted()).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"), cancellationToken: TestContext.Current.CancellationToken);
        var opened = new List<PdfDocument>();
        var stream = new MemoryStream(ImageFiles.Jpeg(10, 10, 1));

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(encrypted).Build())).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => PageOverlay.BringImage(encrypted, PdfImageSource.FromStream(() => stream), sized: false, opened, ClaimJudge.None)).Should().Throw<PdfEncryptedException>();

        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
        opened.Should().BeEmpty();
        stream.CanRead.Should().BeFalse("an image that was not brought is closed");
    }

    [Fact]
    public void A_document_edited_while_a_page_is_brought_refuses_it()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var file = new CallbackSource(ImposedDocument.Of(1));
        using var source = new PdfReader().Open(file, ownsSource: false, cancellationToken: TestContext.Current.CancellationToken);
        _ = source.Pages.Count;
        source.Reader.SettleIndex();
        file.OnNextRead = () => document.SetObject(new PdfObjectId(90), PdfString.FromText("edited"));

        FluentActions.Invoking(() => PageOverlay.Bring(document, source, 0)).Should().Throw<InvalidOperationException>().WithMessage("*callback*");

        document.Changes!.Count.Should().Be(1);
    }

    [Fact]
    public void Layers_are_refused_where_no_catalog_can_list_them()
    {
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(ImposedDocument.Of(1)).Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 2 0 R >>", StringComparison.Ordinal));
        using var document = Open(file);
        using var layered = Open(ImposedDocument.Of([""], "/OCProperties << /OCGs [60 0 R] /D << >> >>", more: more => more.WithObject(60, "<< /Type /OCG /Name (Layer) >>")));
        using var plain = Open(ImposedDocument.Of(1));

        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(layered).Build())).Should().Throw<InvalidOperationException>().WithMessage("*no reference to a catalog*");
        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(plain).Build())).Should().NotThrow();
    }

    [Fact]
    public void A_save_over_the_file_of_a_page_drawn_is_refused()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        File.WriteAllBytes(path, ImposedDocument.Of(1));

        try
        {
            using var document = Open(ImposedDocument.Of(1));
            using var source = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());

            FluentActions.Invoking(() => document.Save(path)).Should().Throw<ArgumentException>().WithParameterName("path").WithMessage("*or drawn on it*");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Two_saves_of_the_same_stamp_write_the_same_bytes()
    {
        using var document = Open(ImposedDocument.Of(2));
        using var source = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).Build());

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            Bytes().Should().Equal(Bytes());

            byte[] Bytes()
            {
                using var output = new MemoryStream();
                _ = document.Save(output, new PdfSaveOptions { Mode = mode });
                return output.ToArray();
            }
        }
    }

    [Fact]
    public void An_element_names_a_document_or_a_file_and_a_size()
    {
        using var source = Open(ImposedDocument.Of(1));
        var image = PdfImageSource.FromFile("logo.png");

        new PdfStampPage(source).Should().Be(new PdfStampPage(source, default, PdfStampSize.TrueSize)).And.NotBe(new PdfStampPage(source, (PdfPageIndex)1));
        new PdfStampImage(image).Should().Be(new PdfStampImage(image, PdfStampSize.TrueSize)).And.NotBe(new PdfStampImage(image, PdfStampSize.FitPage));
        FluentActions.Invoking(() => new PdfStampPage(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfStampImage(default)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Page(source, default, null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfStamp.CreateBuilder().Image(image, null!)).Should().Throw<ArgumentNullException>();
    }

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static PdfStampSize SizeOf(string kind) => kind switch
    {
        "wide" => PdfStampSize.Wide(50),
        "high" => PdfStampSize.High(200),
        "fit" => PdfStampSize.FitPage,
        _ => PdfStampSize.TrueSize,
    };

    private static PdfReference[] Forms(StampedPage page) => [.. page.Resources.GetDictionary(PdfName.XObject)!.Select(entry => (PdfReference)entry.Value)];

    /// <summary>Gives what a page shows over its content.</summary>
    private static List<DrawnShape> Drawn(PdfDocument saved, int index = 0)
    {
        var page = StampedPage.Of(saved, index);
        return DrawnShape.Of(page.Suffix, page.Resources);
    }

    /// <summary>Gives the content of the page brought that draws <paramref name="shape"/>.</summary>
    private static string Brought(PdfDocument saved, DrawnShape shape) => Encoding.Latin1.GetString(((PdfStream)saved.GetObject(shape.Forms[^1])!).Decode().Span);

    /// <summary>Holds a shape upright, its lower-left corner at a place, to its size.</summary>
    private static void ShouldBe(DrawnShape shape, double left, double bottom, double width, double height)
    {
        double[] corners = [shape.Origin.X, shape.Origin.Y, shape.Across.X, shape.Across.Y, shape.Up.X, shape.Up.Y];
        double[] expected = [left, bottom, left + width, bottom, left, bottom + height];

        foreach (var (corner, place) in corners.Zip(expected))
        {
            corner.Should().BeApproximately(place, 1e-3, $"{shape} is at {left} {bottom}, of {width} by {height}");
        }
    }
}
