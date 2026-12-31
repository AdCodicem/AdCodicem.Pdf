using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>Annotations drawn into pages that a layer taken out hides or shows before a save, and marks that are annotations, taken out as any annotation.</summary>
public sealed class FlattenedMarkTests
{
    private const string Off = "/OCProperties << /OCGs [80 0 R 81 0 R] /D << /OFF [81 0 R] >> >>";
    private static readonly PdfAnnotator Annotator = new();
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfName OCGs = PdfName.Get("OCGs");

    // ---- Annotations drawn into a page, then layers ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_was_drawn_in_a_layer_goes_with_it_or_waits_on_it_no_more(bool isRemoved)
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file.WithObject(40, Square("/OC 80 0 R", 90)).WithObject(41, Square("", 91)), Off);
        Annotator.Flatten(document).Should().Be(2);
        var layer = document.Layers.First();

        if (isRemoved)
        {
            document.Layers.Remove(layer);
        }
        else
        {
            document.Layers.Flatten(layer, PdfLayerEvent.View);
        }

        using var saved = Saved(document);
        Content(saved).Should().Be(isRemoved ? "/Artifact BMC % second EMC" : "/Artifact BMC % first EMC /Artifact BMC % second EMC");
        saved.Layers.Should().ContainSingle().Which.Name.Should().Be("Off");
    }

    [Fact]
    public void Nothing_is_added_to_a_page_whose_every_drawing_was_hidden()
    {
        using var document = Open("/Annots [40 0 R]", static file => file.WithObject(40, Square("/OC 81 0 R", 90)), Off);
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.Flatten(PdfLayerEvent.View);

        document.Changes!.PageEdits.Should().BeEmpty();
        using var saved = Saved(document);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents).Should().Match(static contents => contents == null || contents is PdfReference);
    }

    [Fact]
    public void What_waited_on_several_layers_waits_on_those_left()
    {
        using var document = Open(
            "/Annots [40 0 R]", static file => file.WithObject(40, Square("/OC << /Type /OCMD /OCGs [80 0 R 81 0 R] /P /AllOn >>", 90)), Off);
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.Flatten(document.Layers.First(), PdfLayerEvent.View);

        using var saved = Saved(document);
        Content(saved).Should().StartWith("/OC /");
        saved.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.Get("Properties"))!.Should().ContainSingle()
            .Which.Value.AsDictionary()!.GetText(PdfName.Get("Name")).Should().Be("Off");
    }

    /// <summary>The form of what is drawn names a layer, which nothing else does.</summary>
    [Theory]
    [InlineData(true, "/L BMC inside EMC", "/L BMC inside EMC")]
    [InlineData(false, "/OC /L BDC inside EMC", "")]
    public void The_layers_inside_what_is_drawn_are_those_of_the_page(bool isShown, string content, string left)
    {
        using var document = Open(
            "/Annots [40 0 R]",
            file => file.WithObject(40, Square("", 92)).Stream(92, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /Properties << /L 81 0 R >> >>", content),
            Off);
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.RemoveUnused();

        document.Layers.Should().ContainSingle("the other is used by nothing").Which.Id.Number.Should().Be(81);

        document.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Saved(document);
        saved.Layers.Should().BeEmpty();
        Content(saved).Should().Be($"/Artifact BMC {left}{(left.Length > 0 ? " " : "")}EMC");
        isShown.Should().Be(left.Length > 0);
    }

    [Fact]
    public void A_layer_only_what_is_drawn_is_in_is_used()
    {
        using var document = Open("/Annots [40 0 R]", static file => file.WithObject(40, Square("/OC 80 0 R", 90)), Off);
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.RemoveUnused();

        document.Layers.Should().ContainSingle().Which.Id.Number.Should().Be(80);
    }

    /// <summary>The words of a free text are in the structure where they are drawn, and leave it with their layer.</summary>
    [Fact]
    public void The_words_of_what_goes_with_a_layer_leave_the_structure()
    {
        using var document = Open(
            "/StructParents 0 /Annots [40 0 R 41 0 R]",
            static file => file
                .WithObject(40, "<< /Subtype /FreeText /StructParent 1 /F 4 /OC 80 0 R /Rect [0 0 10 10] /AP << /N 90 0 R >> >>")
                .WithObject(41, "<< /Subtype /FreeText /StructParent 2 /F 4 /Rect [0 0 10 10] /AP << /N 91 0 R >> >>")
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [] 1 52 0 R 2 53 0 R] >> /ParentTreeNextKey 3 >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /Annot /P 51 0 R /Alt (gone) /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
                .WithObject(53, "<< /Type /StructElem /S /Annot /P 51 0 R /Alt (kept) /K << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >> >>"),
            Off + " /StructTreeRoot 50 0 R /MarkInfo << /Marked true >>");
        Annotator.Flatten(document).Should().Be(2);

        document.Layers.Remove(document.Layers.First());

        using var saved = Saved(document);
        Content(saved).Should().Be("/Span <</MCID 1>> BDC % second EMC");
        var held = saved.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("K")).GetArray(PdfName.Get("K"))!;
        held.Should().ContainSingle().Which.AsDictionary().GetText(PdfName.Get("Alt")).Should().Be("kept");
    }

    /// <summary>An appearance the library drew goes with the last page that draws it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_the_library_drew_goes_with_its_layer_or_its_page(bool isLayer)
    {
        using var document = Open("", static _ => { }, Off, pages: 2);
        var layer = document.Layers.Add("Notes");
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5), static highlight => highlight.InLayer("Notes")));
        Annotator.Flatten(document).Should().Be(1);
        Forms(document).Should().Be(1);

        if (isLayer)
        {
            document.Layers.Remove(layer);
        }
        else
        {
            document.Pages.RemoveAt((PdfPageIndex)0);
        }

        Forms(document).Should().Be(0, "no save writes what nothing draws");
        using var saved = Saved(document, PdfSaveMode.Incremental);
        saved.Pages.Count.Should().Be(isLayer ? 2 : 1);
    }

    /// <summary>One annotation two pages list is one form, whether they are flattened together or in turn.</summary>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public void What_two_pages_draw_stays_with_the_one_left(bool isInTurn, int removed)
    {
        using var document = Open("", static _ => { }, pages: 2);
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5)));
        var other = document.Pages[(PdfPageIndex)1];
        var lists = other.Dictionary.Clone();
        lists.Set(PdfName.Get("Annots"), new PdfArray([document.ReferenceTo(added.Id!.Value)]));
        document.SetObject(other.Id!.Value, lists);

        if (isInTurn)
        {
            Annotator.Flatten(document, static options => options.Only(static filter => filter.OnPages(0))).Should().Be(1);
        }

        Annotator.Flatten(document).Should().Be(isInTurn ? 1 : 2);

        document.Pages.RemoveAt((PdfPageIndex)removed);

        Forms(document).Should().Be(1);
        using var saved = Saved(document);
        Raw(saved, 0).Should().Contain(" Do");
        saved.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Should().ContainSingle().Which.Value.Resolve().Should().BeOfType<PdfStream>();
    }

    /// <summary>A caller may copy an annotation, whose appearance is then the copy's too.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void What_a_copied_annotation_shares_stays_with_the_one_left(bool isFlattenedAlone, int annotations)
    {
        using var document = Open("", static _ => { }, pages: 2);
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(1, 1, 5, 5)));
        var other = document.Pages[(PdfPageIndex)1];
        var lists = other.Dictionary.Clone();
        lists.Set(PdfName.Get("Annots"), new PdfArray([document.AddObject(((PdfDictionary)document.GetObject(added.Id!.Value)).Clone())]));
        document.SetObject(other.Id!.Value, lists);
        Annotator.Flatten(document, options => options.Only(filter => filter.OnPages(isFlattenedAlone ? PdfPageSelection.EveryPage : PdfPageSelection.Create(0))));

        document.Pages.RemoveAt((PdfPageIndex)0);

        Forms(document).Should().Be(1);
        using var saved = Saved(document);
        saved.Annotations.Should().HaveCount(annotations).And.OnlyContain(static annotation => annotation.HasAppearance);
        Raw(saved, 0).Contains(" Do", StringComparison.Ordinal).Should().Be(isFlattenedAlone);
    }

    /// <summary>A page that gets back what the file says of it is changed no more, and nothing else is to be saved.</summary>
    [Fact]
    public void Nothing_is_left_to_save_once_what_was_drawn_is_gone_and_the_page_is_as_it_was()
    {
        using var document = Open(
            $"/Annots [{Square("/OC 80 0 R", 90)}]",
            static file => file.WithObject(45, "<< /Subtype /Watermark /ADCP_Marks << /Version 1 /Part /Annotation /Id (m) /Layers [82 0 R] >> >>").WithObject(82, "<< /Type /OCG /Name (M) >>"),
            Off);
        var page = document.Pages[(PdfPageIndex)0];
        var catalog = (PdfDictionary)document.GetObject(1);
        Annotator.Flatten(document).Should().Be(1);
        document.Layers.Remove(document.Layers.First());

        var marked = page.Dictionary.Clone();
        marked.Set(PdfName.Get("Annots"), new PdfArray([.. page.Dictionary.GetArray(PdfName.Get("Annots"))!, document.ReferenceTo(new PdfObjectId(45, 0))]));
        marked.Set(PageMarks.Key, PdfBoolean.True);
        document.SetObject(page.Id!.Value, marked);
        var listed = catalog.Clone();
        var properties = catalog.GetDictionary(PdfName.Get("OCProperties"))!.Clone();
        properties.Set(OCGs, new PdfArray([.. properties.GetArray(OCGs)!, document.ReferenceTo(new PdfObjectId(82, 0))]));
        listed.Set(PdfName.Get("OCProperties"), properties);
        document.SetObject(new PdfObjectId(1, 0), listed);
        Stamper.Remove(document, (PdfMarkId)"m").Should().Be(1);

        document.Changes!.Recorded.Should().BeEmpty();
        document.Changes.IsEmpty.Should().BeTrue();
    }

    /// <summary>An annotation written in the list two pages share is one of each.</summary>
    [Fact]
    public void What_a_list_two_pages_share_holds_stays_with_the_page_left()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            ["/Annots 5000 0 R", "/Annots 5000 0 R"], more: static file => file.WithObject(5000, "[<< /Subtype /Square /F 4 /Rect [0 0 10 10] /C [1 0 0] >>]")));
        Annotator.Flatten(document, static options => options.Only(static filter => filter.OnPages(0))).Should().Be(1);
        Annotator.Flatten(document).Should().Be(1);

        document.Pages.RemoveAt((PdfPageIndex)0);

        using var saved = Saved(document);
        Content(saved).Should().Contain("RG");
    }

    /// <summary>Each page removed lets go of its own drawings alone, without what the others have being gone through.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pages_drawn_into_are_removed_one_by_one_at_the_cost_of_what_each_has(bool isCarrying)
    {
        const int Pages = 300;
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([.. Enumerable.Repeat($"/Annots [{string.Concat(Enumerable.Repeat("<< /Subtype /Square /F 4 /Rect [0 0 10 10] /C [1 0 0] >> ", 20))}]", Pages)]));
        Annotator.Flatten(document).Should().Be(20 * Pages);

        if (isCarrying)
        {
            Stamper.Stamp(document, Printed("a", "Office").ToBuilder().OnPages(0).Build());
        }

        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var page = Pages - 1; page > 0; page--)
        {
            document.Pages.RemoveAt((PdfPageIndex)page);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20_000_000);
        Forms(document).Should().Be(isCarrying ? 21 : 20);
    }

    [Fact]
    public void The_layer_a_mark_drawn_into_a_page_brought_goes_with_the_page()
    {
        using var document = Open("", static _ => { }, pages: 2);
        Stamper.Stamp(document, Printed("a", "Office").ToBuilder().OnPages(0).Build());
        Annotator.Flatten(document).Should().Be(1);
        document.Layers.Should().ContainSingle();

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Layers.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_a_mark_drawn_into_a_page_brought_goes_with_the_page(bool isAnnotation)
    {
        using var source = Open("/Resources << /Properties << /L 81 0 R >> >>", static file => file.Stream(11, "", "/OC /L BDC f EMC"), Off);
        using var document = Open("", static _ => { }, pages: 2);
        var stamp = PdfStamp.CreateBuilder().Page(source).OnPages(0);

        if (isAnnotation)
        {
            _ = Annotator.Stamp(document, stamp.Build());
        }
        else
        {
            Stamper.Stamp(document, stamp.OnlyWhenPrinted().InLayer("Office").Build());
        }

        Annotator.Flatten(document).Should().Be(1);
        document.Layers.Should().NotBeEmpty();

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Layers.Should().BeEmpty();
        Forms(document).Should().Be(0);
    }

    /// <summary>What an insertion of pages brought is let go once nothing names it, which the page drawing it says at the save alone.</summary>
    [Theory]
    [InlineData("80 0 R")]
    [InlineData("93 0 R")]
    public void What_a_page_inserted_draws_stays_through_other_insertions(string layer)
    {
        using var source = Open("/Annots [40 0 R]", file => file.WithObject(40, Square($"/OC {layer}", 90)).WithObject(93, "<< /Type /OCMD /OCGs [80 0 R 81 0 R] >>"), Off);
        using var document = Open("", static _ => { });
        document.Pages.Insert((PdfPageIndex)0, source);
        Annotator.Flatten(document).Should().Be(1);

        document.Pages.Insert((PdfPageIndex)2, source);
        document.Pages.Insert((PdfPageIndex)3, source);

        using var saved = Saved(document);
        Content(saved).Should().Contain("% first").And.Contain("/OC /");
        saved.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.Get("Properties"))!.Should().ContainSingle().Which.Value.Resolve().Should().BeOfType<PdfDictionary>();
    }

    /// <summary>An appearance another edit brought, as an insertion of pages, is that edit's to take back.</summary>
    [Fact]
    public void What_a_page_inserted_draws_is_not_taken_back_with_its_layer()
    {
        using var source = Open("/Annots [40 0 R]", static file => file.WithObject(40, Square("/OC 80 0 R", 90)), Off);
        using var document = Open("", static _ => { });
        document.Pages.Insert((PdfPageIndex)0, source);
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.Flatten(PdfLayerEvent.View);

        Forms(document).Should().Be(1);
        document.Pages.Insert((PdfPageIndex)2, source);
        using var saved = Saved(document);
        saved.Annotations.Should().ContainSingle().Which.HasAppearance.Should().BeTrue();
    }

    /// <summary>The form may be in a layer of its own, and hold marked content of its own: both leave the structure with it.</summary>
    [Theory]
    [InlineData("", "/OC 80 0 R")]
    [InlineData("/OC 80 0 R", "")]
    public void What_the_form_of_what_goes_says_leaves_the_structure(string annotation, string form)
    {
        using var document = Open(
            "/StructParents 0 /Annots [40 0 R]",
            file => file
                .WithObject(40, $"<< /Subtype /FreeText /StructParent 1 /F 4 {annotation} /Rect [0 0 10 10] /AP << /N 92 0 R >> >>")
                .Stream(92, $"/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 2 {form}", "/P << /MCID 0 >> BDC secret EMC")
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [] 1 52 0 R 2 [53 0 R]] >> /ParentTreeNextKey 3 >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R 54 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /Annot /P 51 0 R /Alt (annotation) /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
                .WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /Alt (form) /K << /Type /MCR /Stm 92 0 R /Pg 10 0 R /MCID 0 >> >>")
                .WithObject(54, "<< /Type /StructElem /S /P /P 51 0 R /Alt (kept) /K [] >>"),
            Off + " /StructTreeRoot 50 0 R /MarkInfo << /Marked true >>");
        Annotator.Flatten(document).Should().Be(1);

        document.Layers.Remove(document.Layers.First());

        using var saved = Saved(document);
        Content(saved).Should().NotContain("secret");
        var held = saved.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("K")).GetArray(PdfName.Get("K"))!;
        held.Select(static kid => kid.AsDictionary().GetText(PdfName.Get("Alt"))).Should().Equal("kept");
    }

    /// <summary>A page brought by a stamp annotation, or a mark drawn for good, has layers that are the document's until the save.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_layers_of_a_page_brought_are_used_and_decided(bool isMark)
    {
        using var source = Open(
            "/Resources << /Properties << /L 81 0 R >> >>", static file => file.Stream(11, "", "/OC /L BDC 1 2 3 4 re f EMC 5 6 7 8 re f"), Off);
        using var document = Open("", static _ => { });
        var stamp = PdfStamp.CreateBuilder().Page(source).OnlyWhenPrinted().Build();

        if (isMark)
        {
            Stamper.Stamp(document, stamp);
        }
        else
        {
            _ = Annotator.Stamp(document, stamp);
        }

        Annotator.Flatten(document).Should().Be(1);
        document.Layers.RemoveUnused();
        document.Layers.Should().NotBeEmpty();

        document.Layers.Flatten(PdfLayerEvent.View);

        using var saved = Saved(document);
        saved.Layers.Should().BeEmpty();
        Content(saved).Should().Contain("5 6 7 8 re").And.NotContain("1 2 3 4 re");
    }

    // ---- Marks that are annotations, taken out as annotations ----

    [Theory]
    [InlineData(null, false)]
    [InlineData("Office", false)]
    [InlineData("Office", true)]
    public void A_mark_taken_out_as_an_annotation_is_one_no_more(string? layer, bool isByItself)
    {
        using var document = Open("", static _ => { }, pages: 2);
        Stamper.Stamp(document, Printed("a", layer));
        Stamper.Stamp(document, Printed("b", null).ToBuilder().OnPages(1).Build());

        if (isByItself)
        {
            Annotator.Remove(document, document.Annotations.First(static annotation => annotation.Page.Value == 0)).Should().Be(1);
            Stamper.Find(document).Should().Contain(static mark => mark.Id == (PdfMarkId)"a").Which.Pages.Should().Equal((PdfPageIndex)1);
            document.Layers.Should().ContainSingle();
        }

        Annotator.Remove(document, new PdfAnnotationFilter { Pages = PdfPageSelection.Create(0), Subtypes = [PdfAnnotationSubtype.Watermark] }).Should().Be(isByItself ? 0 : 1);
        Annotator.Remove(document, new PdfAnnotationFilter { Subtypes = [PdfAnnotationSubtype.Watermark] }).Should().Be(2);

        Stamper.Find(document).Should().BeEmpty();
        document.Layers.Should().BeEmpty("the mark brought it");
        document.Changes!.PageEdits.Should().BeEmpty();
        Forms(document).Should().Be(0);

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var saved = Saved(document, mode);
            saved.Annotations.Should().BeEmpty();
            saved.Pages.Should().OnlyContain(static page => !page.Dictionary.ContainsKey(PageMarks.Key));
        }

        // And one of that name may be put.
        Stamper.Stamp(document, Printed("a", layer));
        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(2);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Office")]
    public void A_mark_drawn_into_its_page_is_the_page_s_whatever_is_done_to_its_name(string? layer)
    {
        using var document = Open("", static _ => { }, pages: 2);
        Stamper.Stamp(document, Printed("a", layer));

        Annotator.Flatten(document).Should().Be(2);

        Stamper.Find(document).Should().BeEmpty();
        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(0);
        Stamper.Stamp(document, Printed("a", null));
        Stamper.Remove(document, (PdfMarkId)"a").Should().Be(2);

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var saved = Saved(document, mode);
            saved.Annotations.Should().BeEmpty();
            saved.Layers.Should().HaveCount(layer is null ? 0 : 1);
            saved.Pages.Should().OnlyContain(static page => !page.Dictionary.ContainsKey(PageMarks.Key));
            Stamper.Find(saved).Should().BeEmpty();
            Content(saved).Should().Contain("1 2 3 4 re");
            Content(saved, 1).Should().Contain("2 2 3 4 re");
            Content(saved).StartsWith("/OC /", StringComparison.Ordinal).Should().Be(layer is not null);
        }
    }

    /// <summary>A mark is written where the page's content was when it was drawn into it, and says what the save finds.</summary>
    [Fact]
    public void A_mark_drawn_into_its_page_moves_with_it_and_is_numbered_as_the_save_finds_it()
    {
        using var expected = Open("", static _ => { });
        expected.Pages.FitTo(new PdfPageSize(400, 600));
        Stamper.Stamp(expected, Printed("a", null));
        using var alone = Saved(expected);
        var form = Encoding.Latin1.GetString(((PdfStream)alone.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))![0].AsDictionary().GetDictionary(PdfName.Get("AP"))!.Get(PdfName.Get("N"))!).Decode().Span);

        using var document = Open("", static _ => { });
        Stamper.Stamp(document, Printed("a", null));
        document.Pages.FitTo(new PdfPageSize(400, 600));
        Annotator.Flatten(document).Should().Be(1);
        document.Pages.FitTo(new PdfPageSize(200, 300));
        document.Pages.InsertBlank((PdfPageIndex)0, new PdfRectangle(0, 0, 200, 300));

        using var saved = Saved(document);
        Raw(saved, 1).Should().Contain("0.5 0 0 0.5 0 0 cm").And.Contain("q 1 0 0 1 0 0 cm");
        Content(saved, 1).Should().Contain(Inside(Line(form), null).Replace("1 2 3 4 re", "2 2 3 4 re", StringComparison.Ordinal));
    }

    [Fact]
    public void A_mark_scaled_down_is_reported_once_drawn_into_its_page()
    {
        using var document = Open("", static _ => { });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(5000, 5000, static canvas => canvas.Content.Rectangle(1, 2, 3, 4).Fill()).OnlyWhenPrinted().Build());
        Annotator.Flatten(document).Should().Be(1);

        var (written, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.MarkScaledDown);
        }
    }

    [Fact]
    public void A_mark_a_layer_hides_for_good_is_drawn_nowhere()
    {
        using var document = Open("", static _ => { }, pages: 2);
        _ = document.Layers.Add("Draft", static layer => layer.Hidden());
        Stamper.Stamp(document, Printed("a", "Draft"));

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(0);

        Stamper.Find(document).Should().BeEmpty();
        document.Annotations.Should().BeEmpty();
        document.Changes!.PageEdits.Should().BeEmpty();
        document.Changes.HasAppearances.Should().BeFalse();
        Forms(document).Should().Be(0);
    }

    /// <summary>The layer it brought is used by nothing once it decided.</summary>
    [Fact]
    public void A_mark_a_layer_shows_for_good_leaves_it()
    {
        using var source = Open("/Resources << /Properties << /L 81 0 R >> >>", static file => file.Stream(11, "", "/OC /L BDC f EMC"), Off);
        using var document = Open("", static _ => { }, pages: 2);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).OnlyWhenPrinted().InLayer("Office").Build());

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(2);

        document.Layers.Should().NotContain(static layer => layer.Name == "Office").And.NotBeEmpty("those of the page brought stay");
        using var saved = Saved(document);
        Content(saved).Should().Contain("/OC /L BDC f EMC");
        saved.Pages.Select(static page => page.Resources.GetDictionary(PdfName.XObject)!.Single().Value.Resolve()).Cast<PdfStream>()
            .Select(static form => ((PdfReference)form.Dictionary.GetDictionary(PdfName.Resources).GetDictionary(PdfName.XObject)!.Single().Value).Id).Distinct().Should().ContainSingle("the page brought is one object");
    }

    /// <summary>What it draws of another document is read at the save.</summary>
    [Fact]
    public void A_mark_a_layer_shows_for_good_keeps_the_document_of_the_page_it_draws()
    {
        using var source = Open("", static _ => { });
        using var document = Open("", static _ => { });
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(source).OnlyWhenPrinted().InLayer("Office").Build());

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(1);

        document.Changes!.Sources().Should().Contain(source);
    }

    /// <summary>Another annotation is drawn into the page of a mark, which stays one.</summary>
    [Fact]
    public void A_mark_the_filter_leaves_stays_a_mark()
    {
        using var document = Open("/Annots [40 0 R]", static file => file.WithObject(40, Square("", 90)));
        Stamper.Stamp(document, Printed("a", null));

        var forms = Forms(document);

        Annotator.Flatten(document, static options => options.Only(static filter => filter.OfSubtype(PdfAnnotationSubtype.Square))).Should().Be(1);

        Forms(document).Should().Be(forms);

        using var saved = Saved(document);
        Stamper.Find(saved).Should().ContainSingle();
        saved.Annotations.Should().ContainSingle();
    }

    /// <summary>What it draws needs the version it did.</summary>
    [Fact]
    public void A_faded_mark_drawn_into_its_page_raises_the_version()
    {
        using var document = Open("", static _ => { });
        Stamper.Stamp(document, Printed("a", null).ToBuilder().Faded(0.5).Build());
        Annotator.Flatten(document).Should().Be(1);

        document.Changes!.Required()!.Value.Version.Should().BeGreaterThanOrEqualTo(14);
    }

    /// <summary>Those of the file: the page says it has some as long as one is left, and a layer one brought goes with the last, unless a page draws it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mark_of_the_file_taken_out_as_an_annotation_leaves_the_page_with_those_left(bool flattens)
    {
        using var first = Open("", static _ => { });
        Stamper.Stamp(first, Printed("a", "Office"));
        Stamper.Stamp(first, Printed("b", null));
        using var document = Saved(first);

        TakeOut(annotation => annotation.Layer is not null).Should().Be(1);

        Stamper.Find(document).Should().ContainSingle().Which.Id.Should().Be((PdfMarkId)"b");
        document.Layers.Should().HaveCount(flattens ? 1 : 0);
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PageMarks.Key).Should().BeTrue();

        TakeOut(static _ => true).Should().Be(1);

        Stamper.Find(document).Should().BeEmpty();
        Stamper.Remove(document, (PdfMarkId)"b").Should().Be(0);
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PageMarks.Key).Should().BeFalse();
        using var saved = Saved(document);
        saved.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PageMarks.Key).Should().BeFalse();
        Content(saved).Split("1 2 3 4 re").Should().HaveCount(flattens ? 3 : 1);

        int TakeOut(Func<PdfAnnotation, bool> condition)
        {
            var filter = new PdfAnnotationFilter { Condition = condition };
            return flattens ? Annotator.Flatten(document, new PdfFlattenOptions { Filter = filter }) : Annotator.Remove(document, filter);
        }
    }

    [Fact]
    public void A_mark_another_page_lists_too_stays_there()
    {
        using var document = Open("", static _ => { }, pages: 2);
        Stamper.Stamp(document, Printed("a", null).ToBuilder().OnPages(0).Build());
        var other = document.Pages[(PdfPageIndex)1];
        var lists = other.Dictionary.Clone();
        lists.Set(PdfName.Get("Annots"), new PdfArray([document.ReferenceTo(document.Annotations.First().Id!.Value)]));
        document.SetObject(other.Id!.Value, lists);

        Annotator.Remove(document, document.Annotations.First()).Should().Be(1);

        using var saved = Saved(document);
        var annotation = saved.Annotations.Should().ContainSingle().Subject;
        annotation.Page.Value.Should().Be(1);
        annotation.HasAppearance.Should().BeTrue();
    }

    /// <summary>One read aloud is an element of the structure, which goes with it: what a page draws in the place of a mark is an artifact, as every mark.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_mark_taken_out_of_a_document_read_aloud_leaves_its_structure(bool flattens)
    {
        using var document = new PdfReader().Open(StampConformanceTests.Claiming(
            StampConformanceTests.UA1, 2, "/Lang (en) /MarkInfo << /Marked true >> /StructTreeRoot << /Type /StructTreeRoot >>"));
        Stamper.Stamp(document, Printed("a", null));
        document.Catalog.GetDictionary(PdfName.StructTreeRoot)!.ContainsKey(PdfName.Get("K")).Should().BeTrue();

        (flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Be(1);

        using var saved = Saved(document);
        saved.Annotations.Should().BeEmpty();
        Encoding.Latin1.GetString(SavedBytes(document)).Should().NotContain("/OBJR").And.NotContain("/StructParent ");
        Raw(saved, 0).Contains("/Artifact BMC", StringComparison.Ordinal).Should().Be(flattens);
    }

    /// <summary>The page of a signed document says nothing of the marks it has.</summary>
    [Fact]
    public void A_mark_of_a_signed_document_takes_its_layer_along()
    {
        using var first = Open("", static _ => { }, "/AcroForm << /Fields [] /SigFlags 1 >>");
        Stamper.Stamp(first, Printed("a", "Office"));
        using var document = Saved(first, PdfSaveMode.Incremental);
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PageMarks.Key).Should().BeFalse();
        document.Layers.Should().ContainSingle();

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.Layers.Should().BeEmpty();
    }

    /// <summary>The layer a mark brought is looked for in what the pages draw with, here more than may be read.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_mark_whose_layer_is_looked_for_past_a_limit_stays(bool isPut, bool flattens)
    {
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } };
        var bytes = ImposedDocument.Of([$"/Resources << /Properties << {string.Concat(Enumerable.Range(0, 10_000).Select(static at => $"/P{at} 1 "))} >> >>"]);
        using var plain = new PdfReader().Open(bytes);
        Stamper.Stamp(plain, Printed("a", "Office"));
        using var document = isPut ? new PdfReader(options).Open(bytes) : new PdfReader(options).Open(SavedBytes(plain));

        if (isPut)
        {
            Stamper.Stamp(document, Printed("a", "Office"));
        }

        FluentActions.Invoking(() => flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Throw<PdfLimitExceededException>();

        document.Annotations.Should().ContainSingle();
        document.Layers.Should().ContainSingle();
        Stamper.Find(document).Should().ContainSingle();
        (document.Changes?.IsEmpty ?? true).Should().Be(!isPut);
    }

    private static byte[] SavedBytes(PdfDocument document)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite });
        return output.ToArray();
    }

    private static PdfStamp Printed(string id, string? layer) =>
        PdfStamp.CreateBuilder().Drawing(20, 20, static (canvas, page) => canvas.Content.Rectangle(page.Number, 2, 3, 4).Fill()).KnownAs(id).OnlyWhenPrinted().Build() with { Layer = layer is null ? null : (PdfLayerName)layer };

    private static string Square(string entries, int form) => $"<< /Subtype /Square /F 4 /Rect [0 0 10 10] {entries} /AP << /N {form} 0 R >> >>";

    /// <summary>How many forms the edits added.</summary>
    private static int Forms(PdfDocument document) =>
        document.Changes!.Recorded.Count(static change => change.Kind == PdfChangeKind.Added && change.Value is PdfStream stream && stream.Dictionary.ContainsKey(PdfName.Get("BBox")));

    private static PdfDocument Saved(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite) => OverlaidDocument.Save(document, mode).Written;

    private static string Line(string content) => string.Join(' ', content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Raw(PdfDocument document, int page) => Line(string.Concat((document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Contents) ?? []).Select(static piece => Text((PdfStream)piece.Resolve()))));

    /// <summary>Gives what a page draws on one line, without the states saved and what moves them, a form's content in the place of what draws it.</summary>
    private static string Content(PdfDocument document, int page = 0) => Inside(Raw(document, page), document.Pages[(PdfPageIndex)page].Resources);

    private static string Inside(string content, PdfDictionary? resources)
    {
        foreach (var (name, form) in resources.GetDictionary(PdfName.XObject) ?? [])
        {
            var drawn = (PdfStream)form.Resolve();
            content = content.Replace($"/{name.Value} Do", Inside(Line(Text(drawn)), drawn.Dictionary.GetDictionary(PdfName.Resources)), StringComparison.Ordinal);
        }

        return Line(string.Join(' ', content.Split(' ').Where(static token => token is not ("q" or "Q"))).Replace("1 0 0 1 0 0 cm", "", StringComparison.Ordinal)
            .Replace("% page 0 0 0 1 1 re f", "", StringComparison.Ordinal).Replace("% page 1 0 0 1 1 re f", "", StringComparison.Ordinal));
    }

    private static string Text(PdfStream stream) => Encoding.Latin1.GetString(stream.Decode().Span) + "\n";

    private static PdfDocument Open(string page, Action<TestPdfBuilder> more, string catalog = "", int pages = 1) =>
        (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page, .. Enumerable.Repeat("", pages - 1)], catalog, file =>
        {
            _ = file.Stream(90, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first").Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% second")
                .WithObject(80, "<< /Type /OCG /Name (On) >>").WithObject(81, "<< /Type /OCG /Name (Off) >>");
            more(file);
        }));
}
