using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>The annotations an imposition draws on its sheets (<see cref="PdfImpositionOptions.FlattenAnnotations"/>).</summary>
public sealed class ImposedAnnotationTests
{
    private const string Drawn = "/F 4 /Rect [10 20 30 60] /AP << /N 90 0 R >>";

    [Fact]
    public void What_a_printer_shows_is_drawn_where_its_page_lies()
    {
        var (sheet, report) = Impose(
            "/Annots [40 0 R 40 0 R 41 0 R 42 0 R]",
            $"/Annots [<< /Subtype /Square {Drawn} >>]");

        using (sheet)
        {
            var page = sheet.Pages[(PdfPageIndex)0];
            Content(page).Should().Be("""
                q 1 0 0 1 0 0 cm /P1 Do Q
                q 0 0 200 300 re W n 2 0 0 4 10 20 cm /P2 Do Q
                q 0 0 200 300 re W n /OC /L1 BDC 1 0 0 1 0 0 cm /P3 Do EMC Q
                q 1 0 0 1 200 0 cm /P4 Do Q
                q 200 0 200 300 re W n 2 0 0 4 210 20 cm /P2 Do Q

                """.ReplaceLineEndings("\n"));
            page.Resources.GetDictionary(PdfName.XObject)!.Select(form => form.Value.Resolve().Should().BeOfType<PdfStream>().Which.Dictionary.GetName(PdfName.Subtype)!.Value).Should().OnlyContain(subtype => subtype == "Form");
            page.Resources.GetDictionary(PdfName.Get("Properties"))!.Get(PdfName.Get("L1")).AsDictionary()!.GetName(PdfName.Type)!.Value.Should().Be("OCG");
            sheet.Annotations.Should().BeEmpty();
            report.Entries.Select(entry => (entry.Code, entry.PageIndex)).Should().Equal((PdfOperationCode.FlattenContentsLost, (PdfPageIndex)0));
        }
    }

    /// <summary>Files written in the annotation, which is an object of its own or is written in the array the pages share.</summary>
    [Theory]
    [InlineData("/Annots [70 0 R]")]
    [InlineData("/Annots 71 0 R")]
    [InlineData("/Annots 72 0 R")]
    public void The_files_of_an_annotation_several_pages_list_are_reported_once(string annotations)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of([annotations, annotations], more: static file => file
            .WithObject(72, "71 0 R")
            .Stream(90, "/Subtype /Form /BBox [0 0 10 10]", "f")
            .WithObject(70, $"<< /Subtype /Square {Drawn} /AF [<< /F (a) >> << /F (b) >>] >>").WithObject(71, $"[<< /Subtype /Square {Drawn} /AF [<< /F (a) >> << /F (b) >>] >>]")));

        var imposer = new PdfImposer(static options => options.AsGrid(2, 1).FlattenAnnotations());

        imposer.Write(imposer.Analyze(document), Stream.Null).Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.AnnotateAttachmentRemoved, PdfOperationCode.AnnotateAttachmentRemoved);
    }

    /// <summary>One page object the tree lists twice holds the annotation written in it once.</summary>
    [Fact]
    public void The_files_of_an_annotation_of_a_page_listed_twice_are_reported_once()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of([$"/Annots [<< /Subtype /Square {Drawn} /AF [<< /F (a) >>] >>]"], more: static file => file
            .WithObject(2, "<< /Type /Pages /Count 2 /MediaBox [0 0 200 300] /Kids [10 0 R 10 0 R] >>")
            .Stream(90, "/Subtype /Form /BBox [0 0 10 10]", "f")));

        var imposer = new PdfImposer(static options => options.AsGrid(2, 1).FlattenAnnotations());

        imposer.Write(imposer.Analyze(document), Stream.Null).Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.AnnotateAttachmentRemoved);
    }

    [Theory]
    [InlineData("/Subtype /Square /F 0 /Rect [0 0 9 9] /AP << /N 90 0 R >>")]
    [InlineData("/Subtype /Square /F 6 /Rect [0 0 9 9] /AP << /N 90 0 R >>")]
    [InlineData("/Subtype /Square /F 4 /Rect [0 0 9 9]")]
    [InlineData("/Subtype /Widget /F 4 /Rect [0 0 9 9] /AP << /N 90 0 R >>")]
    [InlineData("/Subtype /Link /F 4 /Rect [900 900 909 909] /AP << /N 90 0 R >>")]
    [InlineData("/F 4 /Rect [0 0 9 9] /AP << /N 90 0 R >>")]
    public void What_a_printer_does_not_show_or_no_drawing_shows_is_left_out_and_reported(string annotation)
    {
        var (sheet, report) = Impose($"/Annots [<< {annotation} >>]", "");

        using (sheet)
        {
            Content(sheet.Pages[(PdfPageIndex)0]).Should().Be("q 1 0 0 1 0 0 cm /P1 Do Q\nq 1 0 0 1 200 0 cm /P2 Do Q\n");
            report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImposedAnnotationsDropped);
        }
    }

    [Fact]
    public void Pages_that_share_an_array_of_annotations_each_show_them_and_its_links_are_carried_once()
    {
        var (sheet, report) = Impose("/Annots 50 0 R", "/Annots 50 0 R");

        using (sheet)
        {
            Content(sheet.Pages[(PdfPageIndex)0]).Split("re W n").Should().HaveCount(3);
            sheet.Annotations.Should().ContainSingle();
            report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.ImposedAnnotationsDropped && entry.PageIndex == (PdfPageIndex)1);
        }
    }

    [Fact]
    public void A_file_pinned_by_what_is_drawn_is_reported_once()
    {
        var (sheet, report) = Impose($"/Annots [<< /Subtype /FileAttachment /FS 60 0 R {Drawn} >> << /Subtype /FileAttachment /FS 60 0 R {Drawn} >>]", "");

        using (sheet)
        {
            var entry = report.Entries.Should().ContainSingle().Subject;
            entry.Code.Should().Be(PdfOperationCode.AnnotateAttachmentRemoved);
            entry.Message.Should().StartWith("The file a.txt ");
        }
    }

    [Fact]
    public void A_drawing_of_no_size_is_no_loss_and_what_played_is_reported()
    {
        var (sheet, report) = Impose("/Annots [<< /Subtype /Screen /F 4 /Rect [9 9 9 9] /AP << /N 90 0 R >> >>]", "");

        using (sheet)
        {
            Content(sheet.Pages[(PdfPageIndex)0]).Should().NotContain("W n");
            report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.FlattenActiveContentRemoved);
        }
    }

    [Fact]
    public void The_document_is_left_as_it_is_and_a_layer_written_in_place_is_named_on_the_sheet()
    {
        using var document = (PdfDocument)new PdfReader().Open(Document($"/Annots [<< /Subtype /Square /OC << /Type /OCMD /OCGs 80 0 R >> {Drawn} >>]"));
        var imposer = new PdfImposer(options => options.AsGrid(1, 1).DrawBorders().FlattenAnnotations());
        using var output = new MemoryStream();

        _ = imposer.Write(imposer.Analyze(document), output);

        document.ChangeState.Should().Be(default);
        using var sheet = (PdfDocument)new PdfReader().Open(output.ToArray());
        var page = sheet.Pages[(PdfPageIndex)0];
        page.Resources.GetDictionary(PdfName.Get("Properties"))!.Get(PdfName.Get("L1")).AsDictionary()!.Get(PdfName.Get("OCGs")).AsDictionary()!.GetName(PdfName.Type)!.Value.Should().Be("OCG");
        Content(page).Should().EndWith("re S Q\n", "the border is over what the page shows");
    }

    private static string Content(PdfPage page) => Encoding.Latin1.GetString(((PdfStream)page.Dictionary.Get(PdfName.Contents)!).Decode().Span);

    private static (PdfDocument Sheet, PdfOperationReport Report) Impose(params string[] pages)
    {
        using var document = new PdfReader().Open(Document(pages));
        var imposer = new PdfImposer(options => options.AsGrid(2, 1).FlattenAnnotations());
        using var output = new MemoryStream();
        var report = imposer.Write(imposer.Analyze(document), output);
        return ((PdfDocument)new PdfReader().Open(output.ToArray()), report);
    }

    private static byte[] Document(params string[] pages) => ImposedDocument.Of(pages, "/OCProperties << /OCGs [80 0 R] /D << >> >>", file => file
        .WithObject(40, $"<< /Subtype /Text /Contents (said) {Drawn} >>")
        .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R >>")
        .WithObject(42, "<< /Subtype /Square /F 4 /OC 80 0 R /Rect [0 0 2 2] /AP << /N << /On 91 0 R >> >> /AS /On >>")
        .WithObject(50, $"[<< /Subtype /Square {Drawn} >> << /Subtype /Link /Rect [0 0 9 9] /A << /S /URI /URI (https://example.org) >> >>]")
        .WithObject(60, "<< /Type /Filespec /F (a.txt) /EF << /F 61 0 R >> >>")
        .Stream(61, "/Type /EmbeddedFile", "text")
        .WithObject(80, "<< /Type /OCG /Name (A) >>")
        .Stream(90, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
        .Stream(91, "/BBox [0 0 2 2]", "% second"));
}
