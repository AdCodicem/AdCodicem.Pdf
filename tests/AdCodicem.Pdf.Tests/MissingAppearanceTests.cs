using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfAnnotator.DrawMissingAppearances"/> gives the annotations of a file that have no appearance.</summary>
public sealed class MissingAppearanceTests
{
    private const string Quads = "/QuadPoints [20 212 120 212 20 200 120 200]";
    private static readonly int[] Corners = [20, 212, 120, 212, 20, 200, 120, 200];
    private static readonly PdfColor Green = new PdfRgbColor(0, 1, 0);
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_highlight_is_drawn_as_one_we_write_and_keeps_what_it_says(PdfSaveMode mode)
    {
        using var document = Open(
            file => file.WithObject(40, $"<< /Subtype /Highlight /Rect [0 0 1 1] /T (A) /C [1 0.5 0] /CA 0.5 /AS /Off /AP << /N << /On null >> >> {Quads} >>"),
            $"/Annots [40 0 R << /Subtype /Highlight /Contents (direct) {Quads} >>]");
        var alike = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212), highlight => highlight.Colored(new PdfRgbColor(1, 0.5, 0)).Faded(0.5)));

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(0, "none is without any more");
        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            saved.Report.Entries.Should().BeEmpty();
            var read = written.Annotations.Cast<PdfHighlightAnnotation>().ToArray();
            read.Should().OnlyContain(annotation => annotation.HasAppearance && annotation.Area == new PdfRectangle(20, 200, 120, 212));
            read[0].Author.Should().Be("A");
            read[1].Contents.Should().Be("direct");
            read[1].Color.Should().BeNull("what the file does not say stays unsaid");
            Drawing(document, 0).Should().Equal(Drawing(document, 2), "it says the same as the one written");
            alike.HasAppearance.Should().BeTrue();
        }
    }

    /// <summary>pdf.js reads no quad of an annotation where one goes past its rectangle, by however little.</summary>
    [Fact]
    public void The_rectangle_of_what_is_drawn_holds_the_quads_the_file_has()
    {
        const string quads = "[20.12344 212.34566 120.45676 212.34566 20.12344 200.98764 120.45676 200.98764]";
        using var document = Open($"/Annots [<< /Subtype /Highlight /QuadPoints {quads} >> << /Subtype /Highlight /QuadPoints [20.12346 212.34564 120.45674 212.34564 20.12346 200.98766 120.45674 200.98766] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.Annotations.Select(annotation => annotation.Area).Should().AllBeEquivalentTo(new PdfRectangle(20.1234, 200.9876, 120.4568, 212.3457));
        document.Annotations.Cast<PdfHighlightAnnotation>().First().Quads.Single().Bounds.Left.Should().Be(20.12344, "what the file says stays");
    }

    [Fact]
    public void What_the_filter_leaves_or_has_an_appearance_or_has_none_to_have_is_passed_over()
    {
        using var document = Open(
            file => file.Stream(40, "/Subtype /Form /BBox [0 0 1 1]", "f"),
            $"/Annots [<< /Subtype /Highlight /T (A) {Quads} /AP << /N 40 0 R >> >> << /Subtype /Highlight /T (B) {Quads} >> << /Subtype /Link >> << /Subtype /Popup >> << /Subtype /Widget >>]");

        Annotator.DrawMissingAppearances(document, filter => filter.By("A")).Should().Be(0);
        Annotator.DrawMissingAppearances(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Link, PdfAnnotationSubtype.Popup)).Should().Be(0);
        document.Changes.Should().BeNull();
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, filter => filter.OfSubtype(PdfAnnotationSubtype.Widget))).Should().Throw<ArgumentException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, (PdfAnnotationFilter)null!)).Should().Throw<ArgumentNullException>().WithParameterName("filter");
        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(null!, PdfAnnotationFilter.Default)).Should().Throw<ArgumentNullException>().WithParameterName("document");
    }

    [Fact]
    public void What_cannot_be_drawn_is_reported_for_each_page_and_kind()
    {
        using var document = Open(
            "/Annots [<< /Subtype /Highlight >> << /Subtype /Highlight /QuadPoints [1 1 2 1 1 1 2 1] >> << /Subtype /Custom >> << /Subtype /Sound >> << >>]",
            $"/Annots [<< /Subtype /Highlight /QuadPoints [1 1 2 1 1 1 2 1 20 212 120 212 20 200 120 200] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1, "a quad that covers nothing is left out of the drawing");

        document.PendingReport.Entries.Select(entry => (entry.Code, entry.PageIndex, entry.Message)).Should().Equal(
            (PdfOperationCode.AnnotateAppearanceNotDrawn, (PdfPageIndex)0, "2 annotation(s) (Highlight) of the page have no appearance, and were given none."),
            (PdfOperationCode.AnnotateAppearanceNotDrawn, (PdfPageIndex)0, "3 annotation(s) (of another kind) of the page have no appearance, and were given none."));
    }

    /// <summary>Numbers no annotation of ours may have, which leave the annotation as it was, and the others drawn.</summary>
    [Theory]
    [InlineData("/Subtype /Caret /Rect [-1000000000 -1000000000 1000000000 1000000000]")]
    [InlineData("/Subtype /Underline /QuadPoints [-3.4e38 3 3 3 3 1 3 1]")]
    [InlineData("/Subtype /Highlight /QuadPoints [-2000000000 3 3 3 -2000000000 1 3 1]")]
    [InlineData("/Subtype /Underline /QuadPoints [-2000000000 3 3 3 -2000000000 1 3 1]")]
    [InlineData("/Subtype /StrikeOut /QuadPoints [1 3 2000000000 3 1 1 2000000000 1]")]
    [InlineData("/Subtype /Squiggly /QuadPoints [1 2000000000 3 2000000000 1 1 3 1]")]
    public void An_annotation_of_numbers_too_large_is_left_and_reported(string annotation)
    {
        using var document = Open($"/Annots [<< {annotation} >> << /Subtype /Highlight {Quads} >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateAppearanceNotDrawn);
    }

    /// <summary>The largest areas an annotation of ours may have, which are drawn.</summary>
    [Theory]
    [InlineData("/Subtype /Caret /Rect [0 -500000000 1000000000 500000000]", 1)]
    [InlineData("/Subtype /FreeText /Contents (a) /Rect [-1000000000 -1000000000 1000000000 1000000000]", 1)]
    [InlineData("/Subtype /Square /Rect [-1000000000 -1000000000 1000000000 1000000000]", 1)]
    [InlineData("/Subtype /FileAttachment /Rect [-1000000000 -1000000000 1000000000 1000000000]", 1)]
    [InlineData("/Subtype /Text /Rect [-1000000000 -1000000000 1000000000 1000000000]", 1)]
    [InlineData("/Subtype /Squiggly /QuadPoints [20 40 60 40 20 20 20 20]", 1)]
    [InlineData("/Subtype /Squiggly /QuadPoints [-1000000000 1000000000 1000000000 1000000000 -1000000000 -1000000000 1000000000 -1000000000]", 1)]
    public void An_annotation_as_large_as_ours_may_be_is_drawn(string annotation, int drawn)
    {
        using var document = Open($"/Annots [<< {annotation} >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(drawn);
        document.Save(Stream.Null);
    }

    /// <summary>What a file says of each kind drawn, and the annotation we write that looks the same.</summary>
    public static TheoryData<string, PdfAnnotationSpec> Kinds { get; } = new()
    {
        { $"/Subtype /Underline /C [0 1 0] {Quads}", PdfUnderline.Over(new PdfRectangle(20, 200, 120, 212), mark => mark.Colored(Green)) },
        { $"/Subtype /StrikeOut /C [0 1 0] {Quads}", PdfStrikeOut.Over(new PdfRectangle(20, 200, 120, 212), mark => mark.Colored(Green)) },
        { $"/Subtype /Squiggly /C [0 1 0] {Quads}", PdfSquiggly.Over(new PdfRectangle(20, 200, 120, 212), mark => mark.Colored(Green)) },
        {
            "/Subtype /Square /Rect [20 20 120 80] /C [0 1 0] /IC [0.5] /CA 0.5 /BS << /W 2 /S /D /D [4 2] >>",
            PdfSquare.In(new PdfRectangle(20, 20, 120, 80), shape => shape.Colored(Green).Filled(new PdfGrayColor(0.5)).Outlined(2).Dashed(4, 2).Faded(0.5))
        },
        { "/Subtype /Circle /Rect [20 20 120 80]", PdfCircle.In(new PdfRectangle(20, 20, 120, 80), shape => shape.Colored(PdfColor.Black)) },
        { "/Subtype /Polygon /Rect [19.5 19.5 120.5 80.5] /Vertices [20 20 120 20 120 80]", PdfPolygon.Through([new(20, 20), new(120, 20), new(120, 80)], shape => shape.Colored(PdfColor.Black)) },
        { "/Subtype /Text /Rect [20 20 60 60] /Name /Help /C [0 1 0]", PdfNote.At(20, 60, note => note.Showing(PdfNoteIcon.Help).Colored(Green)) },
        { "/Subtype /Text /Rect [20 60 20 60] /Name /Key", PdfNote.At(20, 60, note => note.Showing(PdfNoteIcon.Key)) },
        { "/Subtype /Caret /Rect [20 20 30 30] /C [0 1 0]", PdfCaret.At(25, 30, caret => caret.OfHeight(10).Colored(Green)) },
        { "/Subtype /Caret /Rect [20 20 37.5 30] /Sy /P", PdfCaret.At(25, 30, caret => caret.OfHeight(10).NewParagraph()) },
        {
            "/Subtype /Line /Rect [0 0 200 200] /L [20 100 180 100] /Cap true /Contents (width) /LE [/OpenArrow /None] /C [0 1 0]",
            PdfLine.Between(new(20, 100), new(180, 100), line => line.Captioned("width").StartingIn(PdfLineEnding.OpenArrow).Colored(Green))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (0 1 0 rg /Helv 14 Tf) /Q 1 /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(14).Colored(Green)).AlignedCenter())
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /Q 0 /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /IT /FreeTextTypeWriter /Rect [20 20 180 80] /RC (<body xmlns=\"http://www.w3.org/1999/xhtml\"><p>Words</p></body>) /CA 0.5 /Border [0 0 0]",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)).Typewritten().Faded(0.5))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (/TiRo 9 Tf 0 1 0 rg) /Q 2 /C [1]",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text
                .StyledAs(style => style.InFamily(PdfFontFamily.Serif).OfSize(9).Colored(Green)).AlignedRight().Framed(new PdfLineFrame { Color = Green, Fill = PdfColor.White, Padding = 0 }))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /RD [-10 0 0 0] /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /RD [0 0 0 -10] /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /RD [0 40 0 40] /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (/Helv 2000000000 Tf 0 g) /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /RD [100 0 100 0] /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (0.5 g /Helv 9 Tf \\(1\\) g a g 1 2 rg 1 1 1 k) /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(9).Colored(new PdfGrayColor(0.5))))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (0 1 0 0 k /Cour 9 Tf) /C [1] /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text
                .StyledAs(style => style.InFamily(PdfFontFamily.Monospace).OfSize(9).Colored(new PdfCmykColor(0, 1, 0, 0))).Framed(new PdfLineFrame { Color = PdfColor.White, Fill = PdfColor.White, Padding = 0 }))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /BS << /W 0 >> /DA (0 1 0 rg) /DS (font: italic bold 12pt Arial;text-align:left;color:#00ff00)",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.InFamily(PdfFontFamily.SansSerif).OfSize(12).Bold().Italic().Colored(Green)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /BS << /W 0 >> /DA (/FXF0 20 Tf) /DS (font: 'Arial' ,sans-serif 20.00pt;color:rgb\\(0,255,0\\))",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.InFamily(PdfFontFamily.SansSerif).OfSize(20).Colored(Green)))
        },
        {
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /BS << /W 0 >> /DS <FEFF0066006F006E0074002D00730069007A0065003A00310036007000780020>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(12)))
        },
        {
            // The first color is the border's, the second the words'.
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (0 1 0 rg) /DS (color:#ff0000)",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text
                .StyledAs(style => style.OfSize(10).Colored(new PdfRgbColor(1, 0, 0))).Framed(new PdfLineFrame { Color = Green, Padding = 0 }))
        },
        {
            // One color said twice stays in the ink the first says.
            "/Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA (0 1 0 0 k) /DS (color:#ff00ff) /BS << /W 0 >>",
            PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words", text => text.StyledAs(style => style.OfSize(10).Colored(new PdfCmykColor(0, 1, 0, 0))))
        },
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Every_kind_is_drawn_as_the_one_we_write(string said, PdfAnnotationSpec alike) => IsDrawnAs("", said, alike);

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_captioned_line_of_a_turned_page_is_drawn_as_the_one_we_write(int rotation) =>
        IsDrawnAs(
            $"/Rotate {rotation}", "/Subtype /Line /Rect [0 0 200 200] /L [20 100 180 100] /Cap true /Contents (width)",
            PdfLine.Between(new(20, 100), new(180, 100), line => line.Captioned("width").Colored(PdfColor.Black)));

    /// <summary>The height is that of the rectangle as shown, which on a page turned by a quarter is its width.</summary>
    [Theory]
    [InlineData(0, "20 20 37.5 30")]
    [InlineData(90, "20 20 30 37.5")]
    [InlineData(180, "20 20 37.5 30")]
    [InlineData(270, "20 20 30 37.5")]
    public void A_caret_of_a_turned_page_is_drawn_as_the_one_we_write(int rotation, string area) =>
        IsDrawnAs($"/Rotate {rotation}", $"/Subtype /Caret /Rect [{area}] /Sy /P", PdfCaret.At(25, 30, caret => caret.OfHeight(10).NewParagraph()));

    /// <summary>
    /// A viewer does not turn it with the page: turned back as what goes with the page is, it would be on its side. Its box is at the origin, about which
    /// MuPDF turns it.
    /// </summary>
    [Theory]
    [InlineData("/Subtype /Line /L [30 50 170 50] /Rect [20 20 180 80] /Cap true /Contents (a)")]
    [InlineData("/Subtype /Caret /Rect [20 20 37.5 30] /Sy /P")]
    [InlineData("/Subtype /FreeText /Rect [20 20 180 80] /Contents (a)")]
    [InlineData("/Subtype /FileAttachment /Rect [20 20 40 40] /FS << /Type /Filespec /F (a) >>")]
    public void One_kept_upright_by_its_flag_is_drawn_as_on_a_page_that_is_not_turned(string said)
    {
        DrawnOn(90, 16).Should().Equal(DrawnOn(0, 16));
        DrawnOn(90, 0).Should().NotEqual(DrawnOn(0, 0));

        byte[] DrawnOn(int rotation, int flags)
        {
            using var document = Open($"/Rotate {rotation} /Annots [<< {said} /F {flags} >>]");
            Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
            var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

            using (written)
            {
                var box = Form(written, 0).Dictionary.GetArray(PdfName.Get("BBox"))!;
                box.Take(2).Select(static side => side.AsNumber()).Should().AllSatisfy(side => (side == 0).Should().Be(flags == 16 || said.Contains("Caret", StringComparison.Ordinal)));
                return Drawing(written, 0);
            }
        }
    }

    /// <summary>A shape is drawn the same whichever way the page is shown, but for its box: at the origin where its flag keeps it upright.</summary>
    [Theory]
    [InlineData(0, 20, 20)]
    [InlineData(16, 0, 0)]
    public void The_form_of_a_shape_kept_upright_is_at_the_origin(int flags, double left, double bottom)
    {
        using var document = Open($"/Annots [<< /Subtype /Square /Rect [20 20 180 80] /F {flags} >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        Form(document, 0).Dictionary.GetArray(PdfName.Get("BBox"))!.Select(static side => side.AsNumber()).Should().Equal(left, bottom, left + 160, bottom + 60);
        System.Text.Encoding.Latin1.GetString(Drawing(document, 0)).Contains("1 0 0 1 -20 -20 cm", StringComparison.Ordinal).Should().Be(flags == 16);
    }

    /// <summary>The line is whole where its caption is asked for beside it, and gives way to it otherwise.</summary>
    [Theory]
    [InlineData("/CP /Top", true)]
    [InlineData("/CP /Inline", false)]
    [InlineData("", false)]
    public void The_caption_of_a_line_is_on_the_side_its_file_asks_for(string position, bool isWhole)
    {
        using var document = Open($"/Annots [<< /Subtype /Line /L [30 50 170 50] /Rect [20 20 180 80] /Cap true /Contents (a) {position} >>]");
        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var drawing = System.Text.Encoding.Latin1.GetString([.. Drawing(written, 0)]);
            (drawing.Split(" l\n").Length - 1).Should().Be(isWhole ? 1 : 2, drawing);
        }
    }

    private static void IsDrawnAs(string page, string said, PdfAnnotationSpec alike)
    {
        using var document = Open($"{page} /Annots [<< {said} >>]");
        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
        _ = Annotator.Add(document, (PdfPageIndex)0, alike);

        var (written, saved) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            Drawing(written, 0).Should().Equal(Drawing(written, 1));
            saved.Report.Entries.Should().BeEmpty();
        }
    }

    /// <summary>What the file asks for that is not drawn, and what of it is.</summary>
    [Theory]
    [InlineData("/Subtype /Square /BE << /S /C /I 1 >>", true)]
    [InlineData("/Subtype /Square /BS << /S /B >>", true)]
    [InlineData("/Subtype /Line /L [30 50 170 50] /Cap true /Contents (a) /CO [3 3]", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /BS << /W 3 >>", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /BS << /W 0 /S /D >>", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /BE << /S /C >>", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /BE << /S /S >> /BS << /S /S >>", false)]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Contents (a) /CL [0 0 10 10 20 50] /RD [20 20 0 0]", true)]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Contents (a) /CL [0 0 20 20] /RD [20 20 0 0]", false)]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Contents (a) /CL [-2000000000 0 50 50]", true)]
    [InlineData("/Subtype /FreeText /IT /FreeTextCallout /Contents (a) /CL [50 50 20 20]", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (font: Helv 14.0pt;font-stretch:Normal; text-align:left; color:#6BD929 )", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (font-family:'Liberation Sans','Unknown')", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (font-family:Unknown,Helvetica)", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (font-family:Courier)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (font-family:Unknown)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (text-decoration:underline)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (text-align:center)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS (text-align:center) /Q 1", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Helv 12 Tf) /DS (font: 12pt Arial)", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Helv 12 Tf) /DS (font: 14pt Arial)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Cour 12 Tf) /DS (font: Helv 12pt)", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Cour 12 Tf) /DS (font-family:'Liberation Sans')", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (0 g) /DS (font:Helvetica 12pt;style:Regular;color:#000000)", false)]
    [InlineData("/Subtype /Line /L [30 50 170 50] /Cap true /CP /Top /Contents (a)", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Helv 12 Tf) /DS (font: 12pt Times)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Helv 12 Tf) /DS (font: 12pt Unknown)", true)]
    [InlineData("/Subtype /FreeText /Contents (a) /DS /Name", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /RC 5", false)]
    [InlineData("/Subtype /FreeText /Contents (a) /DA (/Cour 12 Tf) /RC (<p style=\"font-family:Arial\">a</p>)", true)]
    [InlineData("/Subtype /FileAttachment /FS << /F (a) >> /CA 0.5", true)]
    [InlineData("/Subtype /FileAttachment /FS << /F (a) >>", false)]
    public void What_is_drawn_otherwise_than_the_file_asks_is_reported(string said, bool isApproximated)
    {
        using var document = Open($"/Annots [<< /Rect [20 20 180 80] {said} >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Select(static entry => entry.Code).Should().Equal(isApproximated ? [PdfOperationCode.AnnotateAppearanceApproximated] : []);
        document.Annotations.Single().Area.Should().Be(new PdfRectangle(20, 20, 180, 80), "it stays where it was");
    }

    /// <summary>What the styles of a text ask for that is not drawn is named, the rich text's as the default style's: of its parts that show, and where they ask for more than what rounding makes.</summary>
    [Theory]
    [InlineData("<p>a</p>", null)]
    [InlineData("<p style=\"font-size:12.0pt;color:#010001;font-family:Helvetica,sans-serif;font-weight:normal;font-style:normal;text-align:left;font-stretch:normal;xfa-spacerun:yes\">a</p>", null)]
    [InlineData("<p style=\"font-size:12.05pt\">a</p>", null)]
    [InlineData("<p style=\"font-size:12.06pt\">a</p>", "the size")]
    [InlineData("<p style=\"font-size:11.94pt\">a</p>", "the size")]
    [InlineData("<p><span style=\"font-size:8pt\">a</span><span>b</span></p>", "the size")]
    [InlineData("<p><span style=\"font-size:8pt\"> </span>a</p>", null)]
    [InlineData("<p style=\"font-size:8pt\"><span style=\"font-size:12pt\">a</span></p>", null)]
    [InlineData("<p style=\"font-size:8pt\"><span style=\"font-size:12pt\">a</span>b</p>", "the size")]
    [InlineData("<p style=\"font-size:8pt\"><br/></p><p>a</p>", null)]
    [InlineData("<p style=\"font-size:8pt\"><![CDATA[a]]></p>", "the size")]
    [InlineData("<p style=\"font-size:12pt\">a<span style=\"font-size:8pt\"/></p>", null)]
    [InlineData("<p>a<b>b</b></p>", "the weight")]
    [InlineData("<p>a<strong>b</strong></p>", "the weight")]
    [InlineData("<p><b style=\"font-weight:normal\">b</b></p>", null)]
    [InlineData("<p style=\"font-weight:300\">a</p>", "the weight")]
    [InlineData("<p>a<i>b</i></p>", "the slant")]
    [InlineData("<p>a<em>b</em></p>", "the slant")]
    [InlineData("<p style=\"color:#020000\">a</p>", "the color")]
    [InlineData("<p style=\"color:#000200\">a</p>", "the color")]
    [InlineData("<p style=\"color:#000002\">a</p>", "the color")]
    [InlineData("<p style=\"text-align:right\">a</p>", "the alignment")]
    [InlineData("<p style=\"font-family:Courier\">a</p>", "the font")]
    [InlineData("<p style=\"font-family:Unknown\">a</p>", "the font")]
    [InlineData("<p style=\"font-family:Unknown,Arial\">a</p>", null)]
    [InlineData("<p style=\"font-family:'Liberation Sans'\">a</p>", null)]
    [InlineData("<p><span style=\"font-family:Arial\">a</span><span style=\"font-family:Times\">b</span></p>", "the font")]
    [InlineData("<p><span style=\"font-family:Times\">a</span><span style=\"font-family:Arial\">b</span></p>", "the font")]
    [InlineData("<p style=\"font-family:Times\"><span style=\"font:12pt Arial\">a</span>b</p>", "the font")]
    [InlineData("<p style=\"font-family:Times\"><span style=\"font-family:Arial\">a</span>b</p>", "the font")]
    [InlineData("a", null)]
    [InlineData("<p><span style=\"font-size:8pt\">&#xA0;</span>a</p>", null)]
    [InlineData("<p><u>a</u></p>", "a property the library does not draw")]
    [InlineData("<p><s>a</s></p>", "a property the library does not draw")]
    [InlineData("<p><strike>a</strike></p>", "a property the library does not draw")]
    [InlineData("<p><del>a</del></p>", "a property the library does not draw")]
    [InlineData("<p>a<sub>2</sub></p>", "a property the library does not draw")]
    [InlineData("<p>a<sup>2</sup></p>", "a property the library does not draw")]
    [InlineData("<p style=\"color:red;text-align:center\"><b><i style=\"font:8pt/19pt Times;font-weight:bold;font-style:italic\">a</i></b></p>",
        "the font, the size, the weight, the slant, the color, the alignment, the line height")]
    [InlineData("<p style=\"text-decoration:underline;font:12pt/19pt Helv\">a</p>", "the line height, a property the library does not draw")]
    [InlineData("<p style=\"font-weight:bold;line-height:19pt\"><span style=\"font:12pt Arial;line-height:normal\">a</span></p>", null)]
    [InlineData("<p style=\"vertical-align:baseline;direction:ltr;background-color:transparent\">a</p>", null)]
    [InlineData("<p><ins>a</ins></p>", "a property the library does not draw")]
    public void What_a_rich_text_asks_for_that_is_not_drawn_is_named(string markup, string? missed)
    {
        using var document = Open($"/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /Contents (a) /DA (/Helv 12 Tf) /RC ({markup}) >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Select(static entry => (entry.Code, entry.Message[(entry.Message.IndexOf("does.", StringComparison.Ordinal) + 5)..]))
            .Should().Equal(missed is null ? [] : [(PdfOperationCode.AnnotateAppearanceApproximated, $" Of how their texts are to look, not honored: {missed}.")]);
    }

    /// <summary>What each style of each annotation of the page asks for is told together.</summary>
    [Fact]
    public void What_every_text_of_the_page_misses_is_named()
    {
        using var document = Open(
            "/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /DA (/Helv 12 Tf) /DS (font-size:8pt) /RC (<p style=\"color:red\">a</p>) >> << /Subtype /FreeText /Rect [20 20 180 80] /DA (/Helv 12 Tf) /RC (<b>a</b>) >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith("2 annotation(s)").And.EndWith("not honored: the size, the weight, the color.");
    }

    /// <summary>Its words are read once, and its styles once, whatever the number of annotations that share it.</summary>
    [Fact]
    public void The_styles_of_a_rich_text_annotations_share_are_read_once()
    {
        const int Sharing = 200;
        var markup = $"<p>{string.Concat(Enumerable.Repeat("<b>x</b>", 5_000))}</p>";
        using var document = Open(
            file => file.Stream(41, "", markup),
            $"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /FreeText /Rect [20 20 180 80] /Contents (a) /DA (/Helv 12 Tf) /RC 41 0 R >> ", Sharing))}]");
        var before = GC.GetAllocatedBytesForCurrentThread();

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(Sharing);

        ((GC.GetAllocatedBytesForCurrentThread() - before) / Sharing).Should().BeLessThan(200_000, "its markup makes more than that each time it is read");
    }

    /// <summary>One whose words take too much to read is not read again for its styles.</summary>
    [Fact]
    public void A_rich_text_that_takes_too_much_is_not_read_for_its_styles()
    {
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1 << 20 } };
        var page = "/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /Contents (a) /DA (/Helv 12 Tf) /RC 41 0 R >>]";
        using var document = (PdfDocument)new PdfReader(options).Open(
            ImposedDocument.Of([page], more: file => file.Stream(41, "", $"<p>{string.Concat(Enumerable.Repeat("<b>x</b>", 5_000))}</p>")));

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Should().BeEmpty();
        document.Diagnostics.Where(static diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().HaveCount(2, "its words are read to choose it, and to draw it");
    }

    /// <summary>A line whose color has no component is not stroked; its caption is written in black.</summary>
    [Fact]
    public void The_caption_of_a_line_of_no_color_is_black()
    {
        using var document = Open("/Annots [<< /Subtype /Line /Rect [20 20 180 80] /L [30 50 170 50] /C [] /Cap true /Contents (a) >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        var operators = System.Text.Encoding.Latin1.GetString(SavedDrawing(document)).Split('\n');
        operators.Should().Contain("0 g").And.Contain("BT").And.NotContain("S");
    }

    /// <summary>The families of a style are looked for once, however many parts of the text have it: the lookups would take a hundred times what the markup does.</summary>
    [Theory]
    [InlineData("<b>x</b>")]
    [InlineData("x<b style=\"font-family:q\">x</b>")]
    public void The_families_of_a_rich_text_are_looked_for_once_for_all_its_parts(string part)
    {
        const int Parts = 20_000;
        var families = string.Join(',', Enumerable.Range(0, 8).Select(static i => new string((char)('a' + i), 127)));
        var markup = $"<p style=\"font-family:{families}\">{string.Concat(Enumerable.Repeat(part, Parts))}</p>";
        using var document = Open(file => file.Stream(41, "", markup), "/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /Contents (a) /DA (/Helv 12 Tf) /RC 41 0 R >>]");
        var before = GC.GetAllocatedBytesForCurrentThread();

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        ((GC.GetAllocatedBytesForCurrentThread() - before) / Parts).Should().BeLessThan(1500);
    }

    /// <summary>What the library writes of a text of its own, in the default appearance, the default style and the rich text, says one thing.</summary>
    [Theory]
    [InlineData(400, false)]
    [InlineData(700, false)]
    [InlineData(300, true)]
    [InlineData(700, true)]
    public void A_free_text_of_ours_is_drawn_again_as_it_says(int weight, bool leans)
    {
        PdfColor[] colors = [new PdfRgbColor(0.898, 0.133, 0.216), new PdfCmykColor(0.2, 0.9, 0.1, 0.05), new PdfGrayColor(0.333)];
        PdfFontFamily[] families = [PdfFontFamily.SansSerif, PdfFontFamily.Serif, PdfFontFamily.Monospace];
        var annotator = new PdfAnnotator(new PdfFontRegistry(static fonts => fonts.AddLiberationFonts()));
        using var document = Open(string.Empty);

        foreach (var (color, family) in colors.Zip(families))
        {
            annotator.Add(document, (PdfPageIndex)0, PdfFreeText.In(new PdfRectangle(20, 20, 180, 80), "Words  of\nours") with
            {
                Style = PdfTextStyle.Default with
                {
                    Font = PdfTextFont.OfFamily(family) with { Weight = (PdfFontWeight)weight, Slope = leans ? PdfFontSlope.Italic : PdfFontSlope.Upright },
                    Size = (PdfLength)11.37,
                    Color = color,
                },
                Alignment = PdfTextAlignment.Center,
            });
        }

        foreach (var annotation in document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))!)
        {
            annotation.AsDictionary()!.Remove(PdfName.Get("AP")).Should().BeTrue();
        }

        annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(3);

        document.PendingReport.Entries.Select(static entry => entry.Code).Should().NotContain(PdfOperationCode.AnnotateAppearanceApproximated);
    }

    /// <summary>A style many name is read once, and judged for each by how that one is drawn.</summary>
    [Fact]
    public void A_rich_text_annotations_share_is_judged_for_each()
    {
        using var document = Open(
            file => file.Stream(41, "", "<p style=\"font-size:8pt\"><b>Shared words</b></p>"),
            "/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /DA (/HeBo 8 Tf) /RC 41 0 R >> << /Subtype /FreeText /Rect [20 20 180 80] /DA (/Helv 8 Tf) /RC 41 0 R >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith("1 annotation(s)").And.EndWith("not honored: the weight.");
    }

    /// <summary>The font is the one the default appearance names, where a viewer knows it, or the first of the default style's that is registered.</summary>
    [Theory]
    [InlineData("/DS (font: 12pt 'Unknown', 'Liberation Serif', monospace)", "LiberationSerif", false)]
    [InlineData("/DS (font: bold 12pt Courier New)", "LiberationMono-Bold", false)]
    [InlineData("/DS (font: italic 12pt Times)", "LiberationSerif-Italic", false)]
    [InlineData("/DS (font: bold oblique 12pt Unknown)", "LiberationSans-BoldItalic", true)]
    [InlineData("/DA (/TiRo 12 Tf) /DS (font-weight:bold)", "LiberationSerif-Bold", false)]
    [InlineData("/DA (/TiRo 12 Tf) /DS (font-family:'Liberation Mono',Times)", "LiberationSerif", true)]
    [InlineData("/DA (/TiRo 12 Tf) /DS (font-family:'Liberation Serif')", "LiberationSerif", false)]
    [InlineData("/DA (/Unknown 12 Tf) /DS (font-family:'Liberation Serif')", "LiberationSerif", false)]
    [InlineData("/DA (/HeBo 12 Tf)", "LiberationSans-Bold", false)]
    [InlineData("/DA (/HeBO 12 Tf)", "LiberationSans-BoldItalic", false)]
    [InlineData("/DA (/TiIt 12 Tf)", "LiberationSerif-Italic", false)]
    [InlineData("/DA (/TiBI 12 Tf)", "LiberationSerif-BoldItalic", false)]
    [InlineData("/DA (/CoOb 12 Tf)", "LiberationMono-Italic", false)]
    [InlineData("/DA (/Helvetica-Bold 12 Tf)", "LiberationSans-Bold", false)]
    [InlineData("/DA (/Courier-BoldOblique 12 Tf)", "LiberationMono-BoldItalic", false)]
    [InlineData("/DA (/Times-Italic 12 Tf)", "LiberationSerif-Italic", false)]
    [InlineData("/DA (/CourierNewPS-BoldMT 12 Tf)", "LiberationMono-Bold", false)]
    [InlineData("/DA (/FXF0-Bold 12 Tf)", "LiberationSans", false)]
    [InlineData("/DA (/HeBO 12 Tf) /DS (font-weight:normal;font-style:normal)", "LiberationSans", false)]
    [InlineData("/DA (/HeBO 12 Tf) /DS (font: normal normal 12pt Helvetica)", "LiberationSans", false)]
    [InlineData("/DA (/HeBO 12 Tf) /DS (font: 12pt Helvetica)", "LiberationSans", false)]
    [InlineData("/DA (/HeBO 12 Tf) /DS (font-size:12pt)", "LiberationSans-BoldItalic", false)]
    [InlineData("/DA (/TiRo 12 Tf) /DS (font-family:Courier)", "LiberationSerif", true)]
    [InlineData("/DA (/FXF0 12 Tf) /DS (font-family:Courier)", "LiberationMono", false)]
    [InlineData("/DA (/Cour 12 Tf)", "LiberationMono", false)]
    [InlineData("/DA (/ArialMT 12 Tf) /DS (font-family:ArialMT)", "LiberationSans", false)]
    [InlineData("/DA (/FXF0 12 Tf)", "LiberationSans", false)]
    public void A_free_text_is_drawn_in_the_font_its_file_names(string said, string font, bool isApproximated)
    {
        using var document = Open($"/Annots [<< /Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) {said} >>]");
        var annotator = new PdfAnnotator(new PdfFontRegistry(static fonts => fonts.AddLiberationFonts()));

        annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.PendingReport.Entries.Select(static entry => entry.Code).Should().Equal(isApproximated ? [PdfOperationCode.AnnotateAppearanceApproximated] : []);
        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            var fonts = written.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![0].AsDictionary().GetDictionary(PdfName.Get("AP"))
                .GetStream(PdfName.Get("N"))!.Dictionary.GetDictionary(PdfName.Get("Resources")).GetDictionary(PdfName.Get("Font"))!;
            fonts.GetDictionary(fonts.Keys.Single()).GetName(PdfName.Get("BaseFont"))!.Value.Should().EndWith("+" + font);
        }
    }

    [Theory]
    [InlineData("/Subtype /FreeText /Rect [0 0 100 100] /BS << /W 0 >>")]
    [InlineData("/Subtype /FreeText /Rect [0 0 0 100] /Contents (a)")]
    [InlineData("/Subtype /FreeText /Rect [0 0 2000000000 100] /Contents (a)")]
    [InlineData("/Subtype /FreeText /Contents (a)")]
    [InlineData("/Subtype /Text")]
    [InlineData("/Subtype /Text /Rect [2000000000 0 2000000009 9]")]
    [InlineData("/Subtype /Text /Rect [-2000000009 0 9 9]")]
    [InlineData("/Subtype /Caret /Rect [-2000000009 0 9 9]")]
    [InlineData("/Subtype /FileAttachment /Rect [0 -2000000009 9 9]")]
    [InlineData("/Subtype /Caret /Rect [5 5 5 5]")]
    [InlineData("/Subtype /Caret /Rect [5 5 5 9]")]
    [InlineData("/Subtype /Caret /Rect [5 5 9 5]")]
    [InlineData("/Subtype /Caret")]
    [InlineData("/Subtype /FileAttachment /Rect [5 5 5 5]")]
    [InlineData("/Subtype /FileAttachment")]
    [InlineData("/Subtype /Stamp /Name /Draft /Rect [0 0 100 100]")]
    [InlineData("/Subtype /Watermark /Rect [0 0 100 100]")]
    [InlineData("/Subtype /Polygon /Rect [0 0 100 100]")]
    public void One_the_file_says_too_little_of_is_left_without(string said)
    {
        using var document = Open($"/Annots [<< {said} >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(0);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateAppearanceNotDrawn);
        document.Annotations.Single().HasAppearance.Should().BeFalse();
    }

    [Fact]
    public void A_text_too_long_for_its_area_is_cut_and_one_whose_size_says_nothing_has_the_default()
    {
        using var document = Open("/Annots [<< /Subtype /FreeText /Rect [20 20 60 45] /Contents (Words that do not all fit there) /DA (/Helv 0 Tf) >> << /Subtype /FreeText /Rect [20 20 180 80] /Contents (Words) /DA 3 >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().StartWith("1 free text(s)");
        document.PendingReport.Entries[0].Code.Should().Be(PdfOperationCode.AnnotateTextCut);
    }

    [Fact]
    public void A_level_line_whose_rectangle_has_no_height_is_given_one()
    {
        using var document = Open("/Annots [<< /Subtype /Line /Rect [20 50 180 50] /L [20 50 180 50] /BS << /W 2 >> >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.Annotations.Single().Area!.Value.Height.Should().Be(2);
    }

    /// <summary>
    /// The rule for every figure that is drawn from its points: its rectangle grows to hold it, or moves to it where the two do not meet, and is not
    /// written again where it holds it as written.
    /// </summary>
    /// <remarks>
    /// The corpus's producers that write no appearance write the rectangle of the points alone: Okular's line, of width 4, and pypdf's line, polyline and
    /// polygon; PDFium's hand-made ink lies outside its own, where viewers draw it. Those that write one, Acrobat, Foxit, MuPDF and pdf.js, for ink as for
    /// lines, write one that holds the line's width.
    /// </remarks>
    [Theory]
    [InlineData("/Subtype /Ink /InkList [[359 296 350 411]]", 349.5, 295.5, 359.5, 411.5)]
    [InlineData("/Subtype /PolyLine /Vertices [300.5 100 300.5 90]", 300, 89.5, 301, 100.5)]
    [InlineData("/Subtype /PolyLine /Vertices [99.5 100 99.5 90]", 99, 89.5, 100, 100.5)]
    [InlineData("/Subtype /PolyLine /Vertices [150 420.5 190 420.5]", 149.5, 420, 190.5, 421)]
    [InlineData("/Subtype /PolyLine /Vertices [150 79.5 190 79.5]", 149.5, 79, 190.5, 80)]
    [InlineData("/Subtype /PolyLine /Vertices [99.6 100 99.6 90]", 99.1, 80, 300, 420)]
    [InlineData("/Subtype /PolyLine /Vertices [200 296 350 296]", 100, 80, 350.5, 420)]
    [InlineData("/Subtype /PolyLine /Vertices [150 80 150 420]", 100, 79.5, 300, 420.5)]
    [InlineData("/Subtype /PolyLine /Vertices [100.49995 90 299.50004 90]", 100, 80, 300, 420)]
    [InlineData("/Subtype /Line /L [100 200 300 200] /BS << /W 4 >>", 98, 80, 302, 420)]
    [InlineData("/Subtype /Line /L [101 200 299 200]", 100, 80, 300, 420)]
    [InlineData("/Subtype /Ink /InkList [[100 200 150 210] [200 420]]", 99.5, 80, 300, 420.5)]
    [InlineData("/Subtype /Polygon /Vertices [100 80 300 80 300 420 100 420]", 99.5, 79.5, 300.5, 420.5)]
    [InlineData("/Subtype /Square /BS << /W 500 >>", 100, 80, 300, 420)]
    [InlineData("/Subtype /Circle /BS << /W 500 >>", 100, 80, 300, 420)]
    public void The_rectangle_of_a_figure_holds_what_is_drawn(string said, double left, double bottom, double right, double top)
    {
        using var document = Open($"/Annots [<< {said} /Rect [100 80 300 420] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        var annotation = document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![0].AsDictionary()!;
        double[] area = [left, bottom, right, top];
        annotation.GetArray(PdfName.Get("Rect"))!.Select(static side => side.AsNumber()).Should().Equal(area.Select(static side => (double?)side));
        annotation.GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N"))!.Dictionary.GetArray(PdfName.Get("BBox"))!
            .Select(static side => side.AsNumber()).Should().Equal(area.Select(static side => (double?)side), "nothing the rectangle holds is cut by the form");
    }

    /// <summary>A rectangle a hair smaller than what is drawn, which is written alike, is no reason to write it again.</summary>
    [Fact]
    public void A_rectangle_that_holds_a_figure_as_written_is_left_as_the_file_has_it()
    {
        using var document = Open("/Annots [<< /Subtype /Polygon /Vertices [100.5 80.5 299.5 80.5 299.5 419.5 100.5 419.5] /Rect [100.00001 80.00001 299.99999 419.99999] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.Annotations.Single().Area.Should().Be(new PdfRectangle(100.00001, 80.00001, 299.99999, 419.99999));
    }

    /// <summary>A figure with no width and no height to it shows nothing: it keeps the rectangle it has, and no other annotation waits for it.</summary>
    [Theory]
    [InlineData("/Subtype /Line /L [100 100 200 100] /Border [0 0 0] /Rect [100 100 200 100]", 99.5, 99.5, 200.5, 100.5)]
    [InlineData("/Subtype /PolyLine /Vertices [100 100 100 200] /BS << /W 0 >> /Rect [100 100 100 200]", 99.5, 99.5, 100.5, 200.5)]
    [InlineData("/Subtype /Ink /InkList [[100 100]] /BS << /W 0 >> /Rect [0 0 0 0]", 99.5, 99.5, 100.5, 100.5)]
    [InlineData("/Subtype /Line /L [100 100 200 100] /BS << /W 0 >> /Rect [100 100 200 101]", 100, 100, 200, 101)]
    [InlineData("/Subtype /Ink /InkList [[100 100 200 100]] /BS << /W 0 >> /Rect [100 100 200 120]", 100, 100, 200, 120)]
    [InlineData("/Subtype /Polygon /Vertices [100 100 200 100] /IC [1 0 0] /BS << /W 0 >> /Rect [0 0 20 20]", 0, 0, 20, 20)]
    public void A_figure_that_shows_nothing_stops_no_other(string said, double left, double bottom, double right, double top)
    {
        using var document = Open($"/Annots [<< {said} >> << /Subtype /Square /Rect [0 0 20 20] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.Annotations.First().Area.Should().Be(new PdfRectangle(left, bottom, right, top));
    }

    [Fact]
    public void The_rectangle_of_a_line_grows_to_hold_its_caption_and_its_endings()
    {
        using var document = Open("/Annots [<< /Subtype /Line /Rect [20 49 60 51] /L [20 50 60 50] /LE [/Circle /None] /Cap true /Contents (A caption longer than its line) >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.Annotations.Single().Area!.Value.Should().Match<PdfRectangle>(area => area.Left < 0 && area.Right > 80 && area.Bottom < 47 && area.Top > 60);
    }

    [Fact]
    public void An_answer_lacks_no_drawing_and_a_note_of_a_group_does()
    {
        using var document = Open(
            static file => file.WithObject(40, "<< /Subtype /Text /Rect [0 0 20 20] >>"),
            "/Annots [40 0 R << /Subtype /Text /IRT 40 0 R /Rect [0 0 20 20] >> << /Subtype /Text /IRT 40 0 R /RT /Group /Rect [0 0 20 20] >>]");

        Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(2);

        document.Annotations.Select(static annotation => annotation.HasAppearance).Should().Equal(true, false, true);
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_drawing_that_breaks_the_claim_of_the_document_is_refused_or_takes_the_claim_out()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("vendor/verapdf/pdfa1b-annotations-pass.pdf"));
        var id = document.Pages[(PdfPageIndex)0].Id!.Value;
        var page = ((PdfDictionary)document.GetObject(id)).Clone();
        var highlight = new PdfDictionary(2);
        highlight.Set(PdfName.Subtype, PdfName.Get("Highlight"));
        highlight.Set(PdfName.Get("QuadPoints"), new PdfArray([.. Corners.Select(static number => PdfInteger.Create(number))]));
        page.Set(PdfName.Get("Annots"), new PdfArray([highlight]));
        document.SetObject(id, page);
        var before = document.ChangeState;

        FluentActions.Invoking(() => Annotator.DrawMissingAppearances(document, PdfAnnotationFilter.Default)).Should().Throw<PdfConformanceException>();
        document.ChangeState.Should().Be(before);
        document.Annotations.Made.Should().BeEmpty();
        new PdfAnnotator(options => options.RemoveBrokenClaims()).DrawMissingAppearances(document, PdfAnnotationFilter.Default).Should().Be(1);
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AnnotateConformanceClaimRemoved);
    }

    /// <summary>Gives the first drawing, which is made as the document is saved.</summary>
    private static byte[] SavedDrawing(PdfDocument document)
    {
        var (written, _) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            return Drawing(written, 0);
        }
    }

    private static byte[] Drawing(PdfDocument document, int at) => Form(document, at).Decode().ToArray();

    private static PdfStream Form(PdfDocument document, int at) =>
        document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![at].AsDictionary().GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N"))!;

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static PdfDocument Open(Action<TestPdfBuilder> more, params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: more));
}
