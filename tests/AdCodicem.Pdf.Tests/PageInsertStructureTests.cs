using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.PageInsertTests;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// #1038: <see cref="PdfPageCollection.Insert"/> carries the logical structure of the pages inserted into the document's
/// structure tree in place, the document's elements, keys and identifiers staying where they are.
/// </summary>
public class PageInsertStructureTests
{
    private const string Kraxi = "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf";

    /// <summary>An XMP packet that claims PDF/UA-1.</summary>
    private const string AccessibleMetadata = """
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="1"/>
        </rdf:RDF></x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName ID = PdfName.Get("ID");
    private static readonly PdfName IDTree = PdfName.Get("IDTree");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName ClassMap = PdfName.Get("ClassMap");
    private static readonly PdfName Namespaces = PdfName.Get("Namespaces");
    private static readonly PdfName ParentTree = PdfName.Get("ParentTree");
    private static readonly PdfName ParentTreeNextKey = PdfName.Get("ParentTreeNextKey");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName Suspects = PdfName.Get("Suspects");

    [Theory]
    [MemberData(nameof(Modes), MemberType = typeof(PageInsertTests))]
    public void The_structure_of_the_pages_inserted_goes_into_the_documents_tree(PdfSaveMode mode)
    {
        using var document = Tagged(["A", "B"]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Number(document.Catalog!.GetRaw(PdfName.StructTreeRoot)!).Should().Be(3, "the root is written again under its number");
        Number(Root(document).GetRaw(K)!).Should().Be(5, "the root still lists the document's Document element");
        var listed = Kids(Resolve(Root(document).GetRaw(K)!));
        Number(listed[0]).Should().Be(12);
        Number(listed[2]).Should().Be(15);
        Number(Resolve(listed[1]).GetRaw(P)!).Should().Be(5);
        using var saved = Reopen(document, mode);
        Texts(saved.Pages).Should().Equal("A", "x", "B");
        var root = Root(saved);
        var element = Resolve(root.GetRaw(K)!);
        var kids = Kids(element);
        kids.Should().HaveCount(3);
        Resolve(kids[0]).GetRaw(Pg)!.Resolve().Should().BeSameAs(saved.Pages[(PdfPageIndex)0].Dictionary);
        Resolve(kids[2]).GetRaw(Pg)!.Resolve().Should().BeSameAs(saved.Pages[(PdfPageIndex)2].Dictionary);
        var part = Resolve(kids[1]);
        Type(part).Should().Be("Part");
        part.GetRaw(P)!.Resolve().Should().BeSameAs(element);

        // The source's root listed its own Document element: it goes under the Part, its paragraph under it.
        var inserted = Resolve(Kids(Resolve(Kids(part)[0]))[0]);
        Type(inserted).Should().Be("P");
        inserted.GetRaw(Pg)!.Resolve().Should().BeSameAs(saved.Pages[(PdfPageIndex)1].Dictionary);

        saved.Pages[(PdfPageIndex)0].Dictionary.GetInteger(StructParents).Should().Be(0);
        saved.Pages[(PdfPageIndex)1].Dictionary.GetInteger(StructParents).Should().Be(2, "the pages' keys start past the document's");
        saved.Pages[(PdfPageIndex)2].Dictionary.GetInteger(StructParents).Should().Be(1);
        root.GetInteger(ParentTreeNextKey).Should().Be(3);
        var entries = Entries(root);
        entries.Select(entry => entry.Key).Should().Equal(0, 1, 2);
        ((PdfArray)entries[0].Value.Resolve()!)[0].Resolve().Should().BeSameAs(kids[0].Resolve());
        ((PdfArray)entries[1].Value.Resolve()!)[0].Resolve().Should().BeSameAs(kids[2].Resolve());
        ((PdfArray)entries[2].Value.Resolve()!)[0].Resolve().Should().BeSameAs(inserted);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    public void The_pages_elements_go_after_the_element_of_the_page_before_them(int index, int place)
    {
        using var document = Tagged(["A", "B"]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)index, source);

        var kids = Kids(Resolve(Root(document).GetRaw(K)!));
        kids.Select(Type).Should().HaveCount(3);
        Type(kids[place]).Should().Be("Part");
    }

    [Fact]
    public void A_page_before_them_with_no_entry_leads_to_an_earlier_page_and_its_element_stays_before_them()
    {
        // Paragraph 15 is page 1's, which no entry of the parent tree names: its /Pg keeps it before them.
        using var document = Tagged(["A", "B", "C"], page: index => index == 1 ? string.Empty : $"/StructParents {index}");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)2, source);

        var kids = Kids(Resolve(Root(document).GetRaw(K)!));
        kids.Select(kid => Type(kid)).Should().Equal("P", "P", "Part", "P");
        kids.Take(2).Select(Number).Should().Equal(12, 15);
    }

    [Fact]
    public void Where_the_root_lists_its_elements_the_pages_elements_go_among_them()
    {
        using var document = Tagged(["A", "B"], wrapped: false);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Root(document));
        kids.Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
        Number(Resolve(kids[1]).GetRaw(P)!).Should().Be(3, "the Part's parent is the root");
        document.Changes!.TryGet(5, out _).Should().BeFalse();
    }

    [Fact]
    public void Under_keep_the_pages_top_level_elements_go_directly_under_the_documents_element()
    {
        using var document = Tagged(["A", "B"]);
        using var source = Tagged(["x", "y"], wrapped: false);

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { Structure = PdfStructurePolicy.Keep });

        var kids = Kids(Resolve(Root(document).GetRaw(K)!));
        kids.Should().HaveCount(4);
        Number(kids[0]).Should().Be(12);
        Number(kids[3]).Should().Be(15);
        Number(Resolve(kids[1]).GetRaw(P)!).Should().Be(5);
    }

    [Theory]
    [InlineData(PdfStructurePolicy.Nest, false)]
    [InlineData(PdfStructurePolicy.Drop, true)]
    public void Under_drop_the_pages_untagged_take_the_documents_accessibility_claims_away(PdfStructurePolicy policy, bool removed)
    {
        using var document = new PdfReader().Open(Corpus.Read(Kraxi), cancellationToken: TestContext.Current.CancellationToken);
        using var source = new PdfReader().Open(Corpus.Read(Kraxi), cancellationToken: TestContext.Current.CancellationToken);

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { Structure = policy });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        var claims = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).ToList();
        claims.Select(entry => entry.Message).Should().Equal(
            removed
                ? ["The PDF/A-2a claim was removed: the logical structure of part 1 is left out.", "The PDF/UA-1 claim was removed: the logical structure of part 1 is left out."]
                : []);
        claims.Should().OnlyContain(entry => entry.Part == 1);
    }

    [Theory]
    [InlineData(PdfStructurePolicy.Nest)]
    [InlineData(PdfStructurePolicy.Drop)]
    public void An_untagged_part_takes_the_documents_accessibility_claim_away_as_untagged_whatever_the_policy(PdfStructurePolicy policy)
    {
        using var document = Tagged(["A"], catalog: "/Metadata 40 0 R", more: builder => builder.Stream(40, "/Type /Metadata /Subtype /XML", AccessibleMetadata));
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            $"<< /Type /Metadata /Subtype /XML /Length {Encoding.UTF8.GetByteCount(AccessibleMetadata)} >>\nstream\n{AccessibleMetadata}\nendstream");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { Structure = policy });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
            .Which.Message.Should().Be("The PDF/UA-1 claim was removed: part 1 is not tagged.");
    }

    [Fact]
    public void Under_drop_an_untagged_part_is_reported_outside_the_documents_structure()
    {
        using var document = Tagged(["A"]);
        using var source = Open("<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked false >> >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>", "<< /Type /Page /Parent 2 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { Structure = PdfStructurePolicy.Drop });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UntaggedPart).Which.Part.Should().Be(1);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped);
    }

    [Fact]
    public void Under_drop_the_documents_structure_stays_as_it_is_and_the_pages_lose_theirs()
    {
        using var document = Tagged(["A"]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { Structure = PdfStructurePolicy.Drop });

        document.Changes!.TryGet(3, out _).Should().BeFalse("the document's root is not written again");
        document.Changes!.TryGet(5, out _).Should().BeFalse();
        document.Pages[(PdfPageIndex)1].Dictionary.ContainsKey(StructParents).Should().BeFalse();
        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureDropped).Which.Part.Should().Be(1);
        Kids(Resolve(Root(document).GetRaw(K)!)).Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(Modes), MemberType = typeof(PageInsertTests))]
    public void A_document_with_no_structure_gets_the_pages_alone(PdfSaveMode mode)
    {
        // The document's page holds a key no tree holds: the pages' keys start past it.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Lang (fr) >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /StructParents 7 >>");
        using var source = Tagged(["x"], catalog: "/Lang (en)");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.UntaggedPart).Which.Message
            .Should().Be("The document has no logical structure: its content is outside the structure the pages inserted bring.");
        using var saved = Reopen(document, mode);
        saved.Catalog!.GetText(PdfName.Lang).Should().Be("fr");
        saved.Catalog!.GetDictionary(PdfName.MarkInfo)!.GetBoolean(PdfName.Get("Marked"), false).Should().BeTrue();
        var element = Resolve(Root(saved).GetRaw(K)!);
        Type(element).Should().Be("Document");
        var part = Resolve(Kids(element).Single());
        Type(part).Should().Be("Part");
        part.GetText(PdfName.Lang).Should().Be("en");
        saved.Pages[(PdfPageIndex)0].Dictionary.GetInteger(StructParents).Should().Be(7);
        saved.Pages[(PdfPageIndex)1].Dictionary.GetInteger(StructParents).Should().Be(8);
    }

    [Fact]
    public void The_pages_language_goes_on_their_part_and_the_document_keeps_its_own()
    {
        using var document = Tagged(["A"], catalog: "/Lang (fr)");
        using var source = Tagged(["x"], catalog: "/Lang (en)");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Catalog!.GetText(PdfName.Lang).Should().Be("fr");
        var part = Resolve(Kids(Resolve(Root(document).GetRaw(K)!))[1]);
        part.GetText(PdfName.Lang).Should().Be("en");
    }

    [Fact]
    public void A_type_the_document_maps_otherwise_is_renamed_in_the_pages()
    {
        using var document = Tagged(["A"], root: "/RoleMap << /Custom /P >>", type: "Custom");
        using var source = Tagged(["x"], root: "/RoleMap << /Custom /H1 >>", type: "Custom");

        document.Pages.Insert((PdfPageIndex)1, source);

        var map = Root(document).GetDictionary(RoleMap)!;
        map.GetRaw(PdfName.Get("Custom")).AsName()!.Value.Should().Be("P");
        map.GetRaw(PdfName.Get("Custom_2")).AsName()!.Value.Should().Be("H1");
        Type(document.GetObject(new PdfObjectId(12))).Should().Be("Custom", "the document's elements keep their types");
        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.StructureTypeRenamed);
    }

    [Fact]
    public void A_class_of_the_documents_name_is_renamed_in_the_pages()
    {
        using var document = Tagged(["A"], root: "/ClassMap << /c << /O /Layout /Placement /Block >> >>", element: _ => "/C /c");
        using var source = Tagged(["x"], root: "/ClassMap << /c << /O /Layout /Placement /Inline >> >>", element: _ => "/C /c");

        document.Pages.Insert((PdfPageIndex)1, source);

        var classes = Root(document).GetDictionary(ClassMap)!;
        classes.GetDictionary(PdfName.Get("c"))!.GetRaw(PdfName.Get("Placement")).AsName()!.Value.Should().Be("Block");
        classes.GetDictionary(PdfName.Get("c_2"))!.GetRaw(PdfName.Get("Placement")).AsName()!.Value.Should().Be("Inline");
    }

    [Fact]
    public void An_identifier_the_document_holds_is_renamed_in_the_pages()
    {
        using var document = Tagged(["A"], root: "/IDTree << /Names [(x) 12 0 R] >>", element: _ => "/ID (x)");
        using var source = Tagged(["x"], element: _ => "/ID (x)");

        document.Pages.Insert((PdfPageIndex)1, source);

        var tree = (PdfArray)Root(document).GetDictionary(IDTree)!.GetRaw(PdfName.Get("Names"))!.Resolve()!;
        tree.Should().HaveCount(4);
        ((PdfString)tree[0].Resolve()!).ToText().Should().Be("x");
        Number(tree[1]).Should().Be(12);
        ((PdfString)tree[2].Resolve()!).ToText().Should().Be("x_2");
        Resolve(tree[3]).GetText(ID).Should().Be("x_2");
    }

    [Fact]
    public void A_rename_takes_past_the_names_the_document_and_the_pages_hold()
    {
        // x collides; x_2 is the document's, x_3 the pages' own: x becomes x_4.
        using var document = Tagged(["A", "B"], root: "/IDTree << /Names [(x) 12 0 R (x_2) 15 0 R] >>", element: index => index == 0 ? "/ID (x)" : "/ID (x_2)");
        using var source = Tagged(["x", "y"], element: index => index == 0 ? "/ID (x)" : "/ID (x_3)");

        document.Pages.Insert((PdfPageIndex)2, source);

        var tree = (PdfArray)Root(document).GetDictionary(IDTree)!.GetRaw(PdfName.Get("Names"))!.Resolve()!;
        Enumerable.Range(0, tree.Count / 2).Select(at => ((PdfString)tree[2 * at].Resolve()!).ToText()).Should().Equal("x", "x_2", "x_3", "x_4");
    }

    [Fact]
    public void The_documents_identifier_tree_stays_as_it_is_where_the_pages_hold_no_identifier()
    {
        using var document = Tagged(["A"], root: "/IDTree 7 0 R", element: _ => "/ID (x)", extra: [(7, "<< /Names [(x) 12 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Number(Root(document).GetRaw(IDTree)!).Should().Be(7);
        document.Changes!.TryGet(7, out _).Should().BeFalse();
    }

    [Fact]
    public void The_documents_root_keeps_what_the_merge_does_not_extend_and_concatenates_what_it_does()
    {
        using var document = Tagged(["A"], root: "/Namespaces [<< /Type /Namespace /NS (a) >>] /Odd (kept)", marks: "<< /Marked true /Suspects true >>");
        using var source = Tagged(["x"], root: "/Namespaces [<< /Type /Namespace /NS (b) >>]");

        document.Pages.Insert((PdfPageIndex)1, source);

        var root = Root(document);
        root.GetText(PdfName.Get("Odd")).Should().Be("kept");
        root.GetArray(Namespaces)!.Select(space => ((PdfDictionary)space.Resolve()!).GetText(PdfName.Get("NS"))).Should().Equal("a", "b");
        document.Catalog!.GetDictionary(PdfName.MarkInfo)!.GetBoolean(Suspects, false).Should().BeTrue();
    }

    [Fact]
    public void The_Part_element_of_pages_inserted_in_a_document_in_PDF_2_0_is_in_that_version_s_namespace()
    {
        var file = PdfUA2Document.Build();
        using var document = new PdfReader().Open(file);
        using var source = new PdfReader().Open(file);

        document.Pages.Insert((PdfPageIndex)1, source);

        var root = Root(document);
        var part = Kids(Resolve(Kids(root).Should().ContainSingle().Subject)).Single(kid => Type(kid) == "Part");
        var space = Resolve(part).GetRaw(PdfName.Get("NS"))!;
        Resolve(space).GetText(PdfName.Get("NS")).Should().Be("http://iso.org/pdf2/ssn");
        root.GetArray(Namespaces)!.Select(Number).Should().Contain(Number(space)).And.StartWith(16).And.HaveCount(3);
        document.PendingReport.Entries.Should().BeEmpty();
    }

    [Fact]
    public void The_pages_keys_start_past_the_next_key_the_document_names()
    {
        using var document = Tagged(["A"], next: 10);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Pages[(PdfPageIndex)1].Dictionary.GetInteger(StructParents).Should().Be(10);
        Root(document).GetInteger(ParentTreeNextKey).Should().Be(11);
    }

    [Fact]
    public void The_documents_entries_are_written_in_order_of_their_keys_each_once()
    {
        using var document = Tagged(["A", "B"], tree: "<< /Nums [1 [15 0 R] 0 [12 0 R] 1 [12 0 R]] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)2, source);

        var entries = Entries(Root(document));
        entries.Select(entry => entry.Key).Should().Equal(0, 1, 2);
        Number(((PdfArray)entries[1].Value.Resolve()!)[0]).Should().Be(15, "a key met again keeps the value met first");
    }

    [Theory]
    [InlineData(null, 2147483647L, null)]
    [InlineData(null, 4294967296L, null)]
    [InlineData("<< /Nums [0 [12 0 R] 2147483646 [12 0 R]] >>", 1L, null)]
    [InlineData("<< /Nums [0 [12 0 R] 9223372036854775807 [12 0 R]] >>", 1L, null)]
    [InlineData(null, 1L, "/StructParents 2147483647")]
    [InlineData(null, 1L, "/StructParents 9223372036854775807")]
    public void A_key_left_past_the_greatest_one_refuses_the_insertion(string? tree, long next, string? keys)
    {
        // Through the next key the root names, a key of its parent tree, a key a page holds.
        using var document = Tagged(["A"], tree: tree, next: next, page: keys is null ? null : _ => keys);
        using var source = Tagged(["x"]);
        var version = document.ChangeVersion;

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<InvalidOperationException>().WithMessage("*no*left for the pages inserted*Structure*");
        document.ChangeVersion.Should().Be(version);
        document.Pages.Count.Should().Be(1);
    }

    [Theory]
    [InlineData("1 0 R")]
    [InlineData("2 0 R")]
    [InlineData("10 0 R")]
    [InlineData("8 0 R")]
    public void A_root_whose_number_is_no_root_of_its_own_is_written_under_another(string named)
    {
        // The catalog, the page tree, a page, a stream: none is written over.
        using var document = Tagged(["A"], named: named, more: builder => builder.Stream(8, "/Type /StructTreeRoot /K 12 0 R", string.Empty));
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var written = ((PdfReference)document.Catalog!.GetRaw(PdfName.StructTreeRoot)!).Id.Number;
        written.Should().NotBe(int.Parse(named.Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture));
        document.Pages[(PdfPageIndex)0].Dictionary.GetName(PdfName.Type)!.Value.Should().Be("Page");
    }

    [Fact]
    public void A_root_whose_number_is_the_forms_is_written_under_another()
    {
        using var document = Tagged(["A"], named: "7 0 R", catalog: "/AcroForm 7 0 R", extra: [(7, "<< /Fields [] /Type /StructTreeRoot /K 12 0 R >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Number(document.Catalog!.GetRaw(PdfName.StructTreeRoot)!).Should().NotBe(7);
        document.Changes!.TryGet(7, out _).Should().BeFalse("the form is not written over");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void A_document_element_that_is_no_element_of_its_own_is_not_written_over(int number)
    {
        // The catalog, the form, a stream, a page: the pages' elements go under the root, beside it.
        using var document = Tagged(
            ["A"],
            kids: $"{number} 0 R",
            catalog: number == 1 ? "/S /Document /AcroForm 7 0 R" : "/AcroForm 7 0 R",
            page: _ => number == 10 ? "/StructParents 0 /S /Document" : "/StructParents 0",
            extra: [(7, "<< /Fields [] /S /Document >>")],
            more: builder => builder.Stream(8, "/S /Document /K 12 0 R", string.Empty));
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Root(document));
        kids.Should().HaveCount(2);
        Number(kids[0]).Should().Be(number);
        Type(kids[1]).Should().Be("Part");
        document.Changes!.TryGet(number, out _).Should().Be(number == 1, "the catalog alone is written again, as an insertion writes it");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, "Sect", "")]
    [InlineData(PdfSaveMode.Incremental, "Chapter", "/RoleMap << /Chapter /Sect >>")]
    [InlineData(PdfSaveMode.FullRewrite, "Document", "")]
    [InlineData(PdfSaveMode.FullRewrite, "DocumentFragment", "")]
    [InlineData(PdfSaveMode.FullRewrite, "Part", "")]
    [InlineData(PdfSaveMode.FullRewrite, "Art", "")]
    [InlineData(PdfSaveMode.FullRewrite, "Div", "")]
    [InlineData(PdfSaveMode.FullRewrite, "NonStruct", "")]
    public void A_section_that_runs_on_past_them_takes_the_pages_elements(PdfSaveMode mode, string type, string roles)
    {
        using var document = Section(type, roles);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var section = Resolve(Kids(Resolve(Kids(Root(document))[0]))[0]);
        var kids = Kids(section);
        kids.Select(kid => Type(kid)).Should().Equal("P", "Part", "P", "P");
        Number(Resolve(kids[1]).GetRaw(P)!).Should().Be(30);
        document.Changes!.TryGet(5, out _).Should().BeFalse("the Document element lists the section as it did");
        using var saved = Reopen(document, mode);
        Kids(Resolve(Kids(Resolve(Kids(Root(saved))[0]))[0])).Select(kid => Type(kid)).Should().Equal("P", "Part", "P", "P");
    }

    [Fact]
    public void A_page_after_them_with_no_content_leads_to_the_element_of_a_later_page()
    {
        using var document = Section("Sect", string.Empty, keys: i => i == 1 ? string.Empty : $"/StructParents {i}");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0])).Select(kid => Type(kid)).Should().Equal("P", "Part", "P", "P");
    }

    [Fact]
    public void Where_no_page_after_them_holds_content_they_go_after_the_content_before_them()
    {
        using var document = Section("Sect", string.Empty, keys: i => i == 0 ? "/StructParents 0" : string.Empty);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        // Section 30 holds the content before them; nothing says it runs on past them.
        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Sect", "Part");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void What_follows_the_content_before_them_and_holds_content_of_a_page_before_them_stays_before_them_whatever_follows(bool tagged)
    {
        // Note 30 holds content of page 0 after paragraph 15 of page 1; page 2 holds paragraph 18, or no content at all.
        using var document = Tagged(
            ["A", "B", "C"],
            page: i => i < 2 || tagged ? $"/StructParents {i}" : string.Empty,
            tree: $"<< /Nums [0 [12 0 R 30 0 R] 1 [15 0 R] {(tagged ? "2 [18 0 R]" : string.Empty)}] >>",
            wrapper: $"<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R 15 0 R 30 0 R {(tagged ? "18 0 R" : string.Empty)}] >>",
            extra: [(30, "<< /Type /StructElem /S /Note /P 5 0 R /Pg 10 0 R /K << /Type /MCR /Pg 10 0 R /MCID 1 >> >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)2, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal(tagged ? ["P", "P", "Note", "Part", "P"] : ["P", "P", "Note", "Part"]);
    }

    [Fact]
    public void A_kid_that_is_no_dictionary_leads_no_further_down()
    {
        // Paragraph 12 names as parent object 50, a number the Document element lists.
        using var document = Tagged(
            ["A", "B", "C"],
            parent: i => i == 0 ? 50 : 5,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [50 0 R 15 0 R 18 0 R] >>",
            extra: [(50, "42")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Resolve(Kids(Root(document))[0]));
        Number(kids[0]).Should().Be(50);
        kids.Skip(1).Select(kid => Type(kid)).Should().Equal("Part", "P", "P");
    }

    [Fact]
    public void The_pages_elements_go_down_every_grouping_element_that_runs_on_past_them()
    {
        // Section 30 holds division 31, which holds the paragraphs of pages 0 and 1, and the paragraph of page 2.
        using var document = Section(
            "Sect",
            string.Empty,
            kids: "[31 0 R 18 0 R]",
            parent: i => i < 2 ? 31 : 30,
            more: [(31, "<< /Type /StructElem /S /Div /P 30 0 R /K [12 0 R 15 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var section = Resolve(Kids(Resolve(Kids(Root(document))[0]))[0]);
        Kids(section).Select(kid => Type(kid)).Should().Equal("Div", "P");
        var division = Kids(section)[0];
        Kids(Resolve(division)).Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
        Number(Resolve(Kids(Resolve(division))[1]).GetRaw(P)!).Should().Be(31);
        document.Changes!.TryGet(30, out _).Should().BeFalse("the section lists the division as it did");
    }

    [Fact]
    public void Content_of_a_section_of_its_own_after_them_keeps_them_in_that_section()
    {
        // Page 1's content is the section's own; the division before them, which it does not run into, stays whole.
        using var document = Section(
            "Sect",
            string.Empty,
            kids: "[31 0 R 15 0 R 18 0 R]",
            parent: i => i == 0 ? 31 : 30,
            tree: "<< /Nums [0 [12 0 R] 1 [30 0 R] 2 [18 0 R]] >>",
            more: [(31, "<< /Type /StructElem /S /Div /P 30 0 R /K [12 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0])).Select(kid => Type(kid)).Should().Equal("Div", "Part", "P", "P");
    }

    [Fact]
    public void A_table_that_runs_on_past_them_is_not_entered_and_they_go_after_it()
    {
        // Table 31 holds paragraph 12 of page 0 and content of page 1 of its own.
        using var document = Section(
            "Sect",
            string.Empty,
            kids: "[31 0 R 18 0 R]",
            parent: i => i == 0 ? 31 : 30,
            tree: "<< /Nums [0 [12 0 R] 1 [31 0 R] 2 [18 0 R]] >>",
            more: [(31, "<< /Type /StructElem /S /Table /P 30 0 R /K [12 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0])).Select(kid => Type(kid)).Should().Equal("Table", "Part", "P");
    }

    [Theory]
    [InlineData(null, "[12 0 R << /Type /MCR /Pg 10 0 R /MCID 1 >> 15 0 R 18 0 R]", "", 2)]
    [InlineData(null, "[12 0 R << /Type /MCR /MCID 1 >> 15 0 R 18 0 R]", "/Pg 10 0 R", 2)]
    [InlineData(null, "[12 0 R << /Type /OBJR /Obj 6 0 R >> 15 0 R 18 0 R]", "/Pg 10 0 R", 2)]
    [InlineData(null, "[12 0 R 1 15 0 R 18 0 R]", "/Pg 10 0 R", 2)]
    [InlineData(null, "[12 0 R << /S /Span /Pg 10 0 R >> 15 0 R 18 0 R]", "", 2)]
    [InlineData(null, "[12 0 R << /Type /MCR /MCID 1 >> 15 0 R 18 0 R]", "", 1)]
    [InlineData(null, "[12 0 R << /Type /MCR /Pg 13 0 R /MCID 1 >> 15 0 R 18 0 R]", "", 1)]
    [InlineData(null, "[12 0 R << /S /Span >> 15 0 R 18 0 R]", "/Pg 10 0 R", 1)]
    [InlineData(null, "[12 0 R /Span 15 0 R 18 0 R]", "/Pg 10 0 R", 1)]
    [InlineData("<< /Nums [0 [30 0 R] 1 [15 0 R] 2 [18 0 R]] >>", "[<< /Type /MCR /Pg 10 0 R /MCID 0 >> 15 0 R 18 0 R]", "", 1)]
    [InlineData("<< /Nums [0 [12 0 R] 1 [15 0 R] 2 [18 0 R]] >>", "[15 0 R 18 0 R]", "", 0)]
    public void What_follows_the_content_before_them_and_holds_content_of_a_page_before_them_stays_before_them(string? tree, string kids, string page, int place)
    {
        // The section's kids: marked content of page 0, object 10, or of page 1, object 13, named by its /Pg or the section's,
        // or none; an element whose /Pg names page 0, or no page; a name; the paragraph of page 0, object 12, listed or not.
        using var document = Section($"Sect {page}", string.Empty, kids: kids, tree: tree);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var section = Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0]));
        section.FindIndex(kid => kid is PdfReference && Resolve(kid).GetRaw(S)?.AsName()?.Value == "Part").Should().Be(place);
        section.Should().HaveCount(Items(kids) + 1);
    }

    [Fact]
    public void The_content_before_them_read_last_is_the_trees_not_the_pages()
    {
        // Page 0 draws paragraph 40 of section 31 first, paragraph 12 of section 30 last; the tree reads section 31 after 30.
        using var document = Tagged(
            ["A", "B", "C"],
            parent: i => i switch { 0 => 30, 1 => 31, _ => 5 },
            tree: "<< /Nums [0 [40 0 R 12 0 R] 1 [15 0 R] 2 [18 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R 31 0 R 18 0 R] >>",
            extra:
            [
                (30, "<< /Type /StructElem /S /Sect /P 5 0 R /K [12 0 R] >>"),
                (31, "<< /Type /StructElem /S /Sect /P 5 0 R /K [40 0 R 15 0 R] >>"),
                (40, "<< /Type /StructElem /S /P /P 31 0 R /Pg 10 0 R /K 1 >>"),
            ]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var outer = Kids(Resolve(Kids(Root(document))[0]));
        outer.Select(Number).Should().Equal(30, 31, 18);
        var section = Kids(Resolve(outer[1]));
        Number(section[0]).Should().Be(40);
        section.Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
    }

    [Fact]
    public void The_content_after_them_read_first_is_the_trees_not_the_pages()
    {
        // Page 1 draws paragraph 45 of section 31 first, paragraph 15 of section 30 last; the tree reads section 30 first.
        using var document = Tagged(
            ["A", "B", "C"],
            parent: i => i < 2 ? 30 : 31,
            tree: "<< /Nums [0 [12 0 R] 1 [45 0 R 15 0 R] 2 [18 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R 31 0 R] >>",
            extra:
            [
                (30, "<< /Type /StructElem /S /Sect /P 5 0 R /K [12 0 R 15 0 R] >>"),
                (31, "<< /Type /StructElem /S /Sect /P 5 0 R /K [45 0 R 18 0 R] >>"),
                (45, "<< /Type /StructElem /S /P /P 31 0 R /Pg 13 0 R /K 1 >>"),
            ]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var outer = Kids(Resolve(Kids(Root(document))[0]));
        outer.Select(Number).Should().Equal(30, 31);
        Kids(Resolve(outer[0])).Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
    }

    [Fact]
    public void A_paragraph_that_runs_on_past_them_stays_whole_and_they_go_after_it()
    {
        using var document = Tagged(["A", "B", "C"], tree: "<< /Nums [0 [12 0 R] 1 [12 0 R] 2 [18 0 R]] >>", wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R 18 0 R] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void A_grouping_element_that_is_no_element_of_its_own_is_not_entered(int number)
    {
        // The catalog, the form, a stream, a page, written as the section the paragraphs of pages 0 and 1 name as parent.
        const string Section = "/S /Sect /P 5 0 R /K [12 0 R 15 0 R]";
        using var document = Tagged(
            ["A", "B", "C"],
            catalog: number == 1 ? $"{Section} /AcroForm 7 0 R" : "/AcroForm 7 0 R",
            page: i => i == 0 && number == 10 ? $"/StructParents 0 {Section}" : $"/StructParents {i}",
            parent: i => i < 2 ? number : 5,
            wrapper: $"<< /Type /StructElem /S /Document /P 3 0 R /K [{number} 0 R 18 0 R] >>",
            extra: [(7, $"<< /Fields [] {Section} >>")],
            more: builder => builder.Stream(8, Section, string.Empty));
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Resolve(Kids(Root(document))[0]));
        Number(kids[0]).Should().Be(number);
        Type(kids[1]).Should().Be("Part");
        Number(kids[2]).Should().Be(18);
    }

    [Fact]
    public void Elements_whose_parents_loop_lead_nowhere_and_the_pages_go_first()
    {
        using var document = Tagged(
            ["A", "B"],
            wrapped: false,
            tree: "<< /Nums [0 [30 0 R] 1 [15 0 R]] >>",
            extra: [(30, "<< /Type /StructElem /S /Span /P 31 0 R >>"), (31, "<< /Type /StructElem /S /Span /P 30 0 R >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Root(document)).Select(kid => Type(kid)).Should().Equal("Part", "P", "P");
    }

    [Theory]
    [InlineData("[5 0 R]", "/RoleMap << /Doc /Document >>", "Doc", true)]
    [InlineData("5 0 R", "/RoleMap << /Doc /Chapter /Chapter /Doc >>", "Doc", false)]
    [InlineData("<< /Type /StructElem /S /Document /K [12 0 R] >>", "", "Document", false)]
    [InlineData("5 0 R", "", "Document /S 5", false)]
    public void Only_one_document_element_of_its_own_takes_the_pages_elements(string kids, string roles, string type, bool taken)
    {
        using var document = Tagged(
            ["A"],
            kids: kids,
            root: roles,
            wrapper: $"<< /Type /StructElem /S /{type} /P 3 0 R /K [12 0 R] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var container = taken ? Resolve(Kids(Root(document))[0]) : Root(document);
        Type(Kids(container)[^1]).Should().Be("Part");
        document.Changes!.TryGet(5, out _).Should().Be(taken);
    }

    [Fact]
    public void A_role_map_value_that_is_no_name_is_not_carried()
    {
        using var document = Tagged(["A"], root: "/RoleMap << /Custom /P /Odd 5 >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var map = Root(document).GetDictionary(RoleMap)!;
        map.ContainsKey(PdfName.Get("Odd")).Should().BeFalse();
        map.GetName(PdfName.Get("Custom"))!.Value.Should().Be("P");
    }

    [Fact]
    public void The_document_element_kids_that_are_no_reference_stay_where_they_are()
    {
        using var document = Tagged(["A", "B"], wrapped: false, kids: "[12 0 R << /Type /StructElem /S /Span >> 15 0 R]");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Root(document)).Select(kid => Type(kid)).Should().Equal("P", "Part", "Span", "P");
    }

    [Fact]
    public void An_entry_item_that_names_no_element_is_passed_over()
    {
        using var document = Tagged(["A", "B"], wrapped: false, tree: "<< /Nums [0 [12 0 R null] 1 [15 0 R]] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Root(document)).Select(kid => Type(kid)).Should().Equal("P", "Part", "P");
    }

    [Theory]
    [InlineData("<< /Nums [0 12 0 R 1 [15 0 R]] >>", "Part", "P", "P")]
    [InlineData("<< /Nums [1 [15 0 R]] >>", "Part", "P", "P")]
    [InlineData("<< /Nums [0 [30 0 R] 1 [15 0 R]] >>", "Part", "P", "P")]
    [InlineData("<< /Nums [0 [31 0 R] 1 [15 0 R]] >>", "Part", "P", "P")]
    [InlineData("<< /Nums [0 [32 0 R] 1 [15 0 R]] >>", "Part", "P", "P")]
    [InlineData("<< /Nums [0 [null 33 0 R] 1 [15 0 R]] >>", "Part", "P", "P")]
    public void A_page_whose_entry_leads_to_no_kid_leaves_the_pages_first(string tree, string first, string second, string third)
    {
        // 30 names the root as its parent, which does not list it; 31 names none; 32 one the file lacks; 33 is no element.
        using var document = Tagged(
            ["A", "B"],
            wrapped: false,
            tree: tree,
            extra: [(30, "<< /Type /StructElem /S /Span /P 3 0 R >>"), (31, "<< /Type /StructElem /S /Span >>"), (32, "<< /Type /StructElem /S /Span /P 99 0 R >>"), (33, "[1 2]")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Root(document)).Select(kid => Type(kid)).Should().Equal(first, second, third);
    }

    [Fact]
    public void A_kid_that_lists_its_parent_back_is_not_climbed_down_into()
    {
        // Section 31, under section 30, lists 30 back before the paragraphs of pages 0 and 1.
        using var document = Tagged(
            ["A", "B", "C"],
            parent: i => i < 2 ? 31 : 5,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R 18 0 R] >>",
            extra: [(30, "<< /Type /StructElem /S /Sect /P 5 0 R /K [31 0 R] >>"), (31, "<< /Type /StructElem /S /Sect /P 30 0 R /K [30 0 R 12 0 R 15 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var section = Kids(Resolve(Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0]))[0]));
        section.Select(Number).Should().Equal(30, 12, section[2] is PdfReference part ? part.Id.Number : 0, 15);
        Type(section[2]).Should().Be("Part");
    }

    [Fact]
    public void The_kid_that_leads_to_the_content_after_them_ends_what_they_go_past()
    {
        // Paragraph 45 holds page 1's content though its /Pg names page 0: they go before it all the same.
        using var document = Section(
            "Sect",
            string.Empty,
            kids: "[12 0 R 45 0 R 18 0 R]",
            tree: "<< /Nums [0 [12 0 R] 1 [45 0 R] 2 [18 0 R]] >>",
            more: [(45, "<< /Type /StructElem /S /P /P 30 0 R /Pg 10 0 R /K 0 >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Resolve(Kids(Root(document))[0]))[0])).Select(kid => Type(kid)).Should().Equal("P", "Part", "P", "P");
    }

    [Fact]
    public void A_role_map_chain_is_followed_once_down_a_chain_of_sections()
    {
        // Each type followed is one check: the chain is followed for the first section, its end known for the others.
        var steps = ChecksOfMapping(depth: 200) - ChecksOfMapping(depth: 100);

        steps.Should().BeLessThan(1_000);
    }

    [Fact]
    public void A_kids_array_shared_down_a_chain_of_sections_is_read_once()
    {
        // Each level of the chain read is one check, besides the climb's: the array the sections share ends the descent.
        var levels = ChecksOfSharing(depth: 200) - ChecksOfSharing(depth: 100);

        levels.Should().BeInRange(100, 199);
    }

    [Fact]
    public void The_pages_keys_start_past_every_key_the_documents_pages_hold_whichever_holds_the_greatest()
    {
        // Page 0 holds key 7, which no entry of the parent tree holds; page 1, read after it, holds 1.
        using var document = Tagged(["A", "B"], page: i => i == 0 ? "/StructParents 7" : "/StructParents 1", tree: "<< /Nums [0 [12 0 R] 1 [15 0 R]] >>", next: 2);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)2, source);

        document.Pages[(PdfPageIndex)2].Dictionary.GetInteger(StructParents).Should().Be(8);
        Root(document).GetInteger(ParentTreeNextKey).Should().Be(9);
    }

    [Fact]
    public void Each_key_the_documents_parent_tree_holds_many_times_keeps_the_value_met_first_however_many_entries_it_holds()
    {
        // Keys 0 to 63, met in a scrambled order, each first with paragraph 12, then with paragraph 15.
        const int Keys = 64;
        var order = Enumerable.Range(0, Keys).Select(key => (key * 37) % Keys).ToList();
        var nums = string.Concat(order.Select(key => $"{key} [12 0 R] ")) + string.Concat(order.Select(key => $"{key} [15 0 R] "));
        using var document = Tagged(["A", "B"], tree: $"<< /Nums [{nums}] >>", next: Keys);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)2, source);

        var entries = Entries(Root(document));
        entries.Take(Keys).Select(entry => entry.Key).Should().Equal(Enumerable.Range(0, Keys).Select(key => (long)key));
        entries.Take(Keys).Select(entry => Number(((PdfArray)entry.Value.Resolve()!)[0])).Should().AllBeEquivalentTo(12);
    }

    [Fact]
    public void A_root_that_lists_a_Document_element_beside_another_element_takes_the_pages_elements_itself()
    {
        // The Document element, object 5, holds paragraph 12 of page 0; section 30, beside it, paragraph 15 of page 1.
        using var document = Tagged(
            ["A", "B"],
            kids: "[5 0 R 30 0 R]",
            parent: i => i == 0 ? 5 : 30,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R] >>",
            extra: [(30, "<< /Type /StructElem /S /Sect /P 3 0 R /K [15 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Root(document)).Select(kid => Type(kid)).Should().Equal("Document", "Part", "Sect");
        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Number(kid)).Should().Equal(12);
    }

    [Fact]
    public void Two_sections_that_each_hold_one_pages_content_keep_the_pages_elements_between_them()
    {
        using var document = Tagged(
            ["A", "B"],
            parent: i => 30 + i,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R 31 0 R] >>",
            extra: [(30, "<< /Type /StructElem /S /Sect /P 5 0 R /K [12 0 R] >>"), (31, "<< /Type /StructElem /S /Sect /P 5 0 R /K [15 0 R] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Sect", "Part", "Sect");
    }

    [Fact]
    public void A_section_that_holds_the_content_of_the_pages_around_them_itself_stays_whole()
    {
        // Section 30 holds marked content of page 0, object 10, and of page 1, object 13, as its own kids.
        using var document = Tagged(
            ["A", "B"],
            tree: "<< /Nums [0 [30 0 R] 1 [30 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R] >>",
            extra: [(30, "<< /Type /StructElem /S /Sect /P 5 0 R /K [<< /Type /MCR /Pg 10 0 R /MCID 0 >> << /Type /MCR /Pg 13 0 R /MCID 0 >>] >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Resolve(Kids(Root(document))[0]));
        kids.Select(kid => Type(kid)).Should().Equal("Sect", "Part");
        Kids(Resolve(kids[0])).Should().HaveCount(2);
    }

    [Fact]
    public void What_follows_a_table_that_runs_on_past_them_and_holds_content_of_a_page_before_them_stays_before_them()
    {
        // Table 31 holds paragraphs 12 and 15 of pages 0 and 1; note 32, after it, marked content of page 0.
        using var document = Tagged(
            ["A", "B", "C"],
            parent: i => i < 2 ? 31 : 5,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [31 0 R 32 0 R 18 0 R] >>",
            extra:
            [
                (31, "<< /Type /StructElem /S /Table /P 5 0 R /K [12 0 R 15 0 R] >>"),
                (32, "<< /Type /StructElem /S /Note /P 5 0 R /Pg 10 0 R /K << /Type /MCR /Pg 10 0 R /MCID 1 >> >>"),
            ]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Table", "Note", "Part", "P");
    }

    [Fact]
    public void An_entry_item_that_is_no_dictionary_leads_nowhere_though_the_Document_element_lists_it()
    {
        // Page 0's entry names paragraph 12 and object 50, an integer the Document element lists after it.
        using var document = Tagged(
            ["A", "B", "C"],
            tree: "<< /Nums [0 [12 0 R 50 0 R] 1 [15 0 R] 2 [18 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R 50 0 R 15 0 R 18 0 R] >>",
            extra: [(50, "42")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        var kids = Kids(Resolve(Kids(Root(document))[0]));
        kids.Select(kid => Number(kid) == 50 ? "50" : Type(kid)).Should().Equal("P", "Part", "50", "P", "P");
    }

    [Fact]
    public void An_element_whose_parent_is_the_Document_element_that_does_not_list_it_leads_nowhere_whatever_that_elements_parent()
    {
        // Page 0's entry names element 40, whose parent is the Document element, which lists paragraph 12 as its own parent.
        using var document = Tagged(
            ["A", "B", "C"],
            tree: "<< /Nums [0 [40 0 R] 1 [15 0 R] 2 [18 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 12 0 R /K [12 0 R 15 0 R 18 0 R] >>",
            extra: [(40, "<< /Type /StructElem /S /Span /P 5 0 R /Pg 10 0 R /K 0 >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Part", "P", "P", "P");
    }

    [Fact]
    public void Reading_the_keys_the_pages_hold_and_looking_for_content_around_them_are_checked_a_page_at_a_time()
    {
        // Pages 1 on hold no content: the pages' keys are read for each, and each before them is looked at for content.
        const int Pages = 400;
        var nest = ChecksOfLooking(Pages, PdfStructurePolicy.Nest);
        var drop = ChecksOfLooking(Pages, PdfStructurePolicy.Drop);

        (nest - drop).Should().BeGreaterThanOrEqualTo(2 * Pages);
    }

    [Fact]
    public void Going_down_to_the_content_around_them_and_into_the_sections_is_checked_a_level_at_a_time()
    {
        // Each level climbed, gone down twice, and entered as a section the role map is looked up for.
        var levels = ChecksOfDescending(depth: 200) - ChecksOfDescending(depth: 100);

        levels.Should().BeGreaterThanOrEqualTo(350);
    }

    [Fact]
    public void Each_kid_that_holds_content_of_a_page_before_them_is_checked_as_it_is_passed()
    {
        var passed = ChecksOfPassing(300) - ChecksOfPassing(0);

        passed.Should().BeGreaterThanOrEqualTo(300);
    }

    [Fact]
    public void A_kids_array_the_Document_element_lists_and_one_of_its_kids_lists_again_is_read_once()
    {
        ChecksOfRelisting(shared: true).Should().BeLessThan(ChecksOfRelisting(shared: false));
    }

    [Fact]
    public void A_blank_page_before_them_holds_no_content()
    {
        using var document = Tagged(["A"]);
        using var source = Tagged(["x"]);
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Root(document).GetRaw(K)!)).Select(kid => Type(kid)).Should().Equal("Part", "P");
        document.Pages[(PdfPageIndex)1].Dictionary.GetInteger(StructParents).Should().Be(1);
    }

    [Fact]
    public void An_identifier_tree_that_repeats_a_key_is_written_again_with_the_value_met_first_and_reported()
    {
        using var document = Tagged(["A", "B"], root: "/IDTree << /Names [(x) 12 0 R (x) 15 0 R] >>", element: index => index == 0 ? "/ID (x)" : string.Empty);
        using var source = Tagged(["x"], element: _ => "/ID (y)");

        document.Pages.Insert((PdfPageIndex)1, source);

        var tree = (PdfArray)Root(document).GetDictionary(IDTree)!.GetRaw(PdfName.Get("Names"))!.Resolve()!;
        tree.Should().HaveCount(4);
        Number(tree[1]).Should().Be(12);
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == Diagnostics.PdfDiagnosticCode.NameTreeEntriesIgnored);
    }

    [Fact]
    public void A_document_whose_identifier_walk_the_guard_cuts_refuses_the_insertion()
    {
        using var document = StreamedIdentifiers();
        using var source = Tagged(["x"], element: _ => "/ID (y)", root: "/IDTree << /Names [(y) 12 0 R] >>");
        var version = document.ChangeVersion;

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source);

        insert.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        document.ChangeVersion.Should().Be(version);
        document.Pages.Count.Should().Be(1);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("array")]
    [InlineData("direct")]
    public void An_entry_many_pages_lead_to_is_scanned_once(string shared)
    {
        // Each item of an entry scanned is one check: the pages before the insertion scan it once between them, not each.
        var scanned = ChecksOfPlacing(shared, items: 400) - ChecksOfPlacing(shared, items: 0);

        scanned.Should().BeInRange(400, 799);
    }

    /// <summary>
    /// Opens a tagged document of one page per text: page <c>i</c>, object <c>10 + 3i</c>, draws its text as marked content 0
    /// of a paragraph of its own, object <c>12 + 3i</c>, keyed <c>i</c> in the parent tree, object 4; the root, object 3, lists
    /// the paragraphs under a Document element, object 5, where <paramref name="wrapped"/>, directly otherwise.
    /// </summary>
    private static PdfDocument Tagged(
        string[] texts,
        bool wrapped = true,
        string root = "",
        string catalog = "",
        Func<int, string>? element = null,
        Func<int, string>? page = null,
        string? tree = null,
        long? next = null,
        (int Number, string Body)[]? extra = null,
        string type = "P",
        string? kids = null,
        string named = "3 0 R",
        string marks = "<< /Marked true >>",
        Action<TestPdfBuilder>? more = null,
        string? wrapper = null,
        Func<int, int>? parent = null)
    {
        var builder = new TestPdfBuilder();
        var pages = new StringBuilder();
        var elements = new StringBuilder();
        var nums = new StringBuilder();

        for (var i = 0; i < texts.Length; i++)
        {
            pages.Append(10 + (3 * i)).Append(" 0 R ");
            elements.Append(12 + (3 * i)).Append(" 0 R ");
            nums.Append(i).Append(" [").Append(12 + (3 * i)).Append(" 0 R] ");
        }

        kids ??= wrapped ? "5 0 R" : $"[{elements}]";
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /StructTreeRoot {named} /MarkInfo {marks} {catalog} >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{pages}] /Count {texts.Length} /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, $"<< /Type /StructTreeRoot /K {kids} /ParentTree 4 0 R /ParentTreeNextKey {next ?? texts.Length} {root} >>");
        builder.WithObject(4, tree ?? $"<< /Nums [{nums}] >>");
        builder.WithObject(5, wrapper ?? $"<< /Type /StructElem /S /Document /P 3 0 R /K [{elements}] >>");
        builder.WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var i = 0; i < texts.Length; i++)
        {
            var number = 10 + (3 * i);
            var keys = page?.Invoke(i) ?? $"/StructParents {i}";
            builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 6 0 R >> >> /Contents {number + 1} 0 R {keys} >>");
            builder.Stream(number + 1, string.Empty, $"BT /F1 12 Tf /P << /MCID 0 >> BDC ({texts[i]}) Tj EMC ET");
            builder.WithObject(number + 2, $"<< /Type /StructElem /P {parent?.Invoke(i) ?? (wrapped ? 5 : 3)} 0 R /Pg {number} 0 R /K 0 /S /{type} {element?.Invoke(i)} >>");
        }

        foreach (var (number, body) in extra ?? [])
        {
            builder.WithObject(number, body);
        }

        more?.Invoke(builder);
        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static PdfDictionary Root(PdfDocument document) => document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!;

    /// <summary>Gives how many items <paramref name="array"/>, an array written as the file writes it, lists.</summary>
    private static int Items(string array)
    {
        using var document = new PdfReader().Open(new TestPdfBuilder().WithObject(1, $"<< /Type /Catalog /A {array} >>").BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        return ((PdfArray)document.Catalog!.GetRaw(PdfName.Get("A"))!).Count;
    }

    private static PdfDictionary Resolve(PdfObject value) => value.AsDictionary()!;

    private static int Number(PdfObject value) => ((PdfReference)value).Id.Number;

    private static string Type(PdfObject value) => Resolve(value).GetRaw(S).AsName()!.Value;

    private static List<PdfObject> Kids(PdfDictionary element) =>
        element.GetRaw(K)!.Resolve() is PdfArray array ? [.. array] : [element.GetRaw(K)!];

    /// <summary>
    /// A tagged document of three pages whose Document element, object 5, lists one element of <paramref name="type"/>,
    /// object 30, which lists <paramref name="kids"/>, the paragraphs of the three pages by default, each naming as parent
    /// what <paramref name="parent"/> gives, 30 by default.
    /// </summary>
    private static PdfDocument Section(
        string type,
        string roles,
        string kids = "[12 0 R 15 0 R 18 0 R]",
        Func<int, int>? parent = null,
        string? tree = null,
        Func<int, string>? keys = null,
        (int Number, string Body)[]? more = null) => Tagged(
            ["A", "B", "C"],
            root: roles,
            page: keys,
            tree: tree,
            parent: parent ?? (_ => 30),
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [30 0 R] >>",
            extra: [(30, $"<< /Type /StructElem /S /{type} /P 5 0 R /K {kids} >>"), .. more ?? []]);

    /// <summary>Gives the entries of <paramref name="root"/>'s parent tree in the order its nodes list them.</summary>
    private static List<(long Key, PdfObject Value)> Entries(PdfDictionary root)
    {
        var entries = new List<(long Key, PdfObject Value)>();
        var pending = new Stack<PdfDictionary>();
        pending.Push(root.GetDictionary(ParentTree)!);

        while (pending.Count > 0)
        {
            var node = pending.Pop();

            if (node.GetArray(PdfName.Get("Nums")) is { } nums)
            {
                for (var i = 0; i + 1 < nums.Count; i += 2)
                {
                    entries.Add((nums[i].AsInteger()!.Value, nums[i + 1]));
                }
            }

            var kids = node.GetArray(PdfName.Kids) ?? [];

            for (var i = kids.Count - 1; i >= 0; i--)
            {
                pending.Push(kids[i].AsDictionary()!);
            }
        }

        return entries;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before the last of 50 pages makes, every page leading to an
    /// entry of <paramref name="items"/> nulls: one array, object 9, all keyed 0 (<c>key</c>) or each its own key
    /// (<c>array</c>), or one array written in the tree, all keyed 0 (<c>direct</c>).
    /// </summary>
    private static long ChecksOfPlacing(string shared, int items)
    {
        const int Pages = 50;
        var nulls = string.Concat(Enumerable.Repeat("null ", items));
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 3 0 R /MarkInfo << /Marked true >> >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(100, Pages).Select(number => $"{number} 0 R"))}] /Count {Pages} /MediaBox [0 0 200 200] >>");
        builder.WithObject(3, $"<< /Type /StructTreeRoot /K [] /ParentTree 4 0 R /ParentTreeNextKey {Pages} >>");
        builder.WithObject(4, shared switch
        {
            "key" => "<< /Nums [0 9 0 R] >>",
            "array" => $"<< /Nums [{string.Join(' ', Enumerable.Range(0, Pages).Select(key => $"{key} 9 0 R"))}] >>",
            _ => $"<< /Nums [0 [{nulls}]] >>",
        });
        builder.WithObject(9, $"[{nulls}]");

        for (var i = 0; i < Pages; i++)
        {
            builder.WithObject(100 + i, $"<< /Type /Page /Parent 2 0 R /StructParents {(shared == "array" ? i : 0)} >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)(Pages - 1), source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before page 1 of 3 makes, the Document element listing the
    /// first of <paramref name="depth"/> sections, objects 1000 on, each the parent of the next, which all list one array,
    /// object 99: every section but the first, then the three paragraphs, whose parent is the last. The Document element's
    /// kids are an array of their own, object 98.
    /// </summary>
    private static long ChecksOfSharing(int depth)
    {
        var shared = string.Join(' ', Enumerable.Range(1001, depth - 1).Select(number => $"{number} 0 R"));
        (int Number, string Body)[] chain =
        [
            (98, "[1000 0 R]"),
            (99, $"[{shared} 12 0 R 15 0 R 18 0 R]"),
            .. Enumerable.Range(0, depth).Select(i => (1000 + i, $"<< /Type /StructElem /S /Sect /P {(i == 0 ? 5 : 999 + i)} 0 R /K 99 0 R >>")),
        ];
        using var document = Tagged(["A", "B", "C"], parent: _ => 999 + depth, wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K 98 0 R >>", extra: chain);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before page 1 of 3 makes, the Document element listing the
    /// first of <paramref name="depth"/> sections, objects 1000 on, each listing the next, the last the three paragraphs,
    /// each of type <c>T0</c>, which the role map maps through <c>T1</c> to <c>T</c><paramref name="depth"/>, then to
    /// <c>Sect</c>.
    /// </summary>
    private static long ChecksOfMapping(int depth)
    {
        var roles = string.Concat(Enumerable.Range(0, depth).Select(i => $"/T{i} /T{i + 1} ")) + $"/T{depth} /Sect";
        var chain = Enumerable.Range(0, depth).Select(i =>
            (1000 + i, $"<< /Type /StructElem /S /T0 /P {(i == 0 ? 5 : 999 + i)} 0 R /K {(i + 1 < depth ? $"[{1001 + i} 0 R]" : "[12 0 R 15 0 R 18 0 R]")} >>"));
        using var document = Tagged(
            ["A", "B", "C"],
            root: $"/RoleMap << {roles} >>",
            parent: _ => 999 + depth,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [1000 0 R] >>",
            extra: [.. chain]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before the last of <paramref name="pages"/> pages makes under
    /// <paramref name="policy"/>, page 0 alone holding content.
    /// </summary>
    private static long ChecksOfLooking(int pages, PdfStructurePolicy policy)
    {
        using var document = Tagged(
            [.. Enumerable.Range(0, pages).Select(i => $"T{i}")],
            page: i => i == 0 ? "/StructParents 0" : string.Empty,
            tree: "<< /Nums [0 [12 0 R]] >>",
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)(pages - 1), source, options: new PdfPageInsertOptions { Structure = policy });

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before page 1 of 3 makes, the Document element listing the
    /// first of <paramref name="depth"/> sections, objects 1000 on, each listing the next, the last the three paragraphs.
    /// </summary>
    private static long ChecksOfDescending(int depth)
    {
        var chain = Enumerable.Range(0, depth).Select(i =>
            (1000 + i, $"<< /Type /StructElem /S /Sect /P {(i == 0 ? 5 : 999 + i)} 0 R /K {(i + 1 < depth ? $"[{1001 + i} 0 R]" : "[12 0 R 15 0 R 18 0 R]")} >>"));
        using var document = Tagged(
            ["A", "B", "C"],
            parent: _ => 999 + depth,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [1000 0 R] >>",
            extra: [.. chain]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before page 1 of 3 makes, the Document element listing
    /// <paramref name="kids"/> spans of page 0 between the paragraphs of pages 0 and 1.
    /// </summary>
    private static long ChecksOfPassing(int kids)
    {
        var spans = string.Concat(Enumerable.Repeat("<< /S /Span /Pg 10 0 R >> ", kids));
        using var document = Tagged(["A", "B", "C"], wrapper: $"<< /Type /StructElem /S /Document /P 3 0 R /K [12 0 R {spans}15 0 R 18 0 R] >>");
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// Gives the checks of the reader's monitor that inserting before page 1 of 3 makes, the Document element's kids being
    /// array 98, which lists section 30 alone, whose kids are that array again where <paramref name="shared"/>, otherwise
    /// array 97, which lists it too.
    /// </summary>
    private static long ChecksOfRelisting(bool shared)
    {
        using var document = Tagged(
            ["A", "B", "C"],
            parent: _ => 30,
            wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K 98 0 R >>",
            extra: [(97, "[30 0 R]"), (98, "[30 0 R]"), (30, $"<< /Type /StructElem /S /Sect /P 5 0 R /K {(shared ? 98 : 97)} 0 R >>")]);
        using var source = Tagged(["x"]);

        document.Pages.Insert((PdfPageIndex)1, source);

        Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Sect", "Part");
        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// A tagged document of one page whose identifier tree lists leaves of identifiers <c>id100</c> to <c>id499</c>, objects
    /// 100 to 299 in object stream 10, 300 to 499 in 11, of 17 MB decoded each, in turn from each, read with a cache of 64
    /// objects and a guard of one decoding pass: the scan of the numbers decodes each stream once, the walk of the tree is cut.
    /// </summary>
    private static PdfDocument StreamedIdentifiers()
    {
        const int Decoded = 17 * 1024 * 1024;
        var listed = Enumerable.Range(100, 200).SelectMany(number => new[] { number, number + 200 });
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /MarkInfo << /Marked true >> >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R /StructParents 0 >>");
        var root = file.Object(5, $"<< /Type /StructTreeRoot /K [6 0 R] /ParentTree << /Nums [0 [6 0 R]] >> /ParentTreeNextKey 1 /IDTree << /Kids [{string.Join(' ', listed.Select(number => $"{number} 0 R"))}] >> >>");
        var element = file.Object(6, "<< /Type /StructElem /S /P /P 5 0 R /Pg 3 0 R /K 0 >>");
        var first = Enumerable.Range(100, 200).ToArray();
        var second = Enumerable.Range(300, 200).ToArray();
        var odd = file.PaddedObjectStream(10, [.. first.Select(number => (number, Leaf(number)))], Decoded);
        var even = file.PaddedObjectStream(11, [.. second.Select(number => (number, Leaf(number)))], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            500,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, page, 0),
                5 => (1, root, 0),
                6 => (1, element, 0),
                10 => (1, odd, 0),
                11 => (1, even, 0),
                >= 100 and < 300 => (2, 10, number - 100),
                >= 300 and < 500 => (2, 11, number - 300),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var reader = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } });
        return reader.Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        static string Leaf(int number) => $"<< /Names [(id{number}) 6 0 R] >>";
    }

    /// <summary>
    /// Many elements an entry of the parent tree names under one chain of sections, timed alone: each is climbed to what an
    /// earlier one reached, and no further.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class ElementsUnderOneChain
    {
        [Fact]
        public void Many_elements_under_a_deep_chain_cost_what_as_many_under_a_shallow_one_do()
        {
            var deep = Measure(10_000);
            var shallow = Measure(1);

            deep.Should().BeLessThan((3 * shallow) + TimeSpan.FromMilliseconds(250));
        }

        /// <summary>
        /// Times inserting before page 1 of 2, page 0's entry naming 20,000 spans whose parent is the last of
        /// <paramref name="depth"/> sections, objects 1000 on, the first a kid of the Document element, each the parent of the
        /// next.
        /// </summary>
        private static TimeSpan Measure(int depth)
        {
            const int Elements = 20_000;
            const int First = 100_000;
            var spans = string.Join(' ', Enumerable.Range(First, Elements).Select(number => $"{number} 0 R"));
            var chain = Enumerable.Range(0, depth).Select(i =>
                (1000 + i, $"<< /Type /StructElem /S /Sect /P {(i == 0 ? 5 : 999 + i)} 0 R /K [{(i + 1 < depth ? $"{1001 + i} 0 R" : string.Empty)}] >>"));
            var elements = Enumerable.Range(First, Elements).Select(number =>
                (number, $"<< /Type /StructElem /S /Span /P {999 + depth} 0 R /Pg 10 0 R /K 0 >>"));
            using var document = Tagged(
                ["A", "B"],
                tree: $"<< /Nums [0 [{spans}] 1 [15 0 R]] >>",
                wrapper: "<< /Type /StructElem /S /Document /P 3 0 R /K [1000 0 R 15 0 R] >>",
                extra: [.. chain, .. elements]);
            using var source = Tagged(["x"]);

            var started = ThreadCpuTime.Used;
            document.Pages.Insert((PdfPageIndex)1, source);
            var used = ThreadCpuTime.Used - started;

            Kids(Resolve(Kids(Root(document))[0])).Select(kid => Type(kid)).Should().Equal("Sect", "Part", "P");
            return used;
        }
    }
}
