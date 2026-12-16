using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A document given as several parts (#944): what its structure holds is read once, by its first part, and each part derives
/// from it what its own pages keep — the same elements, content and parent tree entries a copy of the document of its own
/// would give it.
/// </summary>
public partial class StructureMergeTests
{
    /// <summary>
    /// Documents of two pages whose structure a part of one page prunes: an element over both pages, an element held outside
    /// the tree, elements written directly in others, a plain tree.
    /// </summary>
    public static TheoryData<int> Shapes => [0, 1, 2, 3];

    private static readonly string[][] SharedShapes =
    [
        [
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
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 4 0 R /K 0 >>",
        ],
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 8 0 R] 1 [9 0 R]] >> /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Art /K [8 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 3 0 R /K 1 >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Pg 4 0 R /K 0 >>",
        ],
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K << /S /Sect /K [<< /S /P /Pg 3 0 R /K 0 >> << /S /P /Pg 6 0 R /K 0 >> << /S /Div /K << /S /Span /Pg 3 0 R /K 1 >> >>] >> >>",
            string.Empty,
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
        ],
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> /Lang (en) >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 4 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R] 1 [8 0 R]] >>",
        ],
    ];

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Each_part_of_a_document_given_as_several_writes_what_a_copy_of_the_document_given_once_would(int shape)
    {
        // One instance given three times shares one reading of its structure; three instances of the same file read it each.
        var bytes = Builder(SharedShapes[shape]).BuildClassic(rootNumber: 1);
        using var shared = new PdfReader().Open(bytes);
        using var first = new PdfReader().Open(bytes);
        using var second = new PdfReader().Open(bytes);
        using var third = new PdfReader().Open(bytes);

        foreach (var policy in (PdfStructurePolicy[])[PdfStructurePolicy.Nest, PdfStructurePolicy.Keep])
        {
            var once = Write(policy, new(shared, [1]), new(shared, [0]), new(shared, [1, 0]));
            var copies = Write(policy, new(first, [1]), new(second, [0]), new(third, [1, 0]));

            once.Should().Equal(copies, $"under {policy}, a part's structure follows its pages, not the parts its document is shared by");
        }
    }

    [Fact]
    public void An_element_over_pages_a_part_gives_out_of_order_lists_its_content_in_its_own_order()
    {
        using var document = new PdfReader().Open(Builder(SharedShapes[0]).BuildClassic(rootNumber: 1));

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [1, 0]));

        using (merged)
        {
            var section = Top(merged);
            section.GetName(S)!.Value.Should().Be("Sect");
            var kids = section.GetArray(K)!;
            kids.Count.Should().Be(5, "both pages are given");
            kids[0].Should().Be(PdfInteger.Create(0));
            ((PdfDictionary)kids.Resolved(1)).GetName(PdfName.Type)!.Value.Should().Be("MCR", "the second page's content comes second, as the element lists it");
            Ref(((PdfDictionary)kids.Resolved(2)).GetRaw(PdfName.Get("Obj"))).Should().Be(Ref(merged.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![0]));
            Ref(((PdfDictionary)kids.Resolved(3)).GetRaw(PdfName.Get("Obj"))).Should().Be(Ref(merged.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)![0]));
            kids[4].Should().Be(PdfInteger.Create(1));
        }
    }

    [Fact]
    public void An_entry_of_the_parent_tree_that_is_neither_an_element_nor_an_array_names_nothing()
    {
        // Key 0 names the page's elements; key 1, which an annotation of the page holds, a dictionary written directly.
        using var document = Open(
            Catalog,
            OnePage,
            "<< /Type /Page /Parent 2 0 R /StructParents 0 /Annots [7 0 R] >>",
            string.Empty,
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R] 1 << /S /P >>] >> >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /P 3 0 R /StructParent 1 >>");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]), new PageAssemblyWriter.Part(document, [0]));

        using (merged)
        {
            var entries = ParentTreeEntries(merged);
            entries.Should().HaveCount(2, "each part writes its page's entry, and none for the annotation's key");
            entries.Values.Should().AllSatisfy(entry => entry.Resolve().Should().BeOfType<PdfArray>());
        }
    }

    [Fact]
    public void An_element_the_parent_tree_alone_names_whose_parent_is_no_object_is_written_outside_the_tree_by_each_part()
    {
        using var document = Open(
            Catalog,
            OnePage,
            KeyedPage,
            string.Empty,
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree << /Nums [0 [6 0 R 7 0 R]] >> >>",
            Paragraph0,
            "<< /Type /StructElem /S /Figure /P 9 0 R /Pg 3 0 R /K 1 >>");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]), new PageAssemblyWriter.Part(document, [0]));

        using (merged)
        {
            foreach (var page in (int[])[0, 1])
            {
                var key = merged.Pages[(PdfPageIndex)page].Dictionary.GetInteger(StructParents)!.Value;
                var figure = (PdfDictionary)((PdfArray)ParentTreeEntries(merged)[key].Resolve()!).Resolved(1);
                figure.GetName(S)!.Value.Should().Be("Figure");
                figure.ContainsKey(P).Should().BeFalse("the object its /P names is none");
                Ref(figure.GetRaw(Pg)).Should().Be(merged.Pages[(PdfPageIndex)page].Id);
            }
        }
    }

    [Theory]
    [InlineData("8 0 R")]
    [InlineData("8")]
    public void Content_on_what_is_no_page_is_kept_by_every_part(string page)
    {
        // The element's /Pg names an integer, through an object or directly: its content lies on no page the copy can
        // name, which each part keeps.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            $"<< /Type /StructElem /S /Note /P 5 0 R /Pg {page} /K 0 >>",
            "7");

        var (result, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]), new PageAssemblyWriter.Part(document, [1]));

        using (merged)
        {
            var parts = Resolve(Root(merged).GetRaw(K)).GetArray(K)!;
            var first = ((PdfDictionary)parts.Resolved(0)).GetArray(K)!;
            var second = ((PdfDictionary)parts.Resolved(1)).GetArray(K)!;
            first.Select(kid => ((PdfDictionary)kid.Resolve()!).GetName(S)!.Value).Should().Equal("P", "Note");
            second.Select(kid => ((PdfDictionary)kid.Resolve()!).GetName(S)!.Value).Should().Equal("Note");
            ((PdfDictionary)second.Resolved(0)).ContainsKey(Pg).Should().BeFalse("what it names is no page");
            result.Report.Count(PdfOperationCode.StructurePruned).Should().Be(1, "the second part leaves the first page's paragraph out");
        }
    }

    [Fact]
    public void A_document_given_as_a_part_a_page_reads_its_structure_once()
    {
        // Three hundred single-page parts of a document of five elements a page, under a reader's cache of 64 objects: its
        // parent tree, and an element of its last page, each a 200 KB object the cache lets go of, are read a few times in
        // all, not once a part.
        const int Pages = 300;
        const int PerPage = 5;
        var padding = new string('x', 200_000);
        var first = 6;
        var bodies = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 3 0 R /MarkInfo << /Marked true >> >>",
            $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(0, Pages).Select(p => $"{first + p} 0 R"))}] /Count {Pages} /MediaBox [0 0 10 10] >>",
            $"<< /Type /StructTreeRoot /K 4 0 R /ParentTree 5 0 R /ParentTreeNextKey {Pages} >>",
            $"<< /Type /StructElem /S /Document /P 3 0 R /K [{string.Join(' ', Enumerable.Range(0, Pages * PerPage).Select(e => $"{first + Pages + e} 0 R"))}] >>",
            $"<< /Nums [{string.Join(' ', Enumerable.Range(0, Pages).Select(p => $"{p} [{string.Join(' ', Enumerable.Range(0, PerPage).Select(e => $"{first + Pages + (p * PerPage) + e} 0 R"))}]"))}] /Padding ({padding}) >>",
        };

        for (var p = 0; p < Pages; p++)
        {
            bodies.Add($"<< /Type /Page /Parent 2 0 R /StructParents {p} >>");
        }

        for (var e = 0; e < Pages * PerPage; e++)
        {
            var alt = e == (Pages * PerPage) - 1 ? $" /Alt ({padding})" : string.Empty;
            bodies.Add($"<< /Type /StructElem /S /P /P 4 0 R /Pg {first + (e / PerPage)} 0 R /K {e % PerPage}{alt} >>");
        }

        var bytes = Builder([.. bodies]).BuildClassic(rootNumber: 1);
        var tree = new CountingSource(bytes) { Watched = bytes.AsSpan().IndexOf("\n5 0 obj"u8) + 100_000 };
        var last = new CountingSource(bytes) { Watched = bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"\n{first + Pages + (Pages * PerPage) - 1} 0 obj")) + 100_000 };

        foreach (var source in (CountingSource[])[tree, last])
        {
            using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
            var watched = source.Watched;
            source.Watched = -1;
            var parts = new PageAssemblyWriter.Part[Pages];

            for (var p = 0; p < Pages; p++)
            {
                parts[p] = new PageAssemblyWriter.Part(document, [p]);
            }

            source.Watched = watched;
            var (result, merged) = Merge(PdfStructurePolicy.Nest, parts);

            using (merged)
            {
                result.Report.Entries.Should().HaveCount(Pages, "each part prunes the elements of the other pages");
                ParentTreeEntries(merged).Should().HaveCount(Pages);
                source.WatchedReads.Should().BeLessThan(4, "the document's structure is read once, then each part reads the elements its page keeps");
            }
        }
    }

    [Fact]
    public void A_document_tagged_or_untagged_only_after_its_analysis_is_written_by_each_of_its_parts()
    {
        // The caller's stream is to stay unchanged; one that gives a document untagged, then tagged, at any of its openings
        // has its parts written still, the structure followed or not as each opening has it.
        // The two as long, so that the plan's fingerprint of the stream's bytes cannot tell them apart.
        const string Tree = "/StructTreeRoot 5 0 R /MarkInfo << /Marked true >>";
        var tagged = Builder(TaggedBodies(Tree)).BuildClassic(rootNumber: 1);
        var untagged = Builder(TaggedBodies(new string(' ', Tree.Length))).BuildClassic(rootNumber: 1);
        var assembler = new PdfAssembler();
        var calls = 0;
        var limit = int.MaxValue;
        Func<Stream> factory = () => new MemoryStream(++calls <= limit ? untagged : tagged);
        PdfAssemblyPart[] parts =
        [
            PdfAssemblyPart.FromStream(factory, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] }),
            PdfAssemblyPart.FromStream(factory, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
        ];

        _ = assembler.Write(assembler.Analyze(parts), new MemoryStream());
        var openings = calls;

        for (limit = 0; limit <= openings; limit++)
        {
            calls = 0;
            var act = () => assembler.Write(assembler.Analyze(parts), new MemoryStream());
            act.Should().NotThrow($"the document is untagged at its first {limit} openings");
        }

        static string[] TaggedBodies(string tree) =>
        [
            $"<< /Type /Catalog /Pages 2 0 R {tree} >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 0 >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 9 0 R /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 4 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R] 1 [8 0 R]] >>",
        ];
    }

    [Theory]
    [InlineData("<< /Type /StructElem /S /P /P 6 0 R /Pg 4 0 R /K 0 >>", "42", "a structure element is gone")]
    [InlineData("<< /Type /StructElem /S /P /P 6 0 R /Pg 4 0 R /K [5 0] >>", "<< /Type /StructElem /S /P /P 6 0 R /Pg 4 0 R /K [5] >>", "a structure element's content is gone")]
    [InlineData("<< /Type /StructElem /S /Sect /P 6 0 R /K [<< /S /P /Pg 4 0 R /K 0 >>] >>", "<< /Type /StructElem /S /Sect /P 6 0 R /K [] >>", "a structure element is gone")]
    public void What_another_opening_of_the_document_holds_no_more_refuses_the_write(string element, string changed, string what)
    {
        // A stream whose last opening gives another document under the same numbers: an element the first part's walk found
        // is no element there, or holds no content where the walk found some, which tells the document changed.
        var first = Builder(Bodies(element)).BuildClassic(rootNumber: 1);
        // As long as the first, so that the plan's fingerprint of the stream's bytes cannot tell them apart.
        var other = Builder(Bodies(changed.PadRight(element.Length))).BuildClassic(rootNumber: 1);
        var calls = 0;
        var limit = int.MaxValue;
        Func<Stream> factory = () => new MemoryStream(++calls <= limit ? first : other);
        var assembler = new PdfAssembler();
        PdfAssemblyPart[] parts =
        [
            PdfAssemblyPart.FromStream(factory, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] }),
            PdfAssemblyPart.FromStream(factory, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
        ];

        _ = assembler.Write(assembler.Analyze(parts), new MemoryStream());
        limit = calls - 1;
        calls = 0;
        var act = () => assembler.Write(assembler.Analyze(parts), new MemoryStream());

        act.Should().Throw<ArgumentException>().WithMessage($"A part changed since it was analyzed: {what}.*");

        static string[] Bodies(string second) =>
        [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /StructTreeRoot /K 6 0 R >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R] >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K 0 >>",
            second,
        ];
    }

    [Fact]
    public void An_array_of_the_parent_tree_an_entry_names_through_another_object_keeps_the_entry_that_names_it_directly()
    {
        // Key 0 names object 12, which only refers on to the array key 1 names: key 1 keeps its array, and the page its
        // elements.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 1 >>",
            string.Empty,
            "<< /Type /StructTreeRoot /K [6 0 R 7 0 R] /ParentTree << /Nums [0 12 0 R 1 10 0 R] >> /ParentTreeNextKey 2 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 1 >>",
            string.Empty,
            string.Empty,
            "[6 0 R 7 0 R]",
            string.Empty,
            "10 0 R");

        var (_, merged) = Merge(PdfStructurePolicy.Nest, new PageAssemblyWriter.Part(document, [0]));

        using (merged)
        {
            var key = merged.Pages[(PdfPageIndex)0].Dictionary.GetInteger(StructParents)!.Value;
            var elements = (PdfArray)ParentTreeEntries(merged)[key].Resolve()!;
            elements.Select(element => element.Resolve()).Should().AllBeOfType<PdfDictionary>("the page's content keeps its two elements")
                .And.HaveCount(2);
        }
    }
}
