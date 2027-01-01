using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the annotations taken out, or drawn into their page, leave behind, and what is said of it (#1496).</summary>
public sealed class AnnotationRemainsTests
{
    private const string Appearance = "/Rect [10 20 30 60] /AP << /N 90 0 R >>";
    private const string Tagged = "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >>";
    private const string Hidden = "/OCProperties << /OCGs [70 0 R 71 0 R] /D << /OFF [70 0 R] >> >>";

    private static readonly PdfAnnotator Annotator = new();

    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Alt = PdfName.Get("Alt");

    [Theory]
    [InlineData("/O << /S /Hide /T 40 0 R >>", false, 1)]
    [InlineData("/O << /S /Hide /T [40 0 R 41 0 R] >>", true, 1)]
    [InlineData("/O << /S /Hide /T 41 0 R >>", true, 0)]
    public void An_action_of_the_page_names_no_annotation_taken_out(string actions, bool isKept, int reports)
    {
        using var document = Open($"/Annots [40 0 R 41 0 R] /AA << {actions} /C << /S /Named /N /Print >> >>", file => file
            .WithObject(40, $"<< /Subtype /Square {Appearance} >>")
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 5 5] >>"));

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        document.PendingReport.Entries.Count(static entry => entry.Code == PdfOperationCode.AnnotateReferenceDropped).Should().Be(reports);
        var events = written.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Get("AA"))!;
        events.ContainsKey(PdfName.Get("C")).Should().BeTrue();
        events.GetDictionary(PdfName.Get("O"))!.ContainsKey(PdfName.Get("T")).Should().Be(isKept);
        written.Annotations.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void What_a_removed_annotation_looked_like_leaves_the_structure_with_it_but_where_another_looks_alike(bool isShared, bool isKept)
    {
        using var document = Open($"/Annots [40 0 R {(isShared ? "41 0 R" : "")}]", file => file
            .WithObject(40, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N << /On 91 0 R >> /D 91 0 R >> /AS /On >>")
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [1 [52 0 R]] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R] >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>")
            .WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>"), Tagged);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(52).Should().BeAssignableTo(isKept ? typeof(PdfDictionary) : typeof(PdfNull));
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Forms(written).Should().Be(isKept ? 1 : 0);
    }

    [Theory]
    [InlineData("/Annots [40 0 R] /Resources << /XObject << /X 91 0 R >> >>", true)]
    [InlineData("/Annots [40 0 R] /Resources << /XObject << /X 92 0 R >> >>", true)]
    [InlineData("/Annots [40 0 R 41 0 R]", true)]
    [InlineData("/Annots [40 0 R]", false)]
    public void What_a_removed_annotation_looked_like_stays_in_the_structure_where_a_page_draws_it(string page, bool isKept)
    {
        using var document = Open(page, file => file
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 9 9] /AP << /N 92 0 R >> >>")
            .Stream(92, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /XObject << /Y 91 0 R /Z 92 0 R >> >>", "/Y Do")
            .WithObject(40, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 [52 0 R]] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>"), Tagged);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(52).Should().BeAssignableTo(isKept ? typeof(PdfDictionary) : typeof(PdfNull));
    }

    [Fact]
    public void A_tagged_drawing_the_session_drew_before_stays_in_the_structure()
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .WithObject(41, "<< /Subtype /Circle /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 [52 0 R]] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>"), Tagged);
        Annotator.Flatten(document, static options => options.Only(static filter => filter.OfSubtype(PdfAnnotationSubtype.Square))).Should().Be(1);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(52).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void A_tagged_drawing_keeps_its_place_in_the_structure_where_it_is_drawn_and_leaves_it_where_it_is_dropped()
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, "<< /Subtype /Square /F 4 /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .WithObject(41, "<< /Subtype /Square /F 4 /Rect [0 0 9 9] /AP << /N 92 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1 /OC 70 0 R", "/Span << /MCID 0 >> BDC EMC")
            .Stream(92, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 2 /OC 71 0 R", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K [52 0 R 53 0 R] /ParentTree << /Nums [1 [52 0 R] 2 [53 0 R]] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>")
            .WithObject(53, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 92 0 R /MCID 0 >> >>")
            .WithObject(70, "<< /Type /OCG /Name (Hidden) >>")
            .WithObject(71, "<< /Type /OCG /Name (Shown) >>"), $"{Hidden} {Tagged}");

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(1);

        document.GetObject(52).Should().Be(PdfNull.Instance);
        document.GetObject(53).Should().BeOfType<PdfDictionary>();
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Forms(written).Should().Be(1, "the page draws the form the structure names");
        ((PdfStream)written.GetObject(((PdfReference)written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Single().Value).Target()))
            .Dictionary.Should().Match<PdfDictionary>(static form => form.ContainsKey(PdfName.Get("StructParents")) && !form.ContainsKey(PdfName.Get("OC")));
    }

    [Fact]
    public void A_redaction_flattened_is_reported_as_never_applied()
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Redact /OverlayText (REDACTED) {Appearance} >>")
            .WithObject(41, $"<< /Subtype /Redact /Contents (A name) {Appearance} >>"));

        Annotator.Flatten(document).Should().Be(2);

        document.PendingReport.Entries.Select(static entry => (entry.Code, entry.Message[..1])).Should().Equal(
            (PdfOperationCode.FlattenContentsLost, "1"), (PdfOperationCode.FlattenContentsLost, "2"));
        document.PendingReport.Entries[1].Message.Should().Contain("never applied");
    }

    [Theory]
    [InlineData("Link", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>", "Span")]
    [InlineData("Annot", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>", "Span")]
    [InlineData("P", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>", "P")]
    [InlineData("Link", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >>", "Link")]
    [InlineData("Link", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> 53 0 R", "Link")]
    [InlineData("Link", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /MCR /Pg 10 0 R /MCID 1 >>", "Span")]
    [InlineData("Link", "<< /Type /MCR /Stm 91 0 R /MCID 0 >>", "Link")]
    [InlineData("Link", "", "Link")]
    public void An_element_left_with_no_annotation_is_one_no_more(string type, string kids, string left)
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, "<< /Subtype /Link /Rect [0 0 9 9] /StructParent 1 /AP << /N 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 2", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(41, $"<< /Subtype /Square {Appearance} >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 52 0 R] >> >>")
            .WithObject(52, $"<< /Type /StructElem /S /{type} /P 50 0 R /Pg 10 0 R /K [0 {kids}] >>")
            .WithObject(53, "<< /Type /StructElem /S /Span /P 52 0 R /Pg 10 0 R /K << /Type /OBJR /Obj 41 0 R >> >>"), Tagged);

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Link)).Should().Be(1);

        ((PdfDictionary)document.GetObject(52)).GetName(S)!.Value.Should().Be(left);
    }

    [Theory]
    [InlineData("<< /Type /OBJR /Obj 40 0 R >>", "Span")]
    [InlineData("[1 << /Type /OBJR /Obj 40 0 R >>]", "Span")]
    [InlineData("[1 << /Type /OBJR /Obj 40 0 R >> << /Type /OBJR /Obj 41 0 R >>]", "Link")]
    public void A_link_whose_annotation_an_element_below_it_held_is_one_no_more(string below, string left)
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, "<< /Subtype /Link /Rect [0 0 9 9] /StructParent 1 >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 53 0 R] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /Link /P 50 0 R /Pg 10 0 R /K [0 53 0 R] >>")
            .WithObject(53, $"<< /Type /StructElem /S /Span /P 52 0 R /Pg 10 0 R /K {below} >>")
            .WithObject(41, $"<< /Subtype /Square {Appearance} >>"), Tagged);

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Link)).Should().Be(1);

        ((PdfDictionary)document.GetObject(52)).GetName(S)!.Value.Should().Be(left, "the element below it held the link");
    }

    [Fact]
    public void A_drawing_in_a_hidden_layer_leaves_with_its_annotation_and_one_in_a_shown_layer_is_drawn_in_none()
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R 43 0 R]", file => file
            .WithObject(40, "<< /Subtype /Square /F 4 /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .WithObject(41, "<< /Subtype /Square /F 4 /Rect [0 0 9 9] /AP << /N 92 0 R >> >>")
            .WithObject(42, "<< /Subtype /Circle /F 4 /Rect [0 0 9 9] /AP << /N 92 0 R >> >>")
            .WithObject(43, "<< /Subtype /Link /Rect [0 0 9 9] /AP << /N 92 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /OC 70 0 R", "% hidden")
            .Stream(92, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /OC 71 0 R", "% shown")
            .WithObject(70, "<< /Type /OCG /Name (Hidden) >>")
            .WithObject(71, "<< /Type /OCG /Name (Shown) >>"), Hidden);

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(2);

        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.FlattenHiddenLayerDropped);
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var drawn = written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Select(static form => ((PdfReference)form.Value).Target()).ToList();
        drawn.Should().ContainSingle("the two look alike").And.OnlyContain(form => !((PdfStream)written.GetObject(form)).Dictionary.ContainsKey(PdfName.Get("OC")));
        written.Annotations.Should().ContainSingle("the link stays, in its layer").Which.Id.Should().NotBeNull();
        Forms(written).Should().Be(2);
    }

    [Theory]
    [InlineData("Sound", true)]
    [InlineData("Movie", true)]
    [InlineData("Link", false)]
    [InlineData("Widget", false)]
    public void What_answers_an_annotation_goes_with_it_whatever_its_kind(string subtype, bool isTaken)
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square {Appearance} >>")
            .WithObject(41, $"<< /Subtype /{subtype} /Rect [0 0 9 9] /IRT 40 0 R >>")
            .WithObject(42, "<< /Subtype /Text /Rect [0 0 9 9] /IRT 41 0 R /Contents (An answer) >>"));

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Square)).Should().Be(isTaken ? 3 : 1);
    }

    [Theory]
    [InlineData("REÇU", "Stamp: REÇU")]
    [InlineData("{title}", "Stamp: 12 & 13")]
    [InlineData(null, "Stamp")]
    public void A_stamp_is_described_by_the_words_it_shows(string? line, string description)
    {
        using var document = OpenTagged("/Title (12 & 13)");
        var builder = PdfStamp.CreateBuilder();
        var stamp = (line is null ? builder.Drawing(20, 20, static canvas => canvas.Content.Rectangle(0, 0, 20, 20).Fill()) : builder.Line(line)).Build();

        Annotator.Stamp(document, stamp).Should().ContainSingle().Which.Contents.Should().Be(description);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("Said otherwise", true)]
    public void The_words_of_a_stamp_are_read_themselves_in_a_document_saved_and_opened_again(string? said, bool isReported)
    {
        using var before = OpenTagged();
        _ = Annotator.Stamp(before, PdfStamp.CreateBuilder().Line("PAID").Build(), said is null ? null : PdfStampAnnotationOptions.Default with { Contents = said });
        using var document = OverlaidDocument.Save(before, PdfSaveMode.FullRewrite).Written;

        Annotator.Flatten(document).Should().Be(1);

        document.PendingReport.Entries.Any(static entry => entry.Code == PdfOperationCode.FlattenContentsLost).Should().Be(isReported);
        LastElement(document).GetName(S)!.Value.Should().Be("Span");
        LastElement(document).ContainsKey(Alt).Should().BeFalse();
    }

    [Theory]
    [InlineData("/Font << /F 99 0 R >>", "", null)]
    [InlineData("/XObject << /A 92 0 R /B 91 0 R >>", "/Font << /F 99 0 R >>", null)]
    [InlineData("/XObject << /A 91 0 R /B 92 0 R >>", "/XObject << /A 91 0 R >>", "Approved")]
    [InlineData("/Font << >>", "", "Approved")]
    public void A_stamp_shows_words_where_a_form_it_draws_has_a_font(string own, string below, string? alt)
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, "<< /Subtype /Stamp /StructParent 1 /Contents (Approved) /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .WithObject(41, "<< /Subtype /Stamp /StructParent 2 /Contents (Approved) /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .Stream(91, $"/Type /XObject /Subtype /Form /BBox [0 0 9 9] /Resources << {own} >>", "")
            .Stream(92, $"/Type /XObject /Subtype /Form /BBox [0 0 9 9] /Resources << {below} >>", "")
            .WithObject(50, "<< /Type /StructTreeRoot /K [52 0 R 53 0 R] /ParentTree << /Nums [1 52 0 R 2 53 0 R] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /Annot /P 50 0 R /Pg 10 0 R /K << /Type /OBJR /Obj 40 0 R >> >>")
            .WithObject(53, "<< /Type /StructElem /S /Annot /P 50 0 R /Pg 10 0 R /K << /Type /OBJR /Obj 41 0 R >> >>"), Tagged);

        Annotator.Flatten(document).Should().Be(2);

        ((PdfDictionary)document.GetObject(52)).GetText(Alt).Should().Be(alt);
        ((PdfDictionary)document.GetObject(53)).GetText(Alt).Should().Be(alt);
        document.PendingReport.Entries.Should().HaveCount(alt is null ? 1 : 0);
    }

    [Fact]
    public void What_a_stamp_drawn_nowhere_said_is_lost_even_where_it_reads_as_the_library_s()
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, "<< /Subtype /Stamp /F 4 /Rect [0 0 9 9] /OC 70 0 R /Contents (Stamp: PAID) >>")
            .WithObject(70, "<< /Type /OCG /Name (Hidden) >>"), "/OCProperties << /OCGs [70 0 R] /D << /OFF [70 0 R] >> >>");

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(0);

        document.PendingReport.Entries.Select(static entry => entry.Code).Should().Equal(PdfOperationCode.FlattenContentsLost, PdfOperationCode.FlattenHiddenLayerDropped);
        document.Annotations.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, null, null, false)]
    [InlineData(true, null, null, false)]
    [InlineData(false, "Signature of Me Durand", "Signature of Me Durand", false)]
    [InlineData(false, "Stamp: approved", "Stamp: approved", false)]
    [InlineData(true, "Said otherwise", null, true)]
    public void A_picture_keeps_what_someone_said_of_it_and_words_shown_are_read_themselves(bool hasWords, string? said, string? alt, bool isReported)
    {
        using var document = OpenTagged();
        var builder = PdfStamp.CreateBuilder();
        var stamp = (hasWords ? builder.Line("PAID") : builder.Drawing(20, 20, static canvas => canvas.Content.Rectangle(0, 0, 20, 20).Fill())).Build();
        var added = Annotator.Stamp(document, stamp, said is null ? null : PdfStampAnnotationOptions.Default with { Contents = said }).Single();

        Annotator.Flatten(document, options => options.Only(filter => filter.Matching(annotation => annotation.Id == added.Id))).Should().Be(1);

        document.PendingReport.Entries.Any(static entry => entry.Code == PdfOperationCode.FlattenContentsLost).Should().Be(isReported);
        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var element = LastElement(written);
        element.GetName(S)!.Value.Should().Be("Span");
        element.GetText(Alt).Should().Be(alt);
    }

    [Theory]
    [InlineData("/Alt (Kept)", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>", "Kept")]
    [InlineData("/ActualText (Kept)", "<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>", null)]
    [InlineData("", "[0 << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >>]", null)]
    [InlineData("", "[<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >>]", "A signature")]
    public void A_picture_is_described_where_its_element_holds_it_alone_and_says_nothing(string entries, string kids, string? alt)
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 /Contents (A signature) {Appearance} >>")
            .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R /Rect [0 0 9 9] >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 52 0 R] >> >>")
            .WithObject(52, $"<< /Type /StructElem /S /Annot /P 50 0 R /Pg 10 0 R {entries} /K {kids} >>"), Tagged);

        Annotator.Flatten(document).Should().Be(1);

        ((PdfDictionary)document.GetObject(52)).GetText(Alt).Should().Be(alt);
    }

    [Theory]
    [InlineData("Highlight", "Highlight", false)]
    [InlineData("Highlight", "Underline", true)]
    [InlineData("Highlight", "", false)]
    [InlineData("Highlight", "Stamp: PAID", true)]
    public void A_description_the_library_writes_is_no_text_lost(string subtype, string contents, bool isReported)
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /{subtype} /Contents ({contents}) /Rect [0 0 9 9] /AP << /N 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << /Font << /F 99 0 R >> >>", ""));

        Annotator.Flatten(document).Should().Be(1);

        document.PendingReport.Entries.Any(static entry => entry.Code == PdfOperationCode.FlattenContentsLost).Should().Be(isReported);
    }

    [Fact]
    public void The_links_taken_out_of_a_real_tagged_letter_leave_their_words_no_link()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("documents/contract/chromium-linked-letter-fr.pdf"), cancellationToken: TestContext.Current.CancellationToken);
        var links = Elements(document).Count(static type => type == "Link");
        var spans = Elements(document).Count(static type => type == "Span");

        Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Link)).Should().Be(3);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        links.Should().Be(3);
        Elements(written).Should().NotContain("Link");
        Elements(written).Count(static type => type == "Span").Should().Be(spans + links);

        static IEnumerable<string?> Elements(PdfDocument document) => Enumerable.Range(1, 400).Select(document.GetObject).OfType<PdfDictionary>()
            .Where(static held => held.GetName(PdfName.Type)?.Value == "StructElem").Select(static held => held.GetName(S)?.Value);
    }

    [Fact]
    public void The_redaction_of_a_real_contract_is_reported_as_never_applied()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("documents/contract/pymupdf-contract-fr-annotated.pdf"), cancellationToken: TestContext.Current.CancellationToken);

        Annotator.Flatten(document).Should().BePositive();

        document.PendingReport.Entries.Where(static entry => entry.Code == PdfOperationCode.FlattenContentsLost).Should()
            .ContainSingle(static entry => entry.Message.Contains("1 redaction(s)", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/R 91 0 R")]
    [InlineData("/D 91 0 R")]
    public void What_an_annotation_looked_like_under_the_pointer_leaves_the_structure_with_it(string look)
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 90 0 R {look} >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 [52 0 R]] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>"), Tagged);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(52).Should().Be(PdfNull.Instance);
    }

    [Fact]
    public void A_free_text_that_shows_no_word_is_described_by_none()
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /FreeText /StructParent 1 /Contents (A remark) /DA (/Helv 9 Tf) {Appearance} >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 52 0 R] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /Annot /P 50 0 R /Pg 10 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>"), Tagged);

        Annotator.Flatten(document).Should().Be(1);

        ((PdfDictionary)document.GetObject(52)).ContainsKey(Alt).Should().BeFalse();
    }

    /// <summary>What pages share is gone through for each, where what an annotation taken out looked like is tagged and not known to be drawn yet, and for none otherwise.</summary>
    [Theory]
    [InlineData("/Annots 3 0 R", "/StructParents 1", "", true)]
    [InlineData("/Annots 3 0 R", "", "", false)]
    [InlineData("/Resources << /XObject 4 0 R >>", "/StructParents 1", "", true)]
    [InlineData("/Resources << /XObject 4 0 R >>", "", "", false)]
    [InlineData("", "/StructParents 1", "/Last 9 0 R", true)]
    [InlineData("", "/StructParents 1", "/Last 8 0 R", false)]
    public void The_pages_are_gone_through_for_a_tagged_look_alone_within_a_limit(string others, string tag, string drawn, bool isRefused)
    {
        const int Count = 1_000;
        const int First = 20_000;
        var all = Enumerable.Range(0, Count).ToArray();
        var forms = drawn.Length == 0 ? "" : string.Concat(all.Select(static at => $"/X{at} {First + at} 0 R "));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 10_000_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [6 0 R] /Resources << /XObject << {forms} {drawn} >> >>", .. all.Select(_ => others)],
            "/StructTreeRoot 5 0 R",
            file =>
            {
                _ = file.WithObject(3, $"[{string.Concat(all.Select(static _ => "7 0 R "))}]")
                    .WithObject(4, $"<< {string.Concat(all.Select(static at => $"/Y{at} 9 0 R "))} >>")
                    .WithObject(5, "<< /Type /StructTreeRoot >>")
                    .WithObject(6, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 8 0 R >> >>")
                    .WithObject(7, "<< /Subtype /Link /Rect [0 0 9 9] >>")
                    .Stream(8, $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] {tag}", "")
                    .Stream(9, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "");

                foreach (var at in all)
                {
                    _ = file.Stream(First + at, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject 4 0 R >>", "");
                }
            }), cancellationToken: TestContext.Current.CancellationToken);
        var removal = () => Annotator.Remove(document, static filter => filter.OfSubtype(PdfAnnotationSubtype.Square).OnPages(0));

        if (isRefused)
        {
            removal.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            removal().Should().Be(1);
        }
    }

    /// <summary>An appearance dictionary annotations share may have entries without end, which would be gone through for each.</summary>
    [Fact]
    public void An_annotation_looks_like_none_of_the_other_entries_its_appearances_have()
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 90 0 R /X 91 0 R >> >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 10 10] /StructParents 1", "/Span << /MCID 0 >> BDC EMC")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 [52 0 R]] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 50 0 R /Pg 10 0 R /K << /Type /MCR /Stm 91 0 R /MCID 0 >> >>"), Tagged);

        Annotator.Remove(document, PdfAnnotationFilter.Default).Should().Be(1);

        document.GetObject(52).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void The_forms_stamps_share_are_gone_through_within_a_limit()
    {
        const int Count = 3_000;
        var drawn = string.Concat(Enumerable.Range(0, Count).Select(static form => $"/X{form} 91 0 R "));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 10_000_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Range(0, Count).Select(static i => $"{100 + i} 0 R "))}]"],
            "",
            file =>
            {
                _ = file.WithObject(60, $"<< {drawn} >>").Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "");

                for (var i = 0; i < Count; i++)
                {
                    _ = file.WithObject(100 + i, $"<< /Subtype /Stamp /Contents (Stamp: {i}) /Rect [0 0 9 9] /AP << /N {100 + Count + i} 0 R >> >>")
                        .Stream(100 + Count + i, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject 60 0 R >>", "");
                }
            }), cancellationToken: TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => Annotator.Flatten(document)).Should().Throw<PdfLimitExceededException>();
        document.Annotations.Should().HaveCount(Count);
    }

    [Theory]
    [InlineData("/Resources << /Font << /F 99 0 R >> >>", 0)]
    [InlineData("", 1)]
    public void The_forms_stamps_share_are_gone_through_once(string resources, int reports)
    {
        const int Count = 2_000;
        var drawn = string.Concat(Enumerable.Range(0, Count).Select(static form => $"/X{form} 91 0 R "));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 10_000_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Range(0, Count).Select(static i => $"{100 + i} 0 R "))}]"],
            "",
            file =>
            {
                _ = file.Stream(91, $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] {resources}", "")
                    .Stream(92, $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << {drawn} >> >>", "");

                for (var i = 0; i < Count; i++)
                {
                    _ = file.WithObject(100 + i, $"<< /Subtype /Stamp /Contents (Stamp: {i}) /Rect [0 0 9 9] /AP << /N {100 + Count + i} 0 R >> >>")
                        .Stream(100 + Count + i, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject << /X 92 0 R >> >>", "");
                }
            }), cancellationToken: TestContext.Current.CancellationToken);

        Annotator.Flatten(document).Should().Be(Count);

        document.PendingReport.Entries.Should().HaveCount(reports);
    }

    /// <summary>On a sheet as in a page: what forms of their own share is gone through for each, and a form several draw once.</summary>
    [Theory]
    [InlineData("60 0 R", true)]
    [InlineData("<< /X 92 0 R >>", false)]
    public void The_forms_stamps_laid_on_a_sheet_share_are_gone_through_within_a_limit(string drawn, bool isRefused)
    {
        const int Count = 2_000;
        var shared = $"<< {string.Concat(Enumerable.Range(0, Count).Select(static form => $"/X{form} 91 0 R "))} >>";
        var file = ImposedDocument.Of([$"/Annots [{string.Concat(Enumerable.Range(0, Count).Select(static i => $"{100 + i} 0 R "))}]"], "", file =>
        {
            _ = file.WithObject(60, shared).Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 1 1]", "")
                .Stream(92, $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject {shared} >>", "");

            for (var i = 0; i < Count; i++)
            {
                _ = file.WithObject(100 + i, $"<< /Subtype /Stamp /F 4 /Contents (Stamp: {i}) /Rect [0 0 9 9] /AP << /N {100 + Count + i} 0 R >> >>")
                    .Stream(100 + Count + i, $"/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << /XObject {drawn} >>", "");
            }
        });
        var laying = () => ImposedDocument.Impose(file, static options => options.FlattenAnnotations(), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 20_000_000 } });

        if (isRefused)
        {
            laying.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            laying().Report.Entries.Should().ContainSingle(static entry => entry.Code == PdfOperationCode.FlattenContentsLost);
        }
    }

    [Fact]
    public void The_states_annotations_share_are_gone_through_within_a_limit()
    {
        const int Count = 3_000;
        var states = string.Concat(Enumerable.Range(0, Count).Select(static state => $"/S{state} 91 0 R "));
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 10_000_000 } }).Open(ImposedDocument.Of(
            [$"/Annots [{string.Concat(Enumerable.Range(0, Count).Select(static i => $"{100 + i} 0 R "))}]"],
            Tagged,
            file =>
            {
                _ = file.WithObject(50, "<< /Type /StructTreeRoot >>").WithObject(60, $"<< {states} >>").Stream(91, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParents 1", "");

                for (var i = 0; i < Count; i++)
                {
                    _ = file.WithObject(100 + i, "<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 60 0 R >> >>");
                }
            }), cancellationToken: TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Throw<PdfLimitExceededException>();
        document.Annotations.Should().HaveCount(Count);
    }

    private static PdfDictionary LastElement(PdfDocument document) =>
        document.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("K")).GetArray(PdfName.Get("K"))![^1].AsDictionary().GetArray(PdfName.Get("K"))![^1].AsDictionary()!;

    private static int Forms(PdfDocument document) => Enumerable.Range(1, 60).Count(number => document.GetObject(number) is PdfStream stream && stream.Dictionary.GetName(PdfName.Subtype)?.Value == "Form");

    private static PdfDocument OpenTagged(string info = "") => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(["/StructParents 0"], Tagged, file => file
        .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [52 0 R]] >> /ParentTreeNextKey 1 >>")
        .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /Pg 10 0 R /K [52 0 R] >>")
        .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>")
        .WithObject(60, $"<< {info} >>"), "/Info 60 0 R"));

    private static PdfDocument Open(string page, Action<TestPdfBuilder> more, string catalog = "") => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], catalog, file =>
    {
        _ = file.Stream(90, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first");
        more(file);
    }));
}
