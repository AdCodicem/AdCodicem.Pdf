using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06: the catalog of a document made of parts is assembled by merges, one for each family of keys — each part analyzed
/// before a page is copied, readied and collected around the copy of its pages —, and every key no merge owns is reported.
/// </summary>
public class CatalogAssemblyTests
{
    private static readonly PdfName X = PdfName.Get("X");

    [Fact]
    public void A_merge_reads_every_part_before_a_page_is_copied_then_each_part_around_the_copy_of_its_pages()
    {
        using var first = Pages(2);
        using var second = Pages(3);
        var merge = new RecordingMerge();

        _ = Write([new(first, [1, 0]), new(second, [2])], merge);

        merge.Calls.Should().Equal(
            "analyze 0 base [1,0] from 0 reported 0",
            "analyze 1 [2] from 2 reported 1",
            "prepare 0",
            "collect 0",
            "prepare 1",
            "collect 1",
            "write");
    }

    [Fact]
    public void One_part_is_the_base_and_its_entries_name_no_part()
    {
        using var document = Pages(1);
        var merge = new RecordingMerge();

        _ = Write([new(document, [0])], merge);

        merge.Calls[0].Should().Be("analyze 0 base [0] from 0 reported -");
    }

    [Fact]
    public void A_value_carried_holds_only_references_to_the_output()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /X << /Font 4 0 R /Thing 5 0 R /Page 3 0 R /Other 6 0 R /Missing 9 0 R /Root 1 0 R"
            + " /List [3 0 R 6 0 R 9 0 R << /Deep 4 0 R >> 7] /N 7 >> >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Type /Thing /F 4 0 R >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var merge = new CarryingMerge();

        var (result, written) = WriteAndOpen([new(document, [0])], merge);

        using (written)
        {
            var carried = written.Catalog!.GetDictionary(X)!;
            var font = ((PdfReference)carried.GetRaw(PdfName.Get("Font"))!).Id;
            ((PdfDictionary)written.GetObject(font)).GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Helvetica");
            ((PdfReference)carried.GetDictionary(PdfName.Get("Thing"))!.GetRaw(PdfName.Get("F"))!).Id.Should().Be(font, "an object met twice is written once");
            ((PdfReference)carried.GetRaw(PdfName.Get("Page"))!).Id.Should().Be(written.Pages[(PdfPageIndex)0].Id!.Value, "a page copied is the page written");
            carried.ContainsKey(PdfName.Get("Other")).Should().BeFalse("a page not copied is nothing");
            carried.ContainsKey(PdfName.Get("Missing")).Should().BeFalse("an object the file lacks is nothing");
            carried.ContainsKey(PdfName.Get("Root")).Should().BeFalse("the catalog is nothing");
            carried.GetInteger(PdfName.Get("N")).Should().Be(7);

            var list = carried.GetArray(PdfName.Get("List"))!;
            list.Count.Should().Be(5);
            ((PdfReference)list[0]).Id.Should().Be(written.Pages[(PdfPageIndex)0].Id!.Value);
            list.Resolved(1).Should().BeOfType<PdfNull>();
            list.Resolved(2).Should().BeOfType<PdfNull>();
            ((PdfReference)((PdfDictionary)list[3]).GetRaw(PdfName.Get("Deep"))!).Id.Should().Be(font);
            list[4].Should().Be(PdfInteger.Create(7));
        }

        result.Report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(1, "the page not copied is counted once");
        result.Report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(0, "the merge owns /X");
    }

    [Fact]
    public void A_reference_carried_alone_is_a_reference_to_the_output_or_null()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /X 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        PdfObject? nothing = null;
        var merge = new CarryingMerge { Also = part => nothing = part.Copier.Carry(new PdfReference(new PdfObjectId(9, 0), part.Source.Document.ObjectSource), part.Buffer) };

        var (_, written) = WriteAndOpen([new(document, [0])], merge);

        using (written)
        {
            written.Catalog!.GetDictionary(X)!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Helvetica");
            ((PdfReference)written.Catalog.GetRaw(X)!).Id.Number.Should().BeGreaterThan(0);
        }

        nothing.Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void A_stream_held_as_a_direct_value_is_carried_as_an_object_of_its_own()
    {
        using var document = Pages(1);
        var holder = new PdfDictionary();
        holder.Set(PdfName.Get("S"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        var merge = new CarryingMerge { Value = holder };

        var (_, written) = WriteAndOpen([new(document, [0])], merge);

        using (written)
        {
            var stream = (PdfStream)written.Catalog!.GetDictionary(X)!.Get(PdfName.Get("S"))!;
            stream.GetRawBytes().ToArray().Should().Equal("abc"u8.ToArray());
        }
    }

    [Fact]
    public void An_object_carried_in_the_shared_context_is_written_once_for_every_part()
    {
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R /X << /Font 4 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        using var second = Open(
            "<< /Type /Catalog /Pages 2 0 R /X << /Font 5 0 R >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Thing >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        var shared = Fonts(new CarryingMerge { Shared = true }, first, second);
        var apart = Fonts(new CarryingMerge(), first, second);

        shared[0].Should().Be(shared[1], "an equal font is written once in the shared context");
        apart[0].Should().NotBe(apart[1], "outside it, each part's object is its own");

        static PdfObjectId[] Fonts(CarryingMerge merge, PdfDocument first, PdfDocument second)
        {
            var (_, written) = WriteAndOpen([new(first, [0]), new(second, [0])], merge);

            using (written)
            {
                var all = written.Catalog!.GetArray(PdfName.Get("All"))!;
                return [((PdfReference)((PdfDictionary)all[0]).GetRaw(PdfName.Get("Font"))!).Id, ((PdfReference)((PdfDictionary)all[1]).GetRaw(PdfName.Get("Font"))!).Id];
            }
        }
    }

    [Fact]
    public void Every_key_no_merge_owns_is_reported_and_names_by_their_key()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /X 7 /Lang (fr) /Names << /Dests << /Names [] >> /JavaScript << /Names [] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        var merge = new CarryingMerge();

        var (result, written) = WriteAndOpen([new(document, [0])], merge);

        using (written)
        {
            written.Catalog!.GetDictionary(PdfName.Names)!.GetName(PdfName.Get("Dests"))!.Value.Should().Be("Owned", "a merge set its name");
        }

        result.Report.Entries.Select(entry => entry.Message).Should().BeEquivalentTo(
            "The catalog's /Lang is not carried by a copy of pages: it was left out.",
            "The catalog's /Names /JavaScript is not carried by a copy of pages: it was left out.");
    }

    [Fact]
    public void A_names_entry_that_is_no_dictionary_is_reported_whole()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names 5 >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>");

        var (result, written) = WriteAndOpen([new(document, [0])], new RecordingMerge());

        using (written)
        {
            written.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse("no merge gave /Names an entry");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Contain("/Names is not carried");
    }

    [Fact]
    public void The_table_is_built_under_settings()
    {
        var act = () => CatalogAssembly.Table(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    private static PdfSaveResult Write(PageAssemblyWriter.Part[] parts, CatalogMerge merge) =>
        PageAssemblyWriter.Write(parts, new MemoryStream(), null, default, merges: [merge]);

    private static (PdfSaveResult Result, PdfDocument Written) WriteAndOpen(PageAssemblyWriter.Part[] parts, CatalogMerge merge)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default, merges: [merge]);
        return (result, new PdfReader().Open(output.ToArray()));
    }

    private static PdfDocument Pages(int count)
    {
        var bodies = new string[2 + count];
        var kids = string.Join(' ', Enumerable.Range(3, count).Select(number => $"{number} 0 R"));
        bodies[0] = "<< /Type /Catalog /Pages 2 0 R >>";
        bodies[1] = $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] >>";

        for (var i = 0; i < count; i++)
        {
            bodies[2 + i] = "<< /Type /Page /Parent 2 0 R >>";
        }

        return Open(bodies);
    }

    private static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A merge that owns nothing and records each call it gets.</summary>
    private sealed class RecordingMerge : CatalogMerge
    {
        public List<string> Calls { get; } = [];

        public override bool Owns(PdfName key) => false;

        public override void Analyze(in CatalogSource part, CatalogOutput output) =>
            Calls.Add($"analyze {part.Index}{(part.IsBase ? " base" : string.Empty)} [{string.Join(',', part.Pages)}] from {part.FirstPage} reported {part.Reported?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}");

        public override void Prepare(in CatalogPart part, CatalogOutput output) => Calls.Add($"prepare {part.Source.Index}");

        public override void Collect(in CatalogPart part, CatalogOutput output) => Calls.Add($"collect {part.Source.Index}");

        public override void Write(CatalogOutput output) => Calls.Add("write");
    }

    /// <summary>
    /// A merge that owns <c>/X</c> and <c>/Names /Dests</c>, carries each part's <c>/X</c> — or the value it is given — to
    /// the output's, and every part's in <c>/All</c>.
    /// </summary>
    private sealed class CarryingMerge : CatalogMerge
    {
        private readonly PdfArray _all = [];

        public bool Shared { get; init; }

        public PdfObject? Value { get; init; }

        public Action<CatalogPart>? Also { get; init; }

        public override bool Owns(PdfName key) => key == X;

        public override bool OwnsName(PdfName key) => key == PdfName.Get("Dests");

        public override void Collect(in CatalogPart part, CatalogOutput output)
        {
            if ((Value ?? part.Source.Catalog.GetRaw(X)) is { } value)
            {
                var carried = part.Copier.Carry(value, part.Buffer, Shared);
                output.Catalog.Set(X, carried);
                _all.Add(carried);
            }

            Also?.Invoke(part);
        }

        public override void Write(CatalogOutput output)
        {
            output.Catalog.Set(PdfName.Get("All"), _all);
            output.Names.Set(PdfName.Get("Dests"), PdfName.Get("Owned"));
        }
    }
}
