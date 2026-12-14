using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's ninth slice on the corpus: three PDF/UA-1 documents, in three languages, merged into one volume keep their logical
/// structure — each under a <c>Part</c> element that names its language where it differs from the volume's, and every piece of
/// marked content their trees reach reached once, from the element the parent tree names for it.
/// </summary>
/// <remarks>
/// What veraPDF's PDF/UA-1 profile says of the volume, and the walk of the content streams' marked content, are the
/// integration suite's <c>StructureRefereeTests</c>.
/// </remarks>
public partial class CorpusAssemblyTests
{
    /// <summary>The PDF/UA-1 documents merged, in order, with the language each declares.</summary>
    public static readonly (string File, string Language)[] TaggedVolume =
    [
        ("vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf", "en"),
        ("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "de-DE"),
        ("vendor/pdf-association/indesign15-pdfua1-form.pdf", "en-GB"),
    ];

    [Fact]
    public void Merged_tagged_documents_stay_tagged()
    {
        var documents = TaggedVolume.Select(part => new PdfReader().Open(Corpus.PathOf(part.File))).ToList();

        try
        {
            var output = new MemoryStream();
            var result = PageAssemblyWriter.Write(
                [.. documents.Select(document => new PageAssemblyWriter.Part(document, [.. Enumerable.Range(0, document.Pages.Count)]))], output, null, default);
            using var merged = new PdfReader().Open(output.ToArray());

            merged.Catalog!.GetText(PdfName.Lang).Should().Be("en", "the volume's language is its first part's");
            var root = merged.Catalog.GetDictionary(PdfName.StructTreeRoot)!;
            var document = (PdfDictionary)root.GetRaw(PdfName.Get("K"))!.Resolve()!;
            document.GetName(PdfName.Get("S"))!.Value.Should().Be("Document");
            var parts = document.GetArray(PdfName.Get("K"))!;
            parts.Count.Should().Be(3, "each document is tagged");
            ((PdfDictionary)parts.Resolved(0)).ContainsKey(PdfName.Lang).Should().BeFalse("the first part's language is the volume's");
            ((PdfDictionary)parts.Resolved(1)).GetText(PdfName.Lang).Should().Be("de-DE");
            ((PdfDictionary)parts.Resolved(2)).GetText(PdfName.Lang).Should().Be("en-GB");

            var expected = documents.Sum(source => MarkedContentOf(source).Count);
            var reached = MarkedContentOf(merged);
            reached.Count.Should().Be(expected, "every piece of marked content the parts' trees reach is reached in the volume");

            foreach (var (content, element) in reached)
            {
                ParentTreeElement(merged, content).Should().Be(element, $"the parent tree names the element that holds MCID {content.Mcid} of {content.Holder}");
            }

            result.Report.Contains(PdfOperationCode.StructurePruned).Should().BeFalse("every page is given");
            // The German chapter's parent tree names figures of an article its tree does not reach, which lists one figure
            // the tree holds elsewhere too: written once, under the tree's element.
            result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.StructureRepaired).Should().ContainSingle()
                .Which.Should().Match<PdfOperationEntry>(entry => entry.Part == 1 && entry.Message.Contains("listed 1 kid(s)"));
        }
        finally
        {
            foreach (var document in documents)
            {
                document.Dispose();
            }
        }
    }

    [Theory]
    [InlineData("vendor/zugferd/mustang-zugferd2-en16931-invoice.pdf", "vendor/opf-format-corpus/openoffice32-writer-simple-pdfa1a.pdf")]
    [InlineData("vendor/opf-format-corpus/openoffice32-writer-simple-pdfa1a.pdf", "vendor/opf-format-corpus/openoffice32-writer-simple-pdfa1a.pdf")]
    public void Documents_whose_role_maps_map_standard_types_to_themselves_keep_their_types(string first, string second)
    {
        using var one = new PdfReader().Open(Corpus.PathOf(first));
        using var two = new PdfReader().Open(Corpus.PathOf(second));
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(
            [new(one, [.. Enumerable.Range(0, one.Pages.Count)]), new(two, [.. Enumerable.Range(0, two.Pages.Count)])], output, null, default);
        using var merged = new PdfReader().Open(output.ToArray());

        result.Report.Contains(PdfOperationCode.StructureTypeRenamed).Should().BeFalse("a type mapped to itself means itself, in each part");
        var roles = merged.Catalog!.GetDictionary(PdfName.StructTreeRoot)!.GetDictionary(PdfName.Get("RoleMap")) ?? new PdfDictionary(0);

        foreach (var (type, _) in roles)
        {
            var at = type;
            var steps = 0;

            while (roles.GetName(at) is { } next && steps++ <= roles.Count)
            {
                next.Should().NotBe(type, $"/{type.Value}'s mappings never lead back to it");
                at = next;
            }
        }
    }

    [Fact]
    public void Widgets_whose_Form_elements_the_tree_does_not_reach_keep_them_through_a_merge()
    {
        using var form = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf"));
        var pages = Enumerable.Range(0, form.Pages.Count).ToArray();
        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write([new(form, pages), new(form, pages)], output, null, default);
        using var merged = new PdfReader().Open(output.ToArray());

        var held = WidgetsInForms(form);
        held.Should().BeGreaterThan(0, "LiveCycle names each widget's Form element in the parent tree alone");
        WidgetsInForms(merged).Should().Be(2 * held, "each part's widgets keep their Form element");
    }

    [Fact]
    public void Elements_of_an_old_tree_an_earlier_save_left_behind_are_left_out()
    {
        using var form = new PdfReader().Open(Corpus.PathOf("vendor/us-federal/designer-distiller23-uscis-i9-javascript-form.pdf"));
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(form, [.. Enumerable.Range(0, form.Pages.Count)])], output, null, default);
        using var copy = new PdfReader().Open(output.ToArray());

        var roots = 0;
        var pageRoots = 0;
        var size = copy.Trailer.GetInteger(PdfName.Size)!.Value;

        for (var number = 1; number < size; number++)
        {
            if (copy.GetObject((int)number) is PdfDictionary dictionary)
            {
                roots += dictionary.GetName(PdfName.Type) == PdfName.StructTreeRoot ? 1 : 0;
                pageRoots += dictionary.GetName(PdfName.Get("S"))?.Value == "PageRoot" ? 1 : 0;
            }
        }

        roots.Should().Be(1, "the old tree's root is never copied");
        pageRoots.Should().Be(0, "the old tree's elements, which its parent tree names under keys no page holds, are left out");
        result.Report.Contains(PdfOperationCode.StructureRepaired).Should().BeFalse("no element of the old tree takes an identifier the tree holds");
    }

    /// <summary>Counts the widgets whose <c>/StructParent</c> names, through the parent tree, a <c>Form</c> element.</summary>
    private static int WidgetsInForms(PdfDocument document)
    {
        var entries = new Dictionary<long, PdfObject>();
        var pending = new Stack<PdfDictionary>();
        pending.Push(document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!.GetDictionary(PdfName.Get("ParentTree"))!);

        while (pending.TryPop(out var node))
        {
            var nums = node.GetArray(PdfName.Get("Nums")) ?? new PdfArray();

            for (var i = 0; i + 1 < nums.Count; i += 2)
            {
                entries[nums[i].AsInteger()!.Value] = nums[i + 1];
            }

            foreach (var kid in node.GetArray(PdfName.Kids) ?? new PdfArray())
            {
                pending.Push(kid.AsDictionary()!);
            }
        }

        var count = 0;

        for (var page = 0; page < document.Pages.Count; page++)
        {
            foreach (var item in document.Pages[(PdfPageIndex)page].Dictionary.GetArray(PdfName.Annots) ?? new PdfArray())
            {
                if (item.AsDictionary() is { } annotation && annotation.GetName(PdfName.Get("Subtype"))?.Value == "Widget"
                    && annotation.GetInteger(PdfName.Get("StructParent")) is { } key && entries.TryGetValue(key, out var value)
                    && value.AsDictionary()?.GetName(PdfName.Get("S"))?.Value == "Form")
                {
                    count++;
                }
            }
        }

        return count;
    }

    /// <summary>
    /// Each piece of marked content a document's structure tree reaches — an MCID of a page or of a form XObject —, with the
    /// element that holds it; a piece reached twice fails the test.
    /// </summary>
    private static Dictionary<(PdfObjectId Holder, long Mcid), PdfObjectId> MarkedContentOf(PdfDocument document)
    {
        var reached = new Dictionary<(PdfObjectId, long), PdfObjectId>();
        var root = document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!;
        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfObject Value, PdfObjectId Element, PdfObjectId Page)>();
        PushKids(root, default, default);

        while (pending.TryPop(out var item))
        {
            switch (item.Value is PdfReference reference ? reference.Resolve() : item.Value)
            {
                case PdfInteger mcid:
                    Reach(item.Page, mcid.Value, item.Element);
                    break;
                case PdfDictionary dictionary when dictionary.GetName(PdfName.Type)?.Value == "MCR":
                    var holder = dictionary.GetRaw(PdfName.Get("Stm")) is PdfReference stream ? stream.Id
                        : dictionary.GetRaw(PdfName.Get("Pg")) is PdfReference page ? page.Id : item.Page;
                    Reach(holder, dictionary.GetInteger(PdfName.Get("MCID"))!.Value, item.Element);
                    break;
                case PdfDictionary dictionary when dictionary.GetName(PdfName.Type)?.Value == "OBJR":
                    break;
                case PdfDictionary { } element when item.Value is PdfReference { Id: var id } && visited.Add(id):
                    PushKids(element, id, element.GetRaw(PdfName.Get("Pg")) is PdfReference own ? own.Id : item.Page);
                    break;
            }
        }

        return reached;

        void PushKids(PdfDictionary element, PdfObjectId id, PdfObjectId page)
        {
            switch (element.GetRaw(PdfName.Get("K"))?.Resolve())
            {
                case PdfArray kids:
                    for (var i = kids.Count - 1; i >= 0; i--)
                    {
                        pending.Push((kids[i], id, page));
                    }

                    break;
                case not null:
                    pending.Push((element.GetRaw(PdfName.Get("K"))!, id, page));
                    break;
            }
        }

        void Reach(PdfObjectId holder, long mcid, PdfObjectId element) =>
            reached.TryAdd((holder, mcid), element).Should().BeTrue($"MCID {mcid} of {holder} is reached once");
    }

    /// <summary>The element the parent tree names for a piece of marked content, through its holder's <c>/StructParents</c>.</summary>
    private static PdfObjectId ParentTreeElement(PdfDocument document, (PdfObjectId Holder, long Mcid) content)
    {
        var holder = document.GetObject(content.Holder) switch
        {
            PdfStream stream => stream.Dictionary,
            var value => (PdfDictionary)value,
        };
        var key = holder.GetInteger(PdfName.Get("StructParents"))!.Value;
        var tree = document.Catalog!.GetDictionary(PdfName.StructTreeRoot)!.GetDictionary(PdfName.Get("ParentTree"))!;
        var pending = new Stack<PdfDictionary>();
        pending.Push(tree);

        while (pending.TryPop(out var node))
        {
            if (node.GetArray(PdfName.Get("Nums")) is { } nums)
            {
                for (var i = 0; i + 1 < nums.Count; i += 2)
                {
                    if (nums[i].AsInteger() == key)
                    {
                        return ((PdfReference)((PdfArray)nums[i + 1].Resolve()!)[(int)content.Mcid]).Id;
                    }
                }
            }

            foreach (var kid in node.GetArray(PdfName.Kids) ?? new PdfArray())
            {
                pending.Push(kid.AsDictionary()!);
            }
        }

        return default;
    }
}
