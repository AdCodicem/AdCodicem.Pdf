using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="IPdfAnnotator.Flatten"/> draws into the pages, and what it takes out of them.</summary>
public sealed partial class AnnotationFlatteningTests
{
    private const string Appearance = "/Rect [10 20 30 60] /AP << /N 90 0 R >>";

    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_annotation_becomes_the_page_s_and_its_appearance_is_drawn_where_it_was(PdfSaveMode mode)
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square {Appearance} >>")
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 5 5] >>")
            .WithObject(42, $"<< /Subtype /Stamp /Rect [0 0 20 10] /AP << /N << /On 91 0 R /Off 90 0 R >> >> /AS /On >>")
            .Stream(91, "/Type /XObject /Subtype /Form /BBox [-1 -1 1 1] /Matrix [0 1 -1 0 0 0]", "% second"));

        Annotator.Flatten(document).Should().Be(2);

        var (written, saved) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            written.Annotations.Should().ContainSingle().Which.Should().BeOfType<PdfLinkAnnotation>();
            Drawn(written).Should().Equal("/Artifact BMC q 2 0 0 4 10 20 cm % first Q EMC", "/Artifact BMC q 10 0 0 5 10 5 cm % second Q EMC");
            saved.Report.Entries.Should().BeEmpty();
        }
    }

    [Fact]
    public void An_annotation_the_page_lists_again_is_drawn_once()
    {
        using var document = Open("/Annots [40 0 R 40 0 R]", file => file.WithObject(40, $"<< /Subtype /Text /Contents (note) {Appearance} >>"));

        Annotator.Flatten(document).Should().Be(1);

        var (written, saved) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            Drawn(written).Should().ContainSingle();
            saved.Report.Entries.Should().ContainSingle().Which.Message.Should().StartWith("1 ");
        }
    }

    /// <summary>
    /// The words of a stamp and of a free text stay in the structure, under the element that held the annotation, whatever the parent tree is like; the
    /// others are artifacts, as is a text no element holds.
    /// </summary>
    [Theory]
    [InlineData("/StructParents 0", "/Nums [0 [51 0 R null] 1 52 0 R 2 52 0 R 3 53 0 R 4 53 0 R]", 2)]
    [InlineData("/StructParents 0", "/Nums [0 60 0 R 1 52 0 R 2 52 0 R 3 53 0 R 4 53 0 R]", 1)]
    [InlineData("/StructParents 9", "/Nums [1 52 0 R 2 52 0 R 3 53 0 R 4 53 0 R]", 0)]
    [InlineData("", "/Nums 61 0 R", 0)]
    [InlineData("", "/Kids [62 0 R]", 0)]
    [InlineData("", "/Limits [1 4] /Nums 61 0 R", 0)]
    public void Words_drawn_stay_in_the_structure_of_a_tagged_document(string page, string tree, int first)
    {
        const string Nums = "[1 52 0 R 2 52 0 R 3 53 0 R 4 53 0 R]";

        using var document = Open($"{page} /Annots [40 0 R 41 0 R 42 0 R 43 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 {Appearance} >>")
            .WithObject(41, $"<< /Subtype /FreeText /StructParent 2 {Appearance} >>")
            .WithObject(42, $"<< /Subtype /Square /StructParent 3 {Appearance} >>")
            .WithObject(43, $"<< /Subtype /FreeText /StructParent 4 {Appearance} >>")
            .WithObject(50, $"<< /Type /StructTreeRoot /K 51 0 R /ParentTree << {tree} >> /ParentTreeNextKey 3 >>")
            .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R] /Pg 10 0 R >>")
            .WithObject(52, "<< /Type /StructElem /S /Annot /P 51 0 R /Alt (Approved) /K [<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >>] >>")
            .WithObject(53, "<< /Type /StructElem /S /Annot /P 51 0 R /K << /Type /OBJR /Obj 42 0 R /Pg 10 0 R >> >>")
            .WithObject(60, "[51 0 R]")
            .WithObject(61, Nums)
            .WithObject(62, $"<< /Limits [1 4] /Nums {Nums} >>"), "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >>");

        Annotator.Flatten(document).Should().Be(4);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Select(drawn => drawn[..drawn.IndexOf('q', StringComparison.Ordinal)].Trim()).Should().Equal(
            $"/Span <</MCID {first}>> BDC", $"/Span <</MCID {first + 1}>> BDC", "/Artifact BMC", "/Artifact BMC");
        var root = written.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
        var element = root.GetDictionary(K)!.GetArray(K)!.Should().ContainSingle("the element of the square held nothing else").Which.AsDictionary()!;
        element.GetName(PdfName.Get("S")).Should().Be(PdfName.Get("Span"));
        element.GetText(PdfName.Get("Alt")).Should().Be("Approved");
        element.GetArray(K)!.Select(kid => (kid.AsDictionary()!.GetName(PdfName.Type)!.Value, kid.AsDictionary()!.GetInteger(PdfName.Get("MCID")))).Should().Equal(("MCR", first), ("MCR", first + 1));
        var entries = new Entries([]);
        NumberTree.Read(root.GetRaw(PdfName.Get("ParentTree")), ref entries);
        var key = written.Pages[(PdfPageIndex)0].Dictionary.GetInteger(PdfName.Get("StructParents"));
        var (held, value) = entries.Read.Should().ContainSingle("the annotations' are gone").Which;
        held.Should().Be(key!.Value);
        value.AsArray()!.Skip(first).Select(parent => parent.AsDictionary()!.GetName(PdfName.Get("S"))!.Value).Should().Equal("Span", "Span");
        (first == 0 && root.GetDictionary(PdfName.Get("ParentTree"))!.ContainsKey(NumberTree.Limits)).Should().BeFalse("a root says no limits, which hid the key added");
        root.GetInteger(PdfName.Get("ParentTreeNextKey")).Should().Be(first == 0 ? 6 : 3);
    }

    /// <summary>No certification lets what a page shows change: the structure of a document flattened all the same follows it.</summary>
    [Fact]
    public void The_structure_of_a_certified_document_follows_what_is_drawn()
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square /StructParent 0 {Appearance} >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 51 0 R] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>"),
            "/StructTreeRoot 50 0 R /Perms << /DocMDP << /Type /Sig >> >>");

        Annotator.Flatten(document).Should().Be(1);

        document.GetObject(51).Should().BeOfType<PdfNull>();
        document.PendingReport.Entries.Should().NotContain(static entry => entry.Code == PdfOperationCode.AnnotateTagKept);
    }

    /// <summary>Where all that is asked for is in a hidden layer, no page shows anything else, and the structure stays as when the annotation is taken out.</summary>
    [Fact]
    public void The_structure_of_a_certified_document_stays_where_nothing_is_drawn()
    {
        using var document = Open("/Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Square /StructParent 0 /OC 70 0 R {Appearance} >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 51 0 R] >> >>")
            .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> >>")
            .WithObject(70, "<< /Type /OCG /Name (Hidden) >>"),
            "/StructTreeRoot 50 0 R /Perms << /DocMDP << /Type /Sig >> >> /OCProperties << /OCGs [70 0 R] /D << /OFF [70 0 R] >> >>");

        Annotator.Flatten(document, options => options.ApplyLayers()).Should().Be(0);

        document.GetObject(40).Should().BeOfType<PdfNull>();
        document.GetObject(51).Should().BeOfType<PdfDictionary>();
        document.PendingReport.Entries.Should().Contain(static entry => entry.Code == PdfOperationCode.AnnotateTagKept);
    }

    /// <summary>What a structure lacks for the words to stay in it leaves them an artifact, and the structure without the annotation.</summary>
    [Theory]
    [InlineData("", "/ParentTree << /Nums [7 52 0 R] >>", "/K << /Type /OBJR /Obj 40 0 R >>")]
    [InlineData("", "/ParentTree << /Nums [1 99 0 R] >>", "/K << /Type /OBJR /Obj 40 0 R >>")]
    [InlineData("", "/ParentTree << /Nums [1 52 0 R] >>", "")]
    [InlineData("", "/ParentTree << /Nums [1 52 0 R] >>", "/K << /Type /OBJR /Obj 41 0 R >>")]
    [InlineData("/StructParents 0", "/ParentTree << /Nums [0 51 0 R 1 52 0 R] >>", "/K << /Type /OBJR /Obj 40 0 R >>")]
    [InlineData("", "/ParentTree << /Nums [1 52 0 R 2147483646 [51 0 R]] >>", "/K << /Type /OBJR /Obj 40 0 R >>")]
    [InlineData("", "/ParentTree << /Nums [1 52 0 R 2147483647 [51 0 R]] >>", "/K << /Type /OBJR /Obj 40 0 R >>")]
    [InlineData("", "", "/K << /Type /OBJR /Obj 40 0 R >>")]
    public void Words_no_element_can_hold_are_an_artifact(string page, string tree, string kid)
    {
        using var document = Open($"{page} /Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 {Appearance} >>")
            .WithObject(41, "<< /Subtype /Link /Rect [0 0 9 9] >>")
            .WithObject(50, $"<< /Type /StructTreeRoot /K 51 0 R {tree} >>")
            .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R] >>")
            .WithObject(52, $"<< /Type /StructElem /S /Annot /P 51 0 R {kid} >>"), "/StructTreeRoot 50 0 R /MarkInfo << /Marked true >>");

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().ContainSingle().Which.Should().StartWith("/Artifact BMC");
    }

    /// <summary>A stamp two pages list is in the structure where the first draws it, and an element that keeps another annotation stays the element of that.</summary>
    [Fact]
    public void A_stamp_two_pages_list_is_marked_on_the_first_and_an_element_that_keeps_an_annotation_stays_one()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            ["/StructParents 0 /Annots [940 0 R 941 0 R]", "/StructParents 5 /Annots [940 0 R]"], "/StructTreeRoot 950 0 R", static file => file
                .Stream(990, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
                .WithObject(940, "<< /Subtype /Stamp /StructParent 1 /Rect [10 20 30 60] /AP << /N 990 0 R >> >>")
                .WithObject(941, "<< /Subtype /Link /StructParent 2 /Rect [0 0 9 9] >>")
                .WithObject(950, "<< /Type /StructTreeRoot /K 952 0 R /ParentTree << /Nums [0 [952 0 R] 1 952 0 R 2 952 0 R 5 [952 0 R 952 0 R 952 0 R]] >> >>")
                .WithObject(952, "<< /Type /StructElem /S /Annot /P 950 0 R /K [<< /Type /OBJR /Obj 940 0 R >> << /Type /OBJR /Obj 941 0 R >>] >>")));

        Annotator.Flatten(document).Should().Be(2);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        written.Pages.Select(static page => string.Concat(page.Dictionary.GetArray(PdfName.Contents)!.Select(static piece => Encoding.Latin1.GetString(((PdfStream)piece.Resolve()).Decode().Span))).Contains("/MCID", StringComparison.Ordinal))
            .Should().Equal(true, false);
        var element = written.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(K)!;
        element.GetName(PdfName.Get("S"))!.Value.Should().Be("Annot");
        element.GetArray(K)!.Select(static kid => kid.AsDictionary().GetName(PdfName.Type)!.Value).Should().Equal("MCR", "OBJR");
    }

    /// <summary>What an element held beside the stamp goes in the same edit: nothing of it is an annotation any more.</summary>
    [Fact]
    public void An_element_whose_other_annotation_goes_too_is_one_no_more()
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 /Popup 41 0 R {Appearance} >>")
            .WithObject(41, "<< /Subtype /Popup /StructParent 2 /Parent 40 0 R >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [1 52 0 R 2 52 0 R] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /Annot /P 50 0 R /K [<< /Type /OBJR /Obj 40 0 R >> << /Type /OBJR /Obj 41 0 R >>] >>"), "/StructTreeRoot 50 0 R");

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var element = written.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(K)!;
        element.GetName(PdfName.Get("S"))!.Value.Should().Be("Span");
        (element.Get(K) as PdfArray ?? new PdfArray([element.Get(K)!])).Should().ContainSingle().Which.AsDictionary().GetName(PdfName.Type)!.Value.Should().Be("MCR");
    }

    /// <summary>A tree may say a page's key twice, and an element hold an annotation twice: the first of each is the one written.</summary>
    [Fact]
    public void What_the_structure_says_twice_is_written_once()
    {
        using var document = Open("/StructParents 0 /Annots [40 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 {Appearance} >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 52 0 R /ParentTree << /Nums [0 [52 0 R] 0 [52 0 R] 1 52 0 R] >> >>")
            .WithObject(52, "<< /Type /StructElem /S /Annot /P 50 0 R /K [<< /Type /OBJR /Obj 40 0 R >> << /Type /OBJR /Obj 40 0 R >>] >>"), "/StructTreeRoot 50 0 R");

        Annotator.Flatten(document).Should().Be(1);

        var root = document.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
        var entries = new Entries([]);
        NumberTree.Read(root.GetRaw(PdfName.Get("ParentTree")), ref entries);
        document.GetObject(52).AsDictionary()!.Get(K).AsArray()!.Should().ContainSingle();
        root.GetDictionary(PdfName.Get("ParentTree")).GetArray(NumberTree.Nums)!.OfType<PdfArray>().Select(static parents => parents.Count).Should().Equal(2, 1);
    }

    /// <summary>Fifty pages that name one entry of five thousand elements are each given their own.</summary>
    [Fact]
    public void An_entry_of_the_parent_tree_many_pages_share_is_copied_within_the_reader_s_guard()
    {
        const int Pages = 50;
        byte[] file = ImposedDocument.Of(
            [.. Enumerable.Range(0, Pages).Select(static page => $"/StructParents {1000 + page} /Annots [{1000 + page} 0 R]")], "/StructTreeRoot 950 0 R", file =>
            {
                _ = file.Stream(990, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
                    .WithObject(950, $"<< /Type /StructTreeRoot /K [{string.Concat(Enumerable.Range(1100, Pages).Select(static number => $"{number} 0 R "))}] /ParentTree << /Nums [{string.Concat(Enumerable.Range(0, Pages).Select(static page => $"{page} {1100 + page} 0 R "))}{string.Concat(Enumerable.Range(1000, Pages).Select(static key => $"{key} 960 0 R "))}] >> >>")
                    .WithObject(960, $"[{string.Concat(Enumerable.Repeat("1100 0 R ", 5000))}]");

                for (var page = 0; page < Pages; page++)
                {
                    _ = file.WithObject(1000 + page, $"<< /Subtype /Stamp /StructParent {page} /Rect [10 20 30 60] /AP << /N 990 0 R >> >>")
                        .WithObject(1100 + page, $"<< /Type /StructElem /S /Annot /P 950 0 R /K << /Type /OBJR /Obj {1000 + page} 0 R >> >>");
                }
            });

        Act(10_000_000).Should().Be(Pages);
        FluentActions.Invoking(() => Act(1_000_000)).Should().Throw<PdfLimitExceededException>();

        int Act(int limit)
        {
            using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);
            return Annotator.Flatten(document);
        }
    }

    /// <summary>Pages that had no entry in the parent tree each have one, in nodes of no more than a leaf holds.</summary>
    [Fact]
    public void Words_drawn_on_many_pages_have_an_entry_for_each()
    {
        const int Pages = 70;
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [.. Enumerable.Range(0, Pages).Select(static page => $"/Annots [{1000 + page} 0 R]")], "/StructTreeRoot 950 0 R /MarkInfo << /Marked true >>", file =>
            {
                _ = file.Stream(990, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first")
                    .WithObject(950, "<< /Type /StructTreeRoot /K 951 0 R /ParentTree 960 0 R >>")
                    .WithObject(951, $"<< /Type /StructElem /S /Document /P 950 0 R /K [{string.Concat(Enumerable.Range(1100, Pages).Select(static number => $"{number} 0 R "))}] >>")
                    .WithObject(960, $"<< /Nums [{string.Concat(Enumerable.Range(0, Pages).Select(static page => $"{page} {1100 + page} 0 R "))}] >>");

                for (var page = 0; page < Pages; page++)
                {
                    _ = file.WithObject(1000 + page, $"<< /Subtype /Stamp /StructParent {page} /Rect [10 20 30 60] /AP << /N 990 0 R >> >>")
                        .WithObject(1100 + page, $"<< /Type /StructElem /S /Annot /P 951 0 R /K << /Type /OBJR /Obj {1000 + page} 0 R >> >>");
                }
            }));

        Annotator.Flatten(document).Should().Be(Pages);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var entries = new Entries([]);
        NumberTree.Read(written.Catalog.GetDictionary(PdfName.StructTreeRoot).GetRaw(PdfName.Get("ParentTree")), ref entries);
        entries.Read.Select(static entry => entry.Key).Should().Equal(written.Pages.Select(static page => page.Dictionary.GetInteger(PdfName.Get("StructParents"))!.Value));
        entries.Read.Should().HaveCount(Pages).And.OnlyContain(static entry => entry.Value.AsArray()!.Count == 1);
    }

    /// <summary>What an annotation says or plays is told by any of what holds it.</summary>
    [Theory]
    [InlineData("/Subtype /Square /Contents (said)", "lost")]
    [InlineData("/Subtype /Square /Contents ()", "")]
    [InlineData("/Subtype /Square /RC (<p>said</p>)", "lost")]
    [InlineData("/Subtype /Text /IRT 41 0 R /State (Accepted) /StateModel (Review)", "lost")]
    [InlineData("/Subtype /Screen", "active")]
    [InlineData("/Subtype /Square /A << /S /Named /N /Print >>", "active")]
    [InlineData("/Subtype /Square /AA << >>", "active")]
    [InlineData("/Subtype /FreeText /Contents (seen)", "")]
    public void What_a_drawing_does_not_show_is_told_by_what_the_annotation_holds(string annotation, string told)
    {
        using var document = Open("/Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< {annotation} {Appearance} >>")
            .WithObject(41, "<< /Subtype /Caret /Rect [0 0 9 9] >>"));

        Annotator.Flatten(document, options => options.Only(static filter => filter.Matching(static annotation => annotation.HasAppearance))).Should().Be(1);

        document.PendingReport.Entries.Select(static entry => entry.Code).Should().Equal(
            told switch { "lost" => [PdfOperationCode.FlattenContentsLost], "active" => [PdfOperationCode.FlattenActiveContentRemoved], _ => (PdfOperationCode[])[] });
    }

    private static readonly PdfName K = PdfName.Get("K");

    private readonly struct Entries(List<(long Key, PdfObject Value)> read) : NumberTree.IVisitor
    {
        public List<(long Key, PdfObject Value)> Read => read;

        public bool Visit(long key, PdfObject value)
        {
            read.Add((key, value));
            return true;
        }
    }

    [Fact]
    public void Annotations_that_share_an_appearance_name_one_resource()
    {
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat($"<< /Subtype /Square {Appearance} >>", 3))}]");

        Annotator.Flatten(document).Should().Be(3);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().HaveCount(3);
        written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Count.Should().Be(1);
    }

    /// <summary>The flags as PDF numbers them, and where each mode draws: qpdf's table, but Invisible says nothing of a subtype PDF names, and what is seen nowhere is never drawn.</summary>
    [Fact]
    public void Every_combination_of_flags_is_drawn_where_it_is_seen_and_stays_an_annotation_elsewhere()
    {
        const int Invisible = 1;
        const int Hidden = 2;
        const int Print = 4;
        const int NoView = 32;
        var flags = Enumerable.Range(0, 64).ToArray();

        foreach (var subtype in new[] { "Square", "Unheard" })
        {
            foreach (var mode in Enum.GetValues<PdfFlattenMode>())
            {
                using var document = Open($"/Annots [{string.Concat(flags.Select(flag => $"<< /Subtype /{subtype} /F {flag} {Appearance} >>"))}]");
                var stay = flags.Where(flag => (flag & Hidden) != 0
                    || (subtype == "Unheard" && (flag & Invisible) != 0)
                    || (mode == PdfFlattenMode.Everything && (flag & Print) == 0 && (flag & NoView) != 0)
                    || (mode == PdfFlattenMode.AsPrinted && (flag & Print) == 0)
                    || (mode == PdfFlattenMode.AsShown && (flag & NoView) != 0)).ToArray();

                Annotator.Flatten(document, new PdfFlattenOptions { Mode = mode }).Should().Be(flags.Length - stay.Length);

                document.Annotations.Select(annotation => (int)annotation.Flags).Should().Equal(stay, $"{subtype}, {mode}");
                var entry = document.Save(Stream.Null).Report.Entries.Should().ContainSingle().Subject;
                entry.Code.Should().Be(PdfOperationCode.FlattenHiddenSkipped);
                entry.Message.Should().StartWith($"{stay.Length} annotation(s)");
                entry.PageIndex.Should().Be((PdfPageIndex)0);
            }
        }
    }

    [Fact]
    public void What_answers_it_goes_with_it_and_what_no_drawing_shows_is_reported()
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R 43 0 R 44 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Text /T (A) /Contents (note) /Popup 41 0 R {Appearance} >>")
            .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R >>")
            .WithObject(42, "<< /Subtype /Text /T (B) /F 2 /Contents (answer) /IRT 40 0 R >>")
            .WithObject(43, $"<< /Subtype /FreeText /T (A) /Contents (seen) {Appearance} >>")
            .WithObject(44, $"<< /Subtype /Screen /T (A) /A << /S /Rendition >> {Appearance} >>"));

        Annotator.Flatten(document, options => options.Only(filter => filter.Matching(annotation => annotation is not PdfMarkupAnnotation { Author: "B" }))).Should().Be(3);

        document.Annotations.Should().BeEmpty();
        document.Save(Stream.Null).Report.Entries.Select(entry => (entry.Code, entry.Message.Split(' ')[0])).Should().BeEquivalentTo(
        [
            (PdfOperationCode.FlattenContentsLost, "2"),
            (PdfOperationCode.FlattenActiveContentRemoved, "1"),
            (PdfOperationCode.AnnotateRepliesRemoved, "1"),
        ]);
    }

    /// <summary>A mark grouped with one drawn stays where it is not: it is seen by itself, which an answer is not.</summary>
    [Theory]
    [InlineData("/RT /Group", 41)]
    [InlineData("/RT /R", null)]
    public void A_part_of_a_group_that_is_not_drawn_stays_and_an_answer_does_not(string relation, int? left)
    {
        using var document = Open("/Annots [40 0 R 41 0 R 42 0 R 43 0 R]", file => file
            .WithObject(40, $"<< /Subtype /Caret /F 4 /T (A) {Appearance} >>")
            .WithObject(41, $"<< /Subtype /Unheard /F 4 /Rect [0 0 9 9] >>")
            .WithObject(42, $"<< /Subtype /StrikeOut /F 4 /T (B) /IRT 40 0 R {relation} /Rect [0 0 9 9] >>")
            .WithObject(43, $"<< /Subtype /Square /F 0 /IRT 40 0 R {relation} {Appearance} >>"));

        Annotator.Flatten(document, options => options.AsPrinted().LeaveMissingAppearances()).Should().Be(1);

        document.Annotations.Select(static annotation => annotation.Id!.Value.Number).Should().Equal(left is null ? [41] : [41, 42, 43]);
        document.Annotations.OfType<PdfMarkupAnnotation>().Should().OnlyContain(static mark => mark.Parent == null);
        document.Save(Stream.Null).Report.Entries.Select(static entry => (entry.Code, entry.Message.Split(' ')[0])).Should().BeEquivalentTo<(PdfOperationCode, string)>(left is null
            ? [(PdfOperationCode.FlattenNoAppearance, "1"), (PdfOperationCode.AnnotateRepliesRemoved, "2")]
            : [(PdfOperationCode.FlattenNoAppearance, "2"), (PdfOperationCode.FlattenHiddenSkipped, "1"), (PdfOperationCode.AnnotateReferenceDropped, "2")]);
    }

    [Theory]
    [InlineData(true, 1, 1)]
    [InlineData(false, 0, 2)]
    public void An_annotation_without_an_appearance_is_given_one_first_unless_asked_not_to(bool draws, int drawn, int left)
    {
        using var document = Open("/Annots [<< /Subtype /Highlight /Rect [0 0 1 1] /QuadPoints [20 212 120 212 20 200 120 200] >> << /Subtype /Unheard /Rect [0 0 1 1] >>]");

        Annotator.Flatten(document, new PdfFlattenOptions { DrawsMissingAppearances = draws }).Should().Be(drawn);

        document.Annotations.Should().HaveCount(left);
        var (written, saved) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            saved.Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.FlattenNoAppearance && entry.Message.StartsWith($"{left} "));
            written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)?.Count.Should().Be(drawn);
        }
    }

    [Theory]
    [InlineData("/Rect [10 20 10 60] /AP << /N 90 0 R >>")]
    [InlineData("/AP << /N 90 0 R >>")]
    [InlineData("/Rect [10 20 30 60] /AP << /N 91 0 R >>")]
    [InlineData("/Rect [10 20 30 60] /AP << /N 92 0 R >>")]
    public void One_that_shows_nothing_is_taken_out_and_draws_nothing(string entries)
    {
        using var document = Open($"/Annots [<< /Subtype /Text /Contents (said) {entries} >>]", file => file
            .Stream(91, "/Subtype /Form /BBox [0 0 0 0]", "")
            .Stream(92, "/Subtype /Form", ""));

        Annotator.Flatten(document).Should().Be(0);

        document.Annotations.Should().BeEmpty();
        document.Changes!.PageEdits.Should().BeEmpty();
        document.Save(Stream.Null).Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.FlattenContentsLost);
    }

    [Fact]
    public void An_annotation_in_a_layer_is_drawn_in_it_and_one_that_says_no_form_is_made_one()
    {
        using var document = Open(
            "/Annots [<< /Subtype /Square /OC 80 0 R /Rect [0 0 2 2] /AP << /N 91 0 R >> >> << /Subtype /Square /OC << /Type /OCMD /OCGs 80 0 R >> /Rect [0 0 2 2] /AP << /N 91 0 R >> >> << /Subtype /Square /OC 81 0 R /Rect [0 0 2 2] /AP << /N 91 0 R >> >>]",
            file => file.WithObject(80, "<< /Type /OCG /Name (A) >>").Stream(91, "/BBox [0 0 2 2]", "% third"),
            "/OCProperties << /OCGs [80 0 R] /D << >> >>");

        Annotator.Flatten(document).Should().Be(3);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().Equal(
            "/OC /AdcMC1 BDC /Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC EMC", "/OC /AdcMC2 BDC /Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC EMC", "/Artifact BMC q 1 0 0 1 0 0 cm % third Q EMC");
        var layers = written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.Get("Properties"))!;
        layers.Select(layer => layer.Value.AsDictionary()!.GetName(PdfName.Type)!.Value).Should().Equal("OCG", "OCMD");
        written.Pages[(PdfPageIndex)0].Resources.GetDictionary(PdfName.XObject)!.Single().Value.Resolve().Should().BeOfType<PdfStream>().Which.Dictionary.GetName(PdfName.Subtype)!.Value.Should().Be("Form");
    }

    /// <summary>The element of a free text and of its window, an <c>Annot</c>, or a <c>Note</c> in a document that claims PDF/A-1a: the words drawn take its place.</summary>
    [Theory]
    [InlineData("Annot", true)]
    [InlineData("Annot", false)]
    [InlineData("Note", true)]
    [InlineData("Note", false)]
    public void The_element_of_an_annotation_and_its_window_loses_both(string role, bool flattens)
    {
        using var document = Open("/StructParents 0 /Annots [40 0 R 41 0 R]", file => file
            .WithObject(40, $"<< /Subtype /FreeText /Contents (Approved) /StructParent 1 /Popup 41 0 R {Appearance} >>")
            .WithObject(41, "<< /Subtype /Popup /Parent 40 0 R /StructParent 2 /Rect [0 0 9 9] >>")
            .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [51 0 R] 1 52 0 R 2 52 0 R] >> /ParentTreeNextKey 3 >>")
            .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [0 52 0 R] /Pg 10 0 R >>")
            .WithObject(52, $"<< /Type /StructElem /S /{role} /P 51 0 R /K [<< /Type /OBJR /Obj 40 0 R /Pg 10 0 R >> << /Type /OBJR /Obj 41 0 R /Pg 10 0 R >>] >>"),
            "/StructTreeRoot 50 0 R");

        (flattens ? Annotator.Flatten(document) : Annotator.Remove(document, PdfAnnotationFilter.Default)).Should().Be(flattens ? 1 : 2);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        written.Annotations.Should().BeEmpty();
        var root = written.Catalog.GetDictionary(PdfName.Get("StructTreeRoot")).GetDictionary(PdfName.Get("K"))!;
        var kids = root.GetArray(PdfName.Get("K"));

        if (flattens)
        {
            var element = kids![1].AsDictionary()!;
            element.GetName(PdfName.Get("S"))!.Value.Should().Be("Span", "it holds text, and no annotation any more");
            element.Get(PdfName.Get("K")).Should().NotBeOfType<PdfNull>();
            Text(written).Should().Contain("/Span").And.NotContain("/Artifact");
        }
        else
        {
            (kids?.Count ?? 1).Should().Be(1, "the element goes with what it held");
        }
    }

    /// <summary>A layer shown on screen alone, one off by default, a membership of both, and what is no layer.</summary>
    [Theory]
    [InlineData(PdfFlattenMode.Everything, "s m n")]
    [InlineData(PdfFlattenMode.AsShown, "s m n")]
    [InlineData(PdfFlattenMode.AsPrinted, "n")]
    public void The_layers_decide_for_good_where_they_are_applied(PdfFlattenMode mode, string drawn)
    {
        using var document = Open(
            $"/Annots [{Square("80 0 R", 94)} {Square("81 0 R", 91)} {Square("<< /Type /OCMD /OCGs [80 0 R 81 0 R] >>", 92)} {Square("83 0 R", 93)} << /Subtype /Link /Rect [0 0 1 1] /OC 81 0 R >>]",
            static file => file
                .WithObject(80, "<< /Type /OCG /Name (Screen) /Usage << /Print << /PrintState /OFF >> /View << /ViewState /ON >> >> >>").WithObject(81, "<< /Type /OCG /Name (Off) >>")
                .WithObject(83, "<< /Type /Other >>")
                .Stream(91, "/Subtype /Form /BBox [0 0 2 2]", "% h").Stream(92, "/Subtype /Form /BBox [0 0 2 2]", "% m").Stream(93, "/Subtype /Form /BBox [0 0 2 2]", "% n").Stream(94, "/Subtype /Form /BBox [0 0 2 2]", "% s"),
            "/OCProperties << /OCGs [80 0 R 81 0 R] /D << /OFF [81 0 R] /AS [<< /Event /Print /Category [/Print] /OCGs [80 0 R] >> << /Event /View /Category [/View] /OCGs [80 0 R] >>] >> >>");
        var expected = drawn.Split(' ');

        Annotator.Flatten(document, new PdfFlattenOptions { Mode = mode, KeepsLayers = false }).Should().Be(expected.Length);

        var (written, saved) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);

        using (written)
        {
            Drawn(written).Should().Equal(expected.Select(static name => $"/Artifact BMC q 1 0 0 1 0 0 cm % {name} Q EMC"));
            written.Annotations.Should().ContainSingle().Which.Layer.Should().Be("Off", "a link stays in its layer");
            var entry = saved.Report.Entries.Should().ContainSingle().Subject;
            entry.Code.Should().Be(PdfOperationCode.FlattenHiddenLayerDropped);
            entry.Message.Should().StartWith($"{4 - expected.Length} annotation(s)");
        }

        static string Square(string layer, int form) => $"<< /Subtype /Square /F 4 /OC {layer} /Rect [0 0 2 2] /AP << /N {form} 0 R >> >>";
    }

    /// <summary>One without an appearance, of a kind drawn, near to it or not at all: nothing is drawn for it, and it leaves with its layer.</summary>
    [Theory]
    [InlineData("/Subtype /Square /C [1 0 0]")]
    [InlineData("/Subtype /Square /C [1 0 0] /BE << /S /C /I 1 >>")]
    [InlineData("/Subtype /Stamp")]
    public void What_a_layer_hides_for_good_leaves_undrawn_and_breaks_no_claim(string annotation)
    {
        using var document = Open(
            $"/Annots [<< {annotation} /F 4 /Rect [1 1 9 9] /OC 81 0 R >>]",
            static file => file.WithObject(81, "<< /Type /OCG /Name (Off) >>").Stream(82, "/Type /Metadata /Subtype /XML", """
                <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/></rdf:RDF></x:xmpmeta>
                """),
            "/Metadata 82 0 R /OCProperties << /OCGs [81 0 R] /D << /OFF [81 0 R] >> >>");

        Annotator.Flatten(document, static options => options.ApplyLayers()).Should().Be(0);

        document.Annotations.Should().BeEmpty();
        document.PendingReport.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.FlattenHiddenLayerDropped);
    }

    [Fact]
    public void The_caption_of_a_line_is_drawn_and_no_text_is_lost()
    {
        using var document = Open("/Annots [<< /Subtype /Line /F 4 /Rect [0 0 100 100] /L [10 50 90 50] /Cap true /Contents (one) >>]");

        Annotator.Flatten(document).Should().Be(1);

        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void What_was_drawn_moves_with_the_page_that_changes_after_it_and_not_with_what_changed_before()
    {
        using var document = Open($"/Annots [<< /Subtype /Square {Appearance} >>]");
        document.Pages.FitTo(new PdfPageSize(400, 600));
        Annotator.Flatten(document).Should().Be(1);
        document.Pages.FitTo(new PdfPageSize(200, 300));

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Text(written).Should().Contain("0.5 0 0 0.5 0 0 cm").And.Contain("4 0 0 8 20 40 cm");
    }

    [Fact]
    public void A_mark_put_before_is_under_it_one_put_after_is_over_it_and_both_go_without_it()
    {
        using var document = Open($"/Annots [<< /Subtype /Square {Appearance} >>]");
        var stamper = new PdfStamper();
        stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.Content.Rectangle(1, 1, 1, 1).Fill());
        Annotator.Flatten(document).Should().Be(1);
        stamper.Stamp(document, PdfStamp.Watermark("OVER"));
        stamper.Remove(document, PdfStamp.Watermark("OVER").Id).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        var text = Text(written);
        text.IndexOf("1 1 1 1 re", StringComparison.Ordinal).Should().BePositive().And.BeLessThan(text.IndexOf("% first", StringComparison.Ordinal));
    }

    [Fact]
    public void An_annotation_added_and_flattened_before_the_save_is_drawn_once()
    {
        using var document = Open("");
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(20, 200, 120, 212)));

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written;
        written.Annotations.Should().BeEmpty();
        Drawn(written).Should().ContainSingle();
    }

    [Theory]
    [InlineData(90, "0 2 -4 0 50 60 cm")]
    [InlineData(0, "2 0 0 4 10 20 cm")]
    public void A_note_stays_upright_on_a_page_that_is_turned(int rotation, string placed)
    {
        using var document = Open($"/Rotate {rotation} /Annots [<< /Subtype /Text {Appearance} >>]");

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Single().Should().Contain(placed);
    }

    [Fact]
    public void What_cannot_be_flattened_is_refused_and_nothing_is_edited()
    {
        using var document = Open("/Annots [<< /Subtype /Link >>]");

        FluentActions.Invoking(() => Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Link)))).Should().Throw<ArgumentException>().WithParameterName("options");
        FluentActions.Invoking(() => Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Widget)))).Should().Throw<ArgumentException>().WithParameterName("options");
        FluentActions.Invoking(() => Annotator.Flatten(null!)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        Annotator.Flatten(document).Should().Be(0);
        document.Changes?.IsEmpty.Should().NotBe(false);
    }

    /// <summary>The structure is read before the pages change: what is too much of it leaves the document as it was.</summary>
    [Fact]
    public void A_structure_past_the_limits_leaves_the_document_as_it_was()
    {
        using var document = (PdfDocument)new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1000 } }).Open(ImposedDocument.Of(
            ["/StructParents 0 /Annots [40 0 R]"], "/StructTreeRoot 50 0 R", file => file
                .WithObject(40, $"<< /Subtype /Stamp /StructParent 1 {Appearance} >>")
                .WithObject(50, $"<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [] 1 51 0 R {string.Concat(Enumerable.Range(2, 90).Select(static key => $"{key} 51 0 R "))}] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Annot /P 50 0 R /K << /Type /OBJR /Obj 40 0 R >> >>")
                .Stream(90, "/Subtype /Form /BBox [0 0 10 10]", "")));

        FluentActions.Invoking(() => Annotator.Flatten(document)).Should().Throw<PdfLimitExceededException>();

        document.ChangeState.Should().Be(default);
        document.Annotations.Should().ContainSingle();
    }

    [Fact]
    public void An_appearance_that_draws_itself_is_drawn_as_it_was()
    {
        using var document = Open("/Annots [<< /Subtype /Square /Rect [0 0 9 9] /AP << /N 91 0 R >> >>]", static file => file
            .Stream(91, "/Subtype /Form /BBox [0 0 9 9] /Resources << /XObject << /F 91 0 R >> >>", "/F Do"));

        Annotator.Flatten(document).Should().Be(1);

        using var written = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        Drawn(written).Should().ContainSingle().Which.Should().Contain("/F Do");
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => Annotator.Flatten(document)).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void A_certification_that_allows_annotations_forbids_it()
    {
        var file = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] /SigFlags 3 >> /Perms << /DocMDP 5 0 R >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] /Annots [4 0 R 9 0 R] >>")
            .WithObject(9, $"<< /Type /Annot /Subtype /Square {Appearance} >>")
            .Stream(90, "/Subtype /Form /BBox [0 0 10 10]", "% first")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P 3 /V /1.2 >> >>]"))
            .BuildClassic(1);
        using var document = (PdfDocument)new PdfReader().Open(SignedFiles.Cover(file, file.Length));

        Annotator.Flatten(document, options => options.Only(filter => filter.OfSubtype(PdfAnnotationSubtype.Square))).Should().Be(1);

        FluentActions.Invoking(() => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }))
            .Should().Throw<PdfSignatureInvalidationException>().WithMessage("*a change of class Other*");
    }

    /// <summary>What each annotation is drawn as, its form's own content in place of its name.</summary>
    private static string[] Drawn(PdfDocument written) => [.. DrawnRegex().Matches(Text(written)).Select(match => match.Value)];

    /// <summary>The content of the first page, on one line, a form's own in place of what draws it.</summary>
    private static string Text(PdfDocument written)
    {
        var page = written.Pages[(PdfPageIndex)0];
        var text = new StringBuilder();

        foreach (var piece in page.Dictionary.GetArray(PdfName.Contents)!)
        {
            _ = text.Append(Encoding.Latin1.GetString(((PdfStream)piece.Resolve()).Decode().Span)).Append('\n');
        }

        foreach (var (name, form) in page.Resources.GetDictionary(PdfName.XObject)!)
        {
            _ = text.Replace($"/{name.Value} Do", Encoding.Latin1.GetString(((PdfStream)form.Resolve()).Decode().Span));
        }

        return text.Replace('\n', ' ').ToString();
    }

    [GeneratedRegex("(/OC /\\w+ BDC )?(/Artifact BMC|/Span <<.*?>> ?BDC).*?EMC( EMC)?")]
    private static partial Regex DrawnRegex();

    private static PdfDocument Open(string page, Action<TestPdfBuilder>? more = null, string catalog = "") => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], catalog, file =>
    {
        _ = file.Stream(90, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% first");
        more?.Invoke(file);
    }));
}
