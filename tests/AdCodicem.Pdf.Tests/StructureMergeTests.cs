using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's ninth slice: the logical structure of the parts of a document made of several — a <c>Document</c> element over a
/// <c>Part</c> for each tagged part, the parent tree's keys given anew, role map, class map and identifiers renamed where
/// they collide, each part's language kept, what lay only on pages left out pruned, untagged parts reported, and the policy
/// that drops it all.
/// </summary>
public partial class StructureMergeTests
{
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName NS = PdfName.Get("NS");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName StructParent = PdfName.Get("StructParent");

    [Fact]
    public void A_part_s_title_is_its_Part_element_s_title()
    {
        using var first = Tagged("en");
        using var second = Tagged("en");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0, 1], "Contract"), new(second, [0, 1], string.Empty));

        using (merged)
        {
            var parts = Resolve(Root(merged).GetRaw(K)).GetArray(K)!;
            ((PdfDictionary)parts.Resolved(0)).GetText(PdfName.Get("T")).Should().Be("Contract");
            ((PdfDictionary)parts.Resolved(1)).ContainsKey(PdfName.Get("T")).Should().BeFalse("an empty title is none");
        }
    }

    [Fact]
    public void An_assembled_part_s_title_names_its_Part_element()
    {
        using var first = Tagged("en");
        using var second = Tagged("en");
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze(
        [
            PdfAssemblyPart.FromDocument(first, new PdfAssemblyPartOptions { Title = "Contract" }),
            PdfAssemblyPart.FromDocument(second),
        ]);
        var output = new MemoryStream();
        _ = assembler.Write(plan, output);

        using var merged = new PdfReader().Open(output.ToArray());
        var parts = Resolve(Root(merged).GetRaw(K)).GetArray(K)!;
        ((PdfDictionary)parts.Resolved(0)).GetText(PdfName.Get("T")).Should().Be("Contract");
        ((PdfDictionary)parts.Resolved(1)).ContainsKey(PdfName.Get("T")).Should().BeFalse();
    }

    [Fact]
    public void Each_tagged_part_goes_under_a_Part_element_of_one_Document_element()
    {
        using var first = Tagged("en");
        using var second = Tagged("en");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            var root = Root(merged);
            var document = Resolve(root.GetRaw(K));
            document.GetName(S)!.Value.Should().Be("Document");
            Ref(document.GetRaw(P)).Should().Be(RootId(merged));
            var parts = document.GetArray(K)!;
            parts.Count.Should().Be(2);

            for (var p = 0; p < 2; p++)
            {
                var part = (PdfDictionary)parts.Resolved(p);
                part.GetName(S)!.Value.Should().Be("Part");
                part.ContainsKey(PdfName.Lang).Should().BeFalse("the part's language is the document's");
                var own = (PdfDictionary)part.GetArray(K)!.Resolved(0);
                own.GetName(S)!.Value.Should().Be("Document", "the part's own top-level element is kept as it is");
                Ref(own.GetRaw(P)).Should().Be(((PdfReference)parts[p]).Id);

                for (var i = 0; i < 2; i++)
                {
                    var paragraph = (PdfDictionary)own.GetArray(K)!.Resolved(i);
                    Ref(paragraph.GetRaw(Pg)).Should().Be(merged.Pages[(PdfPageIndex)((2 * p) + i)].Id!.Value);
                    Ref(paragraph.GetRaw(P)).Should().Be(((PdfReference)part.GetArray(K)![0]).Id);
                }
            }

            root.GetInteger(PdfName.Get("ParentTreeNextKey")).Should().Be(4);
            merged.Catalog!.GetDictionary(PdfName.MarkInfo)!.GetBoolean(PdfName.Get("Marked"), false).Should().BeTrue();
            merged.Catalog.GetText(PdfName.Lang).Should().Be("en");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfStructurePolicy.Nest)]
    [InlineData(PdfStructurePolicy.Keep)]
    public void The_elements_a_merge_adds_to_a_document_in_PDF_2_0_are_in_that_version_s_namespace(PdfStructurePolicy policy)
    {
        using var first = new PdfReader().Open(PdfUA2Document.Build());
        using var second = new PdfReader().Open(PdfUA2Document.Build());

        var (result, merged) = Merge(policy, new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            merged.Version.ToString().Should().Be("2.0");
            var root = Root(merged);
            var document = Resolve(root.GetRaw(K));
            document.GetName(S)!.Value.Should().Be("Document");
            var space = Ref(document.GetRaw(NS));
            merged.GetObject(space).Should().BeOfType<PdfDictionary>().Which.Should().Match<PdfDictionary>(
                named => named.GetName(PdfName.Type)!.Value == "Namespace" && named.GetText(NS) == "http://iso.org/pdf2/ssn");
            root.GetArray(PdfName.Get("Namespaces"))!.Select(Ref).Should().HaveCount(3, "one is each part's own").And.OnlyHaveUniqueItems().And.Contain(space);
            var kids = document.GetArray(K)!;
            kids.Count.Should().Be(2);

            for (var p = 0; p < kids.Count; p++)
            {
                var kid = (PdfDictionary)kids.Resolved(p);
                kid.GetName(S)!.Value.Should().Be(policy == PdfStructurePolicy.Nest ? "Part" : "Document");
                (Ref(kid.GetRaw(NS)) == space).Should().Be(policy == PdfStructurePolicy.Nest, "a part's own element keeps the namespace it names");
            }
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfOutputVersion.Pdf17)]
    [InlineData(PdfOutputVersion.Pdf20)]
    public void The_elements_a_merge_adds_name_a_namespace_only_where_the_version_written_has_them(PdfOutputVersion version)
    {
        using var first = Tagged("en");
        using var second = Tagged("en");
        var output = new MemoryStream();

        _ = PageAssemblyWriter.Write([new(first, [0, 1]), new(second, [0, 1])], output, new PdfSaveOptions { Version = version }, default, new AssemblySettings());

        using var merged = new PdfReader().Open(output.ToArray());
        var root = Root(merged);
        var document = Resolve(root.GetRaw(K));
        var named = version == PdfOutputVersion.Pdf20;
        document.ContainsKey(NS).Should().Be(named);
        ((PdfDictionary)document.GetArray(K)!.Resolved(0)).ContainsKey(NS).Should().Be(named);
        root.ContainsKey(PdfName.Get("Namespaces")).Should().Be(named);
    }

    [Fact]
    public void Every_page_finds_its_elements_through_its_new_key_in_the_parent_tree()
    {
        using var first = Tagged("en");
        using var second = Tagged("en");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [1, 0]), new(second, [0]));

        using (merged)
        {
            var keys = new List<long>();
            var entries = ParentTreeEntries(merged);

            for (var i = 0; i < merged.Pages.Count; i++)
            {
                var page = merged.Pages[(PdfPageIndex)i];
                var key = page.Dictionary.GetInteger(StructParents)!.Value;
                keys.Add(key);
                var elements = (PdfArray)entries[key].Resolve()!;
                var element = (PdfDictionary)elements.Resolved(0);
                Ref(element.GetRaw(Pg)).Should().Be(page.Id!.Value, "the element the page's marked content 0 belongs to names the page");
            }

            keys.Should().OnlyHaveUniqueItems();
            keys.Should().BeEquivalentTo([0L, 1L, 2L], "keys are given in the order the copy meets them, one run across the volume");
        }
    }

    [Fact]
    public void Keep_puts_each_part_s_top_level_elements_directly_under_the_Document_element()
    {
        using var first = Tagged("en");
        using var second = Tagged("de-DE");

        var (_, merged) = Merge(PdfStructurePolicy.Keep, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var document = Resolve(Root(merged).GetRaw(K));
            var tops = document.GetArray(K)!;
            tops.Count.Should().Be(2);
            ((PdfDictionary)tops.Resolved(0)).GetName(S)!.Value.Should().Be("Document");
            ((PdfDictionary)tops.Resolved(0)).ContainsKey(PdfName.Lang).Should().BeFalse();
            ((PdfDictionary)tops.Resolved(1)).GetText(PdfName.Lang).Should().Be("de-DE", "the second part's language differs");
            Ref(((PdfDictionary)tops.Resolved(1)).GetRaw(P)).Should().Be(((PdfReference)Root(merged).GetRaw(K)!).Id);
        }
    }

    [Fact]
    public void A_part_whose_language_differs_gives_it_to_its_Part_element()
    {
        using var first = Tagged("en");
        using var second = Tagged("de-DE");
        using var third = Tagged(null);

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]), new(third, [0]), new(first, [1]));

        using (merged)
        {
            var parts = Resolve(Root(merged).GetRaw(K)).GetArray(K)!;
            ((PdfDictionary)parts.Resolved(0)).ContainsKey(PdfName.Lang).Should().BeFalse();
            ((PdfDictionary)parts.Resolved(1)).GetText(PdfName.Lang).Should().Be("de-DE");
            ((PdfDictionary)parts.Resolved(2)).GetText(PdfName.Lang).Should().BeEmpty("a part with no language is one of unknown language, not the base's");
            ((PdfDictionary)parts.Resolved(3)).ContainsKey(PdfName.Lang).Should().BeFalse();
        }
    }

    [Fact]
    public void Pages_extracted_from_one_document_keep_its_structure_s_shape()
    {
        using var document = Tagged("en");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)1]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var top = Top(extracted);
        top.GetName(S)!.Value.Should().Be("Document", "no Document element is added over the source's own");
        Ref(top.GetRaw(P)).Should().Be(RootId(extracted));
        var kept = top.GetArray(K)!;
        kept.Count.Should().Be(1, "the paragraph on the page left out is pruned");
        Ref(((PdfDictionary)kept.Resolved(0)).GetRaw(Pg)).Should().Be(extracted.Pages[(PdfPageIndex)0].Id!.Value);
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StructurePruned);
        result.Report.Entries[0].Message.Should().StartWith("1 structure element(s) and 1 content item(s)");
    }

    [Fact]
    public void An_element_keeps_only_its_content_on_the_pages_the_part_gives()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [9 0 R 10 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 /Annots [11 0 R] >>",
            "<< /Type /StructTreeRoot /K [6 0 R 8 0 R 12 0 R] /ParentTree 7 0 R >>",
            "<< /Type /StructElem /S /Sect /P 5 0 R /Pg 3 0 R /K [0 << /Type /MCR /Pg 4 0 R /MCID 0 >> << /Type /OBJR /Obj 11 0 R >> << /Type /OBJR /Obj 9 0 R >> 1] >>",
            "<< /Nums [0 [6 0 R 6 0 R] 1 [6 0 R] 2 6 0 R 3 6 0 R 4 8 0 R] >>",
            "<< /Type /StructElem /S /Link /P 5 0 R /K << /Type /OBJR /Obj 10 0 R /Pg 3 0 R >> /Ref [6 0 R 12 0 R] >>",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 3 0 R /StructParent 2 >>",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 3 0 R /StructParent 4 >>",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 4 0 R /StructParent 3 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 0 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var tops = Root(extracted).GetArray(K)!;
        tops.Count.Should().Be(2);
        var section = (PdfDictionary)tops.Resolved(0);
        var kids = section.GetArray(K)!;
        kids.Count.Should().Be(3, "the marked content and the annotation on the page left out are taken out");
        kids[0].Should().Be(PdfInteger.Create(0));
        ((PdfDictionary)kids.Resolved(1)).GetName(PdfName.Type)!.Value.Should().Be("OBJR");
        kids[2].Should().Be(PdfInteger.Create(1));
        var link = (PdfDictionary)tops.Resolved(1);
        link.GetArray(PdfName.Get("Ref"))!.Count.Should().Be(1, "the element referred to that lay on the page left out is pruned");
        var annotation = (PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        var entries = ParentTreeEntries(extracted);
        Ref(entries[annotation.GetInteger(StructParent)!.Value]).Should().Be(((PdfReference)tops[0]).Id);
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().StartWith("1 structure element(s) and 3 content item(s)");
    }

    [Fact]
    public void An_element_whose_content_is_all_on_pages_left_out_is_pruned_with_its_parents_that_hold_nothing_else()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K [6 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Table /P 5 0 R /K [7 0 R] >>",
            "<< /Type /StructElem /S /TR /P 6 0 R /K [8 0 R] >>",
            "<< /Type /StructElem /S /TD /P 7 0 R /Pg 4 0 R /K 0 >>",
            "<< /Type /StructElem /S /Artifact /P 5 0 R /Pg 4 0 R >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).ContainsKey(K).Should().BeFalse("every element lay on the page left out");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().StartWith("4 structure element(s) and 1 content item(s)");
    }

    [Fact]
    public void An_XObject_with_StructParents_reached_from_two_parts_is_copied_for_each_with_a_key_of_its_own()
    {
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Resources << /XObject << /X 4 0 R >> >> >>",
            string.Empty,
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [7 0 R]] >> >>",
            "<< /Type /StructElem /S /Sect /P 5 0 R /Pg 3 0 R /K [0 7 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K << /Type /MCR /MCID 0 /Stm 4 0 R >> >>");
        builder.Stream(4, "/Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParents 1", "/P <</MCID 0>> BDC EMC");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(document, [0]), new(document, [0]));

        using (merged)
        {
            var first = Form(merged, 0);
            var second = Form(merged, 1);
            first.Id.Should().NotBe(second.Id);
            var entries = ParentTreeEntries(merged);
            var firstFigure = ((PdfArray)entries[first.Key].Resolve()!)[0];
            var secondFigure = ((PdfArray)entries[second.Key].Resolve()!)[0];
            Ref(firstFigure).Should().NotBe(Ref(secondFigure), "each part's copy of the XObject belongs to that part's elements");
            var stm = ((PdfDictionary)((PdfDictionary)firstFigure.Resolve()!).GetRaw(K)!.Resolve()!).GetRaw(PdfName.Get("Stm"));
            Ref(stm).Should().Be(first.Id);
        }

        static (PdfObjectId Id, long Key) Form(PdfDocument merged, int page)
        {
            var reference = (PdfReference)merged.Pages[(PdfPageIndex)page].Resources!.GetDictionary(PdfName.XObject)!.GetRaw(PdfName.Get("X"))!;
            return (reference.Id, ((PdfStream)reference.Resolve()!).Dictionary.GetInteger(StructParents)!.Value);
        }
    }

    [Fact]
    public void A_type_mapped_otherwise_by_an_earlier_part_is_renamed_in_the_role_map_and_the_elements()
    {
        using var first = Tagged("en", "/RoleMap << /Heading1 /H1 /Body /P >>", "/Heading1");
        using var second = Tagged("en", "/RoleMap << /Heading1 /H2 /Body /P >>", "/Heading1");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var roleMap = Root(merged).GetDictionary(PdfName.Get("RoleMap"))!;
            roleMap.GetName(PdfName.Get("Heading1"))!.Value.Should().Be("H1");
            roleMap.GetName(PdfName.Get("Heading1_2"))!.Value.Should().Be("H2");
            roleMap.GetName(PdfName.Get("Body"))!.Value.Should().Be("P");
            roleMap.Count.Should().Be(3);
            Paragraph(merged, 0).GetName(S)!.Value.Should().Be("Heading1");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Heading1_2");
        }

        var renamed = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureTypeRenamed).Which;
        renamed.Message.Should().Contain("/Heading1 means another thing").And.Contain("/Heading1_2");
        renamed.Part.Should().Be(1);
    }

    [Fact]
    public void A_rename_that_changes_what_another_type_maps_to_renames_that_type_too()
    {
        using var first = Tagged("en", "/RoleMap << /Quote2 /Inner /Inner /P >>", "/Quote2");
        using var second = Tagged("en", "/RoleMap << /Quote2 /Inner /Inner /Span >>", "/Quote2");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var roleMap = Root(merged).GetDictionary(PdfName.Get("RoleMap"))!;
            roleMap.GetName(PdfName.Get("Inner_2"))!.Value.Should().Be("Span");
            roleMap.GetName(PdfName.Get("Quote2_2"))!.Value.Should().Be("Inner_2");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Quote2_2");
        }

        result.Report.Count(PdfOperationCode.StructureTypeRenamed).Should().Be(2);
    }

    [Fact]
    public void A_type_used_as_it_is_by_one_part_and_mapped_by_another_is_renamed_where_its_meaning_would_change()
    {
        using var plain = Tagged("en", null, "/Callout");
        using var mapped = Tagged("en", "/RoleMap << /Callout /Note /P /Span >>", "/Callout");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(plain, [0]), new(mapped, [0]), new(plain, [1]));

        using (merged)
        {
            var roleMap = Root(merged).GetDictionary(PdfName.Get("RoleMap"))!;
            roleMap.ContainsKey(PdfName.Get("Callout")).Should().BeFalse("the first part means it as it is");
            roleMap.GetName(PdfName.Get("Callout_2"))!.Value.Should().Be("Note");
            roleMap.GetName(PdfName.Get("P_2"))!.Value.Should().Be("Span", "a standard type the part remaps is its own");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Callout_2");
            Paragraph(merged, 2).GetName(S)!.Value.Should().Be("Callout", "a part after a mapping means its custom type as it is");
        }

        result.Report.Count(PdfOperationCode.StructureTypeRenamed).Should().Be(2);
    }

    [Fact]
    public void A_role_map_that_loops_is_renamed_once_a_type()
    {
        using var first = Tagged("en", "/RoleMap << /A /P /B /P >>", "/A");
        using var second = Tagged("en", "/RoleMap << /A /B /B /A >>", "/A");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0, 1]), new(second, [0, 1]));

        using (merged)
        {
            var roleMap = Root(merged).GetDictionary(PdfName.Get("RoleMap"))!;
            roleMap.GetName(PdfName.Get("A_2"))!.Value.Should().Be("B_2");
            roleMap.GetName(PdfName.Get("B_2"))!.Value.Should().Be("A_2");
            Paragraph(merged, 2).GetName(S)!.Value.Should().Be("A_2");
        }

        result.Report.Count(PdfOperationCode.StructureTypeRenamed).Should().Be(2);
    }

    [Fact]
    public void A_standard_type_one_document_maps_keeps_its_name_when_its_pages_are_extracted()
    {
        using var document = Tagged("en", "/RoleMap << /P /Span >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0, (PdfPageIndex)1]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).GetDictionary(PdfName.Get("RoleMap"))!.GetName(PdfName.Get("P"))!.Value.Should().Be("Span", "no other part means it");
        Paragraph(extracted, 0).GetName(S)!.Value.Should().Be("P");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_class_defined_otherwise_by_an_earlier_part_is_renamed_and_an_equal_one_is_shared()
    {
        using var first = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 2 >> /Same << /O /Layout /Color [0 0 1] >> >>", "/P", "/C [/Box /Same]");
        using var second = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 3 >> /Same << /O /Layout /Color [0 0 1] >> >>", "/P", "/C [/Box 1 /Same]");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var classMap = Root(merged).GetDictionary(PdfName.Get("ClassMap"))!;
            classMap.Count.Should().Be(3);
            classMap.GetDictionary(PdfName.Get("Box_2"))!.GetInteger(PdfName.Get("Padding")).Should().Be(3);
            var classes = Paragraph(merged, 1).GetArray(PdfName.Get("C"))!;
            ((PdfName)classes[0]).Value.Should().Be("Box_2");
            classes[1].Should().Be(PdfInteger.Create(1), "a revision number stays");
            ((PdfName)classes[2]).Value.Should().Be("Same");
        }

        result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
    }

    [Fact]
    public void An_identifier_an_earlier_part_holds_is_renamed_in_the_ID_tree_and_in_the_headers_that_name_it()
    {
        using var first = Tagged("en", null, "/TH", "/ID (h1)");
        using var second = Tagged("en", null, "/TH", "/ID (h1) /A << /O /Table /Headers [(h1) (other)] >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0, 1]), new(second, [0]));

        using (merged)
        {
            Paragraph(merged, 0).GetRaw(PdfName.Get("ID")).AsText().Should().Be("h1");
            Paragraph(merged, 1).ContainsKey(PdfName.Get("ID")).Should().BeFalse("two elements of the first part hold it, and it names one");
            Paragraph(merged, 2).GetRaw(PdfName.Get("ID")).AsText().Should().Be("h1_2");
            var headers = Paragraph(merged, 2).GetDictionary(PdfName.Get("A"))!.GetArray(PdfName.Get("Headers"))!;
            headers.Select(header => header.AsText()).Should().Equal(["h1_2"], "the part's own h1 is renamed, and no element of it holds the other");
            var tree = Root(merged).GetDictionary(PdfName.Get("IDTree"))!.GetArray(PdfName.Names)!;
            Enumerable.Range(0, tree.Count / 2).Select(i => tree[2 * i].AsText()).Should().Equal("h1", "h1_2");
        }

        result.Report.Count(PdfOperationCode.StructureIdRenamed).Should().Be(1);
        result.Report.Count(PdfOperationCode.StructureRepaired).Should().Be(1);
    }

    [Fact]
    public void The_ID_tree_is_written_in_the_order_of_its_identifiers_text_whatever_order_the_parts_give_them()
    {
        // b in PDFDocEncoding, then a in UTF-16BE: by bytes b comes first, by text a does.
        using var first = Tagged("en", null, "/P", "/ID (b)");
        using var second = Tagged("en", null, "/P", "/ID <FEFF0061>");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var tree = Root(merged).GetDictionary(PdfName.Get("IDTree"))!.GetArray(PdfName.Names)!;
            Enumerable.Range(0, tree.Count / 2).Select(i => tree[2 * i].AsText()).Should().Equal("a", "b");
        }
    }

    [Fact]
    public void A_renamed_identifier_is_printed_cut_to_its_first_and_last_characters()
    {
        var identifier = new string('i', 100);
        using var first = Tagged("en", null, "/P", $"/ID ({identifier})");
        using var second = Tagged("en", null, "/P", $"/ID ({identifier})");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));
        merged.Dispose();

        var message = result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.StructureIdRenamed).Message;
        message.Should().Contain($"({new string('i', 48)}...{new string('i', 16)})").And.NotContain(new string('i', 49));
        message.Should().Contain($"({new string('i', 48)}...{new string('i', 14)}_2)", "the suffix shows");
    }

    [Fact]
    public void An_untagged_part_in_a_tagged_volume_is_reported_and_loses_its_keys_into_a_parent_tree()
    {
        using var tagged = Tagged("en");
        using var untagged = Open(
            "<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(tagged, [0, 1]), new(untagged, [0]));

        using (merged)
        {
            merged.Pages[(PdfPageIndex)2].Dictionary.ContainsKey(StructParents).Should().BeFalse();
            merged.Catalog!.GetDictionary(PdfName.MarkInfo)!.GetBoolean(PdfName.Get("Marked"), false).Should().BeTrue();
            Resolve(Root(merged).GetRaw(K)).GetArray(K)!.Count.Should().Be(1);
        }

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.UntaggedPart);
        result.Report.Entries[0].Part.Should().Be(1);
    }

    [Fact]
    public void A_volume_with_no_tagged_part_carries_no_mark_and_says_so()
    {
        using var untagged = Open(
            "<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked false >> /Lang (fr) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>");

        var output = new MemoryStream();
        var result = untagged.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Catalog!.ContainsKey(PdfName.MarkInfo).Should().BeFalse();
        extracted.Catalog.ContainsKey(PdfName.StructTreeRoot).Should().BeFalse();
        extracted.Catalog.GetText(PdfName.Lang).Should().Be("fr");
        extracted.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(StructParents).Should().BeFalse();
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.CatalogEntryDropped);
    }

    [Fact]
    public void Drop_leaves_the_structure_out_and_reports_each_tagged_part()
    {
        using var first = Tagged("en");
        using var second = Tagged("de-DE");

        var (result, merged) = Merge(PdfStructurePolicy.Drop, new(first, [0]), new(second, [1]));

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.StructTreeRoot).Should().BeFalse();
            merged.Catalog.ContainsKey(PdfName.MarkInfo).Should().BeFalse();
            merged.Catalog.GetText(PdfName.Lang).Should().Be("en", "the document's language is not the structure's");
            merged.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(StructParents).Should().BeFalse();
            merged.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(StructParents).Should().BeFalse();
        }

        result.Report.Entries.Select(entry => (entry.Code, entry.Part)).Should().Equal(
            (PdfOperationCode.StructureDropped, 0),
            (PdfOperationCode.StructureDropped, 1),
            (PdfOperationCode.CatalogEntryDropped, 1));
        result.Report.Entries[2].Message.Should().Contain("/Lang", "the second part's language had no element left to carry it");
    }

    [Fact]
    public void A_part_s_own_language_with_no_element_written_to_carry_it_is_reported_lost()
    {
        using var tagged = Tagged("en");
        using var untagged = Open(
            "<< /Type /Catalog /Pages 2 0 R /Lang (de) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var empty = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /Lang (fr) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot >>");
        using var carried = Tagged("de-DE");
        using var same = Tagged("EN");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(tagged, [0]), new(untagged, [0]), new(empty, [0]), new(carried, [0]), new(same, [0]));
        merged.Dispose();

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.CatalogEntryDropped).Select(entry => entry.Part).Should().Equal(1, 2);
    }

    [Fact]
    public void An_element_listed_twice_or_above_itself_is_written_once_and_reported()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K [5 0 R 6 0 R 4 0 R 0] >>",
            "<< /Type /StructElem /S /Sect /P 4 0 R /K [6 0 R 5 0 R (text)] >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var tops = Root(extracted).GetArray(K)!;
        tops.Count.Should().Be(2, "an element goes where it is listed first, its parent's kids listed before its own");
        var section = Top(extracted);
        section.GetName(S)!.Value.Should().Be("Sect");
        section.ContainsKey(K).Should().BeFalse("each of its kids is broken");
        Ref(Top(extracted, 1).GetRaw(P)).Should().Be(RootId(extracted));
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StructureRepaired);
        result.Report.Entries[0].Message.Should().Contain("listed 5 kid(s)");
    }

    [Fact]
    public void An_array_of_kids_met_again_gives_its_kids_once_under_the_element_that_names_it_first()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K [5 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Sect /K 6 0 R >>",
            "[<< /S /P /K 6 0 R >> << /S /Span /Pg 3 0 R /K 0 >>]",
            "<< /Type /StructElem /S /Div /K 6 0 R >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var section = Top(extracted);
        var kids = section.GetArray(K)!;
        kids.Count.Should().Be(2);
        var paragraph = (PdfDictionary)kids.Resolved(0);
        paragraph.ContainsKey(K).Should().BeFalse("the array that holds it is its parent's, met already");
        Ref(paragraph.GetRaw(P)).Should().Be(((PdfReference)Root(extracted).GetArray(K)![0]).Id);
        ((PdfDictionary)kids.Resolved(1)).GetRaw(K)!.AsInteger().Should().Be(0);
        Top(extracted, 1).ContainsKey(K).Should().BeFalse("the section took the array's kids first");
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StructureRepaired);
        result.Report.Entries[0].Message.Should().Contain("listed 2 kid(s), or arrays of kids");
    }

    [Fact]
    public void A_deep_chain_of_elements_written_in_arrays_of_kids_is_numbered_by_each_array()
    {
        const int depth = 20_000;
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /StructParents 0 >>");
        builder.WithObject(4, "<< /Type /StructTreeRoot /K 5 0 R >>");

        for (var i = 0; i < depth; i++)
        {
            var number = 5 + i;
            builder.WithObject(number, i < depth - 1 ? $"[<< /S /Div /K {number + 1} 0 R >>]" : "[<< /S /P /Pg 3 0 R /K 0 >>]");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        result.Report.Entries.Should().BeEmpty();
        using var extracted = new PdfReader().Open(output.ToArray());
        extracted.ObjectCount.Should().BeGreaterThan(depth);
    }

    [Fact]
    public void An_Info_that_names_a_structure_element_names_the_one_written()
    {
        using var document = new PdfReader().Open(Builder(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree 7 0 R >>",
            "<< /Type /StructElem /S /Document /P 4 0 R /K 6 0 R >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [6 0 R]] >>",
            "<< /Title (t) /Element 6 0 R >>").BuildClassic(rootNumber: 1, trailerEntries: "/Info 8 0 R"));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var info = extracted.Trailer.GetDictionary(PdfName.Info)!;
        Ref(info.GetRaw(PdfName.Get("Element"))).Should().Be(Ref(Top(extracted).GetRaw(K)));
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Content_on_a_page_the_tree_no_longer_holds_is_pruned_and_that_page_never_copied()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            "<< /Type /StructElem /S /Sect /K [6 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /P /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /Pg 8 0 R /K [<< /Type /MCR /Pg 8 0 R /MCID 0 >>] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 5 5] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Top(extracted).GetArray(K)!.Count.Should().Be(1);
        Enumerable.Range(1, extracted.ObjectCount - 1)
            .Count(number => extracted.GetObject(number) is PdfDictionary dictionary && dictionary.GetName(PdfName.Type) == PdfName.Page)
            .Should().Be(1);
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("1 structure element(s) and 1 content item(s)");
    }

    [Fact]
    public void Content_on_a_page_of_the_tree_that_names_no_type_lies_on_that_page()
    {
        // The page tree's second leaf names no type: a page all the same, and a part that leaves it out leaves out what lies on it.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 0 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        document.Pages.Count.Should().Be(2);
        Root(extracted).GetArray(K).Should().ContainSingle("the second paragraph lies on the page left out");
    }

    [Fact]
    public void A_header_no_element_of_the_part_that_lives_holds_is_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 8 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            "<< /Type /StructElem /S /Table /K [6 0 R 9 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /TH /ID (gone) /Pg 8 0 R /K 0 >>",
            "<< /Type /StructElem /S /TD /Pg 3 0 R /K 0 /A << /O /Table /Headers [(gone) (kept) (none) 1] >> >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructElem /S /TH /ID (kept) /Pg 3 0 R /K 1 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var cell = (PdfDictionary)Top(extracted).GetArray(K)!.Resolved(1);
        cell.GetName(S)!.Value.Should().Be("TD");
        var headers = cell.GetDictionary(PdfName.Get("A"))!.GetArray(PdfName.Get("Headers"))!;
        headers.Count.Should().Be(2);
        headers[0].AsText().Should().Be("kept");
        headers[1].AsInteger().Should().Be(1, "what names no identifier is no header the copy can bind elsewhere");
        result.Report.Count(PdfOperationCode.StructurePruned).Should().Be(1);
    }

    [Fact]
    public void An_element_written_directly_inside_another_is_given_an_object_of_its_own()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K << /S /Sect /K [<< /S /P /Pg 3 0 R /K 0 >> << /S /P /Pg 6 0 R /K 0 >> << /S /Div /K << /S /Span /Pg 3 0 R /K 1 >> >>] >> >>",
            string.Empty,
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var section = Top(extracted);
        section.GetName(S)!.Value.Should().Be("Sect");
        var kids = section.GetArray(K)!;
        kids.Count.Should().Be(2);
        kids.Should().AllBeOfType<PdfReference>();
        var span = Resolve(((PdfDictionary)kids.Resolved(1)).GetRaw(K));
        span.GetName(S)!.Value.Should().Be("Span");
        Ref(span.GetRaw(P)).Should().Be(((PdfReference)kids[1]).Id);
        result.Report.Count(PdfOperationCode.StructurePruned).Should().Be(1);
    }

    [Fact]
    public void A_deep_chain_of_elements_is_walked_without_recursion()
    {
        const int depth = 20_000;
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /StructParents 0 >>");
        builder.WithObject(4, "<< /Type /StructTreeRoot /K 5 0 R >>");

        for (var i = 0; i < depth; i++)
        {
            var number = 5 + i;
            builder.WithObject(number, i < depth - 1 ? $"<< /S /Div /K {number + 1} 0 R >>" : "<< /S /P /Pg 3 0 R /K 0 >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        result.Report.Entries.Should().BeEmpty();
        using var extracted = new PdfReader().Open(output.ToArray());
        extracted.ObjectCount.Should().BeGreaterThan(depth);
    }

    [Fact]
    public void The_first_array_of_a_key_the_parent_tree_names_twice_wins()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 7 >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [7 6 0 R 7 7 0 R] >> >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>",
            "[5 0 R]",
            "[4 0 R]");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var entries = ParentTreeEntries(extracted);
        entries.Should().ContainSingle();
        Ref(((PdfArray)entries[0].Resolve()!)[0]).Should().Be(Ref(Root(extracted).GetArray(K)![0]), "the first array of a key named twice wins");
    }

    [Fact]
    public void A_parent_tree_whose_kids_loop_ends()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 7 >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree 6 0 R >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>",
            "<< /Kids [6 0 R 8 0 R] >>",
            string.Empty,
            "<< /Nums [7 [5 0 R] 7 [4 0 R]] /Kids [6 0 R] >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var key = extracted.Pages[(PdfPageIndex)0].Dictionary.GetInteger(StructParents)!.Value;
        key.Should().Be(0);
        var entries = ParentTreeEntries(extracted);
        entries.Should().ContainSingle();
        Ref(((PdfArray)entries[0].Resolve()!)[0]).Should().Be(Ref(Root(extracted).GetArray(K)![0]), "the first value of a key duplicated wins");
    }

    [Fact]
    public void A_parent_tree_whose_nodes_share_one_array_of_kids_ends()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Kids 6 0 R >> >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>",
            "[<< /Kids 6 0 R >> << /Kids 6 0 R /Nums [0 [5 0 R]] >>]");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        ParentTreeEntries(extracted).Should().ContainSingle();
    }

    [Fact]
    public void Values_elements_share_are_rewritten_and_written_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 12 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [16 0 R] >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree 11 0 R >>",
            "<< /Type /StructElem /S /Table /K [6 0 R 7 0 R 8 0 R 13 0 R] >>",
            "<< /Type /StructElem /S /TH /ID (h) /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /TD /Pg 3 0 R /K 1 /A 9 0 R /Ref 10 0 R /ID 14 0 R >>",
            "<< /Type /StructElem /S /TD /Pg 3 0 R /K 2 /A 9 0 R /Ref 10 0 R /ID 14 0 R >>",
            "<< /O /Table /Headers [(h) (gone) (x)] >>",
            "[6 0 R 13 0 R]",
            "<< /Nums [0 15 0 R 1 15 0 R] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructElem /S /TH /ID (gone) /Pg 12 0 R /K 0 >>",
            "(x)",
            "[6 0 R 7 0 R 8 0 R]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /StructParent 1 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var cells = Top(extracted).GetArray(K)!;
        var first = (PdfDictionary)cells.Resolved(1);
        var second = (PdfDictionary)cells.Resolved(2);
        Ref(first.GetRaw(PdfName.Get("A"))).Should().Be(Ref(second.GetRaw(PdfName.Get("A"))), "the attribute object changes once, for both");
        Resolve(first.GetRaw(PdfName.Get("A"))).GetArray(PdfName.Get("Headers"))!.Select(header => header.AsText()).Should().Equal("h", "x");
        Ref(first.GetRaw(PdfName.Get("Ref"))).Should().Be(Ref(second.GetRaw(PdfName.Get("Ref"))));
        ((PdfArray)first.GetRaw(PdfName.Get("Ref"))!.Resolve()!).Count.Should().Be(1, "the pruned header is no element to refer to");
        first.GetRaw(PdfName.Get("ID"))!.Resolve().AsText().Should().Be("x");
        second.ContainsKey(PdfName.Get("ID")).Should().BeFalse("an identifier names one element");
        var entries = ParentTreeEntries(extracted);
        entries.Should().HaveCount(2);
        Ref(entries[0]).Should().Be(Ref(entries[1]), "the keys shared one array");
        result.Report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.StructurePruned, PdfOperationCode.StructureRepaired);
        result.Report.Entries[1].Message.Should().Contain("1 element(s) held an identifier an earlier element of the part holds");
    }

    [Fact]
    public void Classes_elements_share_are_renamed_once()
    {
        using var first = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 2 >> >>", "/P", "/C /Box");
        using var second = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 3 >> >>", "/P", "/C 10 0 R", "[/Box]");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0, 1]));

        using (merged)
        {
            Ref(Paragraph(merged, 1).GetRaw(PdfName.Get("C"))).Should().Be(Ref(Paragraph(merged, 2).GetRaw(PdfName.Get("C"))));
            ((PdfName)((PdfArray)Paragraph(merged, 1).GetRaw(PdfName.Get("C"))!.Resolve()!)[0]).Value.Should().Be("Box_2");
        }
    }

    [Fact]
    public void An_element_of_a_namespace_keeps_its_type_whatever_the_role_maps_say()
    {
        const string Namespace = "/NS << /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>";
        using var first = Tagged("en", "/RoleMap << /Heading1 /H1 >>", "/Heading1");
        using var second = Tagged("en", "/RoleMap << /Heading1 /H2 >>", "/Heading1", Namespace);
        using var third = Tagged("en", null, "/Custom", Namespace);
        using var fourth = Tagged("en", "/RoleMap << /Custom /P >>", "/Custom");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]), new(third, [0]), new(fourth, [0]));

        using (merged)
        {
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Heading1", "a namespace's types are not the role map's");
            Paragraph(merged, 3).GetName(S)!.Value.Should().Be("Custom", "the third part's Custom, of a namespace, is no plain one the fourth's mapping would change");
        }

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.StructureTypeRenamed).Select(entry => entry.Part).Should().Equal(1);
    }

    [Fact]
    public void A_page_that_says_it_is_a_content_item_takes_a_key_of_the_output()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 9 /StructParent 0 >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [0 5 0 R 9 [5 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var page = extracted.Pages[(PdfPageIndex)0].Dictionary;
        page.GetInteger(StructParents).Should().Be(0);
        page.GetInteger(StructParent).Should().Be(1, "the output's key 0 is its content's");
    }

    [Fact]
    public void Each_structure_element_is_checked_for_cancellation_by_each_walk()
    {
        const int Elements = 400;
        var elements = string.Concat(Enumerable.Range(0, Elements).Select(i => $"<< /S /Span /Pg 3 0 R /K {i} >>"));

        var walked = Checks(PdfStructurePolicy.Nest) - Checks(PdfStructurePolicy.Drop);

        // Each element is checked as the first walk enters it and leaves it, as the second enters it, and as the copier writes it.
        walked.Should().BeGreaterThanOrEqualTo(4 * Elements);

        long Checks(PdfStructurePolicy policy)
        {
            // The first check a canceling monitor reaches without throwing is one past the last the merge makes.
            var (low, high) = (1L, 1L << 20);

            while (low < high)
            {
                var middle = (low + high) / 2;
                using var document = Open(
                    "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
                    "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
                    "<< /Type /Page /Parent 2 0 R >>",
                    $"<< /Type /StructTreeRoot /K [{elements}] >>");

                try
                {
                    _ = PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, new OperationMonitor(null, default, middle), new AssemblySettings { Structure = policy });
                    high = middle;
                }
                catch (OperationCanceledException)
                {
                    low = middle + 1;
                }
            }

            return low - 1;
        }
    }

    [Fact]
    public void A_header_object_items_share_is_renamed_once_and_an_attribute_reached_through_a_chain_too()
    {
        using var first = Tagged("en", null, "/TH", "/ID (h1)");
        using var second = Tagged("en", null, "/TH", "/ID 10 0 R /A 11 0 R", "(h1)", "12 0 R", "<< /O /Table /Headers [10 0 R 10 0 R (h1)] >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var cell = Paragraph(merged, 1);
            cell.GetRaw(PdfName.Get("ID"))!.Resolve().AsText().Should().Be("h1_2");
            var headers = Resolve(cell.GetRaw(PdfName.Get("A"))).GetArray(PdfName.Get("Headers"))!;
            headers.Select(header => header.Resolve().AsText()).Should().Equal("h1_2", "h1_2", "h1_2");
            Ref(headers[0]).Should().Be(Ref(headers[1]), "the object the items shared is written once, renamed");
        }

        result.Report.Count(PdfOperationCode.StructureIdRenamed).Should().Be(1);
    }

    [Fact]
    public void A_type_named_by_reference_is_renamed_as_one_named_directly()
    {
        using var first = Tagged("en", "/RoleMap << /Heading1 /H1 >>", "/Heading1");
        using var second = Tagged("en", "/RoleMap << /Heading1 /H2 >>", "10 0 R", string.Empty, "/Heading1");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0, 1]));

        using (merged)
        {
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Heading1_2");
            Paragraph(merged, 2).GetName(S)!.Value.Should().Be("Heading1_2");
        }
    }

    [Fact]
    public void Under_Keep_a_part_s_language_is_written_once_for_all_its_top_level_elements()
    {
        using var first = Tagged("en");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /Lang (de) >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] /ParentTree << /Nums [0 [6 0 R] 1 [7 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 0 >>");

        var (_, merged) = Merge(PdfStructurePolicy.Keep, new(first, [0]), new(second, [0, 1]));

        using (merged)
        {
            var tops = Resolve(Root(merged).GetRaw(K)).GetArray(K)!;
            tops.Count.Should().Be(3);
            var languages = Enumerable.Range(1, 2).Select(i => ((PdfDictionary)tops.Resolved(i)).GetRaw(PdfName.Lang)!).ToList();
            languages.Select(language => language.Resolve().AsText()).Should().Equal("de", "de");
            Ref(languages[0]).Should().Be(Ref(languages[1]));
        }
    }

    [Fact]
    public void A_page_or_the_catalog_listed_as_a_kid_is_no_element()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K [5 0 R 6 0 R 1 0 R << /Type /Pages /Kids [] /Count 0 >>] >>",
            "<< /Type /StructElem /S /P /Pg 3 0 R /K 0 >>",
            "<< /Parent 2 0 R /Rotate 90 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).GetArray(K)!.Count.Should().Be(1);
        Top(extracted).GetName(S)!.Value.Should().Be("P");
        Enumerable.Range(1, extracted.ObjectCount - 1)
            .Count(number => extracted.GetObject(number) is PdfDictionary dictionary && dictionary.ContainsKey(PdfName.Parent))
            .Should().Be(1, "the page left out is not reached");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("listed 3 kid(s)");
    }

    [Fact]
    public void A_class_s_table_headers_name_the_identifiers_as_the_part_renamed_them()
    {
        using var first = Tagged("en", null, "/TH", "/ID (h1)");
        using var second = Tagged("en", "/ClassMap << /Heads << /O /Table /Headers [(h1)] >> >>", "/TH", "/ID (h1) /C /Heads");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var heads = Root(merged).GetDictionary(PdfName.Get("ClassMap"))!.GetDictionary(PdfName.Get("Heads"))!;
            heads.GetArray(PdfName.Get("Headers"))!.Select(header => header.AsText()).Should().Equal("h1_2");
        }
    }

    [Fact]
    public void A_class_whose_headers_a_part_renames_means_another_thing_than_the_same_class_written_as_it_is()
    {
        using var first = Tagged("en", "/ClassMap << /Heads << /O /Table /Headers [(h1)] >> >>", "/TH", "/ID (h1) /C /Heads");
        using var second = Tagged("en", "/ClassMap << /Heads << /O /Table /Headers [(h1)] >> >>", "/TH", "/ID (h1) /C /Heads");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var classes = Root(merged).GetDictionary(PdfName.Get("ClassMap"))!;
            classes.GetDictionary(PdfName.Get("Heads"))!.GetArray(PdfName.Get("Headers"))!.Select(header => header.AsText()).Should().Equal("h1");
            classes.GetDictionary(PdfName.Get("Heads_2"))!.GetArray(PdfName.Get("Headers"))!.Select(header => header.AsText()).Should().Equal("h1_2");
            Paragraph(merged, 1).GetName(C)!.Value.Should().Be("Heads_2", "the second part's header is its own element");
            result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
        }
    }

    [Fact]
    public void A_class_whose_headers_an_earlier_part_pruned_is_renamed_in_a_part_that_keeps_them()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 2 /ClassMap << /Heads << /O /Table /Headers [(h1)] >> >> >>",
            "<< /Type /StructElem /S /Table /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /TH /P 6 0 R /Pg 3 0 R /K 0 /ID (h1) >>",
            "<< /Type /StructElem /S /TD /P 6 0 R /Pg 4 0 R /K 0 /C /Heads >>",
            "<< /Nums [0 [7 0 R] 1 [8 0 R]] >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(document, [1]), new(document, [0, 1]));

        using (merged)
        {
            var classes = Root(merged).GetDictionary(PdfName.Get("ClassMap"))!;
            classes.GetDictionary(PdfName.Get("Heads"))!.GetArray(PdfName.Get("Headers"))!.Should().BeEmpty("the first part has no header");
            classes.GetDictionary(PdfName.Get("Heads_2"))!.GetArray(PdfName.Get("Headers"))!.Select(header => header.AsText()).Should().Equal("h1");
            Paragraph(merged, 0).GetName(C)!.Value.Should().Be("Heads");
            Paragraph(merged, 2).GetName(C)!.Value.Should().Be("Heads_2", "the second part keeps its header");
            result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
        }
    }

    [Fact]
    public void A_type_a_part_maps_to_itself_keeps_its_name_and_its_meaning()
    {
        using var first = Tagged("en", "/RoleMap << /P /P /Document /Document >>");
        using var second = Tagged("en", "/RoleMap << /P /P /Document /Document >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Root(merged).GetDictionary(RoleMap)?.Count.Should().Be(0, "a type mapped to itself says nothing a role map needs to say");
            Paragraph(merged, 0).GetName(S)!.Value.Should().Be("P");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("P");
            result.Report.Contains(PdfOperationCode.StructureTypeRenamed).Should().BeFalse();
        }
    }

    [Fact]
    public void A_standard_type_whose_mappings_lead_back_to_it_means_itself()
    {
        using var first = Tagged("en", type: "/Table");
        using var second = Tagged("en", "/RoleMap << /Table /Grid /Grid /Sheet /Sheet /Table >>", "/Table");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var roles = Root(merged).GetDictionary(RoleMap)!;
            roles.ContainsKey(PdfName.Get("Table")).Should().BeFalse("a standard type means itself");
            roles.GetName(PdfName.Get("Grid"))!.Value.Should().Be("Sheet");
            roles.GetName(PdfName.Get("Sheet"))!.Value.Should().Be("Table");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Table");
            result.Report.Contains(PdfOperationCode.StructureTypeRenamed).Should().BeFalse();
        }
    }

    [Fact]
    public void A_type_a_part_maps_to_but_means_plainly_is_renamed_where_an_earlier_part_maps_it()
    {
        using var first = Tagged("en", "/RoleMap << /Bar /H1 >>", "/Bar");
        using var second = Tagged("en", "/RoleMap << /Foo /Bar >>", "/Foo");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var roles = Root(merged).GetDictionary(RoleMap)!;
            roles.GetName(PdfName.Get("Bar"))!.Value.Should().Be("H1");
            roles.GetName(PdfName.Get("Foo"))!.Value.Should().Be("Bar_2", "the second part's Bar is no heading");
            roles.ContainsKey(PdfName.Get("Bar_2")).Should().BeFalse();
            result.Report.Count(PdfOperationCode.StructureTypeRenamed).Should().Be(1);
        }
    }

    [Fact]
    public void A_dictionary_with_no_type_and_no_structure_type_listed_as_a_kid_is_no_element()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] /ParentTree << /Nums [0 [6 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 (secret)] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).GetArray(K)!.Should().ContainSingle("a node of a number tree is no element");
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StructureRepaired);
    }

    [Fact]
    public void An_element_the_parent_tree_alone_names_is_written_outside_the_tree_and_keeps_its_annotation()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [8 0 R] >>",
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 7 0 R] >> /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Form /K << /Type /OBJR /Obj 8 0 R /Pg 3 0 R >> >>",
            "<< /Type /Annot /Subtype /Widget /Rect [0 0 5 5] /P 3 0 R /StructParent 1 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var widget = (PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        var form = Resolve(ParentTreeEntries(extracted)[widget.GetInteger(StructParent)!.Value]);
        form.GetName(S)!.Value.Should().Be("Form", "the widget keeps its element");
        Ref(form.GetDictionary(K)!.GetRaw(PdfName.Get("Obj"))).Should().Be(Ref(extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![0]));
        form.ContainsKey(P).Should().BeFalse("no element lists it, as in the source");
        Root(extracted).GetArray(K)!.Should().ContainSingle("the tree is the source's");
        Top(extracted).GetName(S)!.Value.Should().Be("P");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void An_element_the_parent_tree_alone_names_is_written_under_the_ancestors_the_tree_does_not_reach_either()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 8 0 R] 1 [9 0 R]] >> /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Art /K [8 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 4 0 R /K 0 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var key = extracted.Pages[(PdfPageIndex)0].Dictionary.GetInteger(StructParents)!.Value;
        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[key].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure");
        var article = Resolve(figure.GetRaw(P));
        article.GetName(S)!.Value.Should().Be("Art", "the figure stays under its article, which the tree does not reach");
        article.GetArray(K)!.Should().ContainSingle("the other figure lay on the page left out");
        article.ContainsKey(P).Should().BeFalse();
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StructurePruned);
    }

    [Fact]
    public void An_element_the_parent_tree_alone_names_takes_its_part_s_language()
    {
        using var first = Tagged("en");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Lang (de) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "",
            "<< /Type /StructTreeRoot /K [] /ParentTree << /Nums [0 [6 0 R]] >> /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /P /Pg 3 0 R /K 0 >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var paragraph = Paragraph(merged, 1);
            paragraph.GetText(PdfName.Lang).Should().Be("de", "no Part element holds it to carry the part's language");
            paragraph.ContainsKey(P).Should().BeFalse();
            Resolve(Root(merged).GetRaw(K)).GetArray(K)!.Should().ContainSingle("only the first part's tree reaches an element");
            result.Report.Contains(PdfOperationCode.CatalogEntryDropped).Should().BeFalse("an element carries the language");
        }
    }

    [Fact]
    public void An_array_of_elements_every_key_of_the_parent_tree_shares_is_read_once()
    {
        const int Count = 64_000;
        var keys = new System.Text.StringBuilder();
        var items = new System.Text.StringBuilder();

        for (var key = 0; key < Count; key++)
        {
            _ = keys.Append(key).Append(" 7 0 R ");
            _ = items.Append("6 0 R ");
        }

        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "",
            $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [{keys}] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            $"[{items}]");

        var started = ThreadCpuTime.Used;
        _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        // Read for each key, the array would cost the keys times its items: some 20 seconds here, against a fifth of one.
        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void An_element_of_a_tree_the_catalog_no_longer_names_is_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [9 0 R 10 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Sect /P 8 0 R /K [9 0 R 10 0 R] >>",
            "<< /Type /StructTreeRoot /K 7 0 R >>",
            "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 1 /ID (old) >>",
            "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 2 /ID (older) >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).ContainsKey(PdfName.Get("IDTree")).Should().BeFalse("the old tree's elements are not written, the second one climbed either");
        ParentTreeEntries(extracted).Should().ContainSingle("no key the copy met names the old tree");
        extracted.Trailer.GetInteger(PdfName.Size)!.Value.Should().BeLessThan(9, "nothing of the old tree is copied");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void An_element_outside_the_tree_that_names_the_root_as_its_parent_names_the_output_s_root()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K 1 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure");
        Ref(figure.GetRaw(P)).Should().Be(RootId(extracted), "its parent is required, and the root it named is the output's");
    }

    [Fact]
    public void A_structure_root_reached_through_a_chain_of_references_is_never_copied()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /PieceInfo << /Tree 4 0 R >> >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [0 [5 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>",
            "4 0 R");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var tree = extracted.Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Get("PieceInfo"))!.GetRaw(PdfName.Get("Tree"));
        (tree is null || tree.Resolve() is PdfNull).Should().BeTrue("the root is the output's own, never a copy of the source's");
        Top(extracted).GetName(S)!.Value.Should().Be("P");
    }

    [Fact]
    public void A_key_that_is_no_integer_is_left_out()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents /Zero >>",
            "<< /Type /StructTreeRoot >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(StructParents).Should().BeFalse();
        Root(extracted).GetInteger(PdfName.Get("ParentTreeNextKey")).Should().Be(0);
    }

    [Fact]
    public void The_roots_namespaces_lexicons_and_associated_files_are_concatenated()
    {
        using var first = Tagged("en", "/Namespaces [<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>] /AF [<< /Type /Filespec /F (a.xml) >>]", "/P");
        using var second = Tagged("en", "/Namespaces [<< /Type /Namespace /NS (http://iso.org/pdf2/ssn) >>] /PronunciationLexicon [<< /Type /Filespec /F (l.pls) >>]", "/P");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var root = Root(merged);
            root.GetArray(PdfName.Get("Namespaces"))!.Count.Should().Be(2);
            root.GetArray(PdfName.Get("AF"))!.Count.Should().Be(1);
            root.GetArray(PdfName.Get("PronunciationLexicon"))!.Count.Should().Be(1);
        }
    }

    [Fact]
    public void Suspects_and_user_properties_are_marked_where_a_part_marks_them()
    {
        using var first = Tagged("en");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true /Suspects true /UserProperties true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot >>");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            var marks = merged.Catalog!.GetDictionary(PdfName.MarkInfo)!;
            marks.GetBoolean(PdfName.Get("Suspects"), false).Should().BeTrue();
            marks.GetBoolean(PdfName.Get("UserProperties"), false).Should().BeTrue();
        }
    }

    [Fact]
    public void The_same_parts_give_the_same_bytes()
    {
        using var first = Tagged("en", "/RoleMap << /Heading1 /H1 >>", "/Heading1", "/ID (x)");
        using var second = Tagged("de", "/RoleMap << /Heading1 /H2 >>", "/Heading1", "/ID (x)");

        var once = Write(PdfStructurePolicy.Nest, new(first, [0, 1]), new(second, [1, 0]));
        var twice = Write(PdfStructurePolicy.Nest, new(first, [0, 1]), new(second, [1, 0]));

        once.Should().Equal(twice);
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_stream_a_large_structure_a_buffer_at_a_time()
    {
        // Twenty sections of a thousand elements, some 1.5 MB written: the writer, deferred, would hold them all but for the
        // steps the structure's writing yields.
        const int Sections = 20;
        const int Each = 1_000;
        var first = 7 + Sections;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree 6 0 R >>",
            $"<< /Type /StructElem /S /Document /P 4 0 R /K [{string.Join(' ', Enumerable.Range(7, Sections).Select(static n => $"{n} 0 R"))}] >>",
            "<< /Nums [] >>",
        };

        for (var section = 0; section < Sections; section++)
        {
            var kids = string.Join(' ', Enumerable.Range(first + (section * Each), Each).Select(static n => $"{n} 0 R"));
            bodies.Add($"<< /Type /StructElem /S /Sect /P 5 0 R /K [{kids}] >>");
        }

        for (var i = 0; i < Sections * Each; i++)
        {
            bodies.Add($"<< /Type /StructElem /S /P /P {7 + (i / Each)} 0 R /Pg 3 0 R /K {i} >>");
        }

        var document = Open([.. bodies]);
        var output = new AsyncOnlyWriteStream(yields: true);

        _ = await PageAssemblyWriter.WriteAsync([new PageAssemblyWriter.Part(document, [0])], output, null, default, new AssemblySettings(), null, [], TestContext.Current.CancellationToken);

        output.Written.Should().Equal(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0])), "both writes settle at the same steps");
        output.Written.Length.Should().BeGreaterThan(20 * PdfOutputBuffer.Capacity);
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the structure as the buffer fills");
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_stream_the_output_s_catalog_a_merge_at_a_time()
    {
        // Eight thousand tagged pages and five thousand named destinations: the page tree's nodes, the parent tree and the
        // destinations' name tree, each under three buffers, some 400 KB together, which the writer gives the stream
        // between the nodes and between the merges.
        const int Pages = 8_000;
        const int Names = 5_000;
        var first = 7;
        var element = first + Pages;
        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> /Dests 6 0 R >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(first, Pages).Select(static n => $"{n} 0 R"))}] /Count {Pages} /MediaBox [0 0 10 10] >>",
            "<< >>",
            $"<< /Type /StructTreeRoot /K 5 0 R /ParentTree {element + Pages} 0 R /ParentTreeNextKey {Pages} >>",
            $"<< /Type /StructElem /S /Document /P 4 0 R /K [{string.Join(' ', Enumerable.Range(element, Pages).Select(static n => $"{n} 0 R"))}] >>",
            $"<< {string.Join(' ', Enumerable.Range(0, Names).Select(n => $"/d{n:D5} [{first + (n % Pages)} 0 R /Fit]"))} >>",
        };

        for (var i = 0; i < Pages; i++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /StructParents {i} >>");
        }

        for (var i = 0; i < Pages; i++)
        {
            bodies.Add($"<< /Type /StructElem /S /P /P 5 0 R /Pg {first + i} 0 R /K 0 >>");
        }

        bodies.Add($"<< /Nums [{string.Join(' ', Enumerable.Range(0, Pages).Select(i => $"{i} [{element + i} 0 R]"))}] >>");
        var document = Open([.. bodies]);
        var output = new AsyncOnlyWriteStream(yields: true);
        int[] all = [.. Enumerable.Range(0, Pages)];

        _ = await PageAssemblyWriter.WriteAsync([new PageAssemblyWriter.Part(document, all)], output, null, default, new AssemblySettings(), null, [], TestContext.Current.CancellationToken);

        output.Written.Should().Equal(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, all)), "both writes take the same steps");
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the catalog's trees as the buffer fills");
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_stream_a_part_s_catalog_a_merge_at_a_time()
    {
        // An outline and an article thread of fifteen hundred items each, each merge's under three buffers, some 250 KB
        // together, which the writer gives the stream between the merges that collect them.
        const int Items = 1_500;
        var item = 10;
        var bead = item + Items;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R /Threads [5 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /B [{string.Join(' ', Enumerable.Range(bead, Items).Select(static n => $"{n} 0 R"))}] >>",
            $"<< /Type /Outlines /First {item} 0 R /Last {item + Items - 1} 0 R /Count {Items} >>",
            $"<< /Type /Thread /F {bead} 0 R /I << /Title (Thread) >> >>",
            "<< >>", "<< >>", "<< >>", "<< >>",
        };

        for (var i = 0; i < Items; i++)
        {
            var links = (i > 0 ? $"/Prev {item + i - 1} 0 R " : string.Empty) + (i < Items - 1 ? $"/Next {item + i + 1} 0 R" : string.Empty);
            bodies.Add($"<< /Title (Item {i}) /Parent 4 0 R {links} /Dest [3 0 R /Fit] >>");
        }

        for (var i = 0; i < Items; i++)
        {
            bodies.Add($"<< /Type /Bead /T 5 0 R /N {bead + ((i + 1) % Items)} 0 R /V {bead + ((i + Items - 1) % Items)} 0 R /P 3 0 R /R [0 0 1 1] >>");
        }

        var document = Open([.. bodies]);
        var output = new AsyncOnlyWriteStream(yields: true);

        _ = await PageAssemblyWriter.WriteAsync([new PageAssemblyWriter.Part(document, [0])], output, null, default, new AssemblySettings(), null, [], TestContext.Current.CancellationToken);

        output.Written.Should().Equal(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0])), "both writes take the same steps");
        output.Written.Length.Should().BeGreaterThan(3 * PdfOutputBuffer.Capacity);
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets each merge's objects as the buffer fills");
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_stream_a_part_s_outline_a_few_items_at_a_time()
    {
        // Eight thousand bookmarks, some 800 KB written: the outline is written in steps, not in one.
        const int Items = 8_000;
        var item = 5;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Outlines /First {item} 0 R /Last {item + Items - 1} 0 R /Count {Items} >>",
        };

        for (var i = 0; i < Items; i++)
        {
            var links = (i > 0 ? $"/Prev {item + i - 1} 0 R " : string.Empty) + (i < Items - 1 ? $"/Next {item + i + 1} 0 R" : string.Empty);
            bodies.Add($"<< /Title (Bookmark {i}) /Parent 4 0 R {links} /Dest [3 0 R /Fit] >>");
        }

        var document = Open([.. bodies]);
        var output = new AsyncOnlyWriteStream(yields: true);

        _ = await PageAssemblyWriter.WriteAsync([new PageAssemblyWriter.Part(document, [0])], output, null, default, new AssemblySettings(), null, [], TestContext.Current.CancellationToken);

        output.Written.Should().Equal(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0])), "both writes take the same steps");
        output.Written.Length.Should().BeGreaterThan(6 * PdfOutputBuffer.Capacity);
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the outline as the buffer fills");
    }

    [Fact]
    public async Task An_asynchronous_write_gives_the_stream_the_output_s_parent_tree_and_id_tree_a_node_at_a_time()
    {
        // Three thousand pages of eight marked spans each, every span with an identifier: the parent tree's arrays and the
        // identifier tree, each over three buffers, which the writer gives the stream between their nodes.
        const int Pages = 3_000;
        const int Spans = 8;
        var first = 7;
        var section = first + Pages;
        var span = section + Pages;
        var parentTree = span + (Pages * Spans);
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(first, Pages).Select(static n => $"{n} 0 R"))}] /Count {Pages} /MediaBox [0 0 10 10] >>",
            "<< >>",
            $"<< /Type /StructTreeRoot /K 5 0 R /ParentTree {parentTree} 0 R /ParentTreeNextKey {Pages} >>",
            $"<< /Type /StructElem /S /Document /P 4 0 R /K [{string.Join(' ', Enumerable.Range(section, Pages).Select(static n => $"{n} 0 R"))}] >>",
            "<< >>",
        };

        for (var i = 0; i < Pages; i++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /StructParents {i} >>");
        }

        for (var i = 0; i < Pages; i++)
        {
            bodies.Add($"<< /Type /StructElem /S /Sect /P 5 0 R /K [{string.Join(' ', Enumerable.Range(span + (i * Spans), Spans).Select(static n => $"{n} 0 R"))}] >>");
        }

        for (var i = 0; i < Pages * Spans; i++)
        {
            bodies.Add($"<< /Type /StructElem /S /Span /P {section + (i / Spans)} 0 R /Pg {first + (i / Spans)} 0 R /K {i % Spans} /ID (span-{i:D6}) >>");
        }

        bodies.Add($"<< /Nums [{string.Join(' ', Enumerable.Range(0, Pages).Select(p => $"{p} [{string.Join(' ', Enumerable.Range(span + (p * Spans), Spans).Select(static n => $"{n} 0 R"))}]"))}] >>");
        var document = Open([.. bodies]);
        var output = new AsyncOnlyWriteStream(yields: true);
        int[] all = [.. Enumerable.Range(0, Pages)];

        _ = await PageAssemblyWriter.WriteAsync([new PageAssemblyWriter.Part(document, all)], output, null, default, new AssemblySettings(), null, [], TestContext.Current.CancellationToken);

        output.Written.Should().Equal(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, all)), "both writes take the same steps");
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity, "the stream gets the parent tree and the identifier tree as the buffer fills");
    }

    [Theory]
    [InlineData("<< /Type /OBJR /Obj 7 0 R /Pg 3 0 R >>", "")]
    [InlineData("0 /Pg 3 0 R", "/AF [9 0 R]")]
    public void A_stream_the_structure_alone_leads_to_keeps_the_keys_of_the_forms_it_draws(string kids, string root)
    {
        // The stream is met first as the structure is written — by an element's object reference, or by the root's associated
        // files, carried after the last element —: the form it draws is written once the copier settles the stream's data,
        // while the part's keys are still in force.
        var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /StructTreeRoot /K 5 0 R /ParentTree 6 0 R /ParentTreeNextKey 2 {root} >>",
            $"<< /Type /StructElem /S /Figure /P 4 0 R /K {kids} >>",
            "<< /Nums [0 5 0 R 1 [5 0 R]] >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParent 0 /Resources << /XObject << /X 8 0 R >> >> /Length 0 >>\nstream\n\nendstream",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /StructParents 1 /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Filespec /F (a) /EF << /F 7 0 R >> >>");

        var merged = new PdfReader().Open(Write(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0])));

        var form = root.Length > 0
            ? ((PdfDictionary)Root(merged).GetArray(PdfName.Get("AF"))!.Resolved(0)!).GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F"))!.Resolve()
            : Figure(merged).GetDictionary(K)!.GetRaw(PdfName.Get("Obj"))!.Resolve();
        var drawn = (PdfStream)((PdfStream)form!).Dictionary.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.XObject)!.GetRaw(PdfName.Get("X"))!.Resolve()!;
        var key = drawn.Dictionary.GetInteger(PdfName.Get("StructParents"));
        key.Should().NotBeNull("the form drawn keeps its key into the parent tree");
        ParentTreeEntries(merged).Should().ContainKey(key!.Value);

        static PdfDictionary Figure(PdfDocument merged)
        {
            var top = Root(merged).GetRaw(K)!.Resolve();
            return top is PdfArray tops ? (PdfDictionary)tops.Resolved(0)! : (PdfDictionary)top!;
        }
    }

    /// <summary>
    /// A tagged document of two pages: a top-level element of type <c>Document</c> holding one element on each page, of type
    /// <paramref name="type"/> with <paramref name="entries"/>, each marking content 0 of its page; <paramref name="more"/>
    /// are objects 10 and after.
    /// </summary>
    private static PdfDocument Tagged(string? language, string? root = null, string type = "/P", string entries = "", params string[] more)
    {
        var lang = language is null ? string.Empty : $"/Lang ({language})";
        return Open(
        [
            $"<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> {lang} >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 2 {root} >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            $"<< /Type /StructElem /S {type} /P 6 0 R /Pg 3 0 R /K 0 {entries} >>",
            $"<< /Type /StructElem /S {type} /P 6 0 R /Pg 4 0 R /K 0 {entries} >>",
            "<< /Nums [0 [7 0 R] 1 [8 0 R]] >>",
            .. more,
        ]);
    }

    /// <summary>The element marking content 0 of page <paramref name="page"/> of a volume of <see cref="Tagged"/> parts.</summary>
    private static PdfDictionary Paragraph(PdfDocument merged, int page)
    {
        var key = merged.Pages[(PdfPageIndex)page].Dictionary.GetInteger(StructParents)!.Value;
        return (PdfDictionary)((PdfArray)ParentTreeEntries(merged)[key].Resolve()!).Resolved(0);
    }

    private static Dictionary<long, PdfObject> ParentTreeEntries(PdfDocument document)
    {
        var entries = new Dictionary<long, PdfObject>();
        var pending = new Stack<PdfDictionary>();
        pending.Push(Root(document).GetDictionary(ParentTree)!);

        while (pending.TryPop(out var node))
        {
            if (node.GetArray(PdfName.Get("Nums")) is { } nums)
            {
                for (var i = 0; i + 1 < nums.Count; i += 2)
                {
                    entries[nums[i].AsInteger()!.Value] = nums[i + 1];
                }
            }

            foreach (var kid in node.GetArray(PdfName.Kids) ?? new PdfArray())
            {
                pending.Push(kid.AsDictionary()!);
            }
        }

        return entries;
    }

    /// <summary>The top-level element at <paramref name="index"/> of a document of one part, whose shape stays the source's.</summary>
    private static PdfDictionary Top(PdfDocument document, int index = 0) => (PdfDictionary)Root(document).GetArray(K)!.Resolved(index);

    private static PdfDictionary Root(PdfDocument document) => document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!;

    private static PdfObjectId RootId(PdfDocument document) => ((PdfReference)document.Catalog!.GetRaw(PdfName.StructTreeRoot)!).Id;

    private static PdfDictionary Resolve(PdfObject? value) => (PdfDictionary)value!.Resolve()!;

    private static PdfObjectId Ref(PdfObject? value) => ((PdfReference)value!).Id;

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(PdfStructurePolicy policy, params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default, new AssemblySettings { Structure = policy });
        return (result, new PdfReader().Open(output.ToArray()));
    }

    private static byte[] Write(PdfStructurePolicy policy, params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(parts, output, null, default, new AssemblySettings { Structure = policy });
        return output.ToArray();
    }

    private static TestPdfBuilder Builder(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            if (bodies[index].Length > 0)
            {
                builder.WithObject(index + 1, bodies[index]);
            }
        }

        return builder;
    }

    private static PdfDocument Open(params string[] bodies) => new PdfReader().Open(Builder(bodies).BuildClassic(rootNumber: 1));
}
