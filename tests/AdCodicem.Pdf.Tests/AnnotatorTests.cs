using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="PdfAnnotator"/> writes on a document's pages.</summary>
public sealed class AnnotatorTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));
    private static readonly PdfRectangle Line = new(20, 200, 120, 212);
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_highlight_added_is_read_back_from_the_document_and_from_what_it_saves(PdfSaveMode mode)
    {
        using var document = Open("/Annots [<< /Subtype /Link /Rect [0 0 1 1] >>]", "");

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight
            .KnownAs("h1").Saying("À vérifier").By("Me Martin").About("Clause 4").At(Noon).Faded(0.5).Colored(new PdfRgbColor(1, 0.5, 0)).Locked()));

        var highlight = added.Should().BeOfType<PdfHighlightAnnotation>().Subject;
        highlight.Page.Value.Should().Be(0);
        highlight.Id.Should().NotBeNull();
        highlight.Area.Should().Be(Line);
        highlight.Quads.Should().Equal(new PdfQuad(Line));
        highlight.Name!.Value.Value.Should().Be("h1");
        highlight.Contents.Should().Be("À vérifier");
        highlight.Author.Should().Be("Me Martin");
        highlight.Subject.Should().Be("Clause 4");
        highlight.Created.Should().Be(Noon);
        highlight.Modified.Should().Be(Noon);
        highlight.Opacity.Should().Be(PdfOpacity.Create(0.5));
        highlight.Color.Should().Be(new PdfRgbColor(1, 0.5, 0));
        highlight.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked);
        highlight.HasAppearance.Should().BeTrue();
        document.Annotations.OnPage((PdfPageIndex)0).Should().HaveCount(2).And.Subject.Last().Should().Be(added);
        document.Annotations.OnPage((PdfPageIndex)1).Should().BeEmpty();

        var (written, _) = OverlaidDocument.Save(document, mode);
        using (written)
        {
            written.Annotations.OfType<PdfHighlightAnnotation>().Should().ContainSingle()
                .Which.Should().Match<PdfHighlightAnnotation>(read => read.Name == highlight.Name && read.Contents == highlight.Contents && read.HasAppearance);
        }
    }

    [Fact]
    public void An_annotation_says_nothing_it_was_not_told()
    {
        using var document = Open("");

        var added = (PdfHighlightAnnotation)Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        added.Contents.Should().BeNull();
        added.Author.Should().BeNull();
        added.Created.Should().BeNull();
        added.Modified.Should().BeNull();
        added.Color.Should().Be(new PdfRgbColor(1, 1, 0));
        added.Flags.Should().Be(PdfAnnotationFlags.Print);
        Dictionary(document, added).Keys.Select(key => key.Value).Should().BeEquivalentTo("Type", "Subtype", "Rect", "F", "C", "QuadPoints", "NM", "P", "AP");
    }

    [Fact]
    public void A_highlight_draws_its_quads_at_once_multiplied_with_the_page()
    {
        using var document = Open("");
        var tilted = new PdfQuad(new PdfPoint(20, 30), new PdfPoint(40, 50), new PdfPoint(25, 25), new PdfPoint(45, 45));

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over([new PdfQuad(Line), tilted], highlight => highlight.Faded(0.25)));

        added.Area.Should().Be(new PdfRectangle(20, 25, 120, 212));
        var form = Dictionary(document, added).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;
        var content = Encoding.ASCII.GetString(form.Decode().Span);
        content.Split('\n').Count(line => line.EndsWith(" m", StringComparison.Ordinal)).Should().Be(2);
        content.Split('\n').Count(line => line == "f").Should().Be(1);
        var state = form.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("ExtGState"))!.Single().Value.AsDictionary()!;
        state.GetName(PdfName.Get("BM"))!.Value.Should().Be("Multiply");
        state.GetNumber(PdfName.Get("ca")).Should().Be(0.25);
    }

    /// <summary>What marks a line of text 14 points high, whose line is a point wide: 20 to 48 along, its foot at 100.</summary>
    [Fact]
    public void A_line_of_text_is_underlined_struck_out_or_underlined_in_a_zigzag()
    {
        var line = new PdfRectangle(20, 100, 24, 114);

        Drawn<PdfUnderlineAnnotation>(PdfUnderline.Over(line), new PdfRectangle(19.5, 99.5, 24.5, 114.5)).Should().Be("1 0 0 RG|1 j|1 w|20 100 m|24 100 l|S");
        Drawn<PdfStrikeOutAnnotation>(PdfStrikeOut.Over(line), new PdfRectangle(19.5, 99.5, 24.5, 114.5)).Should().Be("1 0 0 RG|1 j|1 w|20 107 m|24 107 l|S");
        Drawn<PdfSquigglyAnnotation>(PdfSquiggly.Over(line), new PdfRectangle(18.5, 98.5, 25.5, 115.5))
            .Should().Be("1 0 0 RG|1 j|1 w|20 99 m|21.3333 101 l|22.6667 99 l|24 101 l|S");
    }

    [Fact]
    public void Text_that_is_turned_is_marked_along_its_own_foot()
    {
        // Read upwards: its foot is on the right.
        var up = new PdfQuad(new PdfPoint(100, 20), new PdfPoint(100, 24), new PdfPoint(114, 20), new PdfPoint(114, 24));

        Drawn<PdfUnderlineAnnotation>(PdfUnderline.Over([up]), new PdfRectangle(99.5, 19.5, 114.5, 24.5)).Should().EndWith("|114 20 m|114 24 l|S");
        Drawn<PdfStrikeOutAnnotation>(PdfStrikeOut.Over([up]), new PdfRectangle(99.5, 19.5, 114.5, 24.5)).Should().EndWith("|107 20 m|107 24 l|S");
        Drawn<PdfSquigglyAnnotation>(PdfSquiggly.Over([up]), new PdfRectangle(98.5, 18.5, 115.5, 25.5)).Should().EndWith("|115 20 m|113 21.3333 l|115 22.6667 l|113 24 l|S");
    }

    [Fact]
    public void An_area_and_the_quad_it_is_are_marked_alike()
    {
        IReadOnlyList<PdfQuad> quads = [new(Line)];

        PdfUnderline.Over(Line, underline => underline.Saying("a")).Should().Be(PdfUnderline.Over(quads, underline => underline.Saying("a")));
        PdfStrikeOut.Over(Line, strikeOut => strikeOut.Saying("a")).Should().Be(PdfStrikeOut.Over(quads, strikeOut => strikeOut.Saying("a")));
        PdfSquiggly.Over(Line, squiggly => squiggly.Saying("a")).Should().Be(PdfSquiggly.Over(quads, squiggly => squiggly.Saying("a")));
    }

    [Fact]
    public void Quads_and_points_are_compared_by_their_numbers()
    {
        var quad = new PdfQuad(Line);
        var other = new PdfQuad(new PdfRectangle(0, 0, 1, 2));

        (quad == new PdfQuad(Line)).Should().BeTrue();
        (quad != other).Should().BeTrue();
        quad.Equals((object)other).Should().BeFalse();
        other.ToString().Should().Be("[(0, 2) (1, 2) (0, 0) (1, 0)]");
        (quad.UpperLeft != quad.UpperRight).Should().BeTrue();
        quad.UpperLeft.Equals((object)"a").Should().BeFalse();
        FluentActions.Invoking(() => new PdfPoint(double.NaN, 0)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("x");
        FluentActions.Invoking(() => new PdfPoint(0, double.PositiveInfinity)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("y");
    }

    [Fact]
    public void Corners_named_around_the_text_mark_it_too()
    {
        var around = new PdfQuad(new PdfPoint(20, 114), new PdfPoint(30, 114), new PdfPoint(24, 100), new PdfPoint(20, 100));
        using var document = Open("");

        Annotator.Add(document, (PdfPageIndex)0, PdfUnderline.Over([around])).Should().BeOfType<PdfUnderlineAnnotation>()
            .Which.Quads.Should().Equal(new PdfQuad(new PdfPoint(20, 114), new PdfPoint(30, 114), new PdfPoint(20, 100), new PdfPoint(24, 100)));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    [InlineData(300)]
    public void Text_read_from_right_to_left_that_is_turned_is_underlined_at_its_foot(double turn)
    {
        // Its letters go against their row: the first is at the right where the page is upright.
        var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
        PdfPoint At(double x, double y) => new(100 + (x * cos) - (y * sin), 100 + (x * sin) + (y * cos));
        var line = new PdfQuad(At(40, 14), At(0, 14), At(40, 0), At(0, 0));
        using var document = Open("");

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfUnderline.Over([line])).Should().BeOfType<PdfUnderlineAnnotation>().Which;

        var read = added.Quads.Should().ContainSingle().Which;
        foreach (var (corner, expected) in ((PdfPoint, PdfPoint)[])[(read.LowerLeft, At(0, 0)), (read.LowerRight, At(40, 0)), (read.UpperLeft, At(0, 14)), (read.UpperRight, At(40, 14))])
        {
            double.Hypot(corner.X - expected.X, corner.Y - expected.Y).Should().BeLessThan(0.01);
        }
    }

    [Fact]
    public void Text_read_from_right_to_left_is_underlined_at_its_foot()
    {
        var line = new PdfQuad(new PdfPoint(24, 114), new PdfPoint(20, 114), new PdfPoint(24, 100), new PdfPoint(20, 100));

        Drawn<PdfUnderlineAnnotation>(PdfUnderline.Over([line]), new PdfRectangle(19.5, 99.5, 24.5, 114.5)).Should().EndWith("|20 100 m|24 100 l|S");
    }

    [Fact]
    public void The_same_annotation_put_many_times_is_known_by_as_many_names()
    {
        using var document = Open("");

        for (var i = 0; i < 100; i++)
        {
            _ = Annotator.Add(document, (PdfPageIndex)0, PdfUnderline.Over(Line));
        }

        document.Annotations.Select(annotation => annotation.Name).Distinct().Should().HaveCount(100);
    }

    [Fact]
    public void Layers_no_configuration_orders_are_listed_with_the_one_made()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [""], "/OCProperties << /OCGs [30 0 R] /D << /Name (A) >> >>", more: file => file.WithObject(30, "<< /Type /OCG /Name (Old) >>")));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Review")));

        document.Catalog!.GetDictionary(PdfName.Get("OCProperties"))!.GetDictionary(PdfName.Get("D"))!.GetArray(PdfName.Get("Order"))!.Count.Should().Be(2, "a viewer that lists none without an order would not list the one made");
    }

    [Fact]
    public void Each_piece_of_text_is_marked_by_a_line_of_its_own_width()
    {
        IReadOnlyList<PdfQuad> quads = [new(new PdfRectangle(20, 100, 24, 114)), new(new PdfRectangle(20, 50, 24, 78))];

        Drawn<PdfUnderlineAnnotation>(PdfUnderline.Over(quads, underline => underline.Faded(0.5)), new PdfRectangle(19, 49, 25, 115)).Should().EndWith("|1 w|20 100 m|24 100 l|S|2 w|20 50 m|24 50 l|S");
    }

    [Fact]
    public void A_zigzag_has_so_many_strokes_however_long_and_low_its_text()
    {
        var content = Drawn<PdfSquigglyAnnotation>(PdfSquiggly.Over(new PdfRectangle(0, 100, 10_000, 100.01)), null);

        content.Split('|').Count(line => line.EndsWith(" l", StringComparison.Ordinal)).Should().Be(4096);
        Drawn<PdfSquigglyAnnotation>(PdfSquiggly.Over([new PdfQuad(new PdfPoint(0, 10), new PdfPoint(10, 10), new PdfPoint(5, 0), new PdfPoint(5, 0))]), null).Should().EndWith("|5 0 m|5 0 l|S");
    }

    /// <summary>Marks a page, and gives the operations of the annotation's appearance once saved and read, but for its state.</summary>
    private static string Drawn<T>(PdfTextMarkup markup, PdfRectangle? area)
        where T : PdfTextMarkupAnnotation
    {
        using var document = Open("");
        var added = Annotator.Add(document, (PdfPageIndex)0, markup).Should().BeOfType<T>().Subject;
        added.Color.Should().Be(markup.Color);
        added.Opacity.Should().Be(markup.Opacity);
        added.Quads.Should().HaveCount(markup.Quads.Count);

        if (area is not null)
        {
            added.Area.Should().Be(area);
        }

        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var form = Dictionary(written, written.Annotations.Single()).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;
            var state = form.Dictionary.GetDictionary(PdfName.Resources)?.GetDictionary(PdfName.Get("ExtGState"))?.Single().Value.AsDictionary();
            (state?.GetNumber(PdfName.Get("CA")) ?? 1).Should().Be(markup.Opacity);
            return string.Join('|', Encoding.ASCII.GetString(form.Decode().Span).Split('\n', StringSplitOptions.RemoveEmptyEntries).Where(static line => !line.EndsWith(" gs", StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData(PdfVisibility.EverywhereAlike, PdfAnnotationFlags.Print)]
    [InlineData(PdfVisibility.OnlyWhenPrinted, PdfAnnotationFlags.Print | PdfAnnotationFlags.NoView)]
    [InlineData(PdfVisibility.OnlyOnScreen, PdfAnnotationFlags.None)]
    public void Where_an_annotation_is_seen_is_said_by_its_flags(PdfVisibility visibility, PdfAnnotationFlags flags)
    {
        using var document = Open("");

        Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line) with { Visibility = visibility }).Flags.Should().Be(flags);
    }

    [Fact]
    public void Colors_of_every_space_are_read_back()
    {
        using var document = Open("");

        foreach (var color in (PdfColor[])[new PdfGrayColor(0.25), new PdfRgbColor(0.1, 0.2, 0.3), new PdfCmykColor(0.1, 0.2, 0.3, 0.4)])
        {
            Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line) with { Color = color }).Color.Should().Be(color);
        }
    }

    [Fact]
    public void A_name_not_given_is_derived_and_is_no_other_of_the_page()
    {
        static List<string> Names()
        {
            using var document = Open("", "");
            foreach (var page in (int[])[0, 0, 1, 0])
            {
                _ = Annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(Line));
            }

            _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.Saying("Other")));
            return [.. document.Annotations.Select(annotation => annotation.Name!.Value.Value)];
        }

        var names = Names();

        names.Should().HaveCount(5).And.OnlyHaveUniqueItems();
        Names().Should().Equal(names);
    }

    [Fact]
    public void A_name_the_page_has_is_refused_and_nothing_is_edited()
    {
        using var document = Open("/Annots [<< /Subtype /Link /NM (taken) >>]", "");
        var named = PdfHighlight.Over(Line, highlight => highlight.KnownAs("taken"));

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, named)).Should().Throw<InvalidOperationException>().WithMessage("Page 0 has an annotation known as taken already*");
        document.Changes.Should().BeNull();
        _ = Annotator.Add(document, (PdfPageIndex)1, named);
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)1, named)).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void An_annotation_put_on_a_page_whose_array_another_shares_is_on_that_page_alone()
    {
        using var document = Open(file => file.WithObject(40, "[<< /Subtype /Link >>]"), "/Annots 40 0 R", "/Annots 40 0 R");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        document.Annotations.OnPage((PdfPageIndex)0).Should().HaveCount(2);
        document.Annotations.OnPage((PdfPageIndex)1).Should().ContainSingle();
    }

    [Fact]
    public void A_layer_named_is_the_document_s_or_is_made_shown()
    {
        using var document = Open("");
        var first = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Review")));
        var second = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Review")));
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Other")));

        first.Layer.Should().Be("Review");
        LayerOf(second).Should().Be(LayerOf(first));
        var properties = document.Catalog!.GetDictionary(PdfName.Get("OCProperties"))!;
        properties.GetArray(PdfName.Get("OCGs"))!.Count.Should().Be(2);
        var configuration = properties.GetDictionary(PdfName.Get("D"))!;
        configuration.GetArray(PdfName.Get("Order"))!.Count.Should().Be(2);
        configuration.GetText(PdfName.Get("Name")).Should().Be("Layers");
        document.Layers.VisibilityFor(PdfLayerEvent.View).Shows(document.Layers.First()).Should().BeTrue();

        PdfObjectId LayerOf(PdfAnnotation annotation) => ((PdfReference)Dictionary(document, annotation).GetRaw(PdfName.Get("OC"))!).Id;
    }

    [Fact]
    public void A_layer_made_leaves_each_configuration_named_and_ordering_every_layer()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [""],
            "/OCProperties << /OCGs [30 0 R] /D << /Name () /Order [30 0 R] >> /Configs [<< /Name (Layers) /Order [30 0 R] >> << /Name (Layers 2) >> 31 0 R] >>",
            more: file => file.WithObject(30, "<< /Type /OCG /Name (Old) >>").WithObject(31, "<< /Order [30 0 R] >>")));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Review")));

        var properties = document.Catalog!.GetDictionary(PdfName.Get("OCProperties"))!;
        var configuration = properties.GetDictionary(PdfName.Get("D"))!;
        configuration.GetText(PdfName.Get("Name")).Should().Be("Layers 3");
        configuration.GetArray(PdfName.Get("Order"))!.Count.Should().Be(2);
        properties.GetArray(PdfName.Get("Configs"))!.Select(other => other.AsDictionary()!.GetArray(PdfName.Get("Order"))?.Count ?? 0).Should().Equal(2, 0, 2);
    }

    [Fact]
    public void A_layer_needs_a_catalog_that_lists_it_and_is_undone_without()
    {
        // The trailer gives the catalog written in it, which no object is.
        var file = ImposedDocument.Of([""], trailer: "/Root << /Type /Catalog /Pages 2 0 R >>");
        file[file.AsSpan().LastIndexOf("/Root 1 0 R"u8) + 4] = (byte)'f';
        using var document = (PdfDocument)new PdfReader().Open(file);
        document.Pages.Count.Should().Be(1);

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.InLayer("Review"))))
            .Should().Throw<InvalidOperationException>();
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void An_annotation_raises_the_document_to_the_version_it_needs()
    {
        static string Version(PdfAnnotationSpec annotation, bool isAnswered = false)
        {
            using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>")
                .BuildClassic(1, version: "1.3"));
            var added = Annotator.Add(document, (PdfPageIndex)0, annotation);

            if (isAnswered)
            {
                _ = Annotator.Review(document, added, PdfReviewState.Accepted);
            }

            using var output = new MemoryStream();
            document.Save(output);
            return Encoding.ASCII.GetString(output.ToArray(), 0, 8);
        }

        Version(PdfHighlight.Over(Line)).Should().Be("%PDF-1.4");
        Version(PdfHighlight.Over(Line, highlight => highlight.At(Noon))).Should().Be("%PDF-1.5");
        Version(PdfHighlight.Over(Line, highlight => highlight.InLayer("Review"))).Should().Be("%PDF-1.5");
        Version(PdfUnderline.Over(Line)).Should().Be("%PDF-1.4", "it has a name");
        Version(PdfUnderline.Over(Line, underline => underline.About("Clause 4"))).Should().Be("%PDF-1.5");
        Version(PdfStrikeOut.Over(Line)).Should().Be("%PDF-1.4");
        Version(PdfStrikeOut.Over(Line, strikeOut => strikeOut.Faded(0.5))).Should().Be("%PDF-1.4");
        Version(PdfSquiggly.Over(Line)).Should().Be("%PDF-1.4");
        Version(PdfNote.At(50, 50)).Should().Be("%PDF-1.4");
        Version(PdfCaret.At(50, 50)).Should().Be("%PDF-1.5");
        Version(PdfNote.At(50, 50), isAnswered: true).Should().Be("%PDF-1.6");
    }

    [Fact]
    public void What_is_written_is_the_same_in_every_culture()
    {
        static byte[] Written(string culture)
        {
            var before = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                using var document = Open("");
                _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20.5, 30.25, 50, 60), highlight => highlight.At(Noon).Faded(0.5).InLayer("Review")));
                using var output = new MemoryStream();
                document.Save(output);
                return output.ToArray();
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }

        Written("fr-FR").Should().Equal(Written("ar-SA")).And.Equal(Written(""));
    }

    [Fact]
    public void What_cannot_be_annotated_is_refused()
    {
        using var document = Open("");
        using var direct = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [<< /Type /Page /MediaBox [0 0 200 300] >>] >>")
            .BuildClassic(1));
        var highlight = PdfHighlight.Over(Line);

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)1, highlight)).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Annotator.Add(null!, (PdfPageIndex)0, highlight)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, null!)).Should().Throw<ArgumentNullException>().WithParameterName("annotation");
        FluentActions.Invoking(() => Annotator.Add(Substitute.For<IPdfDocument>(), (PdfPageIndex)0, highlight)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfAnnotator(Substitute.For<IPdfFontRegistry>())).Should().Throw<ArgumentException>().WithParameterName("fonts");
        FluentActions.Invoking(() => Annotator.Add(direct, (PdfPageIndex)0, highlight)).Should().Throw<InvalidOperationException>().WithMessage("Page 0 is no page object*");
    }

    [Fact]
    public void An_encrypted_document_gives_and_takes_no_annotation()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => document.Annotations.GetEnumerator()).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => document.Annotations.OnPage((PdfPageIndex)0)).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line))).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void Text_a_quad_or_an_area_lies_on_nothing_of_is_refused()
    {
        var flat = new PdfQuad(new PdfPoint(0, 0), new PdfPoint(10, 0), new PdfPoint(0, 0), new PdfPoint(10, 0));

        FluentActions.Invoking(() => PdfHighlight.Over([])).Should().Throw<ArgumentException>().WithParameterName("quads");
        FluentActions.Invoking(() => PdfHighlight.Over([flat])).Should().Throw<ArgumentException>().WithParameterName("quads");
        FluentActions.Invoking(() => PdfHighlight.Over((IReadOnlyList<PdfQuad>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => PdfHighlight.Over(new PdfRectangle(1, 1, 1, 5))).Should().Throw<ArgumentException>().WithParameterName("area");
        FluentActions.Invoking(() => PdfHighlight.Over(Line, null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
        FluentActions.Invoking(() => PdfHighlight.Over(Line) with { Contents = "a\ud800" }).Should().Throw<ArgumentException>();
        PdfHighlight.Over(Line).Should().Be(PdfHighlight.Over([new PdfQuad(Line)])).And.NotBe(PdfHighlight.Over(new PdfRectangle(0, 0, 1, 1)));
        PdfHighlight.Over(Line).GetHashCode().Should().Be(PdfHighlight.Over([new PdfQuad(Line)]).GetHashCode());
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void A_certified_document_takes_an_annotation_where_it_permits_them(int permission, bool allowed)
    {
        var file = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: $"/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P {permission} /V /1.2 >> >>]"))
            .BuildClassic(1);
        using var document = (PdfDocument)new PdfReader().Open(SignedFiles.Cover(file, file.Length));
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var save = () => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });

        if (allowed)
        {
            save.Should().NotThrow();
        }
        else
        {
            save.Should().Throw<PdfSignatureInvalidationException>().WithMessage("*a change of class Annotation*");
        }
    }

    [Fact]
    public void An_appearance_with_text_is_drawn_by_the_save_with_the_fonts_it_embeds()
    {
        using var document = Open("");
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var appearance = new AnnotationAppearance.Saved(Line, static canvas => canvas.DrawText("Seen", 20, 200, PdfTextStyle.Default));
        var form = ((PdfReference)Dictionary(document, added).GetDictionary(PdfName.Get("AP"))!.GetRaw(PdfName.Get("N"))!).Id;
        document.Changes!.Draw(form.Number, new PendingAppearance.Drawing(appearance, new PdfFontRegistry()));

        FluentActions.Invoking(() => document.Pages.Extract(Stream.Null, [(PdfPageIndex)0])).Should().Throw<InvalidOperationException>().WithMessage("Annotations were put*");

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            var (written, _) = OverlaidDocument.Save(document, mode);

            using (written)
            {
                var stream = Dictionary(written, written.Annotations.Single()).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;
                Encoding.Latin1.GetString(stream.Decode().Span).Should().Contain("BT");
                stream.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Get("Font"))!.Count.Should().Be(1);
            }
        }

        document.SetObject(form, document.GetObject(form));
        document.Changes!.HasAppearances.Should().BeFalse();
    }

    [Fact]
    public void What_a_page_was_before_an_annotation_stays_as_it_was()
    {
        using var document = Open("");
        var page = document.Pages[(PdfPageIndex)0].Id!.Value;
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var (held, before) = ((PdfDictionary)document.GetObject(page), document.MarkChanges());

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        held.GetArray(PdfName.Get("Annots")).Should().ContainSingle();
        document.Annotations.Should().HaveCount(2);
        document.RestoreChanges(before);
        document.Annotations.Should().ContainSingle();
    }

    [Fact]
    public void Annotating_a_page_costs_no_more_where_the_document_has_thousands()
    {
        const int Count = 100;
        using var document = Open([.. Enumerable.Repeat(string.Empty, 3000)]);
        _ = Annotator.Add(document, default, PdfNote.At(20, 20));
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 1; i <= Count; i++)
        {
            _ = Annotator.Add(document, (PdfPageIndex)i, PdfNote.At(20, 20));
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Count * 64L * 1024, "the list of the pages alone, walked again for each, takes ten times as much");

        // What changes the pages between two annotations is seen all the same.
        document.Pages.RemoveAt((PdfPageIndex)0);
        Annotator.Add(document, (PdfPageIndex)(Count - 1), PdfNote.At(40, 20)).Page.Should().Be((PdfPageIndex)(Count - 1));
        document.Annotations.Count(annotation => annotation.Subtype == PdfAnnotationSubtype.Text && annotation.Page == (PdfPageIndex)(Count - 1)).Should().Be(2);
        document.Pages.Count.Should().Be(2999);
    }

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static PdfDocument Open(Action<TestPdfBuilder> more, params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: more));
}
