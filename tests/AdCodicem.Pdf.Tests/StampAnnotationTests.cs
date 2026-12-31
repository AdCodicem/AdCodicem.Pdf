using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>A stamp put as an annotation (M11, slice 4): what it says, where it stands, what it draws, and what refuses it.</summary>
public sealed class StampAnnotationTests
{
    private static readonly PdfAnnotator Annotator = new();
    private static readonly PdfTextStyle Large = PdfTextStyle.CreateBuilder().OfSize(40).Build();
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_stamp_is_an_annotation_on_each_of_its_pages(PdfSaveMode mode)
    {
        using var document = Open("", "", "");
        var stamp = PdfStamp.CreateBuilder().Line("PAID").Faded(0.5).OnPages(0, 2).Build();

        var added = Annotator.Stamp(document, stamp, options => options
            .KnownAs("paid").Meaning(PdfStampName.Approved).Saying("Payé").By("Me Martin").About("Invoice 7").At(Noon).Locked());

        added.Select(annotation => annotation.Page.Value).Should().Equal(0, 2);
        added.Should().AllSatisfy(annotation =>
        {
            annotation.Name!.Value.Value.Should().Be("paid");
            annotation.StampName.Should().Be(PdfStampName.Approved);
            annotation.Contents.Should().Be("Payé");
            annotation.Author.Should().Be("Me Martin");
            annotation.Subject.Should().Be("Invoice 7");
            annotation.Created.Should().Be(Noon);
            annotation.Modified.Should().Be(Noon);
            annotation.Opacity.Should().Be(PdfOpacity.Create(0.5));
            annotation.Color.Should().BeNull("a stamp has colors of its own");
            annotation.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked);
        });

        var (written, result) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            result.Report.Entries.Should().BeEmpty();
            written.Diagnostics.Should().BeEmpty();
            var read = written.Annotations.OfType<PdfStampAnnotation>().ToArray();
            read.Select(annotation => annotation.Page.Value).Should().Equal(0, 2);
            read.Should().AllSatisfy(annotation => TextOf(written, annotation).Should().Be("PAID"));
            new PdfStamper().Find(written).Should().BeEmpty("an annotation is no mark of the page");
            written.Pages[default].Dictionary.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>("the page's content is left alone");
        }
    }

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, PdfAnnotationFlags.Print)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView)]
    [InlineData(PdfVisibility.OnlyOnScreen, PdfAnnotationFlags.None)]
    public void A_stamp_is_in_its_layer_and_seen_where_it_is_asked(PdfVisibility visibility, PdfAnnotationFlags flags)
    {
        using var document = Open("", "");

        var added = Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAID").InLayer("Office use").Build() with { Visibility = visibility });

        added.Should().HaveCount(2).And.AllSatisfy(annotation => (annotation.Layer, annotation.Flags).Should().Be(("Office use", flags)));
        document.Layers.Select(static layer => layer.Name).Should().Equal("Office use");
    }

    [Fact]
    public void A_stamp_seen_on_paper_alone_breaks_the_claim_of_the_document()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("vendor/verapdf/pdfa1b-annotations-pass.pdf"));
        var stamp = PdfStamp.CreateBuilder().Drawing(20, 20, static canvas => canvas.Content.Rectangle(0, 0, 20, 20).Fill()).Build();

        FluentActions.Invoking(() => Annotator.Stamp(document, stamp with { Visibility = PdfVisibility.OnlyWhenPrinted })).Should().Throw<PdfConformanceException>();
        FluentActions.Invoking(() => Annotator.Stamp(document, stamp with { Layer = (PdfLayerName)"Office use" })).Should().Throw<PdfConformanceException>();
        document.Layers.Should().BeEmpty();
        Annotator.Stamp(document, stamp).Should().ContainSingle();
    }

    [Fact]
    public void A_stamp_says_nothing_it_was_not_told()
    {
        using var document = Open("");

        var added = Annotator.Stamp(document, Stating("PAID")).Should().ContainSingle().Subject;

        Dictionary(document, added).Keys.Select(key => key.Value).Should().BeEquivalentTo("Type", "Subtype", "Rect", "F", "NM", "P", "AP");
        added.StampName.Should().Be(PdfStampName.Draft, "it is what a reader takes one that says nothing for");
    }

    [Fact]
    public void A_stamp_that_names_no_page_of_the_document_is_put_nowhere()
    {
        using var document = Open("");

        Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAID").OnPages(PdfPageSelection.Parse("1-z:even")).Build()).Should().BeEmpty();

        document.Changes.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Rotate 90")]
    [InlineData("/Rotate 180 /UserUnit 2")]
    [InlineData("/Rotate 270 /CropBox [20 30 180 250]")]
    [InlineData("/MediaBox [-50 30 550 830] /CropBox [0 100 400 700] /UserUnit 2.5")]
    public void A_stamp_stands_where_a_stamper_puts_it_and_within_its_box(string page)
    {
        foreach (var angle in new[] { 0d, 30, 90, 135, -45 })
        {
            foreach (var anchor in new[] { PdfMarkAnchor.TopLeft, PdfMarkAnchor.Center, PdfMarkAnchor.BottomRight })
            {
                var stamp = PdfStamp.CreateBuilder().Drawing(60, 20, static canvas => canvas.Content.Rectangle(0, 0, 60, 20).Fill()).Turned(angle).Build()
                    with
                { Place = new PdfMarkPlace { Anchor = anchor, HorizontalOffset = 11, VerticalOffset = 7 } };
                using var annotated = Open(page);
                using var stamped = Open(page);
                var added = Annotator.Stamp(annotated, stamp).Should().ContainSingle().Subject;
                new PdfStamper().Stamp(stamped, stamp);
                using var written = OverlaidDocument.Save(annotated, PdfSaveMode.FullRewrite).Written;
                using var expected = OverlaidDocument.Save(stamped, PdfSaveMode.FullRewrite).Written;

                var annotation = written.Annotations.OfType<PdfStampAnnotation>().Should().ContainSingle().Subject;
                var form = Appearance(written, annotation);
                var shape = ShapeOf(form);
                var page0 = StampedPage.Of(expected);
                var put = DrawnShape.Of(page0.Suffix, page0.Resources).Should().ContainSingle().Subject;
                (shape.Origin, shape.Across, shape.Up).Should().Be((put.Origin, put.Across, put.Up), "one code draws both");

                var box = ImposedDocument.Numbers(form.Dictionary.Get(PdfName.Get("BBox")));
                box.Should().Equal(ImposedDocument.Numbers(Dictionary(written, annotation).Get(PdfName.Get("Rect"))), "a viewer then moves nothing");
                (double X, double Y)[] corners = [shape.Origin, shape.Across, shape.Up, (shape.Across.X + shape.Up.X - shape.Origin.X, shape.Across.Y + shape.Up.Y - shape.Origin.Y)];
                var unit = Math.Sqrt(Math.Pow(shape.Across.X - shape.Origin.X, 2) + Math.Pow(shape.Across.Y - shape.Origin.Y, 2)) / 60;

                // A point of room on each side, turned with it: at most its diagonal.
                (corners.Min(corner => corner.X) - box[0]).Should().BeInRange(0.99 * unit, 1.42 * unit);
                (corners.Min(corner => corner.Y) - box[1]).Should().BeInRange(0.99 * unit, 1.42 * unit);
                (box[2] - corners.Max(corner => corner.X)).Should().BeInRange(0.99 * unit, 1.42 * unit);
                (box[3] - corners.Max(corner => corner.Y)).Should().BeInRange(0.99 * unit, 1.42 * unit);
                added.Area!.Value.Width.Should().BeApproximately(box[2] - box[0], 0.001);
            }
        }
    }

    [Fact]
    public void The_box_holds_what_letters_reach_past_their_lines_and_a_frame()
    {
        using var document = Open("", "");
        var plain = PdfStamp.CreateBuilder().Line("ÇÅj", Large).OnPages(0).Build();
        var framed = PdfStamp.CreateBuilder().Line("ÇÅj", Large).Framed(frame => frame.Padded(20)).OnPages(1).Build();

        var bare = Annotator.Stamp(document, plain).Single().Area!.Value;
        var held = Annotator.Stamp(document, framed).Single().Area!.Value;

        bare.Height.Should().BeApproximately((40 * 1.2) + (2 * 40 * 1.2 * 0.25), 0.01);
        held.Height.Should().BeApproximately((40 * 1.2) + (2 * (20 + 1)) + 2, 0.01, "the frame's own room is enough");
    }

    [Fact]
    public void The_fields_are_filled_when_the_stamp_is_put()
    {
        using var document = Open("", "");
        var stamp = PdfStamp.CreateBuilder().Line("{page} of {pages}").Drawing(10, 10, (canvas, page) => canvas.DrawText($"No {page.Number}/{page.Count}", 0, 0, PdfTextStyle.Default)).Build();

        var added = Annotator.Stamp(document, stamp);
        document.Pages.RemoveAt((PdfPageIndex)0);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        added.Should().HaveCount(2);
        TextOf(written, written.Annotations.OfType<PdfStampAnnotation>().Single()).Should().Contain("2 of 2").And.Contain("No 2/2");
    }

    [Fact]
    public void A_field_filled_with_nothing_is_reported_when_the_stamp_is_put()
    {
        using var document = Open("");

        _ = Annotator.Stamp(document, Stating("{title}."));

        using var written = Saved(document, out var report);
        report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StampFieldEmpty);
    }

    [Fact]
    public void A_drawing_larger_than_its_page_is_scaled_down_and_reported()
    {
        using var document = Open("");
        var stamp = PdfStamp.CreateBuilder().Drawing(400, 100, static canvas => canvas.DrawText("x", 0, 0, PdfTextStyle.Default)).Build();

        var added = Annotator.Stamp(document, stamp).Single();

        added.Area!.Value.Width.Should().BeInRange(199, 203);
        using var written = Saved(document, out var report);
        report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.MarkScaledDown);
    }

    [Fact]
    public void A_page_and_an_image_are_brought_once_for_all_the_pages()
    {
        using var document = Open("", "");
        using var source = Open("/MediaBox [0 0 50 40]");
        var image = ImageFiles.Jpeg(100, 50, 1, ImageFiles.Jfif(1, 72, 72));
        var stamp = PdfStamp.CreateBuilder().Page(source).Image(PdfImageSource.FromStream(() => new MemoryStream(image)), PdfStampSize.High(20)).Build();

        Annotator.Stamp(document, stamp).Should().HaveCount(2);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var drawn = written.Annotations.Select(annotation => FormsOf(Appearance(written, annotation))).ToArray();
        drawn[0].Should().HaveCount(2);
        drawn[0].Should().AllSatisfy(forms => forms.Should().NotBeEmpty());
        drawn[1].Should().BeEquivalentTo(drawn[0], order => order.WithStrictOrdering());
        written.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_stamp_under_the_page_is_refused()
    {
        using var document = Open("");
        var stamp = Stating("PAID") with { Depth = PdfMarkDepth.Under };

        FluentActions.Invoking(() => Annotator.Stamp(document, stamp)).Should().Throw<ArgumentException>().WithParameterName("stamp");
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void A_stamp_refused_on_one_page_is_on_none()
    {
        using var document = Open("", "/Annots [<< /Subtype /Link /Rect [0 0 1 1] /NM (paid) >>]");

        FluentActions.Invoking(() => Annotator.Stamp(document, Stating("PAID"), options => options.KnownAs("paid"))).Should().Throw<InvalidOperationException>();

        document.Annotations.Should().ContainSingle();
        document.Annotations.OnPage(default).Should().BeEmpty();
    }

    [Fact]
    public void What_the_pages_repeat_is_bounded()
    {
        var file = ImposedDocument.Of([.. Enumerable.Repeat("", 100)], more: builder => builder.WithObject(5, $"<< /Title ({new string('t', 1000)}) >>"), trailer: "/Info 5 0 R");
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1_000_000 };
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        FluentActions.Invoking(() => Annotator.Stamp(document, Stating("{title}"))).Should().Throw<PdfLimitExceededException>().WithMessage("*MaxContentCheckLength*");

        document.Annotations.Should().BeEmpty();
        Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("{title}").OnPages(0).Build()).Should().ContainSingle();
    }

    [Fact]
    public void A_claim_is_kept_or_let_go_as_the_policy_says()
    {
        const string Ua = "pdfuaid:part=\"1\"";
        using var kept = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(Ua, 3));
        FluentActions.Invoking(() => Annotator.Stamp(kept, Stating("PAID"))).Should().Throw<PdfConformanceException>();
        kept.Annotations.Should().BeEmpty();

        using var document = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(Ua, 3));
        new PdfAnnotator(options => options.RemoveBrokenClaims()).Stamp(document, Stating("PAID")).Should().ContainSingle();
        using var written = Saved(document, out var report);
        report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.AnnotateConformanceClaimRemoved);
        written.Annotations.Should().ContainSingle();
    }

    [Fact]
    public void A_claim_a_drawing_breaks_is_kept_or_let_go_by_the_save()
    {
        const string A2 = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"";
        var stamp = PdfStamp.CreateBuilder().Drawing(60, 20, canvas => canvas.Content.SetFillColor(new PdfCmykColor(1, 0, 0, 0)).Rectangle(0, 0, 60, 20).Fill()).Build();
        using var kept = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(A2, 3));
        _ = Annotator.Stamp(kept, stamp);
        FluentActions.Invoking(() => kept.Save(Stream.Null)).Should().Throw<PdfConformanceException>().Which.Message.Should().Contain("annotation").And.NotContain("stamper");

        using var document = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(A2, 3));
        _ = new PdfAnnotator(options => options.RemoveBrokenClaims()).Stamp(document, stamp);
        using var written = Saved(document, out var report);
        report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.AnnotateConformanceClaimRemoved);
        written.Annotations.Should().ContainSingle();

        // A mark beside it breaks the claim too: each is said.
        using var both = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming(A2, 3));
        _ = new PdfAnnotator(options => options.RemoveBrokenClaims()).Stamp(both, stamp);
        new PdfStamper(options => options.RemoveBrokenClaims()).Stamp(both, stamp);
        using var marked = Saved(both, out var said);
        said.Entries.Select(entry => entry.Code).Should().BeEquivalentTo([PdfOperationCode.StampConformanceClaimRemoved, PdfOperationCode.AnnotateConformanceClaimRemoved]);
    }

    [Fact]
    public void What_a_stamper_refuses_is_refused_and_nothing_is_put()
    {
        using var document = Open("");
        using var source = Open("");
        Action<PdfStampBuilder>[] outside = [stamp => stamp.Page(source, (PdfPageIndex)1), stamp => stamp.Line("x").OnPages(1)];

        foreach (var configure in outside)
        {
            FluentActions.Invoking(() => Annotator.Stamp(document, Built(configure))).Should().Throw<ArgumentOutOfRangeException>();
        }

        FluentActions.Invoking(() => Annotator.Stamp(document, Built(stamp => stamp.Page(document)))).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Annotator.Stamp(document, Built(stamp => stamp.Line("x").OnPages(PdfPageSelection.Parse("label:zz"))))).Should().Throw<ArgumentException>();
        _ = Annotator.Stamp(source, Stating("PAID"));
        FluentActions.Invoking(() => Annotator.Stamp(document, Built(stamp => stamp.Page(source)))).Should().Throw<InvalidOperationException>();
        document.Annotations.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/MediaBox [0 0 300 400] /UserUnit 10000000000000000")]
    [InlineData("/MediaBox [100000000000000000000 0 100000000000000020000 100]")]
    [InlineData("/MediaBox [-100000000000000020000 -100000000000000020000 -100000000000000000000 -100000000000000000000]")]
    [InlineData("/MediaBox [0 0 100000000000000000000000000000000000000 100000000000000000000000000000000000000]")]
    public void A_page_on_which_a_stamp_covers_nothing_is_saved_all_the_same(string page)
    {
        using var document = Open(page);
        _ = Annotator.Stamp(document, Stating("PAID"));

        using var written = Saved(document, out _);

        written.Annotations.Should().ContainSingle();
    }

    [Fact]
    public void A_stamp_that_covers_nothing_at_the_edge_of_a_page_stays_on_it()
    {
        // As narrow as a page goes: the middle of it is its left edge.
        using var document = Open($"/MediaBox [0 0 0.{new string('0', 323)}5 400]");

        Annotator.Stamp(document, Stating("PAID")).Single().Area!.Value.Left.Should().Be(0);
    }

    [Theory]
    [InlineData(1e20)]
    [InlineData(-1e20)]
    [InlineData(float.MaxValue)]
    [InlineData(-float.MaxValue)]
    public void A_stamp_as_far_as_numbers_go_is_saved(double away)
    {
        using var document = Open("");
        _ = Annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAID").AtTopLeft(away, 0).Build());

        using var written = Saved(document, out _);

        written.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData(64_000, true)]
    [InlineData(63_999, false)]
    public void The_annotations_pages_share_are_given_to_each_within_a_limit(int limit, bool isPut)
    {
        // Three pages and one array of a thousand: two copies more than the file holds, of 32 bytes an entry.
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.CreateBuilder().CapContentCheckLength(limit).Build() }).Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 300 400] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots 7 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots 7 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>")
            .WithObject(6, "7 0 R")
            .WithObject(7, $"[{string.Concat(Enumerable.Repeat("8 0 R ", 1000))}]")
            .WithObject(8, "<< /Type /Annot /Subtype /Text /Rect [0 0 9 9] >>")
            .BuildClassic(1));
        var put = () => Annotator.Stamp(document, Stating("PAID"));

        if (isPut)
        {
            put().Should().HaveCount(3);
            // Counted in the pages' arrays: listing the annotations is weighed against the same limit, and three thousand pass it.
            document.Pages.Select(page => page.Dictionary.GetArray(AnnotationKeys.Annots)!.Count).Should().Equal(1001, 1001, 1001);
        }
        else
        {
            put.Should().Throw<PdfLimitExceededException>().Which.Message.Should().Contain("share").And.Contain(nameof(PdfReaderLimits.MaxContentCheckLength));
            document.Changes?.IsEmpty.Should().NotBe(false);
        }
    }

    [Fact]
    public void What_a_stamp_brings_goes_with_it_where_its_name_is_taken()
    {
        using var source = Open("");
        using var document = Open("");
        void Put(PdfStamp stamp) => Annotator.Stamp(document, stamp, options => options.KnownAs("one"));
        Put(Stating("PAID"));
        var before = document.Changes!.Count;

        FluentActions.Invoking(() => Put(PdfStamp.CreateBuilder().Page(source).Build())).Should().Throw<InvalidOperationException>();

        document.Changes.Count.Should().Be(before);
    }

    [Fact]
    public void A_claim_stays_where_the_name_of_what_breaks_it_is_taken()
    {
        using var document = (PdfDocument)new PdfReader().Open(StampConformanceTests.Claiming("pdfaid:part=\"1\" pdfaid:conformance=\"B\"", 3));
        var annotator = new PdfAnnotator(options => options.RemoveBrokenClaims());
        void Put(PdfStamp stamp) => annotator.Stamp(document, stamp, options => options.KnownAs("one"));
        Put(Stating("PAID"));
        var before = document.Changes!.Count;

        FluentActions.Invoking(() => Put(PdfStamp.CreateBuilder().Line("PAID").Faded(0.5).Build())).Should().Throw<InvalidOperationException>();

        document.Changes.Count.Should().Be(before);
        using var written = Saved(document, out var report);
        report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_stamp_is_laid_out_on_the_page_as_it_was()
    {
        using var document = Open("");
        var added = Annotator.Stamp(document, Stating("PAID")).Single();
        document.Pages.Only(0).Crop(PdfCropArea.Margins(20, 30, 0, 0));

        using var written = Saved(document, out _);

        written.Annotations.Single().Area.Should().Be(added.Area);
        Appearance(written, written.Annotations.Single()).Dictionary.Entry("BBox").Should().NotBeNull();
    }

    [Fact]
    public void Nothing_null_is_taken_and_options_hold_what_names_something()
    {
        using var document = Open("");
        var stamp = Stating("PAID");

        FluentActions.Invoking(() => Annotator.Stamp(null!, stamp)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => Annotator.Stamp(document, null!)).Should().Throw<ArgumentNullException>().WithParameterName("stamp");
        FluentActions.Invoking(() => Annotator.Stamp(document, stamp, (Action<PdfStampAnnotationOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => ((IPdfAnnotator)null!).Stamp(document, stamp, _ => { })).Should().Throw<ArgumentNullException>().WithParameterName("annotator");
#pragma warning disable VO0010 // The default instance is what is refused.
        FluentActions.Invoking(() => new PdfStampAnnotationOptions { Name = default(PdfAnnotationName) }).Should().Throw<ArgumentException>().WithParameterName("Name");
        FluentActions.Invoking(() => new PdfStampAnnotationOptions { Meaning = default(PdfStampName) }).Should().Throw<ArgumentException>().WithParameterName("Meaning");
#pragma warning restore VO0010
        FluentActions.Invoking(() => new PdfStampAnnotationOptions { Contents = "\ud800" }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStampAnnotationOptions { Author = "\ud800" }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStampAnnotationOptions { Subject = "\ud800" }).Should().Throw<ArgumentException>();
        new PdfStampAnnotationOptions { Name = null, Meaning = null, Contents = null }.Should().Be(PdfStampAnnotationOptions.Default);
    }

    private static PdfStamp Stating(string text) => PdfStamp.CreateBuilder().Line(text).Build();

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static PdfStamp Built(Action<PdfStampBuilder> configure)
    {
        var builder = PdfStamp.CreateBuilder();
        configure(builder);
        return builder.Build();
    }

    private static PdfDocument Saved(PdfDocument document, out PdfOperationReport report)
    {
        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        report = result.Report;
        return written;
    }

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfStream Appearance(PdfDocument document, PdfAnnotation annotation) =>
        (PdfStream)Dictionary(document, annotation).GetDictionary(PdfName.Get("AP"))!.Get(PdfName.Get("N"))!;

    private static string Text(PdfStream form) => Encoding.Latin1.GetString(form.Decode().Span);

    private static string TextOf(PdfDocument document, PdfAnnotation annotation) =>
        Appearance(document, annotation) is var form ? string.Concat(ShownText.Of(Text(form), form.Dictionary.GetDictionary(PdfName.Resources)!).Select(shown => shown.Text)) : "";

    private static PdfObjectId[][] FormsOf(PdfStream form) =>
        [.. DrawnShape.Of(Text(form), form.Dictionary.GetDictionary(PdfName.Resources)!).Select(shape => shape.Forms.ToArray())];

    private static DrawnShape ShapeOf(PdfStream form) => DrawnShape.Of(Text(form), form.Dictionary.GetDictionary(PdfName.Resources)!).Should().ContainSingle().Subject;
}
