using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>: each part of a split goes over lists of the document's catalog, so what the
/// parts read of it is bounded all together, whatever the catalog holds many of.
/// </summary>
public class SplitCatalogLimitTests
{
    /// <summary>More than what a part of a page takes with an empty catalog, and less than what one takes of each list below.</summary>
    private const int Bound = 300;

    /// <summary>How many entries each list below has.</summary>
    private const int Many = 400;

    [Theory]
    [InlineData("structure elements", 1_000)]
    [InlineData("metadata longer to parse than to decode", 1_000)]
    [InlineData("bookmarks that lead to pages", 1_000)]
    [InlineData("named destinations", 1_000)]
    public void What_the_parts_share_counts_once_for_them_all(string list, int bound)
    {
        // Read for each of the four parts, any of them takes more than its bound.
        var (catalog, objects) = Catalog(list);
        using var document = Open(catalog, bound, objects);
        var written = 0;

        _ = new PdfSplitter().Write(new PdfSplitter().Analyze(document), PdfSplitOutput.To(_ => Counted(ref written)));

        written.Should().Be(4);
    }

    [Theory]
    [InlineData("suffixes tried for a name every part keeps twice", 1_200)]
    [InlineData("an array of the parent tree every page names", 2_000)]
    [InlineData("fields", 1_300)]
    [InlineData("a long name", 2_000)]
    [InlineData("a destination of a long text", 1_500)]
    [InlineData("long metadata", 26_000)]
    public void What_each_part_does_with_what_they_share_counts(string list, int bound)
    {
        var (catalog, objects) = Catalog(list);
        using var document = Open(catalog, bound, objects);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);

        FluentActions.Invoking(() => splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()))).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxSplitCatalogEntries));
    }

    [Theory]
    [InlineData("destinations")]
    [InlineData("bookmarks")]
    [InlineData("bookmarks with one written in each")]
    public void A_part_reads_nothing_of_what_it_leaves_out_past_what_its_report_lists(string list)
    {
        // Eleven lead to one page of forty, the eleventh with a text that weighs 400 entries: only that page's part is to go
        // over it. The last bookmark opens a site, so that every part has one to reach past them.
        var text = new string('t', 256 * 400);
        var direct = list == "bookmarks" ? string.Empty : "/First << >>";
        (string Catalog, (int, string)[] Objects) file = list == "destinations"
            ? ("/Names << /Dests 90 0 R >>", [(90, $"<< /Names [{string.Concat(Enumerable.Range(1, 12).Select(number => $"(k{number:00}{(number == 11 ? text : "")}) [16 0 R /Fit] "))}] >>")])
            : ("/Outlines 90 0 R", [
                (90, "<< /First 100 0 R >>"),
                .. Enumerable.Range(100, 11).Select(number => (number, $"<< /Title ({(number == 110 ? text : "t")}) /Dest [16 0 R /Fit] {direct} /Next {number + 1} 0 R >>")),
                (111, "<< /Title (u) /A << /S /URI /URI (u) >> >>")]);
        using var document = Open(file.Catalog, 8_000, file.Objects, pages: 40);
        var written = 0;

        _ = new PdfSplitter().Write(new PdfSplitter().Analyze(document), PdfSplitOutput.To(_ => Counted(ref written)));

        written.Should().Be(40);
    }

    [Fact]
    public void What_a_part_goes_over_without_reading_it_again_counts()
    {
        // An entry weighs 16: a node 4, a destination as much as a key, and its text as the text of an object.
        var reads = new DocumentReads();

        reads.CountNodes(40);
        reads.Entries.Should().Be(10);
        reads.CountDestination(0);
        var key = reads.Entries;
        key.Should().BeGreaterThan(10);
        reads.CountDestination(25_600);
        reads.Entries.Should().BeGreaterThanOrEqualTo(key + 100);
    }

    [Fact]
    public void A_split_within_the_bound_is_written_whole()
    {
        using var document = Open(string.Empty, Bound);
        var written = 0;

        _ = new PdfSplitter().Write(new PdfSplitter().Analyze(document), PdfSplitOutput.To(_ => Counted(ref written)));

        written.Should().Be(4);
    }

    [Theory]
    [InlineData("outline")]
    [InlineData("a long title")]
    [InlineData("named destinations")]
    [InlineData("a long name")]
    [InlineData("a dictionary of destinations")]
    [InlineData("scripts")]
    [InlineData("fields")]
    [InlineData("structure elements")]
    [InlineData("kids of one element")]
    [InlineData("elements of one key")]
    [InlineData("beads")]
    [InlineData("threads")]
    [InlineData("associated files")]
    [InlineData("layers")]
    [InlineData("metadata")]
    [InlineData("metadata longer to parse than to decode")]
    [InlineData("a list no merge reads")]
    [InlineData("keys no merge knows")]
    [InlineData("permissions no one knows")]
    [InlineData("name trees no one knows")]
    [InlineData("developer extensions")]
    [InlineData("output intents")]
    [InlineData("an output profile stored as it is")]
    [InlineData("a script the catalog carries")]
    [InlineData("an image every page shows")]
    [InlineData("layer configurations of one name")]
    [InlineData("a role map")]
    [InlineData("namespaces")]
    [InlineData("a print range")]
    [InlineData("requirements")]
    [InlineData("page label ranges")]
    [InlineData("page label nodes")]
    [InlineData("small arrays nested in one object")]
    [InlineData("metadata that a second filter decodes to nothing")]
    [InlineData("metadata a filter reads and gives nothing of")]
    [InlineData("an output profile that inflates")]
    [InlineData("an output profile two filters decode")]
    public void A_catalog_the_parts_read_past_the_bound_refuses_the_split(string list)
    {
        var (catalog, objects) = Catalog(list);
        using var document = Open(catalog, Bound, objects);
        // The pages draw nothing: what they list is carried all the same.
        var splitter = new PdfSplitter(split => split.KeepUnusedResources());

        // What the catalog itself holds, the analysis reads for each part too, and refuses first.
        var thrown = FluentActions.Invoking(() => splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream())))
            .Should().Throw<PdfLimitExceededException>().Which;

        thrown.Code.Should().Be(PdfDiagnosticCode.LimitSplitCatalog);
        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxSplitCatalogEntries));
        thrown.Message.Should().Be(
            "The parts of a split read more than 300 entries of the document: the content of its pages, or the lists its catalog holds, which each part goes over. Raise PdfReaderLimits.MaxSplitCatalogEntries to read past it.");
    }

    [Theory]
    [InlineData(1, "an image every page shows", false)]
    [InlineData(1_000_000, "an image every page shows", true)]
    [InlineData(1, "scripts", false)] // Which the measures alone read.
    [InlineData(1_000_000, "scripts", true)]
    public void The_analysis_of_a_split_by_size_counts_what_it_measures(int most, string list, bool fits)
    {
        // By size, each of four parts measured reads the list, and one part of all the pages reads it once.
        var (catalog, objects) = Catalog(list);
        using var document = Open(catalog, 3 * Many, objects);
        var splitter = new PdfSplitter(options => options.SplitBySize(most).KeepUnusedResources()); // No page draws the image.

        var analyze = FluentActions.Invoking(() => splitter.Analyze(document));

        if (fits)
        {
            analyze.Should().NotThrow().Which.Parts.Should().ContainSingle();
        }
        else
        {
            analyze.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxSplitCatalogEntries));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_parts_written_before_the_bound_stay(bool async)
    {
        var (catalog, objects) = Catalog("outline");
        using var document = Open(catalog, 3 * Many / 2, objects);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);
        var folder = Directory.CreateTempSubdirectory();

        try
        {
            var output = PdfSplitOutput.ToFolder(folder.FullName);
            Func<Task> write = async
                ? () => splitter.WriteAsync(plan, output, cancellationToken: TestContext.Current.CancellationToken).AsTask()
                : () => Task.FromResult(splitter.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken));

            await write.Should().ThrowAsync<PdfLimitExceededException>();

            folder.GetFiles().Should().ContainSingle("the first part was written, and the second refused").Which.Name.Should().Be(plan.Parts[0].FileName);
            using var first = new PdfReader().Open(folder.GetFiles()[0].FullName);
            first.Pages.Count.Should().Be(1);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void The_bound_counts_the_parts_of_one_write_alone()
    {
        var (catalog, objects) = Catalog("outline");
        using var document = Open(catalog, 12 * Many, objects);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);

        for (var write = 0; write < 3; write++)
        {
            splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream())).Parts.Should().HaveCount(4);
        }

        // An extraction reads the catalog once: nothing bounds it.
        using var narrow = Open(catalog, 1, objects);
        narrow.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).BytesWritten.Should().BePositive();
    }

    [Fact]
    public void The_bound_is_reached_past_it_and_not_at_it()
    {
        using var document = Open(string.Empty, 10);
        var reads = new DocumentReads();

        reads.CountData(10 * 1024);
        FluentActions.Invoking(() => reads.ThrowIfPast(document.Reader.Guard)).Should().NotThrow();
        reads.CountData(1024);
        FluentActions.Invoking(() => reads.ThrowIfPast(document.Reader.Guard)).Should().Throw<PdfLimitExceededException>().Which.Limit.Should().Be(10);
    }

    [Fact]
    public void At_the_most_an_integer_holds_the_bound_bounds_nothing()
    {
        using var document = Open(string.Empty, int.MaxValue);
        var reads = new DocumentReads();
        reads.CountData(long.MaxValue);

        FluentActions.Invoking(() => reads.ThrowIfPast(document.Reader.Guard)).Should().NotThrow();
    }

    [Fact]
    public void An_object_weighs_whole_once_a_part_and_little_when_read_again()
    {
        using var document = Open(string.Empty, Bound);
        var reads = new DocumentReads();
        var large = new PdfArray(Enumerable.Repeat<PdfObject>(PdfNull.Instance, 60 + (8 * 100)));
        reads.Start(document);

        reads.CountObject(1, large);
        reads.Entries.Should().Be(100, "sixty items weigh nothing, and eight past them an entry");
        reads.CountObject(1, large);
        reads.Entries.Should().Be(107, "its items may be walked again: a sixteenth of what they weighed");
        reads.Start(document);
        reads.CountObject(1, large);
        reads.Entries.Should().Be(207);
    }

    [Theory]
    [InlineData("<< >>", 8)]
    [InlineData("<< /K 1 >>", 10)]
    [InlineData("[ ]", 8)]
    [InlineData("[1]", 10)]
    public void What_is_written_in_an_object_weighs_what_it_holds(string held, int weight)
    {
        const int Held = 1600;
        using var document = Open("/Names << /Unknown 90 0 R >>", Bound, (90, $"[{string.Concat(Enumerable.Repeat(held, Held))}]"));
        var array = document.Catalog.GetDictionary(PdfName.Names)!.Get(PdfName.Get("Unknown"))!;
        var reads = new DocumentReads();
        reads.Start(document);

        reads.CountObject(1, array);

        // Each takes the two an item weighs as well; the names' bytes, and the array's own weight less what is free, round away.
        reads.Entries.Should().BeCloseTo(Held * (weight + 2) / 16, 20);
    }

    [Fact]
    public void Deflate_data_counts_by_what_it_makes_the_inflater_read()
    {
        // Blocks of dynamic codes that hold nothing cost their tables: counted by what they give, they would count nothing.
        var plain = new byte[4096];
        var compressed = Compressed(plain);
        var stream = Read(compressed, string.Empty, out var guard);
        var before = guard.Decoded;

        stream.Decode().Length.Should().Be(plain.Length);

        (guard.Decoded - before).Should().Be(4096 + (17 * compressed.Length) + (2 * plain.Length), "the pipeline counts what it read and produced, and the inflater its work");
    }

    [Fact]
    public void What_deflate_gives_a_predictor_counts_beside_what_the_predictor_gives()
    {
        // Rows of one byte: a tag, then the byte, so that half of what is inflated is left.
        var plain = new byte[8192];
        var compressed = Compressed(plain);
        var stream = Read(compressed, "/DecodeParms << /Predictor 15 /Columns 1 >>", out var guard);
        var before = guard.Decoded;

        stream.Decode().Length.Should().Be(4096);

        (guard.Decoded - before).Should().Be(4096 + (17 * compressed.Length) + 8192 + 4096);
    }

    [Fact]
    public void Each_reading_a_search_for_a_line_ending_makes_counts()
    {
        // A stored block of line feeds whose checksum is wrong: every one is tried, and those left decode the data again.
        var plain = Enumerable.Repeat((byte)'\n', 1000).ToArray();
        var compressed = Compressed(plain, CompressionLevel.NoCompression);
        compressed[^1] ^= 0x55;
        var stream = Read(compressed, string.Empty, out var guard);
        var before = guard.Decoded;

        _ = stream.Decode();

        (guard.Decoded - before).Should().BeGreaterThan(30L * 16 * compressed.Length, "a reading alone would count it once");
    }

    [Theory]
    [InlineData("whole", 1)]
    [InlineData("its checksum lost", 2)]
    [InlineData("its checksum wrong", 2)]
    [InlineData("a fault inside", 3)]
    [InlineData("no header", 2)]
    [InlineData("white space first", 4)]
    public void Each_reading_of_damaged_deflate_data_counts(string damage, int readings)
    {
        // A reading weighs 4,096, and far less for the few bytes read here and there: the readings are what the count holds.
        var count = new PdfLimitGuard.DecodingCount();

        _ = FlateFilter.TryDecode(Damaged(damage), discard: false, out _, out _, out _, out _, out _, out _, out _, int.MaxValue, count);

        (count.Bytes / 4096).Should().Be(readings);
    }

    [Fact]
    public void Deflate_data_read_raw_then_as_zlib_then_raw_again_counts_each()
    {
        // White space that starts a stored block, whose length passes for a zlib header: eight readings, of 382 bytes handed
        // whole to most, so that each dropped would take one or more off.
        var count = new PdfLimitGuard.DecodingCount();

        _ = FlateFilter.TryDecode(Damaged("raw deflate that passes for zlib past white space"), discard: false, out _, out _, out _, out _, out _, out _, out _, int.MaxValue, count);

        (count.Bytes / 4096).Should().Be(18);
    }

    [Theory]
    [InlineData("its checksum cut and wrong, with a line feed to edit", 3)]
    [InlineData("a carriage return made a line feed", 5)]
    public void Each_reading_a_repaired_line_ending_takes_counts(string damage, int readings)
    {
        // The data, where its deflate data ends, and the search, which reads it once whatever the edits; then, where one is found,
        // the reading that confirms it and the one that keeps what it gives.
        var data = Damaged(damage);
        var count = new PdfLimitGuard.DecodingCount();

        _ = FlateFilter.TryDecode(data, discard: false, out _, out _, out _, out _, out _, out _, out _, int.MaxValue, count);

        Math.Round(count.Bytes / (double)PdfLimitGuard.DecodingCount.WeighInflated(data.Length, 103)).Should().Be(readings);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 5)]
    public void The_readings_that_tell_whether_a_hidden_end_matters_count(bool checksumWrong, int readings)
    {
        // Whole, the data is read once, the step taking what told so; its checksum wrong, twice and once more
        // for the line feed after it, and twice again without the white space whose length is hidden.
        byte[] data = [.. Damaged(checksumWrong ? "its checksum wrong" : "whole"), .. "  \n"u8];
        var guard = new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false, new PdfDiagnostics());
        var stream = new PdfStream(Dictionaries.Of((PdfName.Filter, PdfName.FlateDecode)), new HiddenEndData(data, guard));

        _ = stream.Decode();

        (guard.Decoded / 4096).Should().Be(readings);
    }

    [Fact]
    public void A_profile_inflated_as_it_is_hashed_weighs_what_a_decoding_of_it_does()
    {
        var plain = new byte[8192];
        var compressed = Compressed(plain);
        var stream = Read(compressed, "/N 3", out _);
        var profiles = new ProfileDecoding();

        profiles.DigestOf(stream).Should().NotBeNull();

        profiles.BytesTaken.Should().Be(PdfLimitGuard.DecodingCount.WeighInflated(compressed.Length, plain.Length));
    }

    [Fact]
    public void A_reading_of_more_than_two_gigabytes_of_weight_weighs_as_much() =>
        PdfLimitGuard.DecodingCount.WeighInflated(1 << 28, 5).Should().Be(4096 + (16L << 28) + 5);

    [Fact]
    public void A_decoding_made_apart_or_within_a_budget_counts_for_its_document()
    {
        var plain = new byte[4096];
        var compressed = Compressed(plain);
        var stream = Read(compressed, string.Empty, out var guard);
        var before = guard.Decoded;

        guard.Apart().Decodings!.Add(3);
        guard.Within(16).Decodings!.Add(4);

        guard.Decoded.Should().Be(before + 7);
        _ = PdfFilterPipeline.DecodeWithin(stream, plain.Length, out _, out _, out _, out _);
        guard.Decoded.Should().Be(before + 7 + 4096 + (17 * compressed.Length) + (2 * plain.Length));
        PdfLimitGuard.Default.Decodings.Should().BeNull("a stream built in memory belongs to no document");
    }

    [Fact]
    public void An_added_file_is_read_once_to_decode_it()
    {
        // Its data comes from the caller, who opens it at each read: the count takes the length of what was read.
        var opened = 0;
        using var document = Open(string.Empty, Bound);
        document.Attachments.Add(PdfAttachmentSpec.CreateBuilder("a.txt", () => { opened++; return new MemoryStream(new byte[1000]); }).Build());
        var file = (PdfStream)document.Attachments.Single().FileSpecification.GetDictionary(PdfName.Get("EF"))!.Get(PdfName.Get("F"))!;
        opened = 0;

        file.Decode().Length.Should().Be(1000);

        opened.Should().Be(1);
    }

    [Fact]
    public void A_text_weighs_each_time_its_object_is_read()
    {
        var reads = new DocumentReads();
        var named = new PdfDictionary();
        named.Set(PdfName.Get("Name"), new PdfString(new byte[256 * 100]));
        using var document = Open(string.Empty, Bound);
        reads.Start(document);

        reads.CountObject(1, named);
        reads.CountObject(1, named);

        reads.Entries.Should().Be(200);
    }

    [Fact]
    public void A_profile_decoded_without_a_bound_counts_what_it_took_alone()
    {
        var profile = new string('p', 3000);
        using var source = PdfSplitterTests.Document(
            4,
            "/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (a) /DestOutputProfile 90 0 R >>]",
            (90, $"<< /N 3 /Length {profile.Length} >>\nstream\n{profile}\nendstream"));
        var file = new MemoryStream();
        _ = source.Save(file);
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapProfileDecodeLength(int.MaxValue).CapSplitCatalogEntries(Bound))).Open(file.ToArray());
        var splitter = new PdfSplitter();

        splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ => new MemoryStream())).Parts.Should().HaveCount(4);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_analysis_whose_parts_read_one_list_of_annotations_past_the_bound_refuses_the_document(bool alike)
    {
        var annotations = alike
            ? string.Concat(Enumerable.Repeat("91 0 R ", 8 * Many))
            : string.Concat(Enumerable.Range(91, 2 * Many).Select(number => $"{number} 0 R "));
        using var document = Open(
            string.Empty,
            Bound,
            [
                .. Enumerable.Range(0, 4).Select(page => (10 + (2 * page), "/Annots 90 0 R")),
                (90, $"[{annotations}]"),
                .. Enumerable.Range(91, alike ? 1 : 2 * Many).Select(number => (number, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>")),
            ]);

        FluentActions.Invoking(() => new PdfSplitter().Analyze(document)).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitSplitCatalog);
        document.SplitReads.Should().BeNull();
    }

    [Fact]
    public void A_signature_the_form_lacks_weighs_a_thousand_entries_for_each_part_that_shows_it()
    {
        const string Widget = "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /T (s) /V << /Type /Sig /Filter /Adobe.PPKLite /Contents <00> /ByteRange [0 0 0 0] >> >>";
        (int, string)[] objects = [.. Enumerable.Range(0, 4).Select(page => (10 + (2 * page), "/Annots [90 0 R]")), (90, Widget)];
        using var within = Open(string.Empty, 4100, objects);
        using var past = Open(string.Empty, 3900, objects);

        new PdfSplitter().Analyze(within).Parts.Should().HaveCount(4);
        FluentActions.Invoking(() => new PdfSplitter().Analyze(past)).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void Metadata_whose_decoding_throws_counts_what_it_decoded()
    {
        using var source = PdfSplitterTests.Document(4, "/Metadata 90 0 R", (90, Hex("/Type /Metadata /Subtype /XML /Filter [/ASCIIHexDecode /ASCIIHexDecode]", 2048 * Many)));
        var file = new MemoryStream();
        _ = source.Save(file);
        using var document = new PdfReader(reader => reader.ThrowOnLimit().Limit(limits => limits.CapDecodedStreamLength(1024 * Many).CapSplitCatalogEntries(Bound))).Open(file.ToArray());
        var before = document.Reader.Guard.Decoded;

        FluentActions.Invoking(() => ConformanceClaims.Decode((PdfStream)document.Catalog!.Get(PdfName.Metadata)!, out _)).Should().NotThrow();

        document.Reader.Guard.Decoded.Should().BeGreaterThan(before + (1024 * Many) + (4096 * Many));
    }

    [Fact]
    public void Objects_parsed_again_count_by_their_length()
    {
        using var document = Open("/Names << /Unknown 90 0 R >>", Bound, (90, $"[{string.Concat(Enumerable.Repeat("123456789 ", 50))}]"));
        var reads = new DocumentReads();
        reads.Start(document);
        var parsed = document.Reader.TextRead;

        _ = document.Catalog.GetDictionary(PdfName.Names)!.Get(PdfName.Get("Unknown"));
        parsed = document.Reader.TextRead - parsed;
        reads.End(document);
        var once = reads.Entries;
        reads.CountParsed(256 * 10);

        parsed.Should().BeGreaterThan(500);
        reads.Entries.Should().Be(once + 10);
        once.Should().BeGreaterThanOrEqualTo(3, "the two objects weigh an entry together without the bytes they were parsed from");
    }

    [Fact]
    public void Data_decoded_counts_by_its_length()
    {
        using var document = Open("/Metadata 90 0 R", Bound, (90, Hex("/Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode", 1024 * Many)));
        var stream = (PdfStream)document.Catalog.Get(PdfName.Metadata)!;
        var reads = new DocumentReads();
        reads.Start(document);

        _ = stream.Decode();
        reads.End(document);

        reads.Entries.Should().BeCloseTo(3 * Many, 2, "two digits are read for each byte given, and a kilobyte of either is an entry");
    }

    [Fact]
    public void The_text_of_every_name_and_of_a_stream_s_dictionary_weighs()
    {
        var text = PdfName.Get(new string('n', 256 * 100));
        var key = new PdfDictionary();
        key.Set(text, PdfNull.Instance);
        using var document = Open(string.Empty, Bound);

        Weight(key).Should().Be(100);
        Weight(new PdfArray([text])).Should().Be(100);
        Weight(new PdfStream(key, PdfStreamData.FromMemory(ReadOnlyMemory<byte>.Empty))).Should().Be(100);

        long Weight(PdfObject value)
        {
            var reads = new DocumentReads();
            reads.Start(document);
            reads.CountObject(1, value);
            return reads.Entries;
        }
    }

    [Fact]
    public void What_the_last_part_reads_as_it_is_written_counts_too()
    {
        // A page's private data, spread over blanks: little once read, and long to parse, which counts as the part ends.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /PieceInfo 4 0 R >>")
            .WithObject(4, $"<< /App <<{new string(' ', 512 * Bound)}>> >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(Bound))).Open(file);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);

        FluentActions.Invoking(() => splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()))).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_split_of_the_same_document_within_a_part_leaves_the_reads_counted_as_before()
    {
        using var document = Open(string.Empty, Bound);
        var outer = new DocumentReads();
        var inner = new DocumentReads();

        outer.Start(document);
        inner.Start(document);
        inner.End(document);

        document.SplitReads.Should().BeSameAs(outer);
        outer.End(document);
        document.SplitReads.Should().BeNull();
    }

    [Fact]
    public void Nothing_counts_what_is_read_out_of_a_split()
    {
        var (catalog, objects) = Catalog("outline");
        using var document = Open(catalog, Bound, objects);
        var splitter = new PdfSplitter();
        var plan = splitter.Analyze(document);
        FluentActions.Invoking(() => splitter.Write(plan, PdfSplitOutput.To(_ => new MemoryStream()))).Should().Throw<PdfLimitExceededException>();

        document.SplitReads.Should().BeNull();
    }

    /// <summary>Gives the stream of <paramref name="data"/>, in Flate, of a document read from a file, and the guard its decodings count in.</summary>
    private static PdfStream Read(byte[] data, string entries, out PdfLimitGuard guard)
    {
        var document = Open("/Metadata 90 0 R", Bound, (90, Stream("/Filter /FlateDecode " + entries, Encoding.Latin1.GetString(data))));
        guard = document.Reader.Guard;
        return (PdfStream)document.Catalog.Get(PdfName.Metadata)!;
    }

    private static byte[] Damaged(string damage)
    {
        var whole = Compressed("no line ends"u8.ToArray(), CompressionLevel.NoCompression);
        var filler = new string('x', 100);
        var line = Compressed(Encoding.ASCII.GetBytes("a\nb" + filler), CompressionLevel.NoCompression);
        byte[] wrong = [.. whole[..^1], (byte)(whole[^1] ^ 0x55)];

        return damage switch
        {
            "whole" => whole,
            "its checksum lost" => whole[..^4],
            "its checksum cut and wrong, with a line feed to edit" => [.. line[..^4], 1, 2, 3],
            "its checksum wrong" => wrong,
            "a carriage return made a line feed" => Compressed(Encoding.ASCII.GetBytes("a\rb" + filler), CompressionLevel.NoCompression).Select(value => value == (byte)'\r' ? (byte)'\n' : value).ToArray(),
            "a fault inside" => [.. Compressed(new byte[100])[..^6], 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            "no header" => whole[2..^4],
            "white space first" => [(byte)' ', .. whole],
            _ => [0x00, 0x78, 0x01, 0x87, 0xFE, .. new byte[0x178], 0x07],
        };
    }

    private static byte[] Compressed(byte[] plain, CompressionLevel level = CompressionLevel.Optimal)
    {
        var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, level, leaveOpen: true))
        {
            zlib.Write(plain);
        }

        return output.ToArray();
    }

    /// <summary>Data whose end a guard hides, of a document whose guard is <paramref name="guard"/>.</summary>
    private sealed class HiddenEndData(byte[] bytes, PdfLimitGuard guard) : PdfStreamData
    {
        public override int Length => bytes.Length;

        internal override bool EndHidden => true;

        internal override PdfLimitGuard LimitGuard => guard;

        public override ReadOnlyMemory<byte> GetBytes() => bytes;
    }

    /// <summary>What a catalog holds of <paramref name="list"/>, <see cref="Many"/> entries or as long a text.</summary>
    private static (string Catalog, (int Number, string Body)[] Objects) Catalog(string list)
    {
        var numbers = Enumerable.Range(100, Many).ToArray();
        var references = string.Concat(numbers.Select(number => $"{number} 0 R "));
        var text = new string('t', 256 * Many);

        return list switch
        {
            "outline" => ("/Outlines 90 0 R", [(90, "<< /First 100 0 R >>"), .. Each(number => $"<< /Title (t) {(number < 99 + Many ? $"/Next {number + 1} 0 R" : "")} >>")]),
            "long metadata" => ("/Metadata 90 0 R", [(90, Metadata(1_000_000))]),
            "a destination of a long text" => ("/Names << /Dests 90 0 R >>", [(90, $"<< /Names [(a) [16 0 R /Fit ({text})]] >>")]),
            "suffixes tried for a name every part keeps twice" => ("/Dests << /a [/Fit] >> /Names << /Dests 90 0 R >>", [(90, $"<< /Names [(a) [/Fit] {string.Concat(Enumerable.Range(2, Many).Select(number => $"(a~{number}) 0 "))}] >>")]),
            "an array of the parent tree every page names" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, "<< /Type /StructTreeRoot /K 100 0 R /ParentTree << /Nums [0 91 0 R] >> >>"), (91, $"[{string.Concat(Enumerable.Repeat("0 ", 8 * Many))}]"), (100, "<< /S /P /P 90 0 R >>"), (10, "/StructParents 0"), (12, "/StructParents 0"), (14, "/StructParents 0"), (16, "/StructParents 0")]),
            "bookmarks that lead to pages" => ("/Outlines 90 0 R", [(90, "<< /First 100 0 R >>"), .. Each(number => $"<< /Title (t) /Dest [16 0 R /Fit] {(number < 99 + Many ? $"/Next {number + 1} 0 R" : "")} >>")]),
            "a long title" => ("/Outlines 90 0 R", [(90, "<< /First 100 0 R >>"), (100, $"<< /Title ({text}) >>")]),
            "named destinations" => ("/Names << /Dests 90 0 R >>", [(90, $"<< /Names [{string.Concat(numbers.Select(number => $"({number}) [16 0 R /Fit] "))}] >>")]),
            "a long name" => ("/Names << /Dests 90 0 R >>", [(90, $"<< /Names [({text}) [16 0 R /Fit]] >>")]),
            "a dictionary of destinations" => ("/Dests 90 0 R", [(90, $"<< {string.Concat(numbers.Select(number => $"/D{number} [16 0 R /Fit] "))} >>")]),
            "scripts" => ("/Names << /JavaScript 90 0 R >>", [(90, $"<< /Names [{string.Concat(numbers.Select(number => $"({number}) << /S /JavaScript /JS () >> "))}] >>")]),
            "fields" => ($"/AcroForm << /Fields [{references}] >>", Each(number => $"<< /FT /Tx /T (f{number}) >>")),
            "structure elements" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, $"<< /Type /StructTreeRoot /K [{references}] >>"), .. Each(_ => "<< /S /P /P 90 0 R /Pg 16 0 R /K 0 >>")]),
            "kids of one element" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, "<< /Type /StructTreeRoot /K 100 0 R >>"), (100, $"<< /S /P /P 90 0 R /Pg 16 0 R /K [{string.Concat(Enumerable.Repeat("0 ", 8 * Many))}] >>")]),
            "elements of one key" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, $"<< /Type /StructTreeRoot /K 100 0 R /ParentTree << /Nums [0 [{string.Concat(Enumerable.Repeat("100 0 R ", 8 * Many))}]] >> >>"), (100, "<< /S /P /P 90 0 R /Pg 16 0 R /K 0 >>")]),
            "beads" => ("/Threads [90 0 R]", [(90, "<< /F 100 0 R >>"), .. Each(number => $"<< /P 16 0 R /R [0 0 1 1] /N {(number < 99 + Many ? number + 1 : 100)} 0 R >>")]),
            "threads" => ($"/Threads [{string.Concat(Enumerable.Repeat("90 0 R ", 8 * Many))}]", [(90, "<< /F 100 0 R >>"), (100, "<< /P 16 0 R /R [0 0 1 1] /N 100 0 R >>")]),
            "associated files" => ($"/AF [{string.Concat(numbers.Select(_ => "90 0 R "))}]", [(90, "<< /Type /Filespec /F (a) >>")]),
            "layers" => ($"/OCProperties << /OCGs [{string.Concat(Enumerable.Repeat("90 0 R ", 8 * Many))}] /D << >> >>", [(90, "<< /Type /OCG /Name (a) >>")]),
            "metadata" => ("/Metadata 90 0 R", [(90, Metadata(1024 * Many))]),
            "metadata longer to parse than to decode" => ("/Metadata 90 0 R", [(90, Metadata(70 * Bound))]),
            "keys no merge knows" => (string.Concat(numbers.Select(number => $"/K{number} 1 ")), []),
            "permissions no one knows" => ($"/Perms << {string.Concat(numbers.Select(number => $"/K{number} 1 "))} >>", []),
            "name trees no one knows" => ($"/Names << {string.Concat(numbers.Select(number => $"/K{number} 1 "))} >>", []),
            "developer extensions" => ($"/Extensions << {string.Concat(numbers.Select(number => $"/K{number} << /BaseVersion /1.7 /ExtensionLevel 1 >> "))} >>", []),
            "output intents" => ($"/OutputIntents [{string.Concat(numbers.Select(_ => "90 0 R "))}]", [(90, "<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (a) >>")]),
            "an output profile stored as it is" => ("/OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier (a) /DestOutputProfile 90 0 R >>]", [(90, Data("/N 3"))]),
            "a script the catalog carries" => ("/OpenAction << /S /JavaScript /JS 90 0 R >>", [(90, Data(""))]),
            "an image every page shows" => ("", [.. Enumerable.Range(0, 4).Select(page => (10 + (2 * page), "/Resources << /XObject << /I 90 0 R >> >>")), (90, Data("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8"))]),
            "layer configurations of one name" => ($"/OCProperties << /OCGs [91 0 R] /D << >> /Configs [{string.Concat(numbers.Select(_ => "90 0 R "))}] >>", [(90, $"<< /Name ({text}) >>"), (91, "<< /Type /OCG /Name (a) >>")]),
            "a role map" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, $"<< /Type /StructTreeRoot /RoleMap << {string.Concat(numbers.Select(number => $"/K{number} /P "))} >> /K 100 0 R >>"), (100, "<< /S /P /P 90 0 R /Pg 16 0 R /K 0 >>")]),
            "namespaces" => ("/StructTreeRoot 90 0 R /MarkInfo << /Marked true >>", [(90, $"<< /Type /StructTreeRoot /Namespaces [{string.Concat(Enumerable.Repeat("91 0 R ", 8 * Many))}] /K 100 0 R >>"), (91, "<< /Type /Namespace /NS (a) >>"), (100, "<< /S /P /P 90 0 R /Pg 16 0 R /K 0 >>")]),
            "a print range" => ($"/ViewerPreferences << /PrintPageRange [{string.Concat(Enumerable.Repeat("1 2 ", 8 * Many))}] >>", []),
            "requirements" => ($"/Requirements [{string.Concat(Enumerable.Repeat("90 0 R ", 4 * Many))}]", [(90, "<< /S /EnableJavaScripts >>")]),
            "page label ranges" => ($"/PageLabels << /Nums [{string.Concat(Enumerable.Range(0, 8 * Many).Select(range => $"{range} << /S /D >> "))}] >>", []),
            "page label nodes" => ($"/PageLabels << /Kids [{string.Concat(Enumerable.Repeat("90 0 R ", 8 * Many))}] >>", [(90, "<< /Nums [0 << /S /D >>] /Limits [0 0] >>")]),
            "small arrays nested in one object" => ($"/PieceInfo << /App << /Private [{string.Concat(Enumerable.Repeat($"[{string.Concat(Enumerable.Repeat("[0 0 0 0 0 0 0 0] ", 8))}] ", 16))}] >> >>", []),
            "metadata that a second filter decodes to nothing" => ("/Metadata 90 0 R", [(90, Hex("/Type /Metadata /Subtype /XML /Filter [/ASCIIHexDecode /ASCIIHexDecode]", 512 * Many))]),
            "metadata a filter reads and gives nothing of" => ("/Metadata 90 0 R", [(90, Stream("/Type /Metadata /Subtype /XML /Filter /ASCIIHexDecode", new string(' ', 1024 * Many) + ">"))]),
            "an output profile that inflates" => ("/OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier (a) /DestOutputProfile 90 0 R >>]", [(90, Inflating(1024 * Many))]),
            "an output profile two filters decode" => ("/OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier (a) /DestOutputProfile 90 0 R >>]", [(90, Hex("/N 3 /Filter [/ASCIIHexDecode /ASCIIHexDecode]", 512 * Many))]),
            _ => ($"/PieceInfo << /App << /Private [{text}] >> >>".Replace(text, string.Concat(Enumerable.Repeat("/abcdef ", 32 * Many)), StringComparison.Ordinal), []),
        };

        (int, string)[] Each(Func<int, string> body) => [.. numbers.Select(number => (number, body(number)))];
    }

    private static string Data(string entries) => Stream(entries, new string('p', 1024 * Many));

    private static string Stream(string entries, string data) => string.Create(CultureInfo.InvariantCulture, $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream");

    /// <summary>A stream whose first filter gives <paramref name="blanks"/> spaces, of which the second makes nothing.</summary>
    private static string Hex(string entries, int blanks) => Stream(entries, string.Concat(Enumerable.Repeat("20", blanks)) + "3E>");

    /// <summary>A profile compressed with Flate alone, which inflates to <paramref name="length"/> bytes.</summary>
    private static string Inflating(int length)
    {
        using var packed = new MemoryStream();

        using (var zlib = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(new byte[length]);
        }

        return Stream("/N 3 /Filter /FlateDecode", Encoding.Latin1.GetString(packed.ToArray()));
    }

    private static string Metadata(int padding)
    {
        var packet = "<?xpacket begin='' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/></x:xmpmeta>"
            + new string(' ', padding) + "<?xpacket end='w'?>";
        return string.Create(CultureInfo.InvariantCulture, $"<< /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n{packet}\nendstream");
    }

    private static PdfDocument Open(string catalog, int bound, params (int Number, string Body)[] objects) => Open(catalog, bound, objects, pages: 4);

    private static PdfDocument Open(string catalog, int bound, (int Number, string Body)[] objects, int pages)
    {
        using var source = PdfSplitterTests.Document(pages, catalog, objects);
        var file = new MemoryStream();
        _ = source.Save(file);
        return new PdfReader(reader => reader.Limit(limits => limits.CapSplitCatalogEntries(bound))).Open(file.ToArray());
    }

    private static MemoryStream Counted(ref int written)
    {
        written++;
        return new MemoryStream();
    }
}
