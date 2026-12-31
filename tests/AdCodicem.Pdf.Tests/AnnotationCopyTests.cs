using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a copy of pages does with their annotations beyond copying them (M06's acceptance): a popup keeps its markup as its
/// parent where a page copied lists it (<c>PdfObjectCopier.WritePopups</c>), and the multimedia annotations of the pages copied are
/// reported as active content carried (<c>MediaAnnotationsReport</c>).
/// </summary>
public class AnnotationCopyTests
{
    private static readonly PdfName Popup = PdfName.Get("Popup");

    [Fact]
    public void A_popup_opens_over_its_markup_once_copied()
    {
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Popup 7 0 R >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R >>"));

        var (_, copied) = Write(document, 0);

        using (copied)
        {
            var (markup, popup) = Pair(copied, 0);
            ((PdfReference)popup.Value.GetRaw(PdfName.Parent)!).Id.Should().Be(markup.Id, "the popup opens over its markup");
            ((PdfReference)markup.Value.GetRaw(Popup)!).Id.Should().Be(popup.Id);
        }
    }

    [Fact]
    public void A_popup_whose_markup_its_page_does_not_list_is_copied_without_a_parent()
    {
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Popup 7 0 R >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R >>"));

        var (_, copied) = Write(document, 0);

        using (copied)
        {
            var popup = (PdfDictionary)copied.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
            popup.ContainsKey(PdfName.Parent).Should().BeFalse("its markup lies on a page left out");
        }
    }

    [Theory]
    [InlineData("9 0 R", "9 0 R")]
    [InlineData("9 0 R", "10 0 R")]
    [InlineData("[6 0 R 8 0 R 7 0 R]", "[6 0 R 8 0 R 7 0 R]")]
    public void Pages_that_list_one_popup_keep_its_markup_as_its_parent(string first, string second)
    {
        // A list the pages share, the second through an object of its own that names it, or a list each of its own: object 8
        // is no popup, object 11 a popup whose parent is no annotation of the page.
        using var document = Annotated(
            $"<< /Type /Page /Parent 2 0 R /Annots {first} >>",
            $"<< /Type /Page /Parent 2 0 R /Annots {second} >>",
            "<< /Type /Page /Parent 2 0 R /Annots [11 0 R << /Type /Annot /Subtype /Popup /Parent 6 0 R >>] >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Popup 7 0 R >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R >>"),
            (8, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /Parent 6 0 R >>"),
            (9, "[6 0 R 8 0 R 7 0 R]"),
            (10, "9 0 R"),
            (11, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 12 0 R >>"),
            (12, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>"));

        var (_, copied) = Write(document, 0, 1, 2);

        using (copied)
        {
            for (var page = 0; page < 2; page++)
            {
                var annotations = copied.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots)!;
                var markup = ((PdfReference)annotations[0]).Id;
                ((PdfReference)((PdfDictionary)annotations.Resolved(2)).GetRaw(PdfName.Parent)!).Id.Should().Be(markup, $"page {page}");
                ((PdfDictionary)annotations.Resolved(1)).ContainsKey(PdfName.Parent).Should().BeFalse("only a popup's parent is kept");
            }

            var third = copied.Pages[(PdfPageIndex)2].Dictionary.GetArray(PdfName.Annots)!;
            ((PdfDictionary)third.Resolved(0)).ContainsKey(PdfName.Parent).Should().BeFalse("its parent is on no page copied");
        }
    }

    [Fact]
    public void A_popup_whose_markup_an_earlier_page_wrote_opens_over_it()
    {
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R >>"));

        var (_, copied) = Write(document, 0, 1);

        using (copied)
        {
            var markup = ((PdfReference)copied.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![0]).Id;
            var popup = (PdfDictionary)copied.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
            ((PdfReference)popup.GetRaw(PdfName.Parent)!).Id.Should().Be(markup);
        }
    }

    [Fact]
    public void A_popup_the_resources_of_its_page_name_too_is_written_with_them_and_waits_for_no_markup()
    {
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Resources << /Properties << /P 7 0 R >> >> /Annots [7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Popup 7 0 R >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R >>"));

        var (_, copied) = Write(document, 0, 1);

        using (copied)
        {
            ((PdfDictionary)copied.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0)).ContainsKey(PdfName.Parent).Should().BeFalse();
        }
    }

    [Fact]
    public void A_popup_whose_markup_a_later_page_writes_opens_over_it()
    {
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots [7 0 R 8 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Popup 7 0 R >>"),
            (7, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R /AP << /N 9 0 R >> >>"),
            (8, "<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 10 0 R >>"),
            (9, "<< /Length 0 >> stream\n\nendstream"),
            (10, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>"));

        var (_, copied) = Write(document, 0, 1, 2);
        using var inserted = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>").WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        inserted.Pages.Insert((PdfPageIndex)0, document);

        using (copied)
        {
            foreach (var written in (PdfDocument[])[copied, (PdfDocument)inserted])
            {
                var popups = written.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!;
                var popup = (PdfDictionary)popups.Resolved(0);
                ((PdfReference)popup.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)written.Pages[(PdfPageIndex)2].Dictionary.GetArray(PdfName.Annots)![0]).Id);
                popup.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N")).Should().NotBeNull("what the popup leads to is written after it");
                ((PdfDictionary)popups.Resolved(1)).ContainsKey(PdfName.Parent).Should().BeFalse("its markup is on no page copied");
            }
        }
    }

    [Fact]
    public void Only_a_popup_that_waits_for_its_markup_is_written_after_the_pages_that_prune_what_it_draws_with()
    {
        // A square's parent is on a page left out, a popup's markup is met before it, and what another opens over is a signature the copy leaves out: none waits.
        const string Drawn = "/AP << /N 9 0 R >>";
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 7 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [11 0 R 13 0 R] >>",
            (6, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>"),
            (7, $"<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 6 0 R {Drawn} >>"),
            (8, $"<< /Type /Annot /Subtype /Square /Rect [0 0 5 5] /Parent 10 0 R {Drawn} >>"),
            (9, "<< /Type /XObject /Subtype /Form /BBox [0 0 5 5] /Resources << /XObject << /Used 14 0 R /Unused 14 0 R >> >> /Length 8 >>\nstream\n/Used Do\nendstream"),
            (10, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>"),
            (14, "<< /Type /XObject /Subtype /Form /BBox [0 0 5 5] /Length 0 >>\nstream\n\nendstream"),
            (11, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (s) /V 12 0 R /Rect [0 0 1 1] >>"),
            (12, "<< /Type /Sig >>"),
            (13, $"<< /Type /Annot /Subtype /Popup /Rect [0 0 5 5] /Parent 12 0 R {Drawn} >>"),
            (15, "<< /Type /Page /Parent 2 0 R >>"));

        var assembler = new PdfAssembler();

        foreach (var (page, entry) in new[] { (0, 1), (1, 0), (2, 1) })
        {
            using var output = new MemoryStream();
            _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page), PdfPageRange.Of((PdfPageIndex)3)] })]), output);
            using var copied = (PdfDocument)new PdfReader().Open(output.ToArray());
            var drawn = ((PdfDictionary)copied.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(entry)).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!;
            drawn.Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.Select(static form => form.Key.Value).Should().Equal(["Used"], $"page {page}");
        }
    }

    [Fact]
    public void Multimedia_annotations_of_the_pages_copied_are_reported_once_each_with_their_count()
    {
        // Page 0 and page 1 lead to one list — page 1 through an object of its own —, which names a screen twice; page 2 names
        // two annotations again, and holds a screen written in its list, which ISO 32000 does not allow, so not counted; page
        // 3, left out, holds a movie. The rich media's configuration and instance share a subtype with annotations, and are none.
        using var document = Annotated(
            "<< /Type /Page /Parent 2 0 R /Annots 9 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 10 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] >> 13 0 R 6 0 R] >>",
            (6, "<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] >>"),
            (7, "<< /Type /Annot /Subtype /Movie /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Sound /Rect [0 0 1 1] >>"),
            (9, "[6 0 R 7 0 R 8 0 R 11 0 R 12 0 R 13 0 R 6 0 R 14 0 R]"),
            (10, "9 0 R"),
            (11, "<< /Type /Annot /Subtype /RichMedia /Rect [0 0 1 1] /RichMediaContent << /Configurations [17 0 R] >> >>"),
            (12, "<< /Type /Annot /Subtype /3D /Rect [0 0 1 1] >>"),
            (13, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>"),
            (14, "<< /Type /Annot /Rect [0 0 1 1] >>"),
            (15, "<< /Type /Page /Parent 2 0 R /Annots [16 0 R] >>"),
            (16, "<< /Type /Annot /Subtype /Movie /Rect [0 0 1 1] >>"),
            (17, "<< /Type /RichMediaConfiguration /Subtype /3D /Instances [18 0 R] >>"),
            (18, "<< /Type /RichMediaInstance /Subtype /Sound >>"));

        var (result, copied) = Write(document, 0, 1, 2);
        copied.Dispose();

        var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ActiveContentCarried).Which;
        entry.Part.Should().BeNull("a copy of one document names no part");
        entry.Message.Should().Be(
            "The pages copied carry 5 multimedia annotations (/Screen, /Movie, /Sound, /RichMedia, /3D), with what they play, as written; the library never plays them.");
    }

    [Theory]
    [InlineData("[13 0 R 14 0 R]")]
    [InlineData("13 0 R")]
    [InlineData("<< /Link 13 0 R >>")]
    public void Pages_copied_with_no_multimedia_annotation_report_none(string annotations)
    {
        // Page 3, left out, holds a screen.
        using var document = Annotated(
            $"<< /Type /Page /Parent 2 0 R /Annots {annotations} >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            (6, "<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] >>"),
            (13, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>"),
            (14, "<< /Type /Annot /Rect [0 0 1 1] >>"),
            (15, "<< /Type /Page /Parent 2 0 R /Annots [6 0 R] >>"));

        var (result, copied) = Write(document, 0, 1, 2);
        copied.Dispose();

        result.Report.Contains(PdfOperationCode.ActiveContentCarried).Should().BeFalse();
    }

    /// <summary>The markup and the popup page <paramref name="page"/> of <paramref name="copied"/> lists first, by their objects.</summary>
    private static ((PdfObjectId Id, PdfDictionary Value) Markup, (PdfObjectId Id, PdfDictionary Value) Popup) Pair(PdfDocument copied, int page)
    {
        var annotations = copied.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots)!;
        return ((((PdfReference)annotations[0]).Id, (PdfDictionary)annotations.Resolved(0)), (((PdfReference)annotations[1]).Id, (PdfDictionary)annotations.Resolved(1)));
    }

    /// <summary>
    /// A document of the pages <paramref name="first"/>, <paramref name="second"/> and <paramref name="third"/> — objects 3,
    /// 4 and 5 —, then of page 15 where <paramref name="objects"/> gives it, and of those objects.
    /// </summary>
    private static PdfDocument Annotated(string first, string second, string third, params (int Number, string Body)[] objects)
    {
        var kids = objects.Any(entry => entry.Number == 15) ? "[3 0 R 4 0 R 5 0 R 15 0 R] /Count 4" : "[3 0 R 4 0 R 5 0 R] /Count 3";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids {kids} /MediaBox [0 0 10 10] >>")
            .WithObject(3, first)
            .WithObject(4, second)
            .WithObject(5, third);

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static (PdfSaveResult Result, PdfDocument Copied) Write(PdfDocument document, params int[] pages)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new PageAssemblyWriter.Part(document, pages)], output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
