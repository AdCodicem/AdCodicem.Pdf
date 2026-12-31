using System.Globalization;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>Where an annotation put on a tagged document lies in its logical structure.</summary>
public sealed class AnnotationTagTests
{
    /// <summary>The structure of one page: a section, element 51, of two paragraphs, 52 and 53, the page's two pieces of content.</summary>
    private const string Section = "<< /Type /StructElem /S /Sect /P 50 0 R /K [52 0 R 53 0 R] >>";

    private static readonly PdfRectangle Line = new(20, 200, 120, 212);
    private static readonly PdfAnnotator Annotator = new();

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void An_annotation_is_placed_at_the_end_of_the_last_element_of_its_page(PdfSaveMode mode)
    {
        using var document = Open(file => file
            .WithObject(51, Section)
            .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>")
            .WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 1 >>"));

        var first = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var second = Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToUri("https://example.com/")));

        document.Changes!.Report().Entries.Where(entry => entry.Code == PdfOperationCode.AnnotateTagAppended).Select(entry => (entry.PageIndex, entry.ObjectId))
            .Should().Equal(((PdfPageIndex)0, first.Id), ((PdfPageIndex)0, second.Id));
        var (written, _) = OverlaidDocument.Save(document, mode);

        using (written)
        {
            var annotations = written.Annotations.ToList();
            var kids = Get(written, Path(written, 1)).GetArray(PdfName.Get("K"))!;
            kids[0].AsInteger().Should().Be(1);
            Kinds(kids).Should().Equal(null, "Annot", "Link");
            HeldBy(kids).Should().Equal(annotations.Select(annotation => annotation.Id!.Value));
            kids.Skip(1).Select(kid => kid.AsDictionary()!.GetRaw(PdfName.Get("Pg"))!.AsDictionary()).Should().AllSatisfy(page => page!.GetName(PdfName.Type)!.Value.Should().Be("Page"));
            written.Pages[(PdfPageIndex)0].Dictionary.GetName(PdfName.Get("Tabs"))!.Value.Should().Be("S");
            annotations.Select(annotation => annotation.Contents).Should().Equal("Highlight", "https://example.com/");

            foreach (var (annotation, kid) in annotations.Zip(kids.Skip(1)))
            {
                var key = Dictionary(written, annotation).GetRaw(PdfName.Get("StructParent")).AsInteger()!.Value;
                ((PdfReference)Tree(written).Find(key)!).Target().Should().Be(((PdfReference)kid).Target());
            }
        }

        static PdfObjectId Path(PdfDocument document, int paragraph) =>
            ((PdfReference)Root(document).GetArray(PdfName.Get("K"))![0].AsDictionary()!.GetArray(PdfName.Get("K"))![paragraph]).Target();
    }

    [Fact]
    public void The_one_piece_an_element_held_in_itself_can_be_changed_once_it_has_two()
    {
        using var document = Open(static file => file
            .WithObject(51, Section)
            .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>")
            .WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K << /Type /MCR /MCID 1 >> >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        var kids = Get(document, new PdfObjectId(53, 0)).GetArray(PdfName.Get("K"))!;
        kids.Should().HaveCount(2);
        kids[0].Should().BeOfType<PdfDictionary>().Which.IsReadOnly.Should().BeFalse();
    }

    [Fact]
    public void A_review_state_that_says_nothing_is_read_aloud_as_its_state()
    {
        using var document = Open(static file => file
            .WithObject(51, Section)
            .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>"));
        var note = Annotator.Add(document, (PdfPageIndex)0, PdfNote.At(60, 60));

        Annotator.Review(document, note, PdfReviewState.Accepted).Contents.Should().Be("Accepted");
        Annotator.Review(document, note, PdfReviewState.Rejected, static reply => reply.Saying("No")).Contents.Should().Be("No");
    }

    [Theory]
    [InlineData("<< /Type /StructElem /S /P /P 51 0 R /K 1 /Alt (Said) >>")]
    [InlineData("<< /Type /StructElem /S /P /P 51 0 R /K 1 /ActualText (Said) >>")]
    [InlineData("<< /Type /StructElem /S /Figure /P 51 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /H1 /P 51 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /Picture /P 51 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /Unknown /P 51 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /Loop /P 51 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /P 51 0 R /K 1 >>")]
    public void An_annotation_comes_after_an_element_that_cannot_hold_it(string last)
    {
        using var document = Open(
            file => file
                .WithObject(51, "<< /Type /StructElem /S /Section /P 50 0 R /K [53 0 R 52 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>")
                .WithObject(53, last),
            root: "/RoleMap << /Section /Middle /Middle /Sect /Picture /Figure /Loop /Again /Again /Loop /Sect /Sect >>");

        var ids = new[] { PdfHighlight.Over(Line), PdfHighlight.Over(Line) }.Select(annotation => Annotator.Add(document, (PdfPageIndex)0, annotation).Id!.Value).ToList();

        var kids = Get(document, 51).GetArray(PdfName.Get("K"))!;
        Kinds(kids).Should().Equal(Get(document, 53).GetName(PdfName.Get("S"))?.Value, "Annot", "Annot", "P");
        HeldBy(new PdfArray([kids[1], kids[2]])).Should().Equal(ids);
    }

    [Fact]
    public void An_annotation_is_in_nothing_below_what_a_text_stands_for()
    {
        using var document = Open(file => file
            .WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K 54 0 R >>")
            .WithObject(54, "<< /Type /StructElem /S /Figure /P 51 0 R /K [52 0 R 53 0 R] >>")
            .WithObject(52, "<< /Type /StructElem /S /P /P 54 0 R /K 0 >>")
            .WithObject(53, "<< /Type /StructElem /S /Span /P 52 0 R /K 1 >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))!).Should().Equal("Figure", "Annot");
    }

    [Fact]
    public void An_annotation_is_below_the_root_where_no_element_holds_it()
    {
        using var document = Open(file => file
            .WithObject(52, "<< /Type /StructElem /S /Figure /P 50 0 R /K 0 >>")
            .WithObject(53, "<< /Type /StructElem /S /Figure /P 50 0 R /K 1 >>"), kids: "[53 0 R 52 0 R]");

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        var kids = Root(document).GetArray(PdfName.Get("K"))!;
        Kinds(kids).Should().Equal("Figure", "Annot", "Figure");
        ((PdfReference)kids[1].AsDictionary()!.GetRaw(PdfName.Get("P"))!).Id.Number.Should().Be(50);
        HeldBy(new PdfArray([kids[1]])).Should().Equal(added.Id!.Value);
    }

    [Theory]
    [InlineData("/StructParents 0", "0 [null null]")]
    [InlineData("/StructParents 0", "0 [90 0 R 7]")]
    [InlineData("/StructParents 0", "0 51 0 R")]
    [InlineData("/StructParents 7", "0 [51 0 R]")]
    [InlineData("/StructParents (a)", "0 [51 0 R]")]
    [InlineData("", "0 [51 0 R]")]
    public void An_annotation_of_a_page_no_element_is_on_ends_the_document(string page, string entries)
    {
        foreach (var (type, inElement) in (ReadOnlySpan<(string, bool)>)[("Document", true), ("P", false), ("Table", false)])
        {
            using var document = Open(
                file => file.WithObject(51, $"<< /Type /StructElem /S /{type} /P 50 0 R /K 52 0 R >>").WithObject(52, "<< /Type /StructElem /S /Figure /P 51 0 R /K 0 >>"),
                page: page, entries: entries);

            _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
            _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

            Kinds((inElement ? Get(document, 51) : Root(document)).Get(PdfName.Get("K")) as PdfArray).Should().Equal(inElement ? "Figure" : type, "Annot", "Annot");
        }
    }

    [Fact]
    public void A_structure_with_nothing_in_it_takes_an_annotation()
    {
        using var document = Open(static _ => { }, page: "/StructParents 4", kids: "null", tree: "null");

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        HeldBy(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal(added.Id!.Value);
        KeyOf(document, added).Should().Be(5, "the page asks for the entry before, which it lacks");
        Root(document).ContainsKey(PdfName.Get("ParentTreeNextKey")).Should().BeFalse();
        Tree(document).Largest.Should().Be(5);
    }

    [Theory]
    [InlineData("/ParentTreeNextKey 12", "0 [52 0 R]", 12)]
    [InlineData("/ParentTreeNextKey 3", "0 [52 0 R] 100 52 0 R 40 52 0 R", 101)]
    [InlineData("/ParentTreeNextKey 2147483647", "0 [52 0 R]", 1)]
    [InlineData("/ParentTreeNextKey (a)", "0 [52 0 R] 8", 1)]
    public void The_key_given_is_one_the_parent_tree_lacks(string root, string entries, long key)
    {
        using var document = Open(file => file.WithObject(51, Section).WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>"), root: root, entries: entries);

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        KeyOf(document, added).Should().Be(key);
        ((PdfReference)Tree(document).Find(key)!).Target().Should().Be(((PdfReference)Get(document, 52).GetArray(PdfName.Get("K"))![1]).Target());
        Root(document).GetInteger(PdfName.Get("ParentTreeNextKey"), 0).Should().Be(key + 1);
    }

    [Fact]
    public void A_structure_that_takes_nothing_more_refuses_the_annotation_and_nothing_changes()
    {
        using var full = Open(file => file.WithObject(51, Section), entries: "2147483647 51 0 R");
        using var isPage = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], "/StructTreeRoot 10 0 R"));
        using var hasPage = Open(file => file.WithObject(51, Section), tree: "<< /Kids [10 0 R] >>");
        using var isCatalog = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], "/StructTreeRoot 1 0 R"));

        foreach (var document in (PdfDocument[])[full, isPage, hasPage, isCatalog])
        {
            FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line))).Should().Throw<InvalidOperationException>().WithMessage("*no place there.");
            document.Changes.Should().BeNull();
        }
    }

    [Theory]
    [InlineData("<< /Type /StructElem /S /P /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /P /P 99 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /P /P 53 0 R /K 1 >>")]
    [InlineData("<< /Type /StructElem /S /P /P 54 0 R /K 1 >>")]
    [InlineData("7")]
    public void An_element_the_structure_does_not_lead_to_holds_nothing(string last)
    {
        using var document = Open(file => file
            .WithObject(51, Section)
            .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>")
            .WithObject(53, last)
            .WithObject(54, "<< /Type /StructElem /S /Art /K 53 0 R >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 52).GetArray(PdfName.Get("K"))!).Should().Equal(null, "Annot");
    }

    [Fact]
    public void What_is_beside_the_place_is_not_read()
    {
        const int Beside = 20_000;
        using var document = Open(file =>
        {
            _ = file
                .WithObject(51, $"<< /Type /StructElem /S /Sect /P 50 0 R /K [53 0 R {string.Join(' ', Enumerable.Range(100, Beside).Select(number => $"{number} 0 R"))}] >>")
                .WithObject(53, "<< /Type /StructElem /S /H1 /P 51 0 R /K 0 >>");

            for (var number = 100; number < 100 + Beside; number++)
            {
                _ = file.WithObject(number, "<< /Type /StructElem /S /H1 /P 51 0 R /K [1 2 3 4 5 6 7 8] >>");
            }
        }, entries: "0 [53 0 R]");

        // The first object added has the document's numbers looked for, once, through all of it.
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(100 * Beside, "the elements are copied as references, and none is read");
    }

    [Fact]
    public void A_structure_that_loops_ends()
    {
        using var document = Open(file => file
            .WithObject(51, "<< /Type /StructElem /S /Table /P 52 0 R /K 52 0 R >>")
            .WithObject(52, "<< /Type /StructElem /S /TR /P 51 0 R /K 0 >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal("Table", "Annot");
    }

    [Fact]
    public void An_element_s_place_is_found_however_deep_it_is_and_no_deeper_than_needed()
    {
        const int depth = 5_000;
        using var document = Open(
            file =>
            {
                for (var i = 0; i < depth; i++)
                {
                    _ = file.WithObject(1000 + i, $"<< /Type /StructElem /S /{(i == depth - 1 ? "TD" : "TR")} /P {(i == 0 ? 50 : 999 + i)} 0 R /K {(i == depth - 1 ? "0" : $"{1001 + i} 0 R")} >>");
                }
            },
            kids: "[1000 0 R]", entries: $"0 [{999 + depth} 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 999 + depth).GetArray(PdfName.Get("K"))!).Should().Equal(null, "Annot");
    }

    [Theory]
    [InlineData(400, true)]
    [InlineData(600, false)]
    public void An_element_too_far_from_the_root_places_nothing(int depth, bool isFound)
    {
        using var document = Open(
            file =>
            {
                _ = file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K 1000 0 R >>").WithObject(52, "<< /Type /StructElem /S /H1 /P 50 0 R /K 1 >>");

                for (var i = 0; i < depth; i++)
                {
                    _ = file.WithObject(1000 + i, $"<< /Type /StructElem /S /TR /P {(i == 0 ? 51 : 999 + i)} 0 R /K {(i == depth - 1 ? "0" : $"{1001 + i} 0 R")} >>");
                }
            },
            kids: "[51 0 R 52 0 R]", entries: $"0 [{999 + depth} 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal(isFound ? ["Sect", "H1"] : ["Sect", "H1", "Annot"]);
    }

    [Theory]
    [InlineData(1_000, 1, true)]
    [InlineData(1_100, 1, false)]
    [InlineData(300, 10, true)]
    [InlineData(500, 10, false)]
    public void Elements_that_lead_nowhere_are_passed_over_as_far_as_a_bound(int orphans, int length, bool isFound)
    {
        using var document = Open(
            file =>
            {
                _ = file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K 0 >>").WithObject(52, "<< /Type /StructElem /S /H1 /P 50 0 R /K 1 >>");

                for (var i = 0; i < orphans * length; i++)
                {
                    _ = file.WithObject(1000 + i, $"<< /Type /StructElem /S /P {(i % length == length - 1 ? "" : $"/P {1001 + i} 0 R")} >>");
                }
            },
            kids: "[51 0 R 52 0 R]", entries: $"0 [51 0 R {string.Join(' ', Enumerable.Range(0, orphans).Select(at => $"{1000 + (at * length)} 0 R"))}]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal(isFound ? ["Sect", "H1"] : ["Sect", "H1", "Annot"]);
    }

    [Fact]
    public void A_key_a_page_or_an_annotation_brought_from_another_document_is_given_to_no_other()
    {
        // The second page has the key of the first, and the annotation one no entry has.
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            ["/StructParents 0", "/StructParents 0", "/StructParents 3 /Annots 61 0 R", "/Annots 61 0 R", "/StructParents 2147483640"], "/StructTreeRoot 50 0 R", file => file
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [52 0 R]] >> /ParentTreeNextKey 1 >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K 52 0 R >>")
                .WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 0 >>")
                .WithObject(61, "[62 0 R 62 0 R << /Subtype /Square /StructParent 5 >>]")
                .WithObject(62, "<< /Subtype /Square /StructParent 7 >>")));
        var first = document.Pages[(PdfPageIndex)0].Id!.Value;
        first.Number.Should().Be(10, "the element is of the first page");

        var onSecond = Annotator.Add(document, (PdfPageIndex)1, PdfHighlight.Over(Line));
        var onFirst = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Dictionary(document, onSecond).GetInteger(PdfName.Get("StructParent"), 0).Should().Be(8);
        Dictionary(document, onFirst).GetInteger(PdfName.Get("StructParent"), 0).Should().Be(9);
        Kinds(Get(document, 52).GetArray(PdfName.Get("K"))!).Should().Equal(null, "Annot");
        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))!).Should().Equal(["P", "Annot"], "the entry the second page names is the first's");
    }

    [Theory]
    [InlineData("/K [<< /Type /MCR /Pg 20 0 R /MCID 0 >> 1]", true)]
    [InlineData("/K [<< /Type /MCR /Pg 10 0 R /MCID 0 >> 1]", false)]
    public void An_element_begun_on_another_page_holds_what_is_on_a_page_it_goes_on_to(string content, bool isHeld)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            ["", "/StructParents 0"], "/StructTreeRoot 50 0 R", file => file
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [52 0 R]] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K 52 0 R >>")
                .WithObject(52, $"<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R {content} >>")));
        document.Pages[(PdfPageIndex)1].Id!.Value.Number.Should().Be(20);

        _ = Annotator.Add(document, (PdfPageIndex)1, PdfHighlight.Over(Line));

        Kinds(Get(document, 52).GetArray(PdfName.Get("K"))!).Should().HaveCount(isHeld ? 3 : 2);
    }

    [Theory]
    [InlineData("/RoleMapNS << /text /P /body [/part 56 0 R] >>", "/RoleMapNS << /part /Sect >>", "text")]
    [InlineData("/RoleMapNS << /text [/H1 57 0 R] /body [/part 56 0 R] >>", "/RoleMapNS << /part /Sect >>", "body")]
    [InlineData("/RoleMapNS << /text [/text 55 0 R] /body /Sect >>", "", "body")]
    [InlineData("/RoleMapNS << /text [/text] /body [/part 56 0 R] >>", "", "Document")]
    [InlineData("", "", "Document")]
    public void A_type_of_a_namespace_is_what_the_namespace_maps_it_to(string own, string other, string holder)
    {
        using var document = Open(
            file => file
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K 52 0 R >>")
                .WithObject(52, "<< /Type /StructElem /S /body /NS 55 0 R /P 51 0 R /K 53 0 R >>")
                .WithObject(53, "<< /Type /StructElem /S /text /NS 55 0 R /P 52 0 R /K 0 >>")
                .WithObject(55, $"<< /Type /Namespace /NS (urn:own) {own} >>")
                .WithObject(56, $"<< /Type /Namespace /NS (urn:other) {other} >>")
                .WithObject(57, "<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>"),
            entries: "0 [53 0 R]", version: "2.0");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        var number = holder switch { "text" => 53, "body" => 52, _ => 51 };
        Kinds(Get(document, number).GetArray(PdfName.Get("K"))!)[^1].Should().Be("Annot");
    }

    [Theory]
    [InlineData(0, 1, 2)]
    [InlineData(2, 1, 0)]
    [InlineData(1, 0, 2)]
    public void Annotations_after_one_element_of_many_pages_are_in_the_order_of_the_pages(int first, int second, int third)
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            ["/StructParents 0", "/StructParents 1", "/StructParents 2"], "/StructTreeRoot 50 0 R", file => file
                .WithObject(50, "<< /Type /StructTreeRoot /K 51 0 R /ParentTree << /Nums [0 [52 0 R] 1 [52 0 R] 2 [52 0 R]] >> >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /Figure /Alt (a) /P 51 0 R /K 0 >>")));

        foreach (var page in (int[])[first, second, third])
        {
            _ = Annotator.Add(document, (PdfPageIndex)page, PdfHighlight.Over(Line));
        }

        Get(document, 51).GetArray(PdfName.Get("K"))!.Skip(1).Select(kid => ((PdfReference)kid.AsDictionary()!.GetRaw(PdfName.Get("Pg"))!).Id)
            .Should().Equal(document.Pages.Select(page => page.Id!.Value));
    }

    [Fact]
    public void A_root_the_catalog_holds_is_made_an_object_elements_can_name()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], "/StructTreeRoot << /Type /StructTreeRoot /RoleMap << /a /P >> >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        var root = document.Catalog.GetRaw(PdfName.StructTreeRoot).Should().BeOfType<PdfReference>().Subject;
        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal("Annot", "Annot");
        Root(document).ContainsKey(PdfName.Get("RoleMap")).Should().BeTrue();
        ((PdfReference)Root(document).GetArray(PdfName.Get("K"))![1].AsDictionary()!.GetRaw(PdfName.Get("P"))!).Id.Should().Be(root.Id);
        KeyOf(document, added).Should().Be(1);
    }

    [Fact]
    public void Annotations_after_an_element_that_holds_none_keep_the_order_they_are_put_in()
    {
        using var document = Open(file => file
            .WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [53 0 R 54 0 R 55 0 R] >>")
            .WithObject(53, "<< /Type /StructElem /S /H1 /P 51 0 R /K 0 >>")
            .WithObject(54, "<< /Type /StructElem /S /Annot /Pg 10 0 R /P 51 0 R /K << /Type /OBJR /Obj 70 0 R >> >>")
            .WithObject(55, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>")
            .WithObject(70, "<< /Type /Annot >>"), entries: "0 [53 0 R]");

        var added = Enumerable.Range(0, 3).Select(_ => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line)).Id!.Value).ToList();

        var kids = Get(document, 51).GetArray(PdfName.Get("K"))!;
        Kinds(kids).Should().Equal("H1", "Annot", "Annot", "Annot", "Annot", "P");
        kids.Skip(2).Take(3).Select(kid => ((PdfReference)kid.AsDictionary().GetArray(PdfName.Get("K"))![0].AsDictionary()!.GetRaw(PdfName.Get("Obj"))!).Id).Should().Equal(added);
    }

    [Fact]
    public void A_certified_document_whose_structure_takes_nothing_is_annotated_beside_it()
    {
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of([""], "/StructTreeRoot << /Type /StructTreeRoot >> /Perms << /DocMDP << /Type /Sig >> >>", static _ => { }));

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Dictionary(document, added).ContainsKey(PdfName.Get("StructParent")).Should().BeFalse();
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Get("Tabs")).Should().BeFalse();
    }

    [Fact]
    public void An_element_is_of_the_namespace_of_what_holds_it()
    {
        using var document = (PdfDocument)new PdfReader().Open(PdfUA2Document.Build());

        _ = new PdfAnnotator(options => options.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(5, 5, 20, 20)));

        var element = Get(document, 11).GetArray(PdfName.Get("K"))![2].AsDictionary()!;
        element.GetName(PdfName.Get("S"))!.Value.Should().Be("Annot");
        ((PdfReference)element.GetRaw(PdfName.Get("NS"))!).Id.Number.Should().Be(16);
        document.Changes!.Report().Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.AnnotateTagAppended, "the claim holds").And.HaveCount(1);
    }

    [Theory]
    [InlineData(false, false, 7)]
    [InlineData(false, true, null)]
    [InlineData(true, false, 7)]
    [InlineData(true, true, 7)]
    public void The_window_of_an_annotation_is_in_its_element_but_in_pdf_2(bool isPdf20, bool isTreeHeld, int? next)
    {
        using var document = Open(
            file => file.WithObject(51, Section).WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>"),
            root: next is null ? "" : $"/ParentTreeNextKey {next}", tree: isTreeHeld ? "60 0 R" : null, version: isPdf20 ? "2.0" : "1.7");

        var (_, window) = WindowedAnnotation.Put(document, (PdfPageIndex)0, Line);

        var element = Get(document, 52).GetArray(PdfName.Get("K"))![1];
        var first = next ?? 1;
        Tree(document).Find(first).Should().BeOfType<PdfReference>().Which.Target().Should().Be(((PdfReference)element).Target());
        var held = element.AsDictionary()!.GetArray(PdfName.Get("K"))!;
        held.Should().HaveCount(isPdf20 ? 1 : 2);
        var popup = (PdfDictionary)document.GetObject(window);
        popup.GetText(PdfName.Get("Contents")).Should().Be(isPdf20 ? null : "To check");
        popup.GetRaw(PdfName.Get("StructParent")).AsInteger().Should().Be(isPdf20 ? null : first + 1);
        (Tree(document).Find(first + 1) as PdfReference)?.Target().Should().Be(((PdfReference)element).Target());
        Tree(document).Largest.Should().Be(isPdf20 ? first : first + 1);
        Root(document).GetRaw(PdfName.Get("ParentTreeNextKey")).AsInteger().Should().Be(next is null ? null : Tree(document).Largest + 1);
    }

    [Theory]
    [InlineData("1.7", true)]
    [InlineData("2.0", false)]
    public void What_no_viewer_shows_is_out_of_the_structure_in_pdf_2(string version, bool isPlaced)
    {
        using var document = Open(file => file.WithObject(51, Section).WithObject(52, "<< /Type /StructElem /S /P /P 51 0 R /K 0 >>"), version: version);

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.OnlyWhenPrinted()));

        Dictionary(document, added).ContainsKey(PdfName.Get("StructParent")).Should().Be(isPlaced);
        document.Changes!.Report().Entries.Should().HaveCount(isPlaced ? 1 : 0);
        document.Changes.TryGet(50, out _).Should().Be(isPlaced);
        document.Pages[(PdfPageIndex)0].Dictionary.GetName(PdfName.Get("Tabs"))!.Value.Should().Be("S");
    }

    [Fact]
    public void A_file_pinned_on_a_pdfua2_document_says_what_it_is_to_it()
    {
        using var document = (PdfDocument)new PdfReader().Open(PdfUA2Document.Build());

        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(5, 5, 5, 5), new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));

        pinned.Relationship.Should().Be(PdfAssociatedFileRelationship.Unspecified);
    }

    [Fact]
    public void An_annotation_of_a_certified_document_is_beside_its_structure_and_breaks_nothing()
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p3-annotated.pdf"));

        var added = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Dictionary(document, added).ContainsKey(PdfName.Get("StructParent")).Should().BeFalse();
        var output = new MemoryStream();
        var saved = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
        saved.Report.Entries.Select(entry => (entry.Code, entry.PageIndex, entry.ObjectId)).Should().Equal(
            (PdfOperationCode.AnnotateTagOmitted, (PdfPageIndex)0, added.Id), (PdfOperationCode.ChangedAfterSignature, null, null));
        using var written = new PdfReader().Open(output.ToArray());
        written.ClassifyChanges(written.GetSignatures()[0]).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\" pdfaid:conformance=\"A\"", "Note")]
    [InlineData("pdfaid:part=\"1\" pdfaid:conformance=\"B\"", "Annot")]
    [InlineData("pdfaid:part=\"2\" pdfaid:conformance=\"A\"", "Annot")]
    public void An_annotation_is_a_note_where_the_document_claims_a_level_that_has_no_other_type_for_it(string claim, string type)
    {
        // The second page first: what is put on the first then comes after an element of a page that follows it.
        using var document = Claiming(claim);

        foreach (var page in (int[])[1, 0, 0])
        {
            _ = Annotator.Add(document, (PdfPageIndex)page, PdfUnderline.Over(Line, Green));
            _ = Annotator.Add(document, (PdfPageIndex)page, PdfLink.In(Line, PdfLinkTarget.ToUri("https://example.com/")));
        }

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal(type, "Link", type, "Link", type, "Link");
    }

    [Fact]
    public void A_pin_whose_element_the_caller_took_out_of_the_parent_tree_is_removed_with_it()
    {
        using var document = Open(static _ => { }, kids: "[]", entries: "");
        var pinned = document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));
        var root = Root(document).Clone();
        _ = root.Remove(PdfName.Get("ParentTree"));
        document.SetObject(new PdfObjectId(50), root);

        document.Attachments.Remove(pinned);

        document.Attachments.Should().BeEmpty();
        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().BeEmpty();
    }

    [Fact]
    public void An_annotation_is_the_first_thing_in_an_element_whose_content_is_no_object()
    {
        using var document = Open(file => file.WithObject(51, "<< /Type /StructElem /S /P /P 50 0 R /K 999 0 R >>"), entries: "0 [51 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))!).Should().Equal("Annot");
    }

    [Fact]
    public void An_annotation_is_at_the_end_of_what_does_not_list_the_element_it_comes_after()
    {
        using var document = Open(
            file => file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [53 0 R] >>").WithObject(52, "<< /Type /StructElem /S /Figure /P 51 0 R /K 0 >>").WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /K 1 >>"),
            entries: "0 [52 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))!).Should().Equal("P", "Annot");
    }

    [Fact]
    public void An_annotation_put_after_a_note_of_the_page_that_holds_text_is_in_it()
    {
        using var document = Open(
            file => file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [52 0 R] >>").WithObject(52, "<< /Type /StructElem /S /Note /P 51 0 R /K 0 >>"), entries: "0 [52 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Get(document, 52).GetArray(PdfName.Get("K"))!).Should().Equal(null, "Annot");
    }

    [Fact]
    public void An_annotation_breaks_the_claim_that_asks_for_a_type_another_claim_lacks()
    {
        const string both = "pdfaid:part=\"1\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"";
        using var document = Claiming(both);

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfUnderline.Over(Line, Green))).Should().Throw<PdfConformanceException>().WithMessage("*ISO 14289-1, 7.18.1*");
        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToUri("https://example.com/")))).Should().NotThrow();

        _ = new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, PdfUnderline.Over(Line, Green));

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal("Link", "Note");
        document.Claims.Read().Claims.Should().Be(new ConformanceClaims(1, "A"));
    }

    [Fact]
    public void An_answer_breaks_that_claim_as_an_annotation_does()
    {
        using var document = Claiming("pdfaid:part=\"1\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", page: "/Annots [44 0 R]");
        var note = document.Annotations.Single();

        FluentActions.Invoking(() => Annotator.Review(document, note, PdfReviewState.Accepted)).Should().Throw<PdfConformanceException>().WithMessage("*ISO 14289-1, 7.18.1*");
    }

    [Fact]
    public void An_annotation_that_has_the_level_taken_out_is_no_note()
    {
        using var document = Claiming("pdfaid:part=\"1\" pdfaid:conformance=\"A\"");

        _ = new PdfAnnotator(annotator => annotator.RemoveBrokenClaims()).Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        Kinds(Root(document).GetArray(PdfName.Get("K"))!).Should().Equal("Annot");
    }

    private static void Green(PdfUnderlineBuilder underline) => underline.Colored(new PdfRgbColor(0, 0.5, 0));

    /// <summary>Gives a document of two pages whose metadata makes <paramref name="claim"/>, its structure empty and its colors RGB.</summary>
    private static PdfDocument Claiming(string claim, string page = "") =>
        (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [page, ""],
            "/Metadata 41 0 R /Lang (en) /StructTreeRoot 50 0 R /OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 43 0 R >>]",
            file => file
                .Stream(41, "/Type /Metadata /Subtype /XML", $"""
                    <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                    <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" {claim}/></rdf:RDF></x:xmpmeta>
                    """)
                .Stream(43, "/N 3", "profile")
                .WithObject(44, "<< /Type /Annot /Subtype /Text /Rect [10 10 30 30] /Contents (Read) >>")
                .WithObject(50, "<< /Type /StructTreeRoot >>")));

    [Fact]
    public void What_the_caller_says_stands_for_the_annotation()
    {
        using var document = Open(file => file.WithObject(51, Section));

        Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.Saying("To check"))).Contents.Should().Be("To check");
        Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line, highlight => highlight.Saying(""))).Contents.Should().Be("Highlight");
    }

    [Theory]
    [InlineData("/Lang (en)", true, null)]
    [InlineData("", true, "ISO 14289-1, 7.2")]
    [InlineData("/Lang (en)", false, "ISO 14289-1, 7.18.1")]
    [InlineData("/Lang (en) /Perms << /DocMDP << /Type /Sig >> >>", true, "ISO 14289-1, 7.18.1")]
    public void An_annotation_keeps_the_claim_of_a_tagged_document_that_states_its_language(string catalog, bool isTagged, string? clause)
    {
        const string claim = """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="1"/></rdf:RDF></x:xmpmeta>
            """;
        using var document = (PdfDocument)new PdfReader().Open(ImposedDocument.Of(
            [""],
            $"/Metadata 40 0 R {catalog} {(isTagged ? "/StructTreeRoot 50 0 R" : "")}",
            file => file.Stream(40, "/Type /Metadata /Subtype /XML", claim).WithObject(50, "<< /Type /StructTreeRoot >>")));
        var add = () => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var pin = () => document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));

        if (clause is null)
        {
            add.Should().NotThrow();
            pin.Should().NotThrow();
        }
        else
        {
            add.Should().Throw<PdfConformanceException>().WithMessage($"*{clause}*");
            pin.Should().Throw<PdfConformanceException>().WithMessage("*claims PDF/UA-1*");
            document.Changes.Should().BeNull();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_pinned_is_placed_and_a_pin_removed_leaves_nothing(bool isBelowRoot)
    {
        using var document = Open(
            file => file.WithObject(51, $"<< /Type /StructElem /S /{(isBelowRoot ? "Figure" : "P")} /P 50 0 R /K 0 >>"), entries: "0 [51 0 R]", tree: isBelowRoot ? null : "60 0 R");
        var holder = isBelowRoot ? 50 : 51;

        var pinned = document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));

        Kinds(Get(document, holder).GetArray(PdfName.Get("K"))!).Should().Equal(isBelowRoot ? "Figure" : null, "Annot");
        document.Changes!.Report().Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.AnnotateTagAppended);
        document.Attachments.Remove(pinned);

        Kinds(Get(document, holder).GetArray(PdfName.Get("K"))!).Should().Equal(isBelowRoot ? "Figure" : null);
        Tree(document).Largest.Should().Be(0);
        document.Changes.Recorded.Should().NotContain(change => change.Kind == PdfChangeKind.Added);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, "/Annots [44 0 R 45 0 R]")]
    [InlineData(PdfSaveMode.Incremental, "/Annots [44 0 R 45 0 R]")]
    [InlineData(PdfSaveMode.FullRewrite, "/Annots 46 0 R")]
    [InlineData(PdfSaveMode.FullRewrite, "/Annots [44 0 R << /Type /Annot /Subtype /Popup /Rect [0 0 9 9] /Parent 44 0 R >>]")]
    public void A_pin_the_file_had_leaves_with_its_window_its_element_and_its_file(PdfSaveMode mode, string annotations)
    {
        using var document = Open(static file => Pinned(file).WithObject(52, PinElement).WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /Pg 10 0 R /K 1 >>"), page: annotations, entries: PinEntries);

        document.Attachments.Remove(document.Attachments.Should().ContainSingle().Which);

        document.Annotations.Should().BeEmpty();
        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))).Should().Equal("P");
        Tree(document).Find(1).Should().BeNull();
        Tree(document).Find(2).Should().BeNull();
        Files(Rewritten(document, mode)).Should().Be(0);
    }

    [Fact]
    public void An_element_that_holds_more_than_the_pin_removed_keeps_the_rest()
    {
        using var document = Open(
            static file => Pinned(file).WithObject(52, PinElement.Replace("/K [", "/K [0 ", StringComparison.Ordinal)), page: "/Annots [44 0 R 45 0 R 47 0 R]", entries: PinEntries);

        document.Attachments.Remove(document.Attachments.Single());

        Get(document, 52).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsInteger()).Should().Equal(0);
        document.Annotations.Should().ContainSingle("the window of another annotation stays").Which.Id.Should().Be(new PdfObjectId(47, 0));
        Files(Rewritten(document, PdfSaveMode.FullRewrite)).Should().Be(0);
    }

    [Theory]
    [InlineData("/Annots [44 0 R 45 0 R]", 2)]
    [InlineData("/Annots [45 0 R]", 1)]
    public void What_another_page_lists_of_a_pin_removed_stays_in_the_structure(string other, int left)
    {
        using var document = Open(
            static file => Pinned(file).WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [52 0 R] >>").WithObject(52, PinElement), pages: ["/Annots [44 0 R 45 0 R]", other], entries: PinEntries);

        document.Attachments.Remove(document.Attachments.Single());

        Get(document, 52).GetArray(PdfName.Get("K"))!.Count.Should().Be(left);
        document.Attachments.Should().HaveCount(left - 1);
        document.Annotations.Should().HaveCount(left, "a pin another page shows keeps its window there");
    }

    [Fact]
    public void The_element_the_document_had_of_a_pin_removed_leaves_with_what_held_it_alone()
    {
        using var document = Open(
            static file => Pinned(file)
                .WithObject(44, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 9 9] /FS 48 0 R /StructParent 1 >>")
                .WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [0 52 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /Sect /P 51 0 R /K [53 0 R] >>")
                .WithObject(53, "<< /Type /StructElem /S /Annot /P 52 0 R /K << /Type /OBJR /Obj 44 0 R >> >>"),
            page: "/Annots [44 0 R]",
            entries: "0 [51 0 R] 1 53 0 R");

        document.Attachments.Remove(document.Attachments.Single());

        Get(document, 51).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsInteger()).Should().Equal(0);
    }

    [Fact]
    public void What_only_seems_to_be_the_window_of_a_pin_removed_stays()
    {
        using var document = Open(
            static file => Pinned(file)
                .WithObject(44, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 9 9] /FS 48 0 R /StructParent 1 /Popup 47 0 R >>")
                .WithObject(45, "<< /Type /Annot /Subtype /Text /Rect [0 0 9 9] /Parent 44 0 R /StructParent 2 >>")
                .WithObject(52, PinElement.Replace("/K [", "/K [<< /Type /OBJR /Obj 47 0 R >> ", StringComparison.Ordinal)),
            page: "/Annots [44 0 R 45 0 R]",
            entries: PinEntries);

        document.Attachments.Remove(document.Attachments.Single());

        document.Annotations.Should().ContainSingle().Which.Id.Should().Be(new PdfObjectId(45, 0));
        Get(document, 52).GetArray(PdfName.Get("K"))!.Select(static kid => ((PdfReference)kid.AsDictionary()!.GetRaw(PdfName.Get("Obj"))!).Id.Number).Should().Equal(47, 45);
    }

    [Fact]
    public void A_window_the_caller_gave_a_pin_leaves_with_the_element_it_has_of_its_own()
    {
        using var document = Open(
            static file => file.WithObject(45, "null")
                .WithObject(51, "<< /Type /StructElem /S /P /P 50 0 R /K [0 52 0 R] >>")
                .WithObject(52, "<< /Type /StructElem /S /Annot /P 51 0 R /K << /Type /OBJR /Obj 45 0 R >> >>"),
            entries: "0 [51 0 R]");
        var pinned = document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));
        var window = new PdfDictionary(3);
        window.Set(PdfName.Subtype, PdfName.Get("Popup"));
        window.Set(PdfName.Parent, document.ReferenceTo(pinned.Annotation!.Value));
        document.SetObject(new PdfObjectId(45, 0), window);
        var page = document.Pages[(PdfPageIndex)0];
        var listed = page.Dictionary.Clone();
        listed.GetArray(PdfName.Annots)!.Add(document.ReferenceTo(new PdfObjectId(45, 0)));
        document.SetObject(page.Id!.Value, listed);

        document.Attachments.Remove(document.Attachments.Single());

        document.Annotations.Should().BeEmpty();
        Get(document, 51).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsInteger()).Should().Equal(0);
        Files(Rewritten(document, PdfSaveMode.FullRewrite)).Should().Be(0);
    }

    [Fact]
    public void A_pin_removed_that_names_the_key_of_its_page_leaves_the_page_s()
    {
        using var document = Open(
            static file => Pinned(file)
                .WithObject(44, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 9 9] /FS 48 0 R /StructParent 0 >>")
                .WithObject(52, PinElement),
            page: "/StructParents 0 /Annots [44 0 R 45 0 R]",
            entries: PinEntries);

        document.Attachments.Remove(document.Attachments.Single());

        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))).Should().Equal((string?)null);
        Tree(document).Find(0).Should().BeOfType<PdfArray>("what the page's content is of");
    }

    [Fact]
    public void A_pin_whose_element_the_caller_changed_leaves_the_structure()
    {
        using var document = Open(static file => file.WithObject(51, "<< /Type /StructElem /S /P /P 50 0 R /K 0 >>"), entries: "0 [51 0 R]");
        var pinned = document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));
        var element = ((PdfReference)Get(document, 51).GetArray(PdfName.Get("K"))![1]).Target();
        var changed = Get(document, element).Clone();
        changed.GetArray(PdfName.Get("K"))!.Add(PdfInteger.Create(3));
        document.SetObject(element, changed);

        document.Attachments.Remove(pinned);

        Get(document, element).GetArray(PdfName.Get("K"))!.Select(static kid => kid.AsInteger()).Should().Equal(3);
        Files(Rewritten(document, PdfSaveMode.FullRewrite)).Should().Be(0);
    }

    [Fact]
    public void A_removal_whose_structure_is_more_than_may_be_read_changes_nothing()
    {
        var kids = string.Join(' ', Enumerable.Range(100, 200).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        using var document = Open(
            file =>
            {
                _ = Pinned(file).WithObject(51, $"<< /Type /StructElem /S /Sect /P 50 0 R /K [52 0 R {kids}] >>").WithObject(52, PinElement)
                    .WithObject(70, $"[{string.Join(' ', Enumerable.Repeat("7", 5_000))}]");

                for (var number = 100; number < 300; number++)
                {
                    _ = file.WithObject(number, "<< /Type /StructElem /S /P /P 51 0 R /K 70 0 R >>");
                }
            },
            page: "/Annots [44 0 R 45 0 R]",
            entries: PinEntries,
            options: PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1 << 20 } });
        var remove = () => document.Attachments.Remove(document.Attachments.Single());

        remove.Should().Throw<PdfLimitExceededException>().WithMessage("*structure*");

        document.Attachments.Should().ContainSingle();
        document.Annotations.Should().HaveCount(2);
        Get(document, 52).GetArray(PdfName.Get("K"))!.Count.Should().Be(2);
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_pin_of_an_earlier_save_leaves_a_real_document_with_its_file(PdfSaveMode mode)
    {
        using var document = (PdfDocument)new PdfReader().Open(Corpus.PathOf("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf"));
        _ = document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])));
        var (pinned, _) = OverlaidDocument.Save(document, mode);

        using (pinned)
        {
            Files(pinned).Should().Be(1);
            pinned.Attachments.Remove(pinned.Attachments.Single());
            Files(Rewritten(pinned, mode)).Should().Be(0);
        }
    }

    [Theory]
    [InlineData(1_023, true)]
    [InlineData(1_024, false)]
    public void What_a_page_names_that_is_nothing_is_passed_over_up_to_a_bound(int lost, bool isFound)
    {
        using var document = Open(
            file => file.WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R] >>").WithObject(52, "<< /Type /StructElem /S /Sect /P 51 0 R /K 0 >>").WithObject(53, "<< /Type /StructElem /S /Sect /P 51 0 R /K 1 >>"),
            entries: $"0 [52 0 R {string.Join(' ', Enumerable.Repeat("99 0 R", lost))}]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        (Get(document, 52).GetArray(PdfName.Get("K"))?.Count == 2).Should().Be(isFound);
    }

    [Theory]
    [InlineData(512, true)]
    [InlineData(513, false)]
    public void The_root_is_reached_through_as_many_elements_as_a_bound(int depth, bool isFound)
    {
        using var document = Open(
            file =>
            {
                _ = file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [0] >>");

                for (var at = 0; at < depth; at++)
                {
                    _ = file.WithObject(1_000 + at, $"<< /Type /StructElem /S /{(at == 0 ? "Sect" : "H1")} /P {(at == 0 ? 50 : 999 + at)} 0 R /K {(at == depth - 1 ? "0" : $"{1_001 + at} 0 R")} >>");
                }
            },
            kids: "[1000 0 R 51 0 R]", entries: $"0 [{999 + depth} 0 R]");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        (Get(document, 1_000).GetArray(PdfName.Get("K"))?.Count == 2).Should().Be(isFound);
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void A_type_is_followed_through_as_many_others_as_a_bound(int mapped, bool isHeld)
    {
        using var document = Open(
            file => file.WithObject(51, Section).WithObject(52, "<< /Type /StructElem /S /T0 /P 51 0 R /K 0 >>").WithObject(53, "<< /Type /StructElem /S /T0 /P 51 0 R /K 1 >>"),
            root: $"/RoleMap << {string.Join(' ', Enumerable.Range(0, mapped).Select(at => $"/T{at} /{(at == mapped - 1 ? "P" : $"T{at + 1}")}"))} >>");

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        (Get(document, 53).GetArray(PdfName.Get("K"))?.Count == 2).Should().Be(isHeld);
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void An_element_of_another_page_is_passed_over_where_what_it_holds_is_little_enough_to_read(int content, bool isPassed)
    {
        using var document = Open(
            file => file.WithObject(51, "<< /Type /StructElem /S /Document /P 50 0 R /K [52 0 R 53 0 R] >>").WithObject(52, "<< /Type /StructElem /S /Sect /P 51 0 R /K 0 >>")
                .WithObject(53, $"<< /Type /StructElem /S /Sect /P 51 0 R /Pg 98 0 R /K [{string.Join(' ', Enumerable.Range(0, content))}] >>"));

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        (Get(document, 53).GetArray(PdfName.Get("K"))!.Count == content).Should().Be(isPassed);
    }

    [Theory]
    [InlineData("", "2147483645 1", 2_147_483_646)]
    [InlineData("", "2147483646 1", -1)]
    [InlineData("/ParentTreeNextKey 2147483645", "4 1", 2_147_483_645)]
    [InlineData("/ParentTreeNextKey 2147483646", "4 1", 5)]
    public void The_largest_key_there_is_is_given_and_none_past_it(string root, string entries, long key)
    {
        using var document = Open(static _ => { }, root, kids: "[]", entries: entries);
        var add = () => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        if (key < 0)
        {
            add.Should().Throw<InvalidOperationException>().WithMessage("*largest keys there are*");
            return;
        }

        KeyOf(document, add()).Should().Be(key);
    }

    [Theory]
    [InlineData(1_073_741_823, 1_073_741_824)]
    [InlineData(1_073_741_824, 5)]
    public void A_key_a_page_asks_for_counts_up_to_what_a_tool_writes(long asked, long key)
    {
        using var document = Open(static _ => { }, page: $"/StructParents {asked}", kids: "[]", entries: "4 1");

        KeyOf(document, Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line))).Should().Be(key);
    }

    [Fact]
    public void A_catalog_that_is_the_parent_tree_too_is_refused()
    {
        using var document = Open(static _ => { }, kids: "[]", tree: "1 0 R");

        FluentActions.Invoking(() => Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line))).Should().Throw<InvalidOperationException>().WithMessage("*catalog*no place there.");
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void A_key_the_tree_lacks_is_looked_for_once()
    {
        const int Nodes = 20_000;
        using var document = Open(
            file => file.WithObject(61, "<<>>"), page: "/StructParents 7", kids: "[]", tree: $"<< /Kids [{string.Join(' ', Enumerable.Repeat("61 0 R", Nodes))} << /Nums [1 1] >>] >>");
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var before = GC.GetAllocatedBytesForCurrentThread();
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        // The kids are copied as they are, by the root written again; a look through them makes a node of each, of some 60 bytes.
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(40 * Nodes);
    }

    [Fact]
    public void The_annotations_already_after_an_element_are_read_once_however_many_are_put()
    {
        const int Before = 1_000;
        using var document = Open(
            file =>
            {
                _ = file.WithObject(51, $"<< /Type /StructElem /S /Sect /P 50 0 R /K [53 0 R {string.Join(' ', Enumerable.Range(100, Before).Select(number => $"{number} 0 R"))}] >>")
                    .WithObject(53, "<< /Type /StructElem /S /H1 /P 51 0 R /K 0 >>");

                for (var number = 100; number < 100 + Before; number++)
                {
                    _ = file.WithObject(number, $"<< /Type /StructElem /S /Annot /P 51 0 R /Pg 10 0 R /T ({new string('t', 1_000)}) /K [<< /Type /OBJR /Obj 99 0 R >>] >>");
                }
            },
            entries: "0 [53 0 R]", options: new PdfReaderOptions { ObjectCacheCapacity = 0 });
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var at = 0; at < 20; at++)
        {
            _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(10_000_000, "those there before take 1 MB to read, and would be read 20 times");
    }

    [Fact]
    public void Pages_moved_since_the_last_annotation_was_put_have_the_order_they_have_now()
    {
        using var document = Open(
            file => file.WithObject(51, "<< /Type /StructElem /S /Sect /P 50 0 R /K [53 0 R] >>").WithObject(53, "<< /Type /StructElem /S /H1 /P 51 0 R /K 0 >>"),
            pages: ["/StructParents 0", "/StructParents 1"], entries: "0 [53 0 R] 1 [53 0 R]");
        var first = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var second = Annotator.Add(document, (PdfPageIndex)1, PdfHighlight.Over(Line));

        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        var third = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));

        HeldBy(Get(document, 51).GetArray(PdfName.Get("K"))!).Should().Equal(third.Id!.Value, first.Id!.Value, second.Id!.Value);
    }

    // Lists of annotations no page keeps in memory, read in turn by five times as many pages: as objects each page lists again, or as
    // annotations each list names again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_keys_of_annotations_many_pages_list_are_read_once(bool isListShared)
    {
        const int Pages = 2_500;
        const int Lists = 500;
        var held = string.Concat(Enumerable.Repeat("<< /StructParent 9 >>", 100));
        using var document = Open(
            file =>
            {
                for (var at = 0; at < Lists; at++)
                {
                    _ = isListShared ? file.WithObject(100_000 + at, $"[{held}]") : file.WithObject(100_000 + at, $"<< /Subtype /Text /StructParent 9 /X [{held}] >>");
                }
            },
            pages: [.. Enumerable.Range(0, Pages).Select(page => page is 4 or 5 ? "" : isListShared ? $"/Annots {100_000 + (page % Lists)} 0 R" : $"/Annots [{100_000 + (page % Lists)} 0 R]")],
            kids: "[]", options: new PdfReaderOptions { ObjectCacheCapacity = 0 });
        _ = document.Pages.Count;
        var before = GC.GetAllocatedBytesForCurrentThread();

        new StructuredPages(document).LargestKey.Should().Be(9);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(40_000_000, "the lists take 16 MB, and would be read five times");
    }

    [Fact]
    public void What_a_pin_undone_was_put_after_is_where_the_next_annotation_goes()
    {
        // The parent tree has a leaf to split, whose second half is the object the pin has no number left for.
        using var document = Open(
            file => file.WithObject(51, Section).WithObject(52, "<< /Type /StructElem /S /H1 /P 51 0 R /K 0 >>").WithObject(53, "<< /Type /StructElem /S /P /P 51 0 R /K 1 >>"),
            entries: $"0 [52 0 R] {string.Join(' ', Enumerable.Range(1, 63).Select(key => $"{key} 53 0 R"))}");
        document.SetObject(new PdfObjectId(int.MaxValue - 5), PdfNull.Instance);
        FluentActions.Invoking(() => document.Attachments.Add((PdfPageIndex)0, Line, new PdfAttachmentSpec("a.txt", static () => new MemoryStream([1])))).Should().Throw<InvalidOperationException>();

        _ = Annotator.Add(document, (PdfPageIndex)0, PdfLink.In(Line, PdfLinkTarget.ToUri("https://example.com/")));

        Kinds(Get(document, 51).GetArray(PdfName.Get("K"))).Should().Equal("H1", "Link", "P");
    }

    [Fact]
    public void Keys_asked_for_while_the_document_had_no_structure_are_known_once_it_has_one_again()
    {
        using var document = Open(static _ => { }, kids: "[]", entries: "1 1");
        var catalog = document.Catalog!.Clone();
        document.SetObject(new PdfObjectId(1, 0), catalog);
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        var root = catalog.GetRaw(PdfName.StructTreeRoot)!;

        // Changed in place, which no edit tells of.
        _ = catalog.Remove(PdfName.StructTreeRoot);
        var page = Get(document, 10).Clone();
        page.Set(PdfName.Get("StructParents"), PdfInteger.Create(500));
        document.SetObject(new PdfObjectId(10, 0), page);
        _ = Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line));
        catalog.Set(PdfName.StructTreeRoot, root);

        KeyOf(document, Annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(Line))).Should().Be(501);
    }

    /// <summary>The element of the pin <see cref="Pinned"/> writes, and of its window.</summary>
    private const string PinElement = "<< /Type /StructElem /S /Annot /P 51 0 R /Pg 10 0 R /K [<< /Type /OBJR /Obj 44 0 R >> << /Type /OBJR /Obj 45 0 R >>] >>";

    private const string PinEntries = "0 [53 0 R] 1 52 0 R 2 52 0 R";

    /// <summary>Writes a section, a pinned file, 44, its window, 45, and that of another annotation, 47.</summary>
    private static TestPdfBuilder Pinned(TestPdfBuilder file) => file
        .WithObject(44, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 9 9] /FS 48 0 R /StructParent 1 /Popup 45 0 R >>")
        .WithObject(45, "<< /Type /Annot /Subtype /Popup /Rect [0 0 9 9] /Parent 44 0 R /StructParent 2 >>")
        .WithObject(46, "[44 0 R 45 0 R]")
        .WithObject(47, "<< /Type /Annot /Subtype /Popup /Rect [0 0 9 9] /Parent 99 0 R >>")
        .WithObject(48, "<< /Type /Filespec /F (a.txt) /EF << /F 49 0 R >> >>")
        .Stream(49, "/Type /EmbeddedFile", "secret")
        .WithObject(51, Section);

    /// <summary>Saves the document, and gives what a full rewrite of that leaves: what an incremental update no longer names is still in its bytes.</summary>
    private static PdfDocument Rewritten(PdfDocument document, PdfSaveMode mode)
    {
        var (saved, _) = OverlaidDocument.Save(document, mode);

        if (mode == PdfSaveMode.FullRewrite)
        {
            return saved;
        }

        using (saved)
        {
            return OverlaidDocument.Save(saved, PdfSaveMode.FullRewrite).Item1;
        }
    }

    /// <summary>Counts the files whose bytes a document holds, listed or not.</summary>
    private static int Files(PdfDocument document) => Enumerable.Range(1, 5_000).Count(
        number => document.GetObject(new PdfObjectId(number, 0)) is PdfStream stream && stream.Dictionary.GetName(PdfName.Type)?.Value == "EmbeddedFile");

    private static List<string?> Kinds(PdfArray? kids) => [.. kids!.Select(kid => kid.AsDictionary()?.GetName(PdfName.Get("S"))?.Value)];

    private static List<PdfObjectId> HeldBy(PdfArray kids) =>
        [.. kids.Select(kid => kid.AsDictionary()?.GetArray(PdfName.Get("K"))?[0].AsDictionary()?.GetRaw(PdfName.Get("Obj"))).OfType<PdfReference>().Select(reference => reference.Target())];

    private static long KeyOf(PdfDocument document, PdfAnnotation annotation) => Dictionary(document, annotation).GetRaw(PdfName.Get("StructParent")).AsInteger()!.Value;

    private static PdfDictionary Dictionary(PdfDocument document, PdfAnnotation annotation) => (PdfDictionary)document.GetObject(annotation.Id!.Value);

    private static PdfDictionary Get(PdfDocument document, int number) => Get(document, new PdfObjectId(number, 0));

    private static PdfDictionary Get(PdfDocument document, PdfObjectId id) => (PdfDictionary)document.GetObject(id);

    private static PdfDictionary Root(PdfDocument document) => document.Catalog.GetDictionary(PdfName.StructTreeRoot)!;

    private static ParentTree Tree(PdfDocument document) => new(document, Root(document).GetRaw(PdfName.Get("ParentTree")));

    private static PdfDocument Open(
        Action<TestPdfBuilder> elements, string root = "", string page = "/StructParents 0", string kids = "[51 0 R]", string entries = "0 [52 0 R 53 0 R]", string? tree = null, string version = "1.7",
        string[]? pages = null, PdfReaderOptions? options = null) =>
        (PdfDocument)new PdfReader(options ?? PdfReaderOptions.Default).Open(Declaring(version, ImposedDocument.Of(pages ?? [page], "/StructTreeRoot 50 0 R", file =>
        {
            _ = file
                .WithObject(50, string.Create(CultureInfo.InvariantCulture, $"<< /Type /StructTreeRoot /K {kids} /ParentTree {tree ?? $"<< /Nums [{entries}] >>"} {root} >>"))
                .WithObject(60, $"<< /Nums [{entries}] >>");
            elements(file);
        })));

    private static byte[] Declaring(string version, byte[] file)
    {
        System.Text.Encoding.ASCII.GetBytes($"%PDF-{version}").CopyTo(file, 0);
        return file;
    }
}
