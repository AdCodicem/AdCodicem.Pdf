using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's ninth slice: the defenses of the structure merge against the trees third-party files hold — content and elements
/// listed where they should not be, elements outside the tree, old trees a save left behind, shared values, and a check for
/// cancellation on each step of each walk.
/// </summary>
public partial class StructureMergeTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>";
    private const string OnePage = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>";
    private const string KeyedPage = "<< /Type /Page /Parent 2 0 R /StructParents 0 >>";
    private const string Paragraph0 = "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>";

    [Fact]
    public void An_array_of_content_two_elements_share_is_the_first_one_s_alone()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            OnePage,
            KeyedPage,
            "<< /Type /StructTreeRoot /K [5 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /Sect /Pg 3 0 R /K 6 0 R >>",
            "[0 1]",
            "<< /Type /StructElem /S /Div /Pg 3 0 R /K 6 0 R >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Top(extracted).GetArray(K)!.Count.Should().Be(2, "the section names the array first");
        Top(extracted, 1).ContainsKey(K).Should().BeFalse("each piece of content is marked once, by the section");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("listed 1 kid(s), or arrays of kids");
    }

    [Theory]
    [InlineData("<< /Type /MCR /Pg 3 0 R /MCID 1 >>")]
    [InlineData("<< /Type /OBJR /Pg 3 0 R /Obj 7 0 R >>")]
    public void Content_the_root_lists_is_left_out_and_reported(string content)
    {
        using var document = Open(
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [7 0 R] >>",
            "",
            $"<< /Type /StructTreeRoot /K [6 0 R {content}] /ParentTree << /Nums [0 [6 0 R]] >> >>",
            Paragraph0,
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 3 0 R >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).GetArray(K)!.Should().ContainSingle("the root lists elements only");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("listed 1 kid(s)");
    }

    [Fact]
    public void An_element_the_parent_tree_names_under_an_ancestor_that_does_not_list_it_is_written_under_that_ancestor()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 8 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /Sect /Pg 3 0 R /K 2 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure");
        Resolve(figure.GetRaw(P)).GetName(S)!.Value.Should().Be("Sect", "its parent, which the tree does not reach either, is written too");
    }

    [Fact]
    public void An_entry_of_the_parent_tree_that_names_no_element_names_nothing()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Pg 3 0 R /K 1 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        ((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1).Should().BeOfType<PdfNull>("a dictionary with no structure type is no element");
    }

    [Fact]
    public void An_element_outside_the_tree_whose_parent_is_one_no_element_lists_is_written_alone()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [7 0 R 8 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Sect /Pg 3 0 R /K [8 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 9 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /Div /Pg 3 0 R /K 2 /ID (div) >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).ContainsKey(PdfName.Get("IDTree")).Should().BeFalse("the figure is written under the section that lists it, and nothing names the division");
    }

    [Fact]
    public void Elements_outside_the_tree_whose_parents_loop_are_climbed_once()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 8 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /Sect /P 7 0 R /Pg 3 0 R /K 2 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure");
        Resolve(figure.GetRaw(P)).GetName(S)!.Value.Should().Be("Sect");
    }

    [Fact]
    public void An_element_outside_the_tree_whose_parent_is_no_element_is_written_without_one()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 3 0 R /Pg 3 0 R /K 1 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure", "only a structure root ends a climb at an old tree");
        figure.ContainsKey(P).Should().BeFalse();
    }

    [Fact]
    public void An_element_an_earlier_climb_found_in_an_old_tree_is_left_out_whatever_lists_its_parent()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [10 0 R 11 0 R 9 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructTreeRoot /K 8 0 R >>",
            "<< /Type /StructElem /S /Sect /P 7 0 R /Pg 3 0 R /K 2 >>",
            "<< /Type /StructElem /S /Span /P 8 0 R /Pg 3 0 R /K 3 /ID (old) >>",
            "<< /Type /StructElem /S /Span /P 9 0 R /Pg 3 0 R /K 4 >>",
            "<< /Type /StructElem /S /Div /Pg 3 0 R /K [8 0 R] >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).ContainsKey(PdfName.Get("IDTree")).Should().BeFalse("the span is of the old tree, though a division lists its parent");
    }

    [Fact]
    public void An_object_the_parent_tree_names_many_times_is_read_once()
    {
        // Two object streams, each decoded to 17 MB, under a cache that lets them go: read again for each time the parent
        // tree names them, they would pass the save's guard on the object streams decoded again.
        const int Decoded = 17 * 1024 * 1024;
        var items = new System.Text.StringBuilder("6 0 R");

        for (var round = 0; round < 7; round++)
        {
            for (var number = 20; number <= 100; number++)
            {
                _ = items.Append(System.Globalization.CultureInfo.InvariantCulture, $" {number} 0 R");
            }
        }

        var file = new HandWrittenFile(version: "1.5");
        var offsets = new Dictionary<int, long>
        {
            [1] = file.Object(1, Catalog),
            [2] = file.Object(2, OnePage),
            [3] = file.Object(3, KeyedPage),
            [5] = file.Object(5, "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 1 >>"),
            [6] = file.Object(6, Paragraph0),
            [9] = file.Object(9, $"<< /Nums [0 [{items}]] >>"),
        };
        offsets[10] = file.PaddedObjectStream(10, [(20, "<< /Foo 1 >>")], Decoded);
        offsets[11] = file.PaddedObjectStream(11, [.. Enumerable.Range(21, 80).Select(number => (number, "<< /Foo 2 >>"))], Decoded);
        file.CompressedCrossReferenceStream(
            200,
            201,
            number => offsets.TryGetValue(number, out var at)
                ? (1, at, 0)
                : number == 20 ? (2, 10, 0) : number is >= 21 and <= 100 ? (2, 11, number - 21) : (0, 0, 0),
            "/Root 1 0 R");

        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file.Bytes);
        var output = new MemoryStream();

        var write = () => PageAssemblyWriter.Write([new PageAssemblyWriter.Part(document, [0])], output, null, default, null);

        write.Should().NotThrow("each object the parent tree names is listed once, and read once");
    }

    [Theory]
    [InlineData(PdfStructurePolicy.Nest, true)]
    [InlineData(PdfStructurePolicy.Drop, false)]
    public void A_key_into_the_parent_tree_an_annotation_written_direct_holds_is_given_anew_or_left_out(PdfStructurePolicy policy, bool kept)
    {
        using var first = Tagged(null);
        using var second = Open(
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 5 5] /StructParent 1 >>] >>",
            "",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] /ParentTree << /Nums [0 [6 0 R] 1 7 0 R] >> /ParentTreeNextKey 2 >>",
            Paragraph0,
            "<< /Type /StructElem /S /Link /P 5 0 R /Pg 3 0 R >>");

        var (_, merged) = Merge(policy, new(first, [0, 1]), new(second, [0]));

        using (merged)
        {
            var link = (PdfDictionary)merged.Pages[(PdfPageIndex)2].Dictionary.GetArray(PdfName.Annots)![0];
            link.ContainsKey(StructParent).Should().Be(kept);

            if (kept)
            {
                Resolve(ParentTreeEntries(merged)[link.GetInteger(StructParent)!.Value]).GetName(S)!.Value.Should().Be("Link", "the key is the output's, not the part's");
            }
        }
    }

    [Fact]
    public void An_entry_of_the_parent_tree_that_names_its_array_through_a_chain_of_references_keeps_its_elements()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 8 0 R] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K 1 >>",
            "9 0 R",
            "[6 0 R 7 0 R]");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var entry = (PdfArray)ParentTreeEntries(extracted)[0].Resolve()!;
        ((PdfDictionary)entry.Resolved(0)).GetName(S)!.Value.Should().Be("P");
        ((PdfDictionary)entry.Resolved(1)).GetName(S)!.Value.Should().Be("Figure", "the array is the object the chain ends at");
    }

    [Theory]
    [InlineData("[6 0 R 7 0 R]")]
    [InlineData("6 0 R")]
    public void An_item_of_the_parent_tree_that_names_its_element_through_a_chain_of_references_keeps_it(string kids)
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            $"<< /Type /StructTreeRoot /K {kids} /ParentTree << /Nums [0 [6 0 R 8 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 5 0 R /Pg 3 0 R /K 1 >>",
            "7 0 R");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var entry = (PdfArray)ParentTreeEntries(extracted)[0].Resolve()!;
        ((PdfDictionary)entry.Resolved(1)).GetName(S)!.Value.Should().Be("Figure", "the element is the object the chain ends at");
        Ref(((PdfDictionary)entry.Resolved(1)).GetRaw(P)).Should().Be(RootId(extracted), "the figure is written once, under the root");
        result.Report.Count(PdfOperationCode.StructureRepaired).Should().Be(0);
    }

    [Fact]
    public void Each_item_of_the_parent_tree_read_through_a_chain_of_references_checks_the_token()
    {
        // Items naming the paragraph through a link each, read to the end of its chain: the token checked before each read.
        static long ChecksOf(int links)
        {
            var bodies = new List<string>
            {
                Catalog,
                OnePage,
                KeyedPage,
                "",
                $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R{string.Concat(Enumerable.Range(7, links).Select(n => $" {n} 0 R"))}]] >> >>",
                Paragraph0,
            };
            bodies.AddRange(Enumerable.Repeat("6 0 R", links));
            using var document = new PdfReader().Open(Builder([.. bodies]).BuildClassic(rootNumber: 1));
            _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);
            return document.Reader.LastOperationChecks;
        }

        // Reading each link to the end of its chain checks the token once, beyond the check the copy of the item makes.
        (ChecksOf(100) - ChecksOf(0)).Should().BeGreaterThanOrEqualTo(200);
    }

    [Theory]
    [InlineData("4 0 R")]
    [InlineData("8 0 R")]
    public void An_element_whose_parent_is_the_root_through_a_chain_of_references_is_written_under_the_root(string parent)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 6 0 R /MarkInfo << /Marked true >> >>",
            OnePage,
            KeyedPage,
            "<< /Type /StructTreeRoot /K 5 0 R /ParentTree << /Nums [0 [5 0 R 7 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 4 0 R /Pg 3 0 R /K 0 >>",
            "4 0 R",
            $"<< /Type /StructElem /S /Figure /P {parent} /Pg 3 0 R /K 1 >>",
            "6 0 R");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        figure.GetName(S)!.Value.Should().Be("Figure");
        Ref(figure.GetRaw(P)).Should().Be(RootId(extracted), "the root is the object the chain ends at");
    }

    [Theory]
    [InlineData("[9 0 R 10 0 R]", 2)]
    [InlineData("9 0 R", 1)]
    [InlineData("[9 0 R 6 0 R]", 1)]
    public void Entries_of_the_parent_tree_that_name_elements_of_an_old_tree_are_left_out_and_reported(string entry, int stale)
    {
        using var document = Open(
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "",
            $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 {entry}] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Sect /P 8 0 R /K [9 0 R 10 0 R] >>",
            "<< /Type /StructTreeRoot /K 7 0 R >>",
            "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K 2 >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be(
            $"The part's structure tree was repaired. Its parent tree named, in {stale} place(s) a page or an object copied keys, an element of a structure tree the catalog no longer names, which an earlier save left behind: each reads null.");
    }

    [Fact]
    public void An_entry_naming_an_element_whose_parent_is_an_old_tree_s_element_through_a_chain_is_left_out_and_reported()
    {
        using var document = Open(
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [9 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Sect /P 8 0 R /K [9 0 R] >>",
            "<< /Type /StructTreeRoot /K 7 0 R >>",
            "<< /Type /StructElem /S /P /P 10 0 R /Pg 3 0 R /K 1 >>",
            "7 0 R");

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be(
            "The part's structure tree was repaired. Its parent tree named, in 1 place(s) a page or an object copied keys, an element of a structure tree the catalog no longer names, which an earlier save left behind: each reads null.");
    }

    [Fact]
    public void A_page_with_no_type_that_names_a_structure_type_is_no_element()
    {
        using var document = Open(
            Catalog,
            OnePage,
            "<< /Parent 2 0 R /StructParents 0 /S /P >>",
            "",
            "<< /Type /StructTreeRoot /K [6 0 R 3 0 R] /ParentTree << /Nums [0 [6 0 R 3 0 R]] >> >>",
            Paragraph0);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Root(extracted).GetArray(K)!.Should().ContainSingle("a page is no element");
        var item = ((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!)[1];
        (item.Resolve() is PdfNull).Should().BeTrue("the parent tree names no element there");
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("listed 1 kid(s)");
    }

    [Fact]
    public void An_element_outside_the_tree_that_its_own_kid_lists_is_written_once()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Sect /Pg 3 0 R /K 8 0 R >>",
            "<< /Type /StructElem /S /Span /P 7 0 R /Pg 3 0 R /K [1 7 0 R] >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var section = (PdfDictionary)((PdfArray)ParentTreeEntries(extracted)[0].Resolve()!).Resolved(1);
        var span = Resolve(section.GetRaw(K));
        span.GetArray(K)!.Should().ContainSingle("the section is written once, above the span").Which.AsInteger().Should().Be(1);
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("listed 1 kid(s)");
    }

    [Fact]
    public void A_custom_type_a_document_maps_to_itself_is_written_unmapped()
    {
        using var document = Tagged("en", "/RoleMap << /Custom /Custom >>", "/Custom");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0, 1]));

        using (merged)
        {
            (Root(merged).GetDictionary(RoleMap)?.Count ?? 0).Should().Be(0, "mapped to itself, a type would loop");
            Paragraph(merged, 0).GetName(S)!.Value.Should().Be("Custom");
        }
    }

    [Fact]
    public void A_type_a_part_uses_plainly_and_maps_to_is_renamed_once()
    {
        using var first = Tagged("en", "/RoleMap << /Bar /H1 >>", "/Bar");
        using var second = Tagged("en", "/RoleMap << /Foo /Bar >>", "/Bar");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Root(merged).GetDictionary(RoleMap)!.GetName(PdfName.Get("Foo"))!.Value.Should().Be("Bar_2");
            Paragraph(merged, 1).GetName(S)!.Value.Should().Be("Bar_2");
        }

        result.Report.Count(PdfOperationCode.StructureTypeRenamed).Should().Be(1);
    }

    [Fact]
    public void A_renamed_identifier_of_64_characters_is_printed_whole()
    {
        var identifier = new string('i', 64);
        using var first = Tagged("en", null, "/P", $"/ID ({identifier})");
        using var second = Tagged("en", null, "/P", $"/ID ({identifier})");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));
        merged.Dispose();

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.StructureIdRenamed).Message.Should().Contain($"({identifier})");
    }

    [Fact]
    public void A_class_defined_by_an_object_of_its_own_equal_to_an_earlier_part_s_is_shared()
    {
        using var first = Tagged("en", "/ClassMap << /Same 10 0 R >>", "/P", "/C /Same", "<< /O /Layout /Color [0 0 1] >>");
        using var second = Tagged("en", "/ClassMap << /Same 10 0 R >>", "/P", "/C /Same", "<< /O /Layout /Color [0 0 1] >>");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Root(merged).GetDictionary(PdfName.Get("ClassMap"))!.Count.Should().Be(1);
        }

        result.Report.Contains(PdfOperationCode.StructureClassRenamed).Should().BeFalse();
    }

    [Fact]
    public void A_class_that_refers_to_an_object_the_file_lacks_is_renamed_though_written_alike()
    {
        // No key tells such a value apart from another, so the later part's class cannot be taken for the earlier one's.
        using var first = Tagged("en", "/ClassMap << /Box << /O /Layout /Note 10 0 R >> >>", "/P", "/C /Box");
        using var second = Tagged("en", "/ClassMap << /Box << /O /Layout /Note 10 0 R >> >>", "/P", "/C /Box");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Root(merged).GetDictionary(PdfName.Get("ClassMap"))!.Count.Should().Be(2);
            Paragraph(merged, 1).GetName(C)!.Value.Should().Be("Box_2");
        }

        result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
    }

    [Fact]
    public void A_class_a_part_names_undefined_that_an_earlier_part_defines_is_renamed_in_its_elements()
    {
        using var first = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 2 >> >>", "/P", "/C /Box");
        using var second = Tagged("en", null, "/P", "/C /Box");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Paragraph(merged, 0).GetName(C)!.Value.Should().Be("Box");
            Paragraph(merged, 1).GetName(C)!.Value.Should().Be("Box_2", "the first part's definition is not the second's");
            Root(merged).GetDictionary(PdfName.Get("ClassMap"))!.Count.Should().Be(1, "the second part defines nothing to carry");
        }

        result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
    }

    [Fact]
    public void A_class_an_earlier_part_names_undefined_is_renamed_where_a_later_part_defines_it()
    {
        using var first = Tagged("en", null, "/P", "/C /Box");
        using var second = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 3 >> >>", "/P", "/C /Box");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Paragraph(merged, 0).GetName(C)!.Value.Should().Be("Box");
            Paragraph(merged, 1).GetName(C)!.Value.Should().Be("Box_2");
            var classMap = Root(merged).GetDictionary(PdfName.Get("ClassMap"))!;
            classMap.ContainsKey(PdfName.Get("Box")).Should().BeFalse("defining it would give the first part's elements a class they lacked");
            classMap.GetDictionary(PdfName.Get("Box_2"))!.GetInteger(PdfName.Get("Padding")).Should().Be(3);
        }

        result.Report.Count(PdfOperationCode.StructureClassRenamed).Should().Be(1);
    }

    [Fact]
    public void Classes_written_as_neither_a_name_nor_an_array_are_carried_as_they_are()
    {
        using var first = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 2 >> >>", "/P", "/C /Box");
        using var second = Tagged("en", "/ClassMap << /Box << /O /Layout /Padding 3 >> >>", "/P", "/C (Box)");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new(first, [0]), new(second, [0]));

        using (merged)
        {
            Paragraph(merged, 1).GetRaw(C).AsText().Should().Be("Box", "only a name names a class");
        }
    }

    [Fact]
    public void An_element_whose_page_is_no_page_is_written_without_one()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree << /Nums [0 [6 0 R]] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 7 0 R /K 0 >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Top(extracted).ContainsKey(Pg).Should().BeFalse("only a page may stand there");
        Top(extracted).GetRaw(K).Should().Be(PdfInteger.Create(0), "its content is not taken for content left out");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void An_identifier_object_many_elements_share_is_decoded_once()
    {
        const int Elements = 5_000;
        var kids = string.Concat(Enumerable.Range(0, Elements).Select(i => $"<< /S /Span /Pg 3 0 R /K {i} /ID 6 0 R >>"));

        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            OnePage,
            KeyedPage,
            $"<< /Type /StructTreeRoot /K [{kids}] >>",
            "",
            $"({new string('i', 1 << 21)})");

        var started = ThreadCpuTime.Used;
        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        // Decoded for each element, the identifier would cost the elements times its length: some 15 seconds here.
        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain($"{Elements - 1} element(s) held an identifier");
    }

    [Fact]
    public void An_object_a_later_row_of_the_catalog_copies_keeps_its_key_into_the_parent_tree()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Names << /Templates << /Names [(form) 7 0 R] >> >> >>",
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 [6 0 R]] >> >>",
            Paragraph0,
            "<< /Type /Template /StructParents 1 >>");

        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        var template = (PdfDictionary)NameTreeReader.Read(extracted, extracted.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Get("Templates")), out _)[0].Value.Resolve()!;
        var entries = ParentTreeEntries(extracted);
        entries.Should().HaveCount(2, "the parent tree is written once every row of the catalog copied the part");
        var element = (PdfDictionary)((PdfArray)entries[template.GetInteger(StructParents)!.Value].Resolve()!).Resolved(0);
        element.GetName(S)!.Value.Should().Be("P");
    }

    [Fact]
    public void A_fresh_name_resumes_from_the_last_suffix_given_for_its_name()
    {
        var taken = new HashSet<string>(StringComparer.Ordinal);

        for (var suffix = 2; suffix < 102; suffix++)
        {
            _ = taken.Add($"X_{suffix}");
        }

        var next = new Dictionary<string, int>(StringComparer.Ordinal);
        var tries = 0;

        StructureMerge.Fresh("X", next, Taken).Should().Be("X_102");
        tries.Should().Be(101);
        tries = 0;
        StructureMerge.Fresh("X", next, Taken).Should().Be("X_103");
        tries.Should().Be(1, "n renames of one name cost n tries");

        bool Taken(string name)
        {
            tries++;
            return taken.Contains(name);
        }
    }

    [Fact]
    public void Each_key_of_the_parent_tree_is_checked_for_cancellation_as_the_document_s_index_reads_it()
    {
        // Each key is checked as the index reads it, once; the rewrite takes the keys the copy met alone, from the index.
        (Checks(KeyedArray(400)) - Checks(KeyedArray(200))).Should().BeGreaterThanOrEqualTo(200);

        // Every key names one array of elements.
        static Func<PdfDocument> KeyedArray(int keys) => () => Open(
            Catalog,
            OnePage,
            KeyedPage,
            "",
            $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [{string.Concat(Enumerable.Range(0, keys).Select(key => $"{key} 7 0 R "))}] >> >>",
            Paragraph0,
            "[6 0 R]");
    }

    [Fact]
    public void Each_object_the_parent_tree_names_that_the_tree_does_not_reach_is_checked_for_cancellation()
    {
        // Each is checked as the index tells whether it is an element, and as the reader reads it: none is here, so none is
        // walked.
        (Checks(Named(400)) - Checks(Named(200))).Should().BeGreaterThanOrEqualTo(2 * 200);

        static Func<PdfDocument> Named(int objects) => () => Open(
        [
            Catalog,
            OnePage,
            KeyedPage,
            string.Empty,
            $"<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R {string.Concat(Enumerable.Range(7, objects).Select(i => $"{i} 0 R "))}]] >> >>",
            Paragraph0,
            .. Enumerable.Range(0, objects).Select(_ => "<< /Padding 0 >>"),
        ]);
    }

    [Fact]
    public void Each_kid_of_an_element_is_checked_for_cancellation()
    {
        // Each kid is checked as the index takes it, and as the reader reads it: none is an element here, so none is entered.
        (Checks(Listing(400)) - Checks(Listing(200))).Should().BeGreaterThanOrEqualTo(2 * 200);

        static Func<PdfDocument> Listing(int kids) => () => Open(
        [
            Catalog,
            OnePage,
            KeyedPage,
            string.Empty,
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R]] >> >>",
            $"<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K [0 {string.Concat(Enumerable.Range(7, kids).Select(i => $"{i} 0 R "))}] >>",
            .. Enumerable.Range(0, kids).Select(_ => "<< /Padding 0 >>"),
        ]);
    }

    [Fact]
    public void Each_element_a_part_writes_is_checked_for_cancellation()
    {
        // One tree, its elements on the page copied or on the page left out: the index's walk is the same, and each element the
        // part keeps is checked as it is made to live, and as each of the part's two walks leaves it — a kid, as each enters it.
        const int Elements = 400;
        (Checks(On(3)) - Checks(On(4))).Should().BeGreaterThanOrEqualTo(4 * Elements);

        static Func<PdfDocument> On(int page) => () => Open(
        [
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /StructTreeRoot /K [{string.Concat(Enumerable.Range(6, Elements).Select(i => $"{i} 0 R "))}] >>",
            .. Enumerable.Range(0, Elements).Select(i => $"<< /Type /StructElem /S /P /P 5 0 R /Pg {page} 0 R /K {i} >>"),
        ]);
    }

    [Fact]
    public void Each_element_the_index_enters_is_checked_for_cancellation()
    {
        // Elements on a page the part leaves out, which it keeps none of: each is checked as the index takes it as a kid and as
        // it enters it, besides the two checks the reader makes as it reads it.
        (Checks(Elements(400)) - Checks(Elements(200))).Should().BeGreaterThanOrEqualTo(4 * 200);

        static Func<PdfDocument> Elements(int elements) => () => Open(
        [
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /StructTreeRoot /K [{string.Concat(Enumerable.Range(6, elements).Select(i => $"{i} 0 R "))}] >>",
            .. Enumerable.Range(0, elements).Select(i => $"<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K {i} >>"),
        ]);
    }

    [Fact]
    public void A_part_climbs_through_each_element_above_its_content_once()
    {
        // Content under a chain of a hundred elements: the first piece kept climbs the chain, each step checked; the others stop
        // at the element that lives already, so that the checks follow the content and the chain, not their product.
        (Checks(Under(400)) - Checks(Under(200))).Should().BeLessThan(4 * 200);

        static Func<PdfDocument> Under(int items) => () => Open(
        [
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R >>",
            string.Empty,
            "<< /Type /StructTreeRoot /K 6 0 R >>",
            .. Enumerable.Range(6, 100).Select(i => $"<< /Type /StructElem /S /Div /P {i - 1} 0 R /Pg 3 0 R /K {i + 1} 0 R >>"),
            $"<< /Type /StructElem /S /P /P 105 0 R /Pg 3 0 R /K [{string.Join(' ', Enumerable.Range(0, items))}] >>",
        ]);
    }

    [Fact]
    public void Each_step_of_a_climb_from_an_element_outside_the_tree_is_checked_for_cancellation()
    {
        // Each ancestor is checked as the climb steps to it, and as the reader reads it.
        (Checks(Chain(400)) - Checks(Chain(200))).Should().BeGreaterThanOrEqualTo(2 * 200);

        // An element the parent tree names under a chain of ancestors no element lists, none listing the one below.
        static Func<PdfDocument> Chain(int ancestors) => () => Open(
        [
            Catalog,
            OnePage,
            KeyedPage,
            "",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            .. Enumerable.Range(0, ancestors + 1).Select(i => i < ancestors ? $"<< /Type /StructElem /S /Div /P {8 + i} 0 R >>" : "<< /Type /StructElem /S /Div >>"),
        ]);
    }

    [Fact]
    public void Each_entry_of_the_role_map_and_each_step_a_standard_type_s_mappings_are_followed_is_checked_for_cancellation()
    {
        // Each entry is checked as it is read, and as the standard type's mappings are followed through it.
        (Checks(Mapped(400)) - Checks(Mapped(200))).Should().BeGreaterThanOrEqualTo(2 * 200);

        // A standard type mapped through a chain of custom ones that does not lead back to it.
        static Func<PdfDocument> Mapped(int types) => () => Tagged(
            "en",
            $"/RoleMap << /P /T0 {string.Concat(Enumerable.Range(0, types - 1).Select(i => $"/T{i} /T{i + 1} "))}>>");
    }

    [Fact]
    public void Each_class_of_the_class_map_is_checked_for_cancellation()
    {
        (Checks(Classes(400)) - Checks(Classes(200))).Should().BeGreaterThanOrEqualTo(200);

        static Func<PdfDocument> Classes(int classes) => () => Tagged(
            "en",
            $"/ClassMap << {string.Concat(Enumerable.Range(0, classes).Select(i => $"/C{i} << /O /Layout /Padding {i} >> "))}>>");
    }

    [Fact]
    public void An_array_of_kids_written_directly_is_read_once_a_walk_however_often_the_cache_lets_go_of_it()
    {
        // A Document element whose kids, an array of its own, are forty sections written directly, each over seventy
        // paragraphs: entering a section's paragraphs reads more objects than a cache of 64 holds, which lets go of the array.
        // It is read once by the index's walk and once by each of the part's two, not once a section.
        const int Sections = 40;
        const int Paragraphs = 70;
        var sections = new List<string>();
        var objects = new List<string>();
        var next = 7;

        for (var section = 0; section < Sections; section++)
        {
            var kids = next;
            sections.Add($"<< /S /Sect /K {kids} 0 R >>");
            objects.Add($"[{string.Join(' ', Enumerable.Range(kids + 1, Paragraphs).Select(p => $"{p} 0 R"))}]");

            for (var paragraph = 0; paragraph < Paragraphs; paragraph++)
            {
                objects.Add($"<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K {(section * Paragraphs) + paragraph} >>");
            }

            next += Paragraphs + 1;
        }

        var bytes = Builder(
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 5 0 R >>",
            "<< /Type /StructElem /S /Document /P 4 0 R /K 6 0 R >>",
            $"[{string.Join(' ', sections)} ({new string('x', 200_000)})]",
            .. objects,
        ]).BuildClassic(rootNumber: 1);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf("\n6 0 obj"u8) + 100_000;

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]));

        using (merged)
        {
            Top(merged).GetArray(K).Should().HaveCount(Sections, "each section lives, its paragraphs on the page");
            source.WatchedReads.Should().BeLessThan(5, "the array is read once a walk, not once for each section it holds");
        }
    }

    [Theory]
    [InlineData("element", "<< /Type /StructElem /S /Span /Pg 3 0 R /K 0 {0} >>", "/K [4 0 R]")]
    [InlineData("content", "<< /Type /MCR /Pg 3 0 R /MCID 0 {0} >>", "/K [4 0 R]")]
    [InlineData("annotation", "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 3 0 R {0} >>", "/K [<< /Type /OBJR /Obj 4 0 R >>]")]
    [InlineData("object a page entry names", "<< /Type /Thumb {0} >>", "/Pg 4 0 R /K 0")]
    public void An_object_the_tree_names_again_is_read_once_however_often_the_cache_lets_go_of_it(string what, string watched, string kids)
    {
        // Two thousand elements each naming one 200 KB object — an element, content, an annotation, what is no page named as
        // one —, under a reader's cache of 64 objects that lets go of it between two elements: it is read once by the index's
        // walk, and once more where the copy writes it, not once an element.
        const int Elements = 2_000;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            string.Format(System.Globalization.CultureInfo.InvariantCulture, watched, $"/Padding ({new string('x', 200_000)})"),
            $"<< /Type /StructTreeRoot /K [{string.Join(' ', Enumerable.Range(6, Elements).Select(e => $"{e} 0 R"))}] >>",
        };

        for (var e = 0; e < Elements; e++)
        {
            bodies.Add($"<< /Type /StructElem /S /P /P 5 0 R {kids} >>");
        }

        var bytes = Builder([.. bodies]).BuildClassic(rootNumber: 1);
        var source = new CountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        source.Watched = bytes.AsSpan().IndexOf("\n4 0 obj"u8) + 100_000;

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]));

        using (merged)
        {
            Root(merged).GetRaw(K).Should().NotBeNull($"the elements naming the {what} are written");
            source.WatchedReads.Should().BeLessThan(5, $"the {what} is read once by the walk, not once for each element that names it");
        }
    }

    [Fact]
    public void An_element_the_walk_entered_is_not_read_again_where_the_parent_tree_or_an_element_outside_the_tree_names_it()
    {
        // Elements 5 and 6 are the tree's, entered by its walk before a hundred others let a cache of 64 go of them. A
        // thousand elements the parent tree alone names have 5 as their parent, a thousand more the root: told by its number,
        // neither 5 nor the root is read again where they name it, so 5 is read as often as 6, and the root a few times.
        const int Fillers = 100;
        const int Held = 1_000;
        const int FirstFiller = 7;
        const int FirstHeld = FirstFiller + Fillers;
        const int FirstUnderRoot = FirstHeld + Held;
        var listed = string.Join(' ', Enumerable.Range(FirstFiller, Fillers).Select(n => $"{n} 0 R"));
        var named = string.Join(' ', Enumerable.Range(FirstFiller, Fillers + (2 * Held)).Select(n => $"{n} 0 R"));
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            $"<< /Type /StructTreeRoot /K [5 0 R 6 0 R {listed}] /ParentTree << /Nums [0 [5 0 R 6 0 R {named}]] >> >>",
            "<< /Type /StructElem /S /Sect /P 4 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Sect /P 4 0 R /Pg 3 0 R /K 1 >>",
        };

        for (var at = 0; at < Fillers + (2 * Held); at++)
        {
            var parent = FirstFiller + at < FirstHeld || FirstFiller + at >= FirstUnderRoot ? 4 : 5;
            bodies.Add($"<< /Type /StructElem /S /P /P {parent} 0 R /Pg 3 0 R /K {2 + at} >>");
        }

        var bytes = Builder([.. bodies]).BuildClassic(rootNumber: 1);
        var source = new OffsetCountingSource(bytes);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]));
        merged.Dispose();

        // A load of an object reads from the byte before the row that places it, as many times as one load does.
        long ReadsOf(int number) => document.Reader.Index.TryGet(number, out var entry) ? source.Reads.GetValueOrDefault(entry.Offset - 1) : -1;
        ReadsOf(6).Should().BePositive();
        ReadsOf(5).Should().Be(ReadsOf(6), "the walk entered both, and the copy writes both");
        ReadsOf(4).Should().BeLessThan(10, "the root is told by its number wherever an element names it, not read once a few elements");
    }

    /// <summary>The checks for cancellation a copy of the first page of what <paramref name="open"/> gives makes.</summary>
    private static long Checks(Func<PdfDocument> open)
    {
        // The first check a canceling monitor reaches without throwing is one past the last the copy makes.
        var (low, high) = (1L, 1L << 22);

        while (low < high)
        {
            var middle = (low + high) / 2;
            using var document = open();

            try
            {
                _ = PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, new OperationMonitor(null, default, middle), null);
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
