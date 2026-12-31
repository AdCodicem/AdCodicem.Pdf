using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="PdfDocument.Annotations"/> gives of the annotations a file has.</summary>
public sealed class AnnotationReadingTests
{
    private const string Quad = "/QuadPoints [10 40 110 40 10 20 110 20]";

    [Fact]
    public void What_every_annotation_says_is_read()
    {
        var annotation = Read<PdfOtherAnnotation>("""
            /Subtype /Sound /Rect [110 40 10 20] /NM (one) /Contents (Listen) /M (D:20261231120000+01'00') /C [0.5] /F 196
            /OC << /Type /OCG /Name (Review) >> /AP << /N 40 0 R >>
            """);

        annotation.Subtype.Should().Be(PdfAnnotationSubtype.Sound);
        annotation.Page.Value.Should().Be(0);
        annotation.Id.Should().Be(new PdfObjectId(30, 0));
        annotation.Area.Should().Be(new PdfRectangle(10, 20, 110, 40));
        annotation.Name.Should().Be(PdfAnnotationName.Create("one"));
        annotation.Contents.Should().Be("Listen");
        annotation.Modified.Should().Be(new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1)));
        annotation.Color.Should().Be(new PdfGrayColor(0.5));
        annotation.Flags.Should().Be(PdfAnnotationFlags.Print | PdfAnnotationFlags.ReadOnly | PdfAnnotationFlags.Locked);
        annotation.Layer.Should().Be("Review");
        annotation.HasAppearance.Should().BeTrue();
    }

    [Fact]
    public void What_an_annotation_leaves_out_or_writes_wrong_reads_as_absent()
    {
        foreach (var entries in (string[])["", "/Subtype 3 /Rect [0 0 1] /NM 4 /Contents /No /M (yesterday) /C [1 1] /F (x) /OC 5 /AP 6", "/Rect [0 0 1 /a] /C [/a] /AP << /N << /On 40 0 R >> >> /NM ()"])
        {
            var annotation = Read<PdfOtherAnnotation>(entries);

            annotation.Subtype.Should().BeNull();
            annotation.Area.Should().BeNull();
            annotation.Name.Should().BeNull();
            annotation.Contents.Should().BeNull();
            annotation.Modified.Should().BeNull();
            annotation.Color.Should().BeNull();
            annotation.Flags.Should().Be(PdfAnnotationFlags.None);
            annotation.Layer.Should().BeNull();
            annotation.HasAppearance.Should().BeFalse();
        }
    }

    [Fact]
    public void An_answer_says_the_state_of_what_it_answers()
    {
        Read<PdfNoteAnnotation>("/Subtype /Text /IRT 31 0 R /State (Accepted) /StateModel (Review)").State.Should().Be(PdfReviewState.Accepted);
        Read<PdfNoteAnnotation>("/Subtype /Text /IRT 31 0 R /State <FEFF627F8A8D> /StateModel (Mine)").State.Should().Be(PdfReviewState.Create("承認"), "a state is a text, not a name");
        Read<PdfNoteAnnotation>("/Subtype /Text /State (Accepted) /StateModel (Review)").State.Should().BeNull();
    }

    [Fact]
    public void What_someone_who_annotates_says_is_read()
    {
        var annotation = Read<PdfHighlightAnnotation>($"""
            /Subtype /Highlight {Quad} /T (Me Martin) /Subj (Clause 4) /CreationDate (D:2026) /CA 0.5 /C [1 1 0]
            /RC (<body xmlns="http://www.w3.org/1999/xhtml"><p>To <b>check</b></p><p>Twice</p></body>) /IRT 31 0 R /RT /Group /State (Accepted) /StateModel (Review)
            """);

        annotation.Author.Should().Be("Me Martin");
        annotation.Subject.Should().Be("Clause 4");
        annotation.Created.Should().Be(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        annotation.Opacity.Should().Be(PdfOpacity.Create(0.5));
        annotation.Color.Should().Be(new PdfRgbColor(1, 1, 0));
        annotation.RichText.Should().Be("To check\nTwice");
        annotation.Parent.Should().Be(new PdfAnnotationParent(new PdfObjectId(31, 0), PdfAnnotationRelation.Group));
        annotation.State.Should().BeNull("what is grouped with another answers nothing");
        annotation.Quads.Should().Equal(new PdfQuad(new PdfRectangle(10, 20, 110, 40)));
    }

    [Fact]
    public void What_someone_who_annotates_leaves_out_reads_as_absent()
    {
        var annotation = Read<PdfUnderlineAnnotation>("/Subtype /Underline /IRT << >> /RC (<p>) /CA /a /State ()");

        annotation.Author.Should().BeNull();
        annotation.Subject.Should().BeNull();
        annotation.Created.Should().BeNull();
        annotation.Opacity.Should().Be(PdfOpacity.Opaque);
        annotation.RichText.Should().BeNull();
        annotation.Parent.Should().BeNull();
        annotation.State.Should().BeNull();
        annotation.Quads.Should().BeEmpty();
        Read<PdfHighlightAnnotation>("/Subtype /Highlight /IRT 31 0 R /CA 7").Should().Match<PdfHighlightAnnotation>(
            read => read.Parent!.Relation == PdfAnnotationRelation.Reply && read.Opacity == PdfOpacity.Opaque);
    }

    [Theory]
    [InlineData("110 20 10 20 10 6 110 6", 110, 6)]
    [InlineData("34 10.001 34 110 20 110 20 10", 20, 10)]
    [InlineData("20 110.001 20 10 34 10 34 110", 34, 110)]
    [InlineData("34 10.001 34 110 20 10 20 110", 20, 10)]
    public void The_foot_of_text_that_is_turned_is_told_by_the_order_of_its_points(string points, double x, double y) =>
        Read<PdfSquigglyAnnotation>($"/Subtype /Squiggly /QuadPoints [{points}]").Quads.Should().ContainSingle().Which.UpperLeft.Should().Be(new PdfPoint(x, y));

    [Theory]
    [InlineData("10 40 110 40 10 20 110 20")]
    [InlineData("10 40 110 40 110 20 10 20")]
    public void A_quad_is_read_in_the_order_viewers_write_and_in_the_one_the_standard_says(string points)
    {
        var quad = Read<PdfSquigglyAnnotation>($"/Subtype /Squiggly /QuadPoints [{points}]").Quads.Should().ContainSingle().Subject;

        quad.UpperLeft.Should().Be(new PdfPoint(10, 40));
        quad.UpperRight.Should().Be(new PdfPoint(110, 40));
        quad.LowerLeft.Should().Be(new PdfPoint(10, 20));
        quad.LowerRight.Should().Be(new PdfPoint(110, 20));
    }

    [Fact]
    public void Each_subtype_gives_what_is_its_own()
    {
        Read<PdfStrikeOutAnnotation>($"/Subtype /StrikeOut {Quad} 7").Quads.Should().ContainSingle();
        Read<PdfNoteAnnotation>("/Subtype /Text /Name /Comment /Open true").Should().Match<PdfNoteAnnotation>(note => note.Icon == PdfNoteIcon.Comment && note.IsOpen);
        Read<PdfNoteAnnotation>("/Subtype /Text").Should().Match<PdfNoteAnnotation>(note => note.Icon == PdfNoteIcon.Note && !note.IsOpen);
        Read<PdfCaretAnnotation>("/Subtype /Caret /Sy /P").IsParagraph.Should().BeTrue();
        Read<PdfCaretAnnotation>("/Subtype /Caret /Sy /None").IsParagraph.Should().BeFalse();
        Read<PdfPopupAnnotation>("/Subtype /Popup /Parent 31 0 R /Open true").Should().Match<PdfPopupAnnotation>(popup => popup.Parent == new PdfObjectId(31, 0) && popup.IsOpen);
        Read<PdfPopupAnnotation>("/Subtype /Popup /Parent << >>").Parent.Should().BeNull();
        Read<PdfLinkAnnotation>($"/Subtype /Link {Quad}").Quads.Should().ContainSingle();
        Read<PdfStampAnnotation>("/Subtype /Stamp /Name /Approved").StampName.Should().Be(PdfStampName.Approved);
        Read<PdfStampAnnotation>("/Subtype /Stamp").StampName.Should().Be(PdfStampName.Draft);
        Read<PdfFileAttachmentAnnotation>("/Subtype /FileAttachment /Name /Paperclip /FS << /F (a.txt) /UF (b.txt) >>")
            .Should().Match<PdfFileAttachmentAnnotation>(file => file.Icon == PdfAttachmentIcon.Paperclip && file.FileName == "b.txt");
        Read<PdfFileAttachmentAnnotation>("/Subtype /FileAttachment /FS << /F (a.txt) >>").Should().Match<PdfFileAttachmentAnnotation>(file => file.Icon == PdfAttachmentIcon.PushPin && file.FileName == "a.txt");
        Read<PdfFileAttachmentAnnotation>("/Subtype /FileAttachment /FS (c.txt)").FileName.Should().Be("c.txt");
        Read<PdfRedactAnnotation>($"/Subtype /Redact {Quad} /OverlayText (gone)").Should().Match<PdfRedactAnnotation>(redact => redact.Quads.Count == 1 && redact.OverlayText == "gone");
        Read<PdfWidgetAnnotation>("/Subtype /Widget /AS /On /AP << /N << /On 40 0 R /Off null >> >>").HasAppearance.Should().BeTrue();
        Read<PdfWidgetAnnotation>("/Subtype /Widget /AS /Off /AP << /N << /On 40 0 R /Off null >> >>").HasAppearance.Should().BeFalse();
        Read<PdfWatermarkAnnotation>("/Subtype /Watermark").HasAppearance.Should().BeFalse();
    }

    [Fact]
    public void Free_text_gives_how_it_is_written_and_where_it_points()
    {
        var callout = Read<PdfFreeTextAnnotation>("/Subtype /FreeText /CL [1 2 3 4 5 6] /LE /OpenArrow /IT /FreeTextCallout");

        callout.IsTypewritten.Should().BeFalse();
        callout.Callout!.Points.Should().Equal(new PdfPoint(1, 2), new PdfPoint(3, 4), new PdfPoint(5, 6));
        callout.Callout.Ending.Should().Be(PdfLineEnding.OpenArrow);
        Read<PdfFreeTextAnnotation>("/Subtype /FreeText /CL [1 2 3 4] /IT /FreeTextCallout").Callout!.Ending.Should().Be(PdfLineEnding.None);
        Read<PdfFreeTextAnnotation>("/Subtype /FreeText /CL [1 2 3 4]").Callout.Should().BeNull("PyMuPDF writes one on every free text, which no viewer draws");
        Read<PdfFreeTextAnnotation>("/Subtype /FreeText /CL [1 2] /IT /FreeTextTypeWriter").Should().Match<PdfFreeTextAnnotation>(
            text => text.IsTypewritten && text.Callout == null);
    }

    [Fact]
    public void Shapes_give_their_geometry()
    {
        Read<PdfSquareAnnotation>("/Subtype /Square /BS << /W 3 >> /IC [1 0 0]").Should().Match<PdfSquareAnnotation>(square => square.LineWidth == 3 && Equals(square.Fill, new PdfRgbColor(1, 0, 0)));
        Read<PdfCircleAnnotation>("/Subtype /Circle /Border [0 0 2] /IC [0 0 0 1]").Should().Match<PdfCircleAnnotation>(circle => circle.LineWidth == 2 && Equals(circle.Fill, new PdfCmykColor(0, 0, 0, 1)));
        Read<PdfCircleAnnotation>("/Subtype /Circle /BS << /W -2 >>").Should().Match<PdfCircleAnnotation>(circle => circle.LineWidth == 1 && circle.Fill == null);
        Read<PdfCircleAnnotation>("/Subtype /Circle /BS << /W 2000000000 >>").LineWidth.Should().Be((PdfLength)1, "no line is so thick");
        Read<PdfCircleAnnotation>("/Subtype /Circle /BS << /W 0 >>").LineWidth.Should().BeNull();
        Read<PdfCircleAnnotation>("/Subtype /Circle /Border [0 0 0.00001]").LineWidth.Should().BeNull("it would be written 0");
        var line = Read<PdfLineAnnotation>("/Subtype /Line /L [1 2 3 4] /LE [/Circle /Butt] /Cap true /LL 5 /IC [0]");
        line.Ends.Should().Match<PdfLineEnds>(ends => ends.Start == new PdfPoint(1, 2) && ends.StartEnding == PdfLineEnding.Circle
            && ends.End == new PdfPoint(3, 4) && ends.EndEnding == PdfLineEnding.Butt);
        Read<PdfLineAnnotation>("/Subtype /Line /L [1 2 3 4]").Ends.Should().Match<PdfLineEnds>(ends => ends.StartEnding == PdfLineEnding.None && ends.EndEnding == PdfLineEnding.None);
        line.IsCaptioned.Should().BeTrue();
        line.LeaderLength.Should().Be(5);
        Read<PdfLineAnnotation>("/Subtype /Line /L [1 2 3] /LE [/Circle]").Should().Match<PdfLineAnnotation>(
            read => read.Ends == null && read.LeaderLength == 0 && !read.IsCaptioned);
        Read<PdfPolygonAnnotation>("/Subtype /Polygon /Vertices [1 2 3 4 5 6]").Points.Should().HaveCount(3);
        Read<PdfPolylineAnnotation>("/Subtype /PolyLine /Vertices [1 2 3 4] /LE [/None /Slash]").Should().Match<PdfPolylineAnnotation>(
            read => read.Points.Count == 2 && read.StartEnding == PdfLineEnding.None && read.EndEnding == PdfLineEnding.Slash);
        Read<PdfInkAnnotation>("/Subtype /Ink /InkList [[1 2 3 4] 41 0 R 41 0 R 7]", file => file.WithObject(41, "[5 6]")).Strokes.Select(stroke => stroke.Count).Should().Equal(2, 1, 1, 0);
    }

    [Theory]
    [InlineData("<< /Type /OCMD /OCGs << /Name (A) >> >>", "A")]
    [InlineData("<< /Type /OCMD /OCGs [<< /Name (A) >>] /P /AllOn >>", "A")]
    [InlineData("<< /Type /OCMD /OCGs [<< /Name (A) >>] /P /AllOff >>", null)]
    [InlineData("<< /Type /OCMD /OCGs [<< /Name (A) >> << /Name (B) >>] >>", null)]
    [InlineData("<< /Type /OCMD /OCGs [<< /Name (A) >>] /VE [/Not << /Name (A) >>] >>", null)]
    public void A_membership_of_one_layer_is_that_layer(string content, string? layer) =>
        Read<PdfWatermarkAnnotation>($"/Subtype /Watermark /OC {content}").Layer.Should().Be(layer);

    [Fact]
    public void What_is_no_annotation_is_left_out_and_reported_once_a_page()
    {
        using var document = Open(["/Annots [null 7 (a) 99 0 R << /Subtype /Link >> 40 0 R]", "/Annots 4", "/Annots null", ""]);

        document.Annotations.Select(annotation => (annotation.Page.Value, annotation.Id)).Should().Equal((0, null), (0, new PdfObjectId(40, 0)));
        document.Annotations.OnPage((PdfPageIndex)1).Should().BeEmpty();
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.AnnotationEntryIgnored).Should().HaveCount(2);
    }

    [Fact]
    public void A_page_the_tree_lists_twice_gives_its_annotations_once()
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 200 300] /Kids [3 0 R 3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Link >>] >>")
            .BuildClassic(1));

        document.Annotations.Should().HaveCount(document.Pages.Count == 0 ? 0 : 1);
    }

    [Fact]
    public void The_annotations_of_a_document_disposed_or_of_a_page_it_lacks_are_refused()
    {
        var document = Open([""]);
        FluentActions.Invoking(() => document.Annotations.OnPage((PdfPageIndex)1)).Should().Throw<ArgumentOutOfRangeException>();
        var annotations = document.Annotations;
        document.Dispose();

        FluentActions.Invoking(() => document.Annotations).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => annotations.GetEnumerator()).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => annotations.OnPage((PdfPageIndex)0)).Should().Throw<ObjectDisposedException>();
    }

    private static T Read<T>(string entries, Action<TestPdfBuilder>? more = null)
        where T : PdfAnnotation
    {
        using var document = Open(["/Annots [30 0 R]"], file =>
        {
            _ = file.WithObject(30, $"<< /Type /Annot {entries} >>");
            more?.Invoke(file);
        });

        return document.Annotations.Should().ContainSingle().Which.Should().BeOfType<T>().Subject;
    }

    private static PdfDocument Open(string[] pages, Action<TestPdfBuilder>? more = null) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages, more: file =>
    {
        _ = file.Stream(40, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "");
        more?.Invoke(file);
    }));
}
