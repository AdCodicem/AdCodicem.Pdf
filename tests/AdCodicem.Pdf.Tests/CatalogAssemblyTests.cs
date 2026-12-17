using AdCodicem.Pdf.Diagnostics;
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

    /// <summary>Reading options under which a walk decodes again no more than what its first decodings weighed.</summary>
    private static readonly PdfReaderOptions OnePass = new() { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };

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

    [Theory]
    [InlineData(CatalogPhase.Analyze)]
    [InlineData(CatalogPhase.Prepare)]
    [InlineData(CatalogPhase.Collect)]
    public void A_read_the_walk_s_guard_cuts_while_a_merge_reads_a_part_refuses_the_save(CatalogPhase phase)
    {
        // The merge reads objects 21 to 26 in turn from two object streams the reader cannot keep together: past what their
        // first decodings weighed, it reads null where the file holds an object, and nothing it writes says so.
        using var document = CutWhenRead();
        var merge = new ReadingMerge(phase);

        FluentActions.Invoking(() => Write([new(document, [0])], merge)).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        merge.Read.Should().Contain(read => read is PdfNull, "the guard cut a read");
        merge.Phases[^1].Should().Be(phase, "the save stops once the phase whose read was cut ends, before a page more is copied");
    }

    [Fact]
    public void A_cut_read_of_a_merge_of_the_table_refuses_the_extraction()
    {
        // The page labels, which only their merge reads, lie in the two object streams in turn.
        using var document = CutWhenRead(Labels, pages: 6);

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0, (PdfPageIndex)1, (PdfPageIndex)2, (PdfPageIndex)3, (PdfPageIndex)4, (PdfPageIndex)5]))
            .Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_cut_read_before_the_merges_refuses_the_extraction()
    {
        // The developer extensions are read for the version the output needs, as the save begins, before any merge.
        using var document = CutWhenRead(Extensions);

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0])).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_part_opened_again_for_each_pass_is_refused_for_a_cut_in_its_analysis()
    {
        // The page labels are read in the analysis' walk alone, which ends before the part is opened again for its copy.
        var bytes = CutWhenReadBytes(Labels, pages: 6);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = OnePass });
        var plan = assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]);

        FluentActions.Invoking(() => assembler.Write(plan, new MemoryStream())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_part_whose_version_need_a_cut_read_lowered_is_refused_at_its_analysis()
    {
        // The developer extensions the inspection reads to find the part's version need are cut at the fifth.
        var bytes = CutWhenReadBytes(Extensions);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = OnePass });

        FluentActions.Invoking(() => assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]))
            .Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_part_opened_again_for_each_pass_is_refused_for_a_cut_in_its_collection()
    {
        // The write opens the part for the merges' analysis, then again for its copy, each in a walk of its own: a catalog
        // entry no merge owns is read as it is copied, in the copy's walk alone.
        var bytes = CutWhenReadBytes(Carried);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = OnePass });
        var plan = assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]);

        FluentActions.Invoking(() => assembler.Write(plan, new MemoryStream())).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
    }

    [Fact]
    public void A_cut_an_earlier_walk_counted_refuses_no_later_save()
    {
        using var document = CutWhenRead();
        FluentActions.Invoking(() => Write([new(document, [0])], new ReadingMerge(CatalogPhase.Analyze))).Should().Throw<PdfLimitExceededException>();
        var outside = (Begin: document.Reader.WalkCutsAtBegin, Cuts: document.Reader.WalkCuts);

        var result = Write([new(document, [0])], new RecordingMerge());

        outside.Cuts.Should().BePositive();
        outside.Begin.Should().Be(outside.Cuts, "outside a walk, no cut is a walk's");
        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_page_list_read_through_the_walks_guard_s_cut_serves_that_walk_alone()
    {
        // Eight pages, objects 20 to 27, lie in turn in object streams 10 and 11 of 17 MB each: a walk of one pass that lists
        // them reads pages 4 and 6 as null, the guard's cut. Within it, the list is the walk's, read once. Outside any walk,
        // the pages are listed again, read whole, and the list is kept (#984).
        using var document = new PdfReader(OnePass).Open(Alternating(), cancellationToken: TestContext.Current.CancellationToken);
        var reader = document.Reader;
        object cut;
        reader.BeginWalk("test");

        try
        {
            var before = reader.WalkCuts;
            cut = document.Pages.Listed();
            var after = reader.WalkCuts;

            after.Should().BeGreaterThan(before, "the walk cut pages 4 and 6");
            document.Pages.Listed().Should().BeSameAs(cut);
            reader.WalkCuts.Should().Be(after, "the walk's list is not walked again within it");
        }
        finally
        {
            reader.EndWalk();
        }

        var whole = document.Pages.Listed();
        whole.Should().NotBeSameAs(cut);
        document.Pages.Listed().Should().BeSameAs(whole, "a list read whole is kept");
        document.Pages.Should().HaveCount(8).And.OnlyContain(page => !page.IsStandIn);
    }

    [Fact]
    public void An_extraction_after_one_the_walks_guard_refused_lists_the_pages_again()
    {
        // The first extraction's walk reads pages 4 and 6 as null, and is refused. The second lists the pages again, which it
        // reads whole, the reader holding what the first read whole: no page is written blank as "a kid the page tree names
        // that the file lacks" (#984).
        using var document = new PdfReader(OnePass).Open(Alternating(), cancellationToken: TestContext.Current.CancellationToken);
        PdfPageIndex[] all = [.. Enumerable.Range(0, 8).Select(index => (PdfPageIndex)index)];

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), all, cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);

        using var output = new MemoryStream();
        var result = document.Pages.Extract(output, all, cancellationToken: TestContext.Current.CancellationToken);

        result.Report.Contains(PdfOperationCode.BlankPageWritten).Should().BeFalse();
        using var extracted = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        extracted.Pages.Should().HaveCount(8).And.OnlyContain(page => !page.IsStandIn && page.Dictionary.ContainsKey(PdfName.Type));
    }

    /// <summary>Eight pages, objects 20 to 27, in turn in object streams 10 and 11 of 17 MB each.</summary>
    private static byte[] Alternating() => HostileInputTests.AlternatingPages(8, 17 * 1024 * 1024, "<< /Type /Page /Parent 2 0 R >>");

    [Fact]
    public void A_walk_begun_within_another_counts_cuts_from_the_outermost_s_beginning()
    {
        using var document = CutWhenRead();
        var reader = document.Reader;
        var before = reader.WalkCuts;
        reader.BeginWalk("outer");

        try
        {
            var read = ReadingMerge.ReadAll(document);
            reader.BeginWalk("inner");
            var within = (Begin: reader.WalkCutsAtBegin, Cuts: reader.WalkCuts);
            reader.EndWalk();

            read.Should().Contain(value => value is PdfNull);
            within.Cuts.Should().BeGreaterThan(before);
            within.Begin.Should().Be(before, "the cuts of the outer walk before the inner began are the outer walk's");
        }
        finally
        {
            reader.EndWalk();
        }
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

    /// <summary>Catalog entries naming objects 21 to 26 as developer extensions, each a dictionary of its level.</summary>
    private const string Extensions = "/Extensions << /AAAA 21 0 R /BBBB 22 0 R /CCCC 23 0 R /DDDD 24 0 R /EEEE 25 0 R /FFFF 26 0 R >>";

    /// <summary>A catalog entry no merge owns, naming objects 21 to 26: copied as it stands.</summary>
    private const string Carried = "/ZZZZ [21 0 R 22 0 R 23 0 R 24 0 R 25 0 R 26 0 R]";

    /// <summary>Catalog entries naming objects 21 to 26 as the labels of pages 0 to 5, each a dictionary with a prefix.</summary>
    private const string Labels = "/PageLabels << /Nums [0 21 0 R 1 22 0 R 2 23 0 R 3 24 0 R 4 25 0 R 5 26 0 R] >>";

    /// <summary>
    /// A document of <paramref name="pages"/> pages, objects 3 on, whose objects 21 to 26 lie in turn in object streams 10
    /// and 11 of 17 MB each, which the reader cannot keep together: under <see cref="OnePass"/>, a walk that reads them in
    /// order reads the fifth as null. Each is a dictionary of its number past 20 as a developer extension's level and as a
    /// page label's prefix; the catalog holds <paramref name="entries"/> besides its type and pages.
    /// </summary>
    private static PdfDocument CutWhenRead(string entries = "", int pages = 1) => new PdfReader(OnePass).Open(CutWhenReadBytes(entries, pages));

    /// <summary>The bytes of <see cref="CutWhenRead"/>'s document.</summary>
    private static byte[] CutWhenReadBytes(string entries, int pages = 1)
    {
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>");
        var kids = string.Join(' ', Enumerable.Range(3, pages).Select(number => $"{number} 0 R"));
        var tree = file.Object(2, $"<< /Type /Pages /Kids [{kids}] /Count {pages} /MediaBox [0 0 10 10] >>");
        var offsets = new long[pages];

        for (var index = 0; index < pages; index++)
        {
            offsets[index] = file.Object(3 + index, "<< /Type /Page /Parent 2 0 R >>");
        }

        var odd = file.PaddedObjectStream(10, [(21, Member(1)), (23, Member(3)), (25, Member(5))], Decoded);
        var even = file.PaddedObjectStream(11, [(22, Member(2)), (24, Member(4)), (26, Member(6))], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            27,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                >= 3 and < 10 when number - 3 < pages => (1, offsets[number - 3], 0),
                10 => (1, odd, 0),
                11 => (1, even, 0),
                21 or 23 or 25 => (2, 10, (number - 21) / 2),
                22 or 24 or 26 => (2, 11, (number - 22) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        return file.Bytes;

        static string Member(int level) =>
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<< /Level {level} /BaseVersion /1.7 /S /D /P ({level}-) >>");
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

    /// <summary>The phase of a part's assembly in which <see cref="ReadingMerge"/> reads it.</summary>
    public enum CatalogPhase
    {
        /// <summary>Before any page is copied.</summary>
        Analyze,

        /// <summary>With the part's copier built.</summary>
        Prepare,

        /// <summary>Once the part's pages are copied.</summary>
        Collect,
    }

    /// <summary>A merge that owns nothing, and reads objects 21 to 26 of each part in one phase, as a merge with no check of its own.</summary>
    private sealed class ReadingMerge(CatalogPhase phase) : CatalogMerge
    {
        public List<PdfObject> Read { get; } = [];

        /// <summary>Gets each phase the merge was called in, in order.</summary>
        public List<CatalogPhase> Phases { get; } = [];

        public static List<PdfObject> ReadAll(PdfDocument document)
        {
            var read = new List<PdfObject>();

            for (var number = 21; number <= 26; number++)
            {
                read.Add(document.GetObject(number));
            }

            return read;
        }

        public override bool Owns(PdfName key) => false;

        public override void Analyze(in CatalogSource part, CatalogOutput output) => ReadIn(CatalogPhase.Analyze, part.Document);

        public override void Prepare(in CatalogPart part, CatalogOutput output) => ReadIn(CatalogPhase.Prepare, part.Source.Document);

        public override void Collect(in CatalogPart part, CatalogOutput output) => ReadIn(CatalogPhase.Collect, part.Source.Document);

        private void ReadIn(CatalogPhase now, PdfDocument document)
        {
            Phases.Add(now);

            if (now == phase)
            {
                Read.AddRange(ReadAll(document));
            }
        }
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
