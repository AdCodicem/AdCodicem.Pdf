using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Holds what the reader notes of a document, and what the validator finds in it, to the document rather than to what was
/// read before: a rebuild of the index changes what the reader serves, and nothing kept from before it may still describe
/// what it served then (#128, #237).
/// </summary>
public class ReadOrderTests
{
    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>";

    /// <summary>
    /// The shape of #237: an update whose table indexes objects 1 to 3, whose trailer names object 4 under <c>/Bar</c> and a
    /// <c>/Prev</c> nothing is at; and an older section, which the chain does not reach, indexing 1 to 4, whose trailer names
    /// object 99, which the file lacks, under <c>/Foo</c>.
    /// </summary>
    private const string UpdateWithoutItsPrevious = """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [3 0 R] /Count 1 >>
        endobj
        3 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>
        endobj
        4 0 obj
        (four)
        endobj
        xref
        0 5
        {free}
        {row:1}
        {row:2}
        {row:3}
        {row:4}
        trailer
        << /Size 5 /Root 1 0 R /Foo 99 0 R /Info << /Title 5 >> >>
        startxref
        {xref:1}
        %%EOF
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        trailer
        << /Size 5 /Root 1 0 R /Prev 999999 /Bar 4 0 R >>
        startxref
        {xref:2}
        %%EOF

        """;

    [Fact]
    public void A_rebuild_forgets_that_an_object_it_no_longer_indexes_lacked_its_endobj()
    {
        // Page 5's header is one the parser reads where the row places it and a rebuild's scan does not find
        // (ChainFiles.HiddenHeader); no endobj follows its value. Page 4's row leads nowhere: reading it rebuilds the index,
        // which holds no 5.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [5 0 R 4 0 R] /Count 2 >>"),
            [5] = file.Position + ChainFiles.HiddenHeaderLead,
        };
        file.Raw(ChainFiles.HiddenHeader(5) + "\n<< /Type /Page /Parent 2 0 R >>\n(stray)\nendobj\n");
        rows[6] = file.Padding(6);
        rows[4] = rows[6] + 600;
        file.Object(4, Page);
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfDictionary>();
        document.Reader.IsEndObjMissing(5, out _).Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>();

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).Should().Be(PdfNull.Instance, "the rebuilt index holds no 5");
        document.Reader.IsEndObjMissing(5, out _).Should().BeFalse("the note was of a definition the rebuilt index no longer holds");
    }

    [Fact]
    public void A_member_whose_load_rebuilt_the_index_is_served_as_a_rebuild_run_first_serves_it()
    {
        // Object 5 is in object streams 10 and 7, and the one the file writes last wins: 7. Stream 7 takes its /Length from
        // object 8, whose row leads nowhere: reading 5 rebuilds the index while 7 is being decoded, which reads 7 as null and
        // places 5 in 10 meanwhile. Finished once no load is in flight, the index places 5 in 7 again; stream 12, which
        // decodes to more than the reader keeps of object streams, lets 7 go, and 7, decoded again, reads as the file wrote
        // it, not as the null the loads in flight read it as.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [13] = (2, 12, 0),
        };
        const string Seven = "5 0 6 13 (from seven) (six)";
        rows[10] = (1, file.ObjectStream(10, [(5, "(from ten)")]), 0);
        rows[7] = (1, file.Object(7, $"<< /Type /ObjStm /N 2 /First 9 /Length 8 0 R >>\nstream\n{Seven}\nendstream"), 0);
        rows[9] = (1, file.Padding(9), 0);
        rows[8] = (1, rows[9].Field2 + 600, 0);
        file.Object(8, Seven.Length.ToString(CultureInfo.InvariantCulture));
        var twelve = new byte[33 * 1024 * 1024];
        twelve.AsSpan().Fill((byte)' ');
        Encoding.ASCII.GetBytes("13 0 (thirteen)").CopyTo(twelve, 0);
        var data = Encoding.Latin1.GetString(Compress(twelve));
        rows[12] = (1, file.Object(12, $"<< /Type /ObjStm /N 1 /First 5 /Filter /FlateDecode /Length {data.Length} >>\nstream\n{data}\nendstream"), 0);
        file.CrossReferenceStream(14, 15, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var five = document.GetObject(new PdfObjectId(5));

        document.WasRepaired.Should().BeTrue();
        five.Should().BeOfType<PdfString>().Which.ToText().Should().Be("from seven");
    }

    [Theory]
    [InlineData("a stream its length names soundly")]
    [InlineData("a stream shorter than its length")]
    [InlineData("an index full past an object stream")]
    [InlineData("a number defined twice")]
    [InlineData("an index the scan fills")]
    [InlineData("an object the scan for trailers parses")]
    public void A_rebuild_a_read_sets_off_reports_what_a_rebuild_run_first_reports(string shape)
    {
        // The rebuild is set off by a load in flight — 5's row leads to the catalog's header — or run first, by settling.
        // Expanded while the load was in flight, the object streams read 5 as null: they reported a sound stream's /Length
        // as unreadable, which kept that stream's true fault from being reported, and filled the index at another object
        // stream. The rebuild expands them once, when no load is in flight. What its scan reports — the index it fills, the
        // faults of a dictionary it parses as a trailer — stays as it is finished, which withdraws only what the loads in
        // flight reported, and the scan's faults are not reported again as the object is read.
        var options = shape switch
        {
            "an index full past an object stream" => PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 10 } },
            "an index the scan fills" => PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 13 } },
            "an object the scan for trailers parses" => PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 64 } },
            _ => PdfReaderOptions.Default,
        };
        var file = shape switch
        {
            "a stream its length names soundly" => TwoStreamsOfOneLength("abcdefghij"),
            "a stream shorter than its length" => TwoStreamsOfOneLength("abcdefgh"),
            "a number defined twice" => TwoStreamsOfOneLength("abcdefghij", redefined: true),
            "an index the scan fills" => TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 6).Bytes,
            "an object the scan for trailers parses" => AnObjectTheScanForTrailersParses(),
            _ => TwoObjectStreamsPastAFullIndex(),
        };
        var read = shape switch
        {
            "an index full past an object stream" => new[] { 6 },
            "an index the scan fills" => [7],
            "an object the scan for trailers parses" => [6, 5, 9],
            _ => [4, 6],
        };
        using var first = new PdfReader(options).Open(file);
        using var inFlight = new PdfReader(options).Open(file);

        first.Reader.SettleIndex();

        foreach (var number in read)
        {
            first.GetObject(new PdfObjectId(number));
            inFlight.GetObject(new PdfObjectId(number));
        }

        inFlight.WasRepaired.Should().BeTrue();
        inFlight.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(first.Diagnostics.Select(diagnostic => diagnostic.ToString()));

        if (shape == "an object the scan for trailers parses")
        {
            first.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(
                [PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.StreamLengthInvalid, PdfDiagnosticCodes.LimitObject]);
        }
    }

    /// <summary>Gives each shape of <see cref="ExpansionShapes"/> with each order its numbers can be met in.</summary>
    public static TheoryData<string, string> ValuesTakenFromMembers() => ExpansionShapes.WithOrders();

    [Theory]
    [MemberData(nameof(ValuesTakenFromMembers))]
    public void A_rebuild_a_read_sets_off_reads_what_a_stream_takes_from_a_member_as_a_rebuild_run_first_reads_it(string shape, string order)
    {
        // The files of #356, a table placing object 4 at the catalog's header: reading 4 rebuilds the index while 4 is loaded,
        // and the rebuild is finished once no load is in flight; or it runs first, by settling. Either reads again what it
        // read before taking in the member it read, withdrawing what that reported to where its finish began, and both read
        // the stream, and report, alike, whatever order the numbers are met in.
        var file = ExpansionShapes.File(shape, order, chain: true);
        using var first = new PdfReader().Open(file);
        using var inFlight = new PdfReader().Open(file);
        int[] read = shape == "a stream's /Length" ? [4, 8, 9] : [4, 30, 31];

        first.Reader.SettleIndex();

        foreach (var number in read)
        {
            inFlight.GetObject(new PdfObjectId(number)).ToString().Should().Be(first.GetObject(new PdfObjectId(number)).ToString());
        }

        inFlight.WasRepaired.Should().BeTrue();
        inFlight.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(first.Diagnostics.Select(diagnostic => diagnostic.ToString()));
        first.Diagnostics.Select(diagnostic => diagnostic.Code)
            .Should().NotContain([PdfDiagnosticCodes.StreamLengthInvalid, PdfDiagnosticCodes.ObjectStreamUnreadable, PdfDiagnosticCodes.FilterFailed]);
        first.GetObject(new PdfObjectId(read[1])).ToString().Should().Be(shape == "a stream's /Length" ? "<<stream of 10 bytes>>" : "\"thirty\"");
        first.GetObject(new PdfObjectId(read[2])).ToString().Should().Be(shape == "a stream's /Length" ? "10" : "\"thirty-one\"");
    }

    /// <summary>Gives the dictionary entries and orders of <see cref="ExpansionShapes.StreamNumberListedLater"/>.</summary>
    public static TheoryData<string, string> StreamNumberListedLater() => ExpansionShapes.StreamNumberListedLaterCases();

    [Theory]
    [MemberData(nameof(StreamNumberListedLater))]
    public void A_rebuild_a_read_sets_off_takes_no_member_from_an_object_stream_whose_number_a_later_one_lists_as_a_rebuild_run_first(string entries, string order)
    {
        // Object stream 20, written last, lists an object 10, which leaves 10 no object stream, and object 6, written directly,
        // is 10's member too; a table places object 4 at the catalog's header. Reading 4 rebuilds the index while 4 is loaded,
        // and the rebuild is finished once no load is in flight; or it runs first, by settling. Both take 20 in first, and
        // read 6, 7 and 10, and report, alike, whatever order the numbers are met in (#356).
        var file = ExpansionShapes.StreamNumberListedLater(entries, order, chain: true);
        using var first = new PdfReader().Open(file);
        using var inFlight = new PdfReader().Open(file);

        first.Reader.SettleIndex();

        foreach (var number in (int[])[4, 6, 7, 10])
        {
            inFlight.GetObject(new PdfObjectId(number)).ToString().Should().Be(first.GetObject(new PdfObjectId(number)).ToString());
        }

        inFlight.WasRepaired.Should().BeTrue();
        inFlight.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(first.Diagnostics.Select(diagnostic => diagnostic.ToString()));
        first.GetObject(new PdfObjectId(6)).AsText().Should().Be("six written directly");
        first.GetObject(new PdfObjectId(7)).AsText().Should().Be("seven in 30");
    }

    [Fact]
    public void A_rebuild_forgets_that_the_read_which_set_it_off_found_no_endobj()
    {
        // Stream 5's header is one the parser reads where the row places it and a rebuild's scan does not find
        // (ChainFiles.HiddenHeader); no endobj follows it. Its /Length is object 4, whose row leads nowhere: reading 5 rebuilds
        // the index while 5 is being loaded, and the load notes the missing endobj once the rebuild has begun. The finished
        // index holds no 5, and nothing is noted of it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Position + ChainFiles.HiddenHeaderLead,
        };
        file.Raw(ChainFiles.HiddenHeader(5) + "\n<< /Length 4 0 R >>\nstream\n0123456789\nendstream\n");
        rows[6] = file.Padding(6);
        rows[4] = rows[6] + 600;
        file.Object(4, "10");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(5)).Should().Be(PdfNull.Instance, "the rebuilt index holds no 5");

        document.WasRepaired.Should().BeTrue();
        document.Reader.IsEndObjMissing(5, out _).Should().BeFalse("the note was of a definition the rebuilt index no longer holds");
    }

    [Fact]
    public void A_rebuild_forgets_that_the_read_which_set_it_off_found_a_wrong_length()
    {
        // As above, stream 5's /Length, object 4, gives 3 bytes of its 10: the load notes the wrong length once the rebuild
        // has begun. The finished index holds no 5, and nothing is noted of it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Position + ChainFiles.HiddenHeaderLead,
        };
        file.Raw(ChainFiles.HiddenHeader(5) + "\n<< /Length 4 0 R >>\nstream\n0123456789\nendstream\nendobj\n");
        rows[6] = file.Padding(6);
        rows[4] = rows[6] + 600;
        file.Object(4, "3");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(5)).Should().Be(PdfNull.Instance, "the rebuilt index holds no 5");

        document.WasRepaired.Should().BeTrue();
        document.Reader.TryGetStreamLengthFault(5, out _).Should().BeFalse("the note was of a definition the rebuilt index no longer holds");
    }

    [Fact]
    public void A_rebuild_forgets_that_the_read_which_set_it_off_cut_a_member_at_a_limit()
    {
        // Object stream 6 holds 7 as a string of 300 bytes, past a decoded bound of 128, and takes its /Filter from object 5,
        // whose row leads to the catalog's header; a later 6 holds 7 as "later". Reading 7 rebuilds the index while 6 is being
        // loaded, and the load cuts 7 at the bound once the rebuild has begun. The finished index serves the later 7, which no
        // limit cut.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
        };
        var hex = Convert.ToHexString(Encoding.ASCII.GetBytes("7 0 (" + new string('a', 300) + ")")) + ">";
        rows[6] = (1, file.Object(6, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Filter 5 0 R /Length {hex.Length} >>\nstream\n{hex}\nendstream")), 0);
        rows[7] = (2, 6, 0);
        rows[5] = (1, 9, 0);
        rows[8] = (1, file.Padding(8), 0);
        file.Object(5, "/ASCIIHexDecode");
        file.ObjectStream(6, [(7, "(later)")]);
        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 128 } }).Open(file.Bytes);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("later");

        document.WasRepaired.Should().BeTrue();
        document.Reader.IsCutAtLimit(7).Should().BeFalse("the note was of a definition the rebuilt index no longer serves");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rebuild_forgets_that_a_stream_it_no_longer_indexes_gave_a_wrong_length(bool settling)
    {
        // Stream 5's header is one the parser reads where the row places it and a rebuild's scan does not find
        // (ChainFiles.HiddenHeader); its /Length is short of its data. Object 4's row leads nowhere: reading it rebuilds the
        // index once its load is done, settling rebuilds it at once, and the rebuilt index holds no 5.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Position + ChainFiles.HiddenHeaderLead,
        };
        file.Raw(ChainFiles.HiddenHeader(5) + "\n<< /Length 3 >>\nstream\n0123456789\nendstream\nendobj\n");
        rows[6] = file.Padding(6);
        rows[4] = rows[6] + 600;
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfStream>();
        document.Reader.TryGetStreamLengthFault(5, out _).Should().BeTrue();

        if (settling)
        {
            document.Reader.SettleIndex();
        }
        else
        {
            document.GetObject(new PdfObjectId(4));
        }

        document.WasRepaired.Should().BeTrue();
        document.Reader.TryGetStreamLengthFault(5, out _).Should().BeFalse("the note was of a definition the rebuilt index no longer holds");
    }

    [Fact]
    public void A_rebuild_forgets_that_a_guard_cut_a_definition_it_replaces()
    {
        // Under a MaxObjectLength of 256 bytes, the chain's outline 5 runs past the guard, which cuts it; a later definition of
        // 5 is short. Object 7's row leads nowhere: reading it rebuilds the index, which serves the later 5, read whole.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< /Type /Outlines /Count 0 /Pad (" + new string('y', 400) + ") >>"),
        };
        rows[6] = file.Padding(6);
        rows[7] = rows[6] + 600;
        file.Object(7, "<< /Title (info) >>");
        file.Object(5, "<< /Type /Outlines /Count (zero) >>");
        file.Table(8, rows, "/Size 8 /Info 7 0 R /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(5));
        document.Reader.IsCutAtLimit(5).Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfDictionary>();

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfDictionary>()
            .Which.Get(PdfName.Get("Count")).Should().BeOfType<PdfString>("the rebuilt index serves the later 5");
        document.Reader.IsCutAtLimit(5).Should().BeFalse("the guard cut the definition the rebuilt index no longer serves");
    }

    [Fact]
    public void A_rebuild_run_after_opening_leaves_where_the_index_filled_as_the_document_opened()
    {
        // The table indexes six numbers, under a MaxIndexEntries of 8; the file also defines ten objects the table does not
        // index, 10 to 19. Object 5's row leads nowhere: reading it rebuilds the index, which fills on the ninth number it
        // meets, 15.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = 9,
        };
        var orphans = new Dictionary<int, long>();

        for (var number = 10; number < 20; number++)
        {
            orphans[number] = file.Object(number, "(orphan)");
        }

        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 8 } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(5));

        document.WasRepaired.Should().BeTrue();
        document.Reader.IndexFullAt.Should().Be(orphans[15]);
        document.Reader.Structure.IndexFullAt.Should().Be(-1, "the index had room for every number as the document opened");
        new PdfValidator().Validate(document).Findings
            .Where(finding => finding.RuleId == PdfValidationRuleIds.XRefCheckedInPart)
            .Select(finding => finding.Location.Position).Should().Equal(orphans[15]);
    }

    [Fact]
    public void A_rebuild_run_after_opening_leaves_the_catalog_found_as_the_document_opened()
    {
        // /Root names object 1, no catalog: opening takes catalog 20. Later in the file come catalog 30, and 20 again as an
        // annotation. Object 40's row leads nowhere: reading it rebuilds the index, which serves the later 20, so that the
        // reader takes 30.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        rows[30] = file.Object(30, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(20, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        document.GetObject(new PdfObjectId(40));

        document.WasRepaired.Should().BeTrue();
        document.Reader.CatalogFoundAs.Should().Be(30);
        document.Reader.Structure.CatalogFoundAs.Should().Be(20, "the reader took 20 as the document opened");
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid)
            .Message.Should().Be(
                "The trailer's /Root names object 1 0, which is a dictionary of /Type /Foo, not a document catalog. The reader took object 30, which is one, for the catalog.");
    }

    [Fact]
    public void A_root_the_rebuilt_index_defines_again_is_said_as_the_chain_read_it()
    {
        // /Root names object 1, no catalog: opening takes catalog 20. Later in the file, 1 is defined again as an annotation.
        // Object 40's row leads nowhere: reading it rebuilds the index, which serves the later 1, and takes 20 again. What
        // the finding says of object 1 is what the chain read, not what the index serves now.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        file.Object(1, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        document.GetObject(new PdfObjectId(40));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(1)).AsDictionary()!.GetName(PdfName.Type).Should().Be(PdfName.Get("Annot"));
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid)
            .Message.Should().Be(
                "The trailer's /Root names object 1 0, which the cross-reference chain read as a dictionary of /Type /Foo, not a document catalog. The reader took object 20, which is one, for the catalog.");
    }

    [Fact]
    public void A_catalog_the_rebuilt_index_no_longer_serves_is_not_named_as_the_one_the_reader_took()
    {
        // /Root names object 1, no catalog: opening takes catalog 20. Later in the file, 20 is defined again as an
        // annotation, and no object is a catalog. Object 40's row leads nowhere: the validator rebuilds the index before its
        // first rule, which serves the later 20, and finds no catalog.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        file.Object(20, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        document.Reader.CatalogFoundAs.Should().Be(0);
        document.Reader.Structure.CatalogFoundAs.Should().Be(20, "the reader took 20 as the document opened");
        report.Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 1 0, which is a dictionary of /Type /Foo, not a document catalog. The reader took object 20 for the catalog as the document opened, which the index it rebuilt since serves as no catalog; now no object the reader could read is a catalog.");
    }

    [Fact]
    public void A_catalog_a_guard_cut_which_the_search_took_is_said_to_be_cut_once_the_caller_removes_root()
    {
        // Opening takes catalog 20, which MaxObjectLength cuts after its /Type. Object 40's row leads nowhere: the validator
        // rebuilds the index, which serves a later object 1, a catalog, and searches for none. Once the caller removes /Root,
        // the finding ends with what the search that took 20 met: an object a limit cut, which the catalog it took is. What
        // it says of object 1 is what the chain read, the rebuilt index serving another definition of it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R" + new string(' ', 2000) + ">>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1300 } }).Open(file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        document.Reader.IsCutAtLimit(20).Should().BeTrue();
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 1 0, which the cross-reference chain read as a dictionary of /Type /Foo, not a document catalog. The reader rebuilt the index, through which /Root leads to object 1, which is one.");
        document.Trailer.RemoveEntry(PdfName.Root);

        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 1 0, which the cross-reference chain read as a dictionary of /Type /Foo, not a document catalog. No object the reader read whole is a catalog: one of the reader's limits cut some, which its report names.");
    }

    [Fact]
    public void A_candidate_a_guard_cut_as_a_rebuild_s_search_threw_is_said_to_be_cut_to_a_caller_that_goes_on()
    {
        // As above, with a later object 30 the chain does not index, a catalog MaxObjectLength cuts before its /Type, and the
        // document opened to throw on a guard. Reading object 40 rebuilds the index, whose search for a catalog throws on
        // object 30 once it ends; a caller that goes on to validate is told a limit cut a candidate.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        file.Object(20, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        file.Object(30, "<<" + new string(' ', 2000) + "/Type /Catalog /Pages 2 0 R >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1300 } }).Open(
            file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        var read = () => document.Reader.GetObject(new PdfObjectId(40));

        read.Should().Throw<PdfLimitExceededException>();
        document.WasRepaired.Should().BeTrue();
        document.Reader.CatalogFoundAs.Should().Be(0);
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 1 0, which is a dictionary of /Type /Foo, not a document catalog. The reader took object 20 for the catalog as the document opened, which the index it rebuilt since serves as no catalog; now no object the reader read whole is a catalog: one of the reader's limits cut some, which its report names.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_catalog_a_guard_cut_in_the_rebuilt_index_is_not_said_to_be_none_to_a_caller_that_goes_on(bool throwOnLimit)
    {
        // Opening takes catalog 20; later in the file, 20 is defined again, MaxObjectLength cutting it. Reading object 40
        // rebuilds the index, whose search for a catalog meets the later 20 cut — and, the document opened to throw on a guard,
        // throws once it ends: what that definition is was not read, and a caller that goes on to validate is told a limit cut
        // a candidate, every time.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[40] = rows[6] + 600;
        file.Object(40, "<< /Title (info) >>");
        file.Object(20, "<< /Type /Annot /Subtype /Text" + new string(' ', 2000) + "/Rect [0 0 1 1] >>");
        file.Table(41, rows, "/Size 41 /Info 40 0 R /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1300 } }).Open(
            file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(20);
        var read = () => document.Reader.GetObject(new PdfObjectId(40));

        if (throwOnLimit)
        {
            read.Should().Throw<PdfLimitExceededException>();
        }
        else
        {
            read();
        }

        document.WasRepaired.Should().BeTrue();

        for (var validation = 0; validation < 2; validation++)
        {
            new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
                "The trailer's /Root names object 1 0, which is a dictionary of /Type /Foo, not a document catalog. No object the reader read whole is a catalog: one of the reader's limits cut some, which its report names.");
        }
    }

    [Theory]
    [InlineData(6, "No object the reader could read is a catalog.")]
    [InlineData(7, "No object the reader could read is a catalog.")]
    [InlineData(8, "The reader took object 4, which is one, for the catalog.")]
    public void A_catalog_a_guard_left_out_of_the_rebuilt_index_is_not_said_to_be_none(int maxIndexEntries, string found)
    {
        // Opening takes catalog 4, which the chain indexes and the file holds last, past objects 7 to 10 the chain does not
        // index. Object 5's row leads nowhere: the validator rebuilds the index, which MaxIndexEntries fills before 4 below 8
        // entries. What the rebuilt index does not hold was not read, and is not said to be no catalog.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Foo >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };

        for (var number = 7; number <= 10; number++)
        {
            file.Object(number, "<< /Title (filler) >>");
        }

        rows[4] = file.Object(4, "<< /Type /Catalog /Pages 2 0 R >>");
        rows[5] = rows[4] + 400;
        file.Table(11, rows, "/Size 11 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = maxIndexEntries } }).Open(
            file.Bytes);

        document.Reader.CatalogFoundAs.Should().Be(4);
        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        report.Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 1 0, which is a dictionary of /Type /Foo, not a document catalog. " + found);
    }

    [Fact]
    public void An_object_zero_a_chain_a_limit_cut_gives_in_use_is_not_said_to_be_a_catalog_the_reader_took()
    {
        // No object is a catalog, and MaxXRefSectionCount 2 leaves the oldest of three sections unread. The newest names
        // object 7, no catalog, for /Root, and gives object 0 a row in use: opening rebuilds the index with what the chain
        // gave, object 0 among it, whose search reads 0 as no object. The reader took no catalog as the document opened.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("/Type /Catalog", "/Type /Outlines", StringComparison.Ordinal) + """
            4 0 obj
            (update)
            endobj
            xref
            4 1
            {row:4}
            trailer
            << /Size 5 /Root 1 0 R /Prev {xref:1} >>
            startxref
            {xref:2}
            %%EOF
            7 0 obj
            << /Type /Outlines >>
            endobj
            xref
            0 1
            0000000009 00000 n
            7 1
            {row:7}
            trailer
            << /Size 8 /Root 7 0 R /Prev {xref:2} >>
            startxref
            {xref:3}
            %%EOF

            """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 2 } }).Open(
            file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.CatalogFoundAs.Should().Be(0);
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleIds.FileRootInvalid).Message.Should().Be(
            "The trailer's /Root names object 7 0, which is a dictionary of /Type /Outlines, not a document catalog. No object the reader could read is a catalog.");
    }

    [Fact]
    public void A_root_a_guard_hid_as_the_document_opened_is_not_judged_once_a_rebuild_finds_it()
    {
        // /Root names object 1, which only the oldest of three sections indexes, and MaxXRefSectionCount 2 leaves that section
        // unread: whether the file holds 1 is unknown. The newest section indexes catalog 7, which the reader does not take
        // for it, and gives object 5 a row that leads nowhere: reading it rebuilds the index, which finds 1.
        var file = PdfTemplate.Build(PdfTemplate.Sound + """
            4 0 obj
            (update)
            endobj
            xref
            4 1
            {row:4}
            trailer
            << /Size 5 /Root 1 0 R /Prev {xref:1} >>
            startxref
            {xref:2}
            %%EOF
            7 0 obj
            << /Type /Catalog >>
            endobj
            xref
            7 1
            {row:7}
            5 1
            0000000009 00000 n 
            trailer
            << /Size 8 /Root 1 0 R /Prev {xref:2} >>
            startxref
            {xref:3}
            %%EOF

            """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 2 } }).Open(
            file);

        document.Reader.Structure.RootHiddenByGuard.Should().BeTrue();
        document.Reader.CatalogFoundAs.Should().Be(0, "object 7 is another object than the one /Root names");
        document.GetObject(new PdfObjectId(5));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>("the rebuilt index holds 1");
        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.FileRootInvalid)
            .Should().BeFalse("whether the file held 1 was unknown as the document opened, and the trailer judged is that one's");
    }

    [Fact]
    public void An_object_whose_own_load_rebuilt_the_index_is_read_as_the_rebuilt_index_serves_it()
    {
        // Object 4 is a stream whose /Length is object 5, whose row leads nowhere: reading 4 rebuilds the index, as its length
        // is resolved. The rebuilt index serves a later definition of 4, which is no stream: the read that set the rebuild off
        // gives it, as every read after it does, and as a read after validating, which rebuilds first, does.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\n0123456789\nendstream"),
            [5] = 9,
        };
        rows[6] = file.Padding(6);
        file.Object(5, "10");
        file.Object(4, "<< /Kind (later) >>");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>()
            .Which.ContainsKey(PdfName.Get("Kind")).Should().BeTrue("the rebuild is finished before the read gives what it read");

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>()
            .Which.ContainsKey(PdfName.Get("Kind")).Should().BeTrue("the rebuilt index serves the later definition");
    }

    [Fact]
    public void An_object_stream_whose_own_load_rebuilt_the_index_is_decoded_as_the_rebuilt_index_serves_it()
    {
        // Object stream 6, which holds object 7, has its /Filter in object 5, whose row leads nowhere: reading 7 decodes 6,
        // which rebuilds the index. The rebuilt index serves a later definition of 6, holding another 7, which the rebuild
        // decodes as it takes in what its object streams hold, once the read that set it off no longer holds 6.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.ObjectStream(6, [(7, "(chain)")], "/Filter 5 0 R "), 0),
            [5] = (1, 9, 0),
            [7] = (2, 6, 0),
        };
        rows[8] = (1, file.Padding(8), 0);
        file.Object(5, "null");
        file.ObjectStream(6, [(7, "(later)")]);
        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>()
            .Which.ToText().Should().Be("later", "the rebuild is finished before the read gives what it read");

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>()
            .Which.ToText().Should().Be("later", "the rebuilt index serves the later stream");
    }

    [Theory]
    [InlineData("its row")]
    [InlineData("its /Length")]
    public void A_catalog_in_an_object_stream_whose_load_rebuilds_the_index_is_served_from_the_rebuilt_index(string leadsNowhere)
    {
        // Object stream 6 holds catalog 1, which /Root names, and object 4, which nothing reads as the document opens; 6's row
        // lies 700 bytes before its header, or its /Length is object 5, whose row leads nowhere. Opening reads 1, which
        // decodes 6, which rebuilds the index while 6 is being loaded: the rebuild could not take in what 6 holds, and the
        // index lost both 1 and 4 for good. It is finished once the load returns, and takes them in.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
        };
        rows[8] = (1, file.Padding(8), 0);
        const string Catalog = "<< /Type /Catalog /Pages 2 0 R /Extra 4 0 R >> ";
        var header = string.Create(CultureInfo.InvariantCulture, $"1 0 4 {Catalog.Length} ");
        var data = header + Catalog + "(four) ";
        var length = leadsNowhere == "its row" ? data.Length.ToString(CultureInfo.InvariantCulture) : "5 0 R";
        var at = file.Object(
            6,
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 2 /First {header.Length} /Length {length} >>\nstream\n{data}\nendstream"));
        rows[6] = (1, leadsNowhere == "its row" ? at - 700 : at, 0);
        rows[1] = (2, 6, 0);
        rows[4] = (2, 6, 1);

        if (leadsNowhere != "its row")
        {
            rows[5] = (1, 9, 0);
            file.Object(5, data.Length.ToString(CultureInfo.InvariantCulture));
        }

        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.Should().NotBeNull();
        document.ObjectNumbers.Should().Contain([1, 4]);
        document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>().Which.IsOfType(PdfName.Catalog).Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
    }

    [Theory]
    [InlineData("/Length")]
    [InlineData("/Filter")]
    public void A_member_whose_load_rebuilds_the_index_is_read_alike_first_and_after_settling(string key)
    {
        // Object stream 6 holds object 7; its /Length or its /Filter is object 5, whose row leads nowhere. Reading 7 decodes 6,
        // which rebuilds the index while 6, and 5, are being loaded: 7 was read once, then lost to every later read. It is
        // read as the index rebuilt before any read serves it, from the first read on.
        byte[] Build()
        {
            var file = new HandWrittenFile(version: "1.5");
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
            {
                [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
                [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
                [3] = (1, file.Object(3, Page), 0),
            };
            const string Data = "7 0 (member) ";
            var hex = Convert.ToHexString(Encoding.Latin1.GetBytes(Data)) + ">";
            rows[6] = (1, file.Object(
                6,
                key == "/Length"
                    ? "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"
                    : string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Filter 5 0 R /Length {hex.Length} >>\nstream\n{hex}\nendstream")), 0);
            rows[5] = (1, 9, 0);
            rows[7] = (2, 6, 0);
            rows[8] = (1, file.Padding(8), 0);
            file.Object(5, key == "/Length" ? Data.Length.ToString(CultureInfo.InvariantCulture) : "/ASCIIHexDecode");
            file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
            return file.Bytes;
        }

        using var settled = new PdfReader().Open(Build());
        settled.Reader.SettleIndex();
        using var document = new PdfReader().Open(Build());

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("member");
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("member");
        document.ObjectNumbers.Should().Equal(settled.ObjectNumbers);
        new PdfValidator().Validate(document).Findings.Should().Equal(new PdfValidator().Validate(settled).Findings);
    }

    [Theory]
    [InlineData(1, "nothing")]
    [InlineData(2, "a read")]
    [InlineData(2, "a validation")]
    [InlineData(2, "settling")]
    public void A_rebuild_a_failed_load_set_off_is_finished_before_its_exception_leaves_or_by_what_comes_next(int failures, string next)
    {
        // Object stream 6 holds object 7, and its /Length is object 5, whose row leads nowhere: reading 7 rebuilds the index
        // while 6 is being loaded, then reads 5 where the rebuild found it, which the source fails to give. The read that
        // failed finishes the rebuild before its exception leaves; when the source fails that too, what comes next — a read,
        // a validation, settling — finishes it first: the index serves 7 before 7 is read again.
        var (bytes, five) = MemberWhoseLengthLeadsNowhere();
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(five, [.. Enumerable.Range(1, failures)]);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();

        switch (next)
        {
            case "a read":
                document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>();
                break;

            case "a validation":
                new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString())
                    .Should().Equal(Findings(new PdfReader().Open(bytes), validations: 1), "the rebuild is finished before the first rule");
                break;

            case "settling":
                document.Reader.SettleIndex();
                break;
        }

        document.ObjectNumbers.Should().Contain(7);
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("member");
    }

    [Fact]
    public void What_a_failed_read_noted_of_its_cut_loads_reads_none_of_them_as_null_once_it_finished_its_rebuild()
    {
        // Under a MaxNestedLoads of 8, object stream 6 holds object 7, its first Flate step taking its predictor from stream
        // 20, whose /Length heads streams 21 to 27 by /Length, and its second its parameters from 5, whose row leads to the
        // catalog's header. Reading 7 reads 20 from the 2nd load, cut at 27, then rebuilds the index as it loads 5, which the
        // source then fails to give where the rebuild found it: the read finishes the rebuild before its exception leaves.
        // Read again, 7 reads 20 from the 2nd load again, as cut as before, and 6 decodes with its predictor: what the failed
        // read noted of its cut loads is let go with them, and does not read 20 as null as a load made again within that
        // read would (#163).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
        };
        var data = Encoding.Latin1.GetString(Compress(ConvergenceShapes.PngRows(Compress("7 0 (member) "u8.ToArray()), 12)));
        rows[6] = (1, file.Object(6, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Length {data.Length} /Filter [/FlateDecode /FlateDecode] /DecodeParms [20 0 R 5 0 R] >>\nstream\n{data}\nendstream")), 0);
        rows[20] = (1, file.Object(20, "<< /Predictor 12 /Columns 12 /Length 21 0 R >>\nstream\nrr\nendstream"), 0);

        for (var stream = 21; stream <= 27; stream++)
        {
            var length = stream < 27 ? string.Create(CultureInfo.InvariantCulture, $"{stream + 1} 0 R") : "2";
            rows[stream] = (1, file.Object(stream, $"<< /Length {length} >>\nstream\nrr\nendstream"), 0);
        }

        rows[5] = (1, 9, 0);
        rows[7] = (2, 6, 0);
        rows[8] = (1, file.Padding(8), 0);
        var five = file.Object(5, "<< /Predictor 1 >>");
        file.CrossReferenceStream(28, 29, rows, "/Root 1 0 R");
        using var source = new FailingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 8 } }).Open(source, ownsSource: false);
        source.Fail(five, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("member");
    }

    [Fact]
    public void A_stream_ended_at_a_place_inside_its_data_is_said_so_once_though_the_source_failed_a_rebuild_between_two_readings()
    {
        // Twenty streams, each one's header in a string of the dictionary of the one before, every /Length confirmed by the
        // one endstream 100 KB on, and object 9 placed 100 bytes before it. Streams 11 to 21, read first, keep as much as
        // lengths taken unread may keep whole: stream 10, read next, ends at object 9, and says so. The table's /Prev names no
        // section, and a lookup of object 5000, which it lacks, rebuilds the index, whose scan the source fails: what the
        // rebuild reported is withdrawn, what was said before it stays said. The next read runs the rebuild again, and stream
        // 10, read again, ends where it ended, and is not said again (#280).
        var bytes = HostileInputTests.NestedInStrings(20, 100_000, placedFromEnd: 100, entries: "/Prev 1 0 R");
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);

        for (var number = 11; number < 22; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        var first = document.GetObject(new PdfObjectId(10)).AsStream().Required();
        source.Fail(0, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(5000))).Should().Throw<IOException>();
        var again = document.GetObject(new PdfObjectId(10)).AsStream().Required();

        document.WasRepaired.Should().BeTrue();
        again.Data.Length.Should().Be(first.Data.Length).And.BeLessThan(100_000);
        document.Diagnostics.Count(d => d.Position == first.Data.Position).Should().Be(1);
    }

    [Fact]
    public void A_rebuild_run_again_after_the_source_failed_its_scan_names_the_header_it_leaves_out_under_MaxObjectLength_again()
    {
        // Object 8 puts its obj 1,022 bytes past its number, past what a load reads within a MaxObjectLength of 1 KB, and a
        // comment line of a mebibyte follows it; object 7's row places the catalog's header. A load of 7 rebuilds the index,
        // whose scan leaves 8 out and names the guard there, then fails at its second piece: what it reported is withdrawn.
        // The next load of 7 runs the rebuild again, which names the guard at 8 again (#432).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(" + new string('x', 700) + ")"),
        };
        rows[7] = rows[1];
        rows[8] = file.Position;
        file.Raw("8 0" + new string(' ', 1019) + "obj\n(8)\nendobj\n%" + new string('-', 1024 * 1024) + "\n");
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var bytes = file.Bytes;
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        long secondPiece;

        using (var counting = new OffsetCountingSource(bytes))
        using (var probe = new PdfReader(options).Open(counting, ownsSource: false))
        {
            _ = probe.GetObject(new PdfObjectId(7));
            secondPiece = counting.Reads.Keys.Single(offset => offset is > (1024 * 1024) - 200 and < 1024 * 1024);
        }

        using var source = new FailingSource(bytes);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        source.Fail(secondPiece, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        _ = document.GetObject(new PdfObjectId(7));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitObject).Select(diagnostic => diagnostic.Position)
            .Should().Equal(rows[8]);
    }

    [Fact]
    public void A_rebuild_whose_finish_the_source_fails_is_finished_whole_by_the_next_read()
    {
        // Object stream 6 holds objects 10 and 11; object stream 8 holds 7, and its /Length is object 5, whose row leads
        // nowhere. Reading 7 rebuilds the index while 8 is being loaded; finishing it expands 6, then fails to read 5 for 8.
        // The next read finishes it again from the scan: 6's members are not met a second time, as redefinitions.
        var (bytes, five) = TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 0);
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(five, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        var seven = document.GetObject(new PdfObjectId(7));

        seven.Should().BeOfType<PdfString>().Which.ToText().Should().Be("member");
        document.ObjectNumbers.Should().Contain([7, 10, 11]);
        document.Diagnostics.Contains(PdfDiagnosticCodes.ObjectRedefined).Should().BeFalse();
    }

    [Fact]
    public void A_rebuild_whose_finish_the_source_fails_throws_the_guard_the_next_finish_reaches()
    {
        // As above, with an index of thirteen numbers, which the scan fills to the brim with five objects written outside it,
        // opened to throw on a limit: the first finish fills the index as it expands 6, then fails; the next, which a read of
        // the catalog sets off, reaches the index's guard again, and throws it.
        var (bytes, five) = TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 5);
        using var source = new FailingSource(bytes);
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxIndexEntries = 13 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        source.Fail(five, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(1))).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxIndexEntries));
    }

    [Theory]
    [InlineData("an I/O error")]
    [InlineData("a refused access")]
    [InlineData("an error of the caller's own")]
    public void A_read_the_source_fails_leaves_with_its_own_exception_whatever_the_source_throws_in_the_finish_after_it(string failure)
    {
        // Reading 7 rebuilds the index while object stream 6 is being loaded, and the source fails to give 5, 6's /Length,
        // where the rebuild found it: the read finishes the rebuild before its exception leaves. The source fails that finish
        // too, with an I/O error or with what a caller's own source throws: the rebuild's other steps take either as the
        // source failing, and so does this one. The read's own exception is the one that leaves, and the next read finishes
        // the rebuild.
        Exception finishing = failure switch
        {
            "an I/O error" => new IOException("The source failed the finish."),
            "a refused access" => new UnauthorizedAccessException("The source refused the finish."),
            _ => new InvalidOperationException("The caller's source failed the finish."),
        };
        var (bytes, five) = MemberWhoseLengthLeadsNowhere();
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var failed = 0;

        // The read after the failed load is the finish's first.
        source.Failing = () =>
        {
            if (++failed == 1)
            {
                source.FailRead(1, finishing);
            }
        };
        source.Fail(five, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>()
            .Which.Should().NotBeSameAs(finishing);

        failed.Should().Be(2, "the source failed the load, then the finish");
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("member");
        document.ObjectCount.Should().Be(8);
    }

    [Theory]
    [InlineData("/Root 1 0 R", "a read", "a read")]
    [InlineData("/Root 1 0 R", "a read", "a validation")]
    [InlineData("/Root 1 0 R", "a validation", "a read")]
    [InlineData("/Root 1 0 R", "a validation", "a validation")]
    [InlineData("", "a read", "a read")]
    [InlineData("", "a read", "a validation")]
    [InlineData("", "a validation", "a read")]
    [InlineData("", "a validation", "a validation")]
    public void A_rebuild_the_source_fails_at_any_of_its_reads_is_run_again_by_what_comes_next(string trailer, string setOff, string next)
    {
        // Object stream 6 holds object 7, and its /Length is object 5, whose row leads nowhere: reading 7 rebuilds the index,
        // and so does the start of a validation, whose checks find the row. A rebuild scans the file for its objects, then for
        // its trailers, and is finished by expanding 6 — and by searching for the catalog, where the file's trailer names no
        // /Root. The source fails each read of the operation in turn, once — a check's, a load's, the scan's, the finish's,
        // a rule's —: whatever it failed, what comes next, a read or a validation, runs the rebuild again or finishes it, so
        // that the document serves 7 and its catalog, counts 8 entries, and validates as one read soundly does (#167).
        var (bytes, _) = MemberWhoseLengthLeadsNowhere(trailer);
        var sound = Findings(new PdfReader().Open(bytes), validations: 1);
        int reads;

        using (var counting = new FailingSource(bytes))
        using (var document = new PdfReader().Open(counting, ownsSource: false))
        {
            var opened = counting.Reads;
            SetOff(document);
            reads = counting.Reads - opened;
        }

        reads.Should().BeGreaterThan(10, "the operation reads the file in a scan and a finish besides its loads");

        for (var failing = 1; failing <= reads; failing++)
        {
            using var source = new FailingSource(bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);
            source.FailRead(failing);

            FluentActions.Invoking(() => SetOff(document)).Should().Throw<IOException>("read {0} of {1} fails", failing, reads);

            if (next == "a validation")
            {
                Validated(document).Should().Equal(sound, "read {0} of {1} failed", failing, reads);
            }

            document.GetObject(new PdfObjectId(7)).AsText().Should().Be("member", "read {0} of {1} failed", failing, reads);
            document.ObjectCount.Should().Be(8, "read {0} of {1} failed", failing, reads);
            document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
            Validated(document).Should().Equal(sound, "read {0} of {1} failed", failing, reads);
        }

        void SetOff(PdfDocument document)
        {
            if (setOff == "a read")
            {
                _ = document.GetObject(new PdfObjectId(7));
            }
            else
            {
                _ = new PdfValidator().Validate(document);
            }
        }

        static List<string> Validated(PdfDocument document) =>
            [.. new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString())];
    }

    [Theory]
    [InlineData("/Root 1 0 R", "the scan", 0)]
    [InlineData("/Root 1 0 R", "the trailers' merge", 7)]
    [InlineData("", "the scan", 0)]
    [InlineData("", "the trailers' merge", 7)]
    public void A_rebuild_whose_scan_the_source_fails_holds_what_the_scan_reached_until_the_next_read_runs_it_again(
        string trailer, string failed, int reached)
    {
        // Reading 7 rebuilds the index while object stream 6 is being loaded. Of the reads from the file's start, the first
        // is a load's, the second the scan's; once the scan is done, the rebuild reads the cross-reference stream's
        // dictionary again, to merge it as a trailer. The source failing either, the read throws at once, leaving the index
        // the scan had reached — none of the objects, or those written directly, 6's member not taken in — and the trailer
        // it had merged, holding the file's own /Root. The next read runs the rebuild again from its scan, into a new
        // trailer, so that the one taken meanwhile is left as it was; it reports what a rebuild run whole reports, and serves
        // 7 as it does (#167).
        var (bytes, _) = MemberWhoseLengthLeadsNowhere(trailer);
        using var whole = new PdfReader().Open(bytes);
        whole.GetObject(new PdfObjectId(7));
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);

        if (failed == "the scan")
        {
            source.Fail(0, 2);
        }
        else
        {
            source.Fail(Encoding.Latin1.GetString(bytes).IndexOf("9 0 obj", StringComparison.Ordinal), 1);
        }

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        var waiting = document.Trailer;
        var keys = Keys(waiting);
        var count = document.ObjectCount;
        var numbers = document.ObjectNumbers.ToList();
        var seven = document.GetObject(new PdfObjectId(7));

        count.Should().Be(reached);
        numbers.Should().HaveCount(reached).And.NotContain(7);
        document.WasRepaired.Should().BeTrue();
        seven.AsText().Should().Be("member");
        document.ObjectCount.Should().Be(8);
        document.Trailer.Should().NotBeSameAs(waiting);
        Keys(waiting).Should().Equal(keys);
        waiting.ContainsKey(PdfName.Root).Should().Be(trailer.Length > 0);
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(whole.Diagnostics.Select(diagnostic => diagnostic.ToString()));

        static List<string> Keys(PdfDictionary trailer) => [.. trailer.Keys.Select(key => key.Value)];
    }

    [Theory]
    [InlineData("an object defined twice, the catalog let go by the cache")]
    [InlineData("an index the scan fills")]
    public void A_rebuild_settling_runs_reports_once_run_again_after_any_read_the_source_fails_what_it_reports_run_whole(string shape)
    {
        // The start of a validation settles the index, which rebuilds it: object 5's row leads nowhere. The source fails
        // each read of settling in turn — a check's, the scan's, the finish's —: settling throws, and settling again runs
        // the rebuild again from its scan, or checks again, so that what the document reports is what settling soundly
        // reports. Object 4 is defined twice, which the finish reports before it reads the catalog the cache let go; or the
        // scan meets one number more than the index has room for, which it reports (#167).
        var (bytes, options) = shape == "an index the scan fills"
            ? (TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 6).Bytes,
                PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 13 } })
            : (AnObjectDefinedTwiceTheCatalogLetGoByTheCache().Bytes, PdfReaderOptions.Default with { ObjectCacheCapacity = 64 });
        using var whole = new PdfReader(options).Open(bytes);
        whole.Reader.SettleIndex();
        int reads;

        using (var counting = new FailingSource(bytes))
        using (var document = new PdfReader(options).Open(counting, ownsSource: false))
        {
            var opened = counting.Reads;
            document.Reader.SettleIndex();
            reads = counting.Reads - opened;
        }

        whole.WasRepaired.Should().BeTrue();
        whole.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == (shape == "an index the scan fills"
            ? PdfDiagnosticCodes.LimitIndexEntries
            : PdfDiagnosticCodes.ObjectRedefined));

        for (var failing = 1; failing <= reads; failing++)
        {
            using var source = new FailingSource(bytes);
            using var document = new PdfReader(options).Open(source, ownsSource: false);
            source.FailRead(failing);

            FluentActions.Invoking(document.Reader.SettleIndex).Should().Throw<IOException>("read {0} of {1} fails", failing, reads);
            document.Reader.SettleIndex();

            document.ObjectNumbers.Should().Equal(whole.ObjectNumbers, "read {0} of {1} failed", failing, reads);
            document.Diagnostics.Select(diagnostic => diagnostic.ToString())
                .Should().Equal(whole.Diagnostics.Select(diagnostic => diagnostic.ToString()), "read {0} of {1} failed", failing, reads);
        }
    }

    [Fact]
    public void A_trailer_taken_while_a_rebuild_waits_to_be_finished_is_left_as_it_was_by_the_read_that_finishes_it()
    {
        // The file's trailer names no /Root, so that opening searched for the catalog and took object 1. Reading 7 rebuilds
        // the index, which sets the search's guess aside, and the source fails twice to give 5: the rebuild waits to be
        // finished, and a trailer taken then has no /Root. The next read finishes it, searches again and sets /Root: in a new
        // trailer, so that the one taken is left as it was, and so is the one taken at opening, which keeps the guess (#167).
        var (bytes, five) = MemberWhoseLengthLeadsNowhere(trailer: string.Empty);
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = document.Trailer;
        source.Fail(five, 1, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        var waiting = document.Trailer;
        document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>();

        opened.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
        waiting.Should().NotBeSameAs(opened);
        waiting.ContainsKey(PdfName.Root).Should().BeFalse();
        document.Trailer.Should().NotBeSameAs(waiting);
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Theory]
    [InlineData(0, "a read")]
    [InlineData(0, "a validation")]
    [InlineData(1, "a read")]
    [InlineData(1, "a validation")]
    [InlineData(3, "a read")]
    [InlineData(3, "a validation")]
    [InlineData(4, "a read")]
    [InlineData(4, "a validation")]
    public void While_a_rebuild_waits_to_be_finished_the_document_answers_from_it_until_a_read_or_a_validation_finishes_it(int root, string next)
    {
        // Reading 7 rebuilds the index while object stream 6 is being loaded, and the source fails twice to give 5, 6's
        // /Length: the rebuild waits to be finished, 6 not expanded. ObjectCount, ObjectNumbers and IsEncrypted answer from
        // the unfinished rebuild, and asking them finishes nothing: the scan's entries, without 7, which 6 holds. Catalog
        // reads the /Root the file's own trailer names, the catalog opening found set aside: none, and it is null; object 1,
        // the catalog; object 3, a page; or 4, a free number, and it is null. Reading that object finishes the rebuild
        // first, and the next Catalog is the finished rebuild's, object 1; what comes next, a read or a validation, finishes
        // it otherwise (#167).
        var (bytes, five) = MemberWhoseLengthLeadsNowhere(root == 0 ? string.Empty : $"/Root {root} 0 R");
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(five, 1, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        var count = document.ObjectCount;
        var numbers = document.ObjectNumbers.ToList();
        var encrypted = document.IsEncrypted;
        var countAgain = document.ObjectCount;
        var catalog = document.Catalog;
        var countAfterCatalog = document.ObjectCount;
        var named = root == 0 ? null : document.GetObject(new PdfObjectId(root)) as PdfDictionary;

        if (next == "a read")
        {
            document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>();
        }
        else
        {
            _ = new PdfValidator().Validate(document);
        }

        document.WasRepaired.Should().BeTrue();
        count.Should().Be(7);
        countAgain.Should().Be(7);
        numbers.Should().BeEquivalentTo([1, 2, 3, 5, 6, 8, 9]);
        encrypted.Should().BeFalse();
        countAfterCatalog.Should().Be(root == 0 ? 7 : 8);
        catalog.Should().BeSameAs(named);
        catalog?.IsOfType(root == 1 ? PdfName.Catalog : PdfName.Page).Should().BeTrue();
        document.ObjectCount.Should().Be(8);
        document.ObjectNumbers.Should().BeEquivalentTo([1, 2, 3, 5, 6, 7, 8, 9]);
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Fact]
    public void A_rebuild_whose_scan_for_trailers_the_source_fails_waits_without_those_it_had_not_reached()
    {
        // #237's shape, the older trailer naming /Encrypt: reading object 4 rebuilds the index, whose scan merges the trailers
        // it finds, the newest first. The source fails to give the older one: until the next read runs the rebuild again,
        // Trailer lacks its /Encrypt and /Info; the rebuild run again merges them into a new trailer, leaving the one taken
        // meanwhile as it was, and says it found /Encrypt after opening, the document staying read as it opened (#154, #167).
        var bytes = PdfTemplate.Build(UpdateWithoutItsPrevious.Replace("/Foo 99 0 R", "/Encrypt 99 0 R", StringComparison.Ordinal));
        var older = Encoding.Latin1.GetString(bytes).IndexOf("trailer", StringComparison.Ordinal) + "trailer".Length;
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(older, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(4))).Should().Throw<IOException>();
        var waiting = document.Trailer;
        var keys = Keys(waiting);
        var encrypted = document.IsEncrypted;
        var four = document.GetObject(new PdfObjectId(4));

        keys.Should().Equal("Size", "Root", "Prev", "Bar");
        encrypted.Should().BeFalse();
        four.AsText().Should().Be("four");
        Keys(waiting).Should().Equal(keys);
        Keys(document.Trailer).Should().Equal("Size", "Root", "Prev", "Bar", "Encrypt", "Info");
        document.IsEncrypted.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.TrailerEncryptLate);

        static List<string> Keys(PdfDictionary trailer) => [.. trailer.Keys.Select(key => key.Value)];
    }

    [Theory]
    [InlineData("trailer\n<< /Newer true /Nested << /K 1 >>\nstream\nabc\nendstream /After 2 >>\n", "stream\nabc")]
    [InlineData("trailer\n5 0 R\n", "5 0 R")]
    public void What_a_rebuild_s_scan_for_trailers_noted_before_the_source_failed_it_is_noted_once_by_the_rebuild_run_again(
        string tail, string noted)
    {
        // Object 4's row leads into padding, and reading 4 rebuilds the index. The scan for trailers parses what follows each
        // trailer keyword, the newest first: the table's dictionary, then a dictionary a stream nested in it cuts short, or a
        // reference to object 5 in the dictionary's place, which is noted, then an older dictionary, which the source fails
        // to give. The read throws, what the rebuild reported withdrawn; the next read runs the rebuild again from its scan,
        // which notes the stream or the reference again: the document reports what a rebuild run whole reports, the note
        // once (#167, #171).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "<< /Marker true >>"),
        };
        var older = file.Position + "trailer".Length;
        file.Raw("trailer\n<< /Older true >>\n");
        var at = file.Position + tail.IndexOf(noted, StringComparison.Ordinal);
        file.Raw(tail);
        rows[8] = file.Padding(8);
        rows[4] = rows[8] + 600;
        file.Object(4, "(four)");
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var bytes = file.Bytes;
        using var whole = new PdfReader().Open(bytes);
        whole.GetObject(new PdfObjectId(4));
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(older, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(4))).Should().Throw<IOException>();
        var four = document.GetObject(new PdfObjectId(4));

        four.AsText().Should().Be("four");
        document.Trailer.Keys.Select(key => key.Value).Should().Equal(whole.Trailer.Keys.Select(key => key.Value));
        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(whole.Diagnostics.Select(diagnostic => diagnostic.ToString()));
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.SyntaxUnexpectedToken)
            .Which.Position.Should().Be(at);
    }

    [Fact]
    public void A_rebuild_whose_scan_the_source_fails_keeps_when_run_again_the_entries_a_chain_a_guard_cut_gave()
    {
        // The cross-reference stream decodes no further than its first ten rows, a guard's cut; object 6, which holds 7, has
        // a header the scan does not find (ChainFiles.HiddenHeader); object 4's row leads into padding, and reading 4
        // rebuilds the index. The source fails the scan's read of the file: the next read runs the rebuild again, which
        // keeps, as the first would have, the chain's entries for 6 and 7, so that 7 is read from 6 (#167).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [6] = file.Position + ChainFiles.HiddenHeaderLead,
        };
        file.Raw(ChainFiles.HiddenHeader(6) + "\n<< /Type /ObjStm /N 1 /First 4 /Length 18 >>\nstream\n7 0 (packed seven)\nendstream\nendobj\n");
        rows[8] = file.Padding(8);
        rows[4] = rows[8] + 600;
        file.Object(4, "(four)");

        for (var number = 10; number < 30; number++)
        {
            rows[number] = file.Object(number, "null");
        }

        var data = new byte[31 * 7];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(5), 65535);

        foreach (var (number, offset) in rows)
        {
            data[number * 7] = 1;
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan((number * 7) + 1), (uint)offset);
        }

        data[7 * 7] = 2;
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan((7 * 7) + 1), 6);
        var xref = file.Position;
        data[30 * 7] = 1;
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan((30 * 7) + 1), (uint)xref);
        using var compressed = new MemoryStream();

        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        var stream = Encoding.Latin1.GetString(compressed.ToArray());
        file.Object(30, string.Create(CultureInfo.InvariantCulture, $"<< /Type /XRef /Size 31 /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {stream.Length} >>\nstream\n{stream}\nendstream"));
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{xref}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 70 } };
        using var source = new FailingSource(file.Bytes);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        source.Fail(0, 1);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(4))).Should().Throw<IOException>();
        var reached = document.ObjectCount;

        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("four");
        reached.Should().Be(0);
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("packed seven");
    }

    [Fact]
    public void A_rebuild_with_room_for_every_number_its_scan_finds_leaves_the_index_full_no_more()
    {
        // The table gives twenty rows, the index room for ten: the chain fills it, and a number it lacks is unindexed, whether
        // the file holds it unknown. Object 4's row leads into the catalog, and reading 4 rebuilds the index, whose scan
        // finds three objects: the rebuilt index has room for each, and a number it lacks is missing.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };

        for (var number = 4; number < 21; number++)
        {
            rows[number] = rows[1];
        }

        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 10 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var before = document.Reader.GetPresence(15);

        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance);

        document.WasRepaired.Should().BeTrue();
        before.Should().Be(ObjectPresence.Unindexed);
        document.ObjectCount.Should().Be(3);
        document.Reader.GetPresence(15).Should().Be(ObjectPresence.Missing);
    }

    [Fact]
    public void A_rebuild_forgets_that_the_reader_could_not_produce_an_object_the_rebuilt_index_serves_before_it_is_read()
    {
        // Object 5's row places it in object 4, a stream that is no object stream: the reader cannot produce it, and notes so.
        // Object 6's row leads into the catalog, and reading 6 rebuilds the index, which takes 5 in from object stream 9. The
        // note is forgotten as the rebuild begins: what the reader says of 5 is true before 5 is read again.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [4] = (1, file.Object(4, "<< /Length 3 >>\nstream\nabc\nendstream"), 0),
            [5] = (2, 4, 0),
            [9] = (1, file.ObjectStream(9, [(5, "(five)")]), 0),
        };
        rows[6] = (1, rows[1].Field2, 0);
        file.CrossReferenceStream(10, 11, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);
        var before = document.Reader.GetPresence(5);

        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance);

        document.WasRepaired.Should().BeTrue();
        before.Should().Be(ObjectPresence.Unproduced);
        document.Reader.GetPresence(5).Should().Be(ObjectPresence.Defined);
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("five");
    }

    [Fact]
    public void A_rebuild_lets_go_of_the_order_of_what_the_cache_held_so_that_it_holds_no_more_than_it_has_room_for()
    {
        // Objects 4 to 223 are written directly, and the cache has room for 64. Reading 100 to 163 fills it; reading 3, whose
        // row leads into the catalog, rebuilds the index, whose finish reads every object written directly, the cache keeping
        // the last it read, 200 among them. Reading 64 objects the cache does not hold then lets go of 200, read again as a
        // new object: had the rebuild kept the order of what the cache held, the cache would have let go of numbers it no
        // longer held first, and held some more objects than it has room for.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 4; number < 224; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"({number})"));
        }

        rows[3] = rows[1];
        file.Table(224, rows, "/Size 224 /Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file.Bytes);

        for (var number = 100; number < 164; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        var held = document.GetObject(new PdfObjectId(200));

        for (var number = 4; number < 68; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.WasRepaired.Should().BeTrue();
        held.AsText().Should().Be("200");
        document.GetObject(new PdfObjectId(200)).Should().NotBeSameAs(held);
    }

    [Fact]
    public void A_rebuild_lets_go_of_the_order_the_object_streams_were_kept_in()
    {
        // Object streams 10, 11 and 12 each decode to 12 MB, two members far apart, and the reader keeps 32 MB of them: two
        // at most. Reading 11's member, then 10's, keeps 11 and 10. Object 5's row leads into the catalog, and reading 5
        // rebuilds the index, whose finish decodes 12, 11 and 10, the last written first (#348): keeping 10 lets go of 12,
        // the oldest kept since the rebuild. Had the rebuild kept the order of before, the reader would have let go of 11
        // first, kept first then, though it was kept again since.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        for (var stream = 10; stream < 13; stream++)
        {
            var first = 20 + ((stream - 10) * 2);
            var far = 12 * 1024 * 1024;
            var header = string.Create(CultureInfo.InvariantCulture, $"{first} 0 {first + 1} {far} ");
            var data = new byte[header.Length + far + 3];
            data.AsSpan().Fill((byte)' ');
            Encoding.Latin1.GetBytes(header, data);
            "(a)"u8.CopyTo(data.AsSpan(header.Length));
            "(b)"u8.CopyTo(data.AsSpan(header.Length + far));
            using var compressed = new MemoryStream();

            using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(data);
            }

            var bytes = Encoding.Latin1.GetString(compressed.ToArray());
            rows[stream] = (1, file.Object(stream, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 2 /First {header.Length} /Filter /FlateDecode /Length {bytes.Length} >>\nstream\n{bytes}\nendstream")), 0);
            rows[first] = (2, stream, 0);
            rows[first + 1] = (2, stream, 1);
        }

        rows[5] = (1, rows[1].Field2, 0);
        file.CrossReferenceStream(30, 31, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(22)).AsText().Should().Be("a");
        document.GetObject(new PdfObjectId(21)).AsText().Should().Be("b");
        var keptBefore = (Ten: !document.Reader.KeptObjectStreamData(10).IsEmpty, Eleven: !document.Reader.KeptObjectStreamData(11).IsEmpty);

        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);

        document.WasRepaired.Should().BeTrue();
        keptBefore.Should().Be((true, true));
        document.Reader.KeptObjectStreamData(10).IsEmpty.Should().BeFalse();
        document.Reader.KeptObjectStreamData(11).IsEmpty.Should().BeFalse();
        document.Reader.KeptObjectStreamData(12).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_rebuild_forgets_that_a_guard_hid_an_object_stream_whose_rebuilt_definition_it_reads_whole()
    {
        // Object stream 6, as the chain places it, holds 7 and 8, and its dictionary runs past an object guard of 128 bytes:
        // reading 7 finds 6 hidden by the guard. A later definition of 6 holds 7 alone; object 5's row leads into the
        // catalog, and reading 5 rebuilds the index, which serves the later 6, read whole. The guard hid the earlier one
        // only: the rebuild keeps none of the members the chain placed in 6 for it, and 8 is no number of the index.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [6] = (1, file.ObjectStream(6, [(7, "(seven)"), (8, "(eight)")], "/Pad (" + new string('x', 200) + ") "), 0),
            [7] = (2, 6, 0),
            [8] = (2, 6, 1),
        };
        file.ObjectStream(6, [(7, "(seven again)")]);
        rows[5] = (1, rows[1].Field2, 0);
        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var seven = document.GetObject(new PdfObjectId(7));

        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);

        seven.Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("seven again");
        document.ObjectNumbers.Should().Contain(7).And.NotContain(8);
    }

    [Fact]
    public void A_trailer_a_caller_s_source_takes_inside_a_rebuilding_read_may_change_and_one_taken_before_or_after_does_not()
    {
        // #237's shape: reading object 4 rebuilds the index, which renews the trailer as it begins and then merges the older
        // trailer's /Foo and /Info into the renewed one while it still reads the file. A trailer taken before the read, or
        // after it, is never changed by the reader; one the caller's own source takes from inside the read may be: the one
        // taken before the merges gains them (#167).
        using var source = new FailingSource(PdfTemplate.Build(ConvergenceShapes.TrailerPrevLastTemplate));
        using var document = new PdfReader().Open(source, ownsSource: false);
        var before = document.Trailer;
        var inside = new List<(PdfDictionary Trailer, List<string> Keys)>();
        source.Reading = () => inside.Add((document.Trailer, Keys(document.Trailer)));

        _ = document.GetObject(new PdfObjectId(4));
        source.Reading = null;
        var after = document.Trailer;
        _ = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        Keys(before).Should().Equal("Size", "Root", "Bar", "Prev");
        Keys(after).Should().Equal("Size", "Root", "Bar", "Prev", "Foo", "Info");
        document.Trailer.Should().BeSameAs(after);
        var changed = inside.Where(taken => !taken.Keys.SequenceEqual(Keys(taken.Trailer))).ToList();
        changed.Should().NotBeEmpty("the reader merged the older trailer into one the source took inside the read");
        changed.Should().AllSatisfy(taken =>
        {
            taken.Trailer.Should().NotBeSameAs(before);
            taken.Keys.Should().Equal("Size", "Root", "Bar", "Prev");
            Keys(taken.Trailer).Should().Equal("Size", "Root", "Bar", "Prev", "Foo", "Info");
        });

        static List<string> Keys(PdfDictionary trailer) => [.. trailer.Keys.Select(key => key.Value)];
    }

    [Fact]
    public void An_enumeration_of_the_diagnostics_a_caller_s_source_begins_inside_a_read_ends_with_the_entries_the_read_leaves()
    {
        // Object stream 6's /Length is short, which the finish of the rebuild reading 7 sets off reports before the source
        // fails to give 5 for stream 8: the finish withdraws what it reported. A source that enumerates the document's
        // diagnostics as it fails began with two entries, of which the read leaves one: the enumeration ends with it, and
        // reads no entry past those held. One the source stepped to the second still gives it, withdrawn (#167).
        var (bytes, five) = AShortObjectStreamThenOneWhoseLengthLeadsNowhere();
        using var source = new FailingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var enumerator = default(PdfDiagnostics.Enumerator);
        var stepped = default(PdfDiagnostics.Enumerator);
        var began = new List<PdfDiagnostic>();
        source.Fail(five, 2);
        source.Failing = () =>
        {
            enumerator = document.Diagnostics.GetEnumerator();
            stepped = document.Diagnostics.GetEnumerator();
            stepped.MoveNext();
            stepped.MoveNext();
            began.AddRange(document.Diagnostics);
        };

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();

        began.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.StreamLengthInvalid);
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCodes.XRefRebuilt);
        enumerator.MoveNext().Should().BeTrue();
        enumerator.Current.Should().Be(document.Diagnostics[0]);
        enumerator.MoveNext().Should().BeFalse();
        stepped.Current.Should().Be(began[1]);
        stepped.MoveNext().Should().BeFalse();
    }

    [Fact]
    public void Between_two_calls_a_document_s_diagnostics_only_grow_and_an_enumeration_begun_before_one_gives_what_preceded_it()
    {
        // An enumeration of a document's diagnostics reads the entries it began with where they lie (#167), which holds as
        // long as no call drops an entry an earlier one left: a rebuild a read sets off, whose finish the source may fail
        // and the next call make again, withdraws what it reported within the call that reported it. Over the shapes whose
        // rebuild waits on a load in flight, reads of their objects and validations, and the source failing any of the first
        // reads of object 5.
        var cases =
            from shape in Gen.Choose(0, 2)
            from failing in Gen.SubListOf([1, 2, 3, 4])
            from count in Gen.Choose(1, 8)
            from calls in Gen.ArrayOf(Gen.Elements(0, 1, 3, 5, 6, 7, 8), count)
            select (shape, failing.ToArray(), calls);

        Check.One(PropertySettings, Prop.ForAll(cases.ToArbitrary(), drawn =>
        {
            var (shape, failing, calls) = drawn;
            var (bytes, five) = shape switch
            {
                0 => MemberWhoseLengthLeadsNowhere(),
                1 => TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 0),
                _ => AShortObjectStreamThenOneWhoseLengthLeadsNowhere(),
            };
            using var source = new FailingSource(bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);
            source.Fail(five, failing);
            var before = document.Diagnostics.ToList();

            foreach (var call in calls)
            {
                var enumerator = document.Diagnostics.GetEnumerator();

                try
                {
                    _ = call == 0 ? new PdfValidator().Validate(document) : (object)document.GetObject(new PdfObjectId(call));
                }
                catch (IOException)
                {
                    // The source failed this read, or the finish of a rebuild the next one makes.
                }

                var enumerated = new List<PdfDiagnostic>();

                while (enumerator.MoveNext())
                {
                    enumerated.Add(enumerator.Current);
                }

                var after = document.Diagnostics.ToList();

                if (!enumerated.SequenceEqual(before) || after.Count < before.Count || !after.Take(before.Count).SequenceEqual(before))
                {
                    return false;
                }

                before = after;
            }

            return true;
        }));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void A_guard_a_read_reaches_after_setting_off_a_rebuild_leaves_the_next_read_free(int first)
    {
        // Stream 4 takes its /Length from object 5, whose row leads to the catalog's header, and 5 runs past the object guard
        // of a document opened to throw on one. Reading 4 rebuilds the index while 5 is being loaded, and 5 throws there,
        // a load deep; reading 5 first throws a load deep too. Either way the rebuild is finished before the exception
        // leaves: the next read, of the catalog, throws nothing.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\n0123456789\nendstream"),
            [5] = 9,
        };
        rows[6] = file.Padding(6, 600);
        rows[7] = file.Padding(7, 600);
        file.Object(5, "10" + new string(' ', 2000));
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var options = PdfReaderOptions.Default with { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(first))).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("a validation")]
    [InlineData("the object the update's trailer names")]
    public void Validation_finds_the_same_whatever_was_read_before_it(string before)
    {
        // #237: the update's trailer names a /Prev nothing is at, which leaves the index incomplete; the older trailer, which
        // only a rebuild reads, adds /Foo, naming an object the file lacks. Reading object 4 under the update's /Bar rebuilt
        // the index, which merged /Foo into the trailer: a validation that read it first found /Foo, one whose walk read it
        // after taking the trailer's entries did not.
        var file = PdfTemplate.Build(UpdateWithoutItsPrevious);
        var expected = Findings(new PdfReader().Open(file), validations: 2);
        using var document = new PdfReader().Open(file);

        if (before == "a validation")
        {
            new PdfValidator().Validate(document);
        }
        else if (before != "nothing")
        {
            document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>();
        }

        new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()).Should().Equal(expected);
        expected.Should().Contain(
            "Warning object.reference-missing at offset 510: The trailer refers to object 99 0 under /Foo, which the file lacks: the reference reads as null.");
    }

    [Theory]
    [InlineData("nothing", false)]
    [InlineData("the objects beside it", false)]
    [InlineData("a validation", false)]
    [InlineData("nothing", true)]
    [InlineData("the objects beside it", true)]
    [InlineData("a validation", true)]
    public void The_definition_served_for_a_row_off_its_object_is_the_same_whatever_was_read_before_it(string before, bool glued)
    {
        // The rows of objects 3, 4 and 5 point 100 bytes past their headers, and object 4 is written again 53 bytes past its
        // row. Reading 3 and 5 first relocates them, which changes the index the reader reads with: the rows beside 4's are
        // taken from the index as the file wrote it, and the header of each from the scan's memo, so that 4 is served from
        // the same definition, and judged alike, whatever was read first (#171). So is object 4's header glued to the digits
        // before its row, with no other definition near it, the rows of 3 and 5 two bytes past their headers.
        var (file, _) = glued
            ? NearbyFiles.FourNear("3 0 obj\n(three)\nendobj\nstartxref\n1234 0 obj\n(first four)\nendobj\n5 0 obj\n(five)\nendobj\n", "4 0 obj\n(first", 0, neighborShift: 2)
            : NearbyFiles.FourNear(NearbyFiles.FoursAmongNeighbors, "4 0 obj\n(first", 100, neighborShift: 100);
        var expected = Findings(new PdfReader().Open(file), validations: 1);
        using var document = new PdfReader().Open(file);

        if (before == "a validation")
        {
            new PdfValidator().Validate(document);
        }
        else if (before != "nothing")
        {
            document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>();
            document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfString>();
        }

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("first four");
        new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()).Should().Equal(expected);
        expected.Should().Contain(finding => finding.StartsWith(
            glued ? "Error xref.entry-unconfirmed at object 4 0" : "Warning xref.entry-shifted at object 4 0", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("inside another object")]
    [InlineData("outside the file")]
    public void An_entry_whose_object_a_read_would_not_find_has_the_index_rebuilt_before_the_first_rule(string where)
    {
        // Object 4's row places it in the middle of object 6, more than the neighborhood a read searches away from its header,
        // or past the file's end; nothing refers to it. Reading it would rebuild the index: the validator does so first.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };
        rows[6] = file.Padding(6);
        rows[4] = where == "outside the file" ? 99999 : rows[6] + 600;
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeFalse();
        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        var finding = report.Findings.Should().ContainSingle("the rules judge the row as the file wrote it").Which;
        finding.RuleId.Should().Be(PdfValidationRuleIds.XRefEntryBroken);
        finding.Message.Should().Be(where == "outside the file"
            ? "The entry of object 4 gives offset 99999, outside the file."
            : string.Create(CultureInfo.InvariantCulture, $"The entry of object 4 gives offset {rows[4]}, where there is no object header, and the object is not within 512 bytes of it."));
        new PdfValidator().Validate(document).Findings.Should().Equal(report.Findings);
    }

    [Theory]
    [InlineData("a few bytes off")]
    [InlineData("cut by the object guard")]
    [InlineData("after a long comment")]
    [InlineData("after a comment longer than the object guard")]
    public void An_object_a_read_finds_sets_off_no_rebuild_before_the_first_rule(string shape)
    {
        // A read finds object 4 where its row places it, or near: a few bytes off; past the 256 bytes MaxObjectLength lets it
        // read, which cuts its body, not its header; after a comment longer than the first bytes the validator reads of a
        // header; or after one longer than the guard, which the neighborhood search passes over.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Position,
        };

        switch (shape)
        {
            case "a few bytes off":
                rows[4] += 3;
                file.Object(4, "(four)");
                break;
            case "cut by the object guard":
                file.Object(4, "(" + new string('y', 400) + ")");
                break;
            default:
                file.Raw("%" + new string('c', shape == "after a long comment" ? 100 : 300) + "\n");
                file.Object(4, "(four)");
                break;
        }

        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(
            file.Bytes);

        new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeFalse();

        // The string the object guard's edge leaves open is dropped, the object found and cut (#420).
        var four = document.GetObject(new PdfObjectId(4));
        (shape == "cut by the object guard" ? document.Reader.IsCutAtLimit(4) : four is PdfString).Should().BeTrue();
        document.WasRepaired.Should().BeFalse("a read finds what the validator found a read finds");
    }

    [Theory]
    [InlineData("an obj keyword the first bytes read cut, which runs on", "                                                         4 0 objx\n(not an object)\n")]
    [InlineData("a generation past 65535", "4 70000 obj\n(not an object)\nendobj\n")]
    [InlineData("a negative generation", "4 -1 obj\n(not an object)\nendobj\n")]
    [InlineData("object 0", "0 0 obj\n(not an object)\nendobj\n")]
    [InlineData("a number past the largest", "99999999999 0 obj\n(not an object)\nendobj\n")]
    [InlineData("a keyword that runs on, which the search near the row takes for a header", "4 0 objection\n(not an object)\n")]
    public void A_header_a_read_refuses_has_the_index_rebuilt_by_settling(string refused, string written)
    {
        // Object 4's row places it at bytes a read does not take for its header, and nothing near them is one: a read of 4
        // would rebuild the index, which finds the later 4. Settling does so first.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Position,
        };
        file.Raw(written);
        rows[6] = file.Padding(6);
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeTrue($"a read refuses {refused}");
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
    }

    [Fact]
    public void A_header_after_a_comment_longer_than_the_neighborhood_sets_off_no_rebuild()
    {
        // Object 4's row places it at a comment of 2,000 bytes, its header after it: a read finds it there, though nothing near
        // the row is a header, and so does settling, which reads past the comment as a read does.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [6] = file.Padding(6),
            [4] = file.Position,
        };
        file.Raw("%" + new string('c', 1999) + "\n");
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_header_past_the_object_guard_is_settled_as_a_read_takes_it(bool throwOnLimit)
    {
        // Object 4's row places it at a comment of 2,000 bytes, its header after it, under a MaxObjectLength of 1,024 bytes,
        // and nothing near the row is a header. A read there reports the guard and rebuilds the index; opened to throw on a
        // guard, it throws, and rebuilds nothing. Settling does what the read would, short of throwing.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [6] = file.Padding(6),
            [4] = file.Position,
        };
        file.Raw("%" + new string('c', 1999) + "\n");
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(
            file.Bytes);

        document.Reader.SettleIndex();

        if (throwOnLimit)
        {
            document.WasRepaired.Should().BeFalse("a read throws there, and rebuilds nothing");
            FluentActions.Invoking(() => document.GetObject(new PdfObjectId(4))).Should().Throw<PdfLimitExceededException>()
                .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        }
        else
        {
            document.WasRepaired.Should().BeTrue();
            document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCodes.LimitObject && entry.Position == rows[4])
                .Select(entry => entry.ToString()).Should().Equal(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Warning limit.object at {rows[4]}: The header of the object at this place runs past 1 KB; no object was read there. Raise PdfReaderLimits.MaxObjectLength to read past it."));
            document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        }
    }

    [Fact]
    public void A_header_whose_keyword_ends_at_the_object_guard_is_one_a_read_finds()
    {
        // Object 4's row places it at a comment, its header after it, whose obj ends at the 1,024th byte, the object guard: a
        // read takes the header, whole, and reaches the guard in the object's body, rebuilding nothing. Settling takes it too.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [6] = file.Padding(6),
            [4] = file.Position,
        };
        file.Raw("%" + new string('c', 1015) + "\n");
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file.Bytes);

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse("a read finds the header there");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_header_found_near_its_row_past_the_object_guard_is_settled_as_a_read_takes_it(bool throwOnLimit)
    {
        // Object 4's row places it inside object 6's array; 30 bytes on, 4's header runs on past the 256 bytes of the object
        // guard, 400 blanks between its generation and obj. A read finds it there and reaches the guard: it reports it, finds
        // no object, and rebuilds the index; opened to throw on a guard, it throws, and rebuilds nothing. Settling does what
        // the read would, short of throwing.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };
        rows[6] = file.Object(6, "[1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20]\n%\n4 0" + new string(' ', 400) + "obj (four) endobj");
        rows[4] = rows[6] + 12;
        file.Padding(7);
        file.Object(4, "(four)");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(
            file.Bytes);

        document.Reader.SettleIndex();

        if (throwOnLimit)
        {
            document.WasRepaired.Should().BeFalse("a read throws there, and rebuilds nothing");
            FluentActions.Invoking(() => document.GetObject(new PdfObjectId(4))).Should().Throw<PdfLimitExceededException>()
                .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        }
        else
        {
            document.WasRepaired.Should().BeTrue();
            document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        }
    }

    [Fact]
    public void A_comment_ending_the_file_where_a_row_leads_is_no_header_the_object_guard_cut()
    {
        // Object 4's row places it at a comment of 128 bytes that ends the file, the object guard's size; 4 is written more
        // than 512 bytes earlier, before six small objects. The window that reads the comment ends where the file does, which
        // cuts nothing: a read finds no header there, nor near, and rebuilds the index, though it was opened to throw on a
        // guard. Settling does so.
        static HandWrittenFile Write(long row, out Dictionary<int, long> rows)
        {
            var file = new HandWrittenFile();
            rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                [3] = file.Object(3, Page),
            };
            file.Object(4, "(four)");

            for (var number = 6; number < 12; number++)
            {
                file.Padding(number, 100);
            }

            rows[4] = row;
            file.Table(7, rows, "/Size 7 /Root 1 0 R");
            return file;
        }

        var row = Write(0, out _).Position;
        var file = Write(row, out _);
        file.Raw("% " + new string('c', 125) + "\n");
        var bytes = file.Bytes;
        bytes.Length.Should().Be((int)row + 128);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } }).Open(bytes);

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
    }

    [Fact]
    public void A_guard_the_rebuild_before_the_first_rule_reaches_throws_in_the_first_validation_only()
    {
        // Object 5's row leads nowhere, and the file defines ten objects the table does not index: the rebuild the validator
        // runs first fills the index under a MaxIndexEntries of 8, and a document opened to throw on a guard throws, its index
        // whole. The next validation reads it so.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = 9,
        };

        for (var number = 10; number < 20; number++)
        {
            file.Object(number, "(orphan)");
        }

        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxIndexEntries = 8 } }).Open(
            file.Bytes);
        var validator = new PdfValidator();

        FluentActions.Invoking(() => validator.Validate(document)).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxIndexEntries));

        document.WasRepaired.Should().BeTrue();
        validator.Validate(document).Contains(PdfValidationRuleIds.XRefCheckedInPart).Should().BeTrue();
    }

    [Theory]
    [InlineData("a read", "/Root 1 0 R")]
    [InlineData("a read", "")]
    [InlineData("a validation", "/Root 1 0 R")]
    [InlineData("a validation", "")]
    public void Each_trailer_whose_stream_length_runs_past_a_guard_is_merged_by_a_rebuild_that_throws_on_one(
        string setOff, string trailer)
    {
        // A rebuild's scan for trailers parses the dictionary that follows each trailer keyword alone, the newest first, and
        // loads nothing (#171): the streams two keywords introduce give their dictionaries, each with a key of its own,
        // whatever their /Length names — objects 21 and 23, each past an object guard of 200 bytes. Reading 7, which object
        // stream 6 holds, sets the rebuild off while 6 is being loaded, its /Length leading nowhere; or the start of a
        // validation does, the table lacking 6 and 7 and naming its previous section as a reference. Loading the /Length,
        // the scan reached 23's guard, and a document opened to throw on one left both trailers out. The scan now reaches
        // no guard, and such a document merges every trailer it finds, the oldest included, as one read without throwing
        // does. The first guard the rebuild reaches is the expansion's, which loads each object the scan indexed, 21 first,
        // and it is thrown once the rebuild is finished: 6 is expanded, so that 7 is read, and a catalog the trailer does not
        // name is searched for and found.
        var (bytes, older) = TwoTrailersPastTheObjectGuard(crossReferenceStream: setOff == "a read", trailer);
        var limits = PdfReaderLimits.Default with { MaxObjectLength = 200 };
        using var tolerant = new PdfReader(PdfReaderOptions.Default with { Limits = limits }).Open(bytes);
        SetOff(tolerant);
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = limits, ThrowOnLimit = true }).Open(bytes);

        var thrown = FluentActions.Invoking(() => SetOff(document)).Should().Throw<PdfLimitExceededException>().Which;
        var seven = document.GetObject(new PdfObjectId(7));
        var catalog = document.Catalog;

        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        thrown.Position.Should().Be(older);
        document.WasRepaired.Should().BeTrue();
        Keys(document).Should().Equal(Keys(tolerant)).And.Contain(["Older", "Newer"]);
        seven.AsText().Should().Be("member");
        catalog.Should().NotBeNull().And.BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);

        void SetOff(PdfDocument opened)
        {
            if (setOff == "a read")
            {
                _ = opened.GetObject(new PdfObjectId(7));
            }
            else
            {
                _ = new PdfValidator().Validate(opened);
            }
        }

        static List<string> Keys(PdfDocument opened) => [.. opened.Trailer.Keys.Select(key => key.Value).Order(StringComparer.Ordinal)];
    }

    [Theory]
    [InlineData("/Info 12 0 R")]
    [InlineData("/Encrypt 12 0 R")]
    public void A_rebuild_merges_the_same_trailers_whatever_was_read_before_it(string entry)
    {
        // A rebuild's scan for trailers parses the dictionary that follows each trailer keyword alone, and loads nothing
        // (#171): the stream a keyword introduces gives its dictionary — the entry, and a /Length naming 21, past an object
        // guard of 200 bytes — whatever is in flight. Loading what the /Length named, the scan read 21 as null when the read
        // that set the rebuild off was loading 21, and merged the trailer; set off by a validation, or by the validation
        // after a read of the catalog, it reached the guard, and a document opened to throw on one left the trailer out. What
        // the trailer held, whether the document was encrypted, and what a later validation found, which throws only where
        // its walk reads what a guard cut, then depended on what was read first. Now, the rebuild run by the end of the first
        // validation whatever it threw, the trailer holds the entry, and the document is encrypted as a read without
        // throwing finds it, in every order, the stream after the dictionary noted nowhere; and a validation after the first
        // finds the same in every order.
        var bytes = AStreamTrailerWhoseLengthRunsPastTheObjectGuard(entry);
        var limits = PdfReaderLimits.Default with { MaxObjectLength = 200 };
        var key = entry[1..entry.IndexOf(' ', StringComparison.Ordinal)];
        var states = new Dictionary<string, string>();
        var laters = new Dictionary<string, string>();

        foreach (var throwOnLimit in (bool[])[false, true])
        {
            foreach (var first in (string[])["the /Length object", "a validation", "the catalog"])
            {
                var options = PdfReaderOptions.Default with { Limits = limits, ThrowOnLimit = throwOnLimit, ThrowOnEncrypted = false };
                using var document = new PdfReader(options).Open(bytes);
                var order = string.Create(CultureInfo.InvariantCulture, $"{first} first, ThrowOnLimit {throwOnLimit}");

                Attempt(() => _ = first switch
                {
                    "the /Length object" => document.GetObject(new PdfObjectId(21)),
                    "the catalog" => document.GetObject(new PdfObjectId(1)),
                    _ => (object)new PdfValidator().Validate(document),
                });
                Attempt(() => _ = new PdfValidator().Validate(document));

                document.WasRepaired.Should().BeTrue(order);
                document.Trailer.ContainsKey(PdfName.Get(key)).Should().BeTrue(order);
                document.Diagnostics.Contains(PdfDiagnosticCodes.SyntaxUnexpectedToken).Should().BeFalse(order);
                var keys = string.Join(' ', document.Trailer.Keys.Select(name => name.Value).Order(StringComparer.Ordinal));
                states[order] = $"{keys}; encrypted {document.IsEncrypted}";
                laters[order] = Validated(document);
            }
        }

        states.Should().AllSatisfy(state => state.Value.Should().Be(states.First().Value, state.Key));
        laters.Where(later => later.Key.EndsWith("False", StringComparison.Ordinal))
            .Should().AllSatisfy(later => later.Value.Should().Be(laters["a validation first, ThrowOnLimit False"], later.Key));
        laters.Where(later => later.Key.EndsWith("True", StringComparison.Ordinal))
            .Should().AllSatisfy(later => later.Value.Should().Be(laters["a validation first, ThrowOnLimit True"], later.Key));

        static void Attempt(Action read)
        {
            try
            {
                read();
            }
            catch (PdfLimitExceededException)
            {
                // A guard the read or the rebuild reached; the document is read on.
            }
        }

        static string Validated(PdfDocument opened)
        {
            try
            {
                return string.Join(" | ", new PdfValidator().Validate(opened).Findings.Select(finding => finding.ToString()));
            }
            catch (PdfLimitExceededException exception)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{exception.LimitName} at {exception.Position}");
            }
        }
    }

    [Fact]
    public void A_rebuild_follows_no_reference_after_a_trailer_keyword_whatever_was_read_before_it()
    {
        // A rebuild's scan for trailers parses what follows each trailer keyword as the dictionary alone, and loads nothing
        // (#171): a reference written in the dictionary's place — to object 10, a dictionary naming /Encrypt, whose row
        // leads to the pages' header, so that reading 10 sets the rebuild off while 10 is being loaded — is not followed,
        // and is noted once, where it starts. Followed, it read 10 as null when the read that set the rebuild off was
        // loading 10, and merged nothing; set off by a validation, or by the validation after a read of the catalog, it
        // merged 10's /Encrypt. What the trailer held, whether the document was encrypted, and what a later validation
        // found then depended on what was read first, whether the document was opened to throw on a guard or not. Now the
        // trailer lacks /Encrypt, and the document is not encrypted, in every order; and a validation after the first finds
        // the same in every order.
        var (bytes, reference) = AReferenceAfterATrailerKeyword();
        var states = new Dictionary<string, string>();
        var laters = new Dictionary<string, string>();

        foreach (var throwOnLimit in (bool[])[false, true])
        {
            foreach (var first in (string[])["object 10", "a validation", "the catalog"])
            {
                var options = PdfReaderOptions.Default with { ThrowOnLimit = throwOnLimit, ThrowOnEncrypted = false };
                using var document = new PdfReader(options).Open(bytes);
                var order = string.Create(CultureInfo.InvariantCulture, $"{first} first, ThrowOnLimit {throwOnLimit}");

                _ = first switch
                {
                    "object 10" => document.GetObject(new PdfObjectId(10)),
                    "the catalog" => document.GetObject(new PdfObjectId(1)),
                    _ => (object)new PdfValidator().Validate(document),
                };
                _ = new PdfValidator().Validate(document);

                document.WasRepaired.Should().BeTrue(order);
                document.Trailer.ContainsKey(PdfName.Encrypt).Should().BeFalse(order);
                document.IsEncrypted.Should().BeFalse(order);
                document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.SyntaxUnexpectedToken, order)
                    .Which.Position.Should().Be(reference, order);
                states[order] = string.Join(' ', document.Trailer.Keys.Select(name => name.Value).Order(StringComparer.Ordinal));
                laters[order] = string.Join(" | ", new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()));
            }
        }

        states.Should().AllSatisfy(state => state.Value.Should().Be(states.First().Value, state.Key));
        laters.Should().AllSatisfy(later => later.Value.Should().Be(laters.First().Value, later.Key));
    }

    [Theory]
    [InlineData("a read")]
    [InlineData("a validation")]
    public void A_rebuild_that_throws_on_a_guard_follows_no_reference_after_a_trailer_keyword_and_throws_once_it_is_finished(
        string setOff)
    {
        // A rebuild's scan for trailers parses what follows each trailer keyword as the dictionary alone, and loads nothing
        // (#171): a reference written in the dictionary's place — to object 21, a dictionary holding /Info whose comment runs
        // past an object guard of 200 bytes — is not followed. Reading 4, whose row points past the end of the file, sets
        // the rebuild off, and so does the start of a validation. Followed, the reference reached 21's guard in the scan, and
        // a document opened to throw on one let the exception leave the rebuild before the object streams were expanded,
        // never to finish it: object stream 10's member 13 read as null, and the index lacked it. The first guard the rebuild
        // reaches is the expansion's, which loads 21 as it loads each object the scan indexed, and it is thrown once the
        // rebuild is finished: 13 is read, the catalog is found, and the index counts what a read without throwing counts.
        // Neither merges /Info.
        var (bytes, referenced) = AReferenceAfterATrailerKeywordPastTheObjectGuard();
        var limits = PdfReaderLimits.Default with { MaxObjectLength = 200 };
        using var tolerant = new PdfReader(PdfReaderOptions.Default with { Limits = limits }).Open(bytes);
        SetOff(tolerant);
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = limits, ThrowOnLimit = true }).Open(bytes);

        var thrown = FluentActions.Invoking(() => SetOff(document)).Should().Throw<PdfLimitExceededException>().Which;
        var thirteen = document.GetObject(new PdfObjectId(13));
        var catalog = document.Catalog;

        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        thrown.Position.Should().Be(referenced);
        document.WasRepaired.Should().BeTrue();
        thirteen.AsText().Should().Be("member");
        catalog.Should().NotBeNull().And.BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
        document.ObjectCount.Should().Be(tolerant.ObjectCount);
        tolerant.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();
        document.Trailer.ContainsKey(PdfName.Info).Should().BeFalse();

        void SetOff(PdfDocument opened)
        {
            if (setOff == "a read")
            {
                _ = opened.GetObject(new PdfObjectId(4));
            }
            else
            {
                _ = new PdfValidator().Validate(opened);
            }
        }
    }

    [Fact]
    public void Settling_a_sound_index_allocates_nothing_an_entry()
    {
        // Settling built the message of the object guard for every entry, about 230 bytes each, before it knew whether the
        // guard was reached (#175): what it allocates is the same for a thousand entries as for four thousand.
        static long Settling(int padding)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                [3] = file.Object(3, Page),
            };

            for (var number = 4; number < padding + 4; number++)
            {
                rows[number] = file.Padding(number, 10);
            }

            file.Table(padding + 4, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {padding + 4} /Root 1 0 R"));
            var bytes = file.Bytes;

            return Allocations.Least(
                () => new PdfReader().Open(bytes),
                document =>
                {
                    document.Reader.SettleIndex();
                    return document.WasRepaired;
                },
                out var settled,
                out var repaired) + (repaired ? 1 : 0) + Dispose(settled);
        }

        static long Dispose(PdfDocument document)
        {
            document.Dispose();
            return 0;
        }

        var thousand = Settling(1_000);
        var fourThousand = Settling(4_000);

        thousand.Should().BeLessThan(512);
        fourThousand.Should().Be(thousand);
    }

    [Fact]
    public void Settling_the_index_of_a_disposed_document_is_refused()
    {
        var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound));
        var reader = document.Reader;
        document.Dispose();

        FluentActions.Invoking(reader.SettleIndex).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData("/Bad /A#00B", "/Good 1", "Object 5 holds a name with a null character, which a name cannot contain.")]
    [InlineData("/Ref 99 0 R", "/Ref 3 0 R", "Object 5 refers to an object the file lacks: the reference reads as null.")]
    [InlineData("/Bad /A#00B /Worse /C#00D", "/Good 1", "Object 5 holds 2 names with a null character, which a name cannot contain.")]
    [InlineData("/Ref 99 0 R /Ref2 98 0 R", "/Ref 3 0 R", "Object 5 holds 2 references to objects the file lacks, which read as null.")]
    public void The_object_graph_says_what_it_counted_of_an_object_a_rebuild_redefined_since(string fault, string later, string message)
    {
        // Object 5 holds a fault and object 7, whose row leads nowhere; a later definition of 5 holds no fault. Walked without
        // the validator settling the index first, following 7 rebuilds it while 5 is being walked, and reading 5 again to
        // describe it reads the later 5, which holds no fault: the finding says what the walk counted, without where — not a
        // reference to "object 0 0", nor a crash on the name.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 5 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< " + fault + " /Info 7 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[7] = rows[6] + 600;
        file.Object(7, "<< /Title (info) >>");
        file.Object(5, "<< " + later + " >>");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var graph = ObjectGraph.Run(document, PageTreeWalk.Run(document));

        document.WasRepaired.Should().BeTrue();
        graph.MissingReferences.Concat(graph.NullCharacterNames).Should().ContainSingle().Which.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("/Ref 9 0 R", "Object 5 refers to an object whose chain of references reaches no value: the reference reads as null.")]
    [InlineData("/Ref 9 0 R /Ref2 9 0 R", "Object 5 holds 2 references whose chains of references reach no value, which read as null.")]
    public void The_object_graph_says_what_it_counted_of_references_to_a_chain_in_an_object_a_rebuild_redefined_since(string fault, string message)
    {
        // As above, object 5 referring to object 9, which names itself, and its later definition to page 3: the finding says
        // what the walk counted, without where (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 5 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< " + fault + " /Info 7 0 R >>"),
            [9] = file.Object(9, "9 0 R"),
        };
        rows[6] = file.Padding(6);
        rows[7] = rows[6] + 600;
        file.Object(7, "<< /Title (info) >>");
        file.Object(5, "<< /Ref 3 0 R >>");
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var graph = ObjectGraph.Run(document, PageTreeWalk.Run(document));

        document.WasRepaired.Should().BeTrue();
        graph.CutChains.Should().ContainSingle().Which.Message.Should().Be(message);
    }

    [Fact]
    public void The_object_graph_names_no_name_of_an_object_a_rebuild_redefined_since_as_a_sound_name()
    {
        // As above, the later definition of 5 being a name with no null character: the name it now is is not the one the walk
        // counted, and the finding says what the walk counted, without naming it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 5 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< /Bad /A#00B /Info 7 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[7] = rows[6] + 600;
        file.Object(7, "<< /Title (info) >>");
        file.Object(5, "/Good");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var graph = ObjectGraph.Run(document, PageTreeWalk.Run(document));

        document.WasRepaired.Should().BeTrue();
        graph.NullCharacterNames.Should().ContainSingle().Which.Message.Should().Be(
            "Object 5 holds a name with a null character, which a name cannot contain.");
    }

    [Theory]
    [InlineData("/Ref 99 0 R", "/Ref 3 0 R", "/Zz [99 0 R] /Zy [98 0 R]", "Object 1 holds 2 references to objects the file lacks, which read as null; the first refers to object 99 0 under /Zz[0].", "Object 5 refers to an object the file lacks: the reference reads as null.")]
    [InlineData("/Bad /A#00B", "/Good 1", "/Zz [/C#00D] /Zy [/E#00F]", "Object 1 holds 2 names with a null character, which a name cannot contain; the first is /C#00D, under /Zz[0].", "Object 5 holds a name with a null character, which a name cannot contain.")]
    public void The_object_graph_says_what_it_counted_of_a_redefined_object_after_placing_another_s_fault_in_a_container(
        string fault, string later, string catalog, string placed, string counted)
    {
        // The catalog holds a fault in an array, and a second of the same kind in another array after it; object 5 holds one
        // a rebuild then redefines away, as above. The catalog's first is placed, inside its array, and the search lets go of
        // the containers it went through: the search of the later object 5, which finds nothing, starts from none and ends
        // with its own, rather than going on into the catalog's, where it would find the second and place it in object 5.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 5 0 R " + catalog + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< " + fault + " /Info 7 0 R >>"),
        };
        rows[6] = file.Padding(6);
        rows[7] = rows[6] + 600;
        file.Object(7, "<< /Title (info) >>");
        file.Object(5, "<< " + later + " >>");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var graph = ObjectGraph.Run(document, PageTreeWalk.Run(document));

        document.WasRepaired.Should().BeTrue();
        graph.MissingReferences.Concat(graph.NullCharacterNames).Select(finding => finding.Message).Should().Equal(placed, counted);
    }

    /// <summary>The cases a property draws, from a fixed seed, so that a failure replays exactly.</summary>
    private static Config PropertySettings =>
        Config.QuickThrowOnFailure.WithMaxTest(100).WithReplay(0x5EED_1729UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    /// <summary>
    /// A file read from memory, some of whose reads starting at one offset fail with an I/O error, or one of whose reads,
    /// wherever it starts, does.
    /// </summary>
    private sealed class FailingSource(byte[] data) : PdfFileSource
    {
        private readonly PdfFileSource _inner = FromMemory(data);
        private readonly HashSet<int> _failing = [];
        private long _at = -1;
        private int _reads;
        private int _failingRead;
        private Exception? _failure;

        /// <inheritdoc/>
        public override long Length => _inner.Length;

        /// <summary>Gets how many reads were asked of the source, failed or not.</summary>
        public int Reads { get; private set; }

        /// <summary>Gets or sets what the source does as a read fails, before it throws: a caller's code inside the read.</summary>
        public Action? Failing { get; set; }

        /// <summary>Gets or sets what the source does as any read begins, failed or not: a caller's code inside the read.</summary>
        public Action? Reading { get; set; }

        /// <summary>Makes the reads starting at <paramref name="at"/> whose ordinals <paramref name="reads"/> gives, from 1, fail.</summary>
        public void Fail(long at, params int[] reads)
        {
            _at = at;
            _reads = 0;
            _failing.Clear();
            _failing.UnionWith(reads);
        }

        /// <summary>
        /// Makes the read that comes <paramref name="read"/>th from now, counted from 1, fail, wherever it starts: with
        /// <paramref name="failure"/>, or with an I/O error when none is given.
        /// </summary>
        public void FailRead(int read, Exception? failure = null)
        {
            _failingRead = Reads + read;
            _failure = failure;
        }

        /// <inheritdoc/>
        public override int Read(long offset, Span<byte> buffer)
        {
            Reading?.Invoke();
            var read = ++Reads;

            if ((offset == _at && _failing.Contains(++_reads)) || read == _failingRead)
            {
                Failing?.Invoke();
                throw read == _failingRead && _failure is not null ? _failure : new IOException("The source failed to give the bytes asked for.");
            }

            return _inner.Read(offset, buffer);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// A file whose catalog names object 7, which object stream 6 holds; 6's /Length is object 5, whose row leads to the
    /// catalog's header; its cross-reference stream's dictionary holds <paramref name="trailer"/>. Gives the file and where 5
    /// is.
    /// </summary>
    private static (byte[] Bytes, long Five) MemberWhoseLengthLeadsNowhere(string trailer = "/Root 1 0 R")
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
        };
        const string Data = "7 0 (member) ";
        rows[6] = (1, file.Object(6, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[5] = (1, 9, 0);
        rows[7] = (2, 6, 0);
        rows[8] = (1, file.Padding(8), 0);
        var five = file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.CrossReferenceStream(9, 10, rows, trailer);
        return (file.Bytes, five);
    }

    /// <summary>
    /// A file whose catalog names object 7, which object stream 6 holds, and in which a rebuild's scan for trailers meets
    /// two <c>trailer</c> keywords between objects, each before a stream whose /Length is an object running past an object guard of 200 bytes: 21,
    /// then 23. The older stream's dictionary holds <c>/Older</c>, the newer's <c>/Newer</c>, which neither the table's
    /// trailer nor the cross-reference stream's dictionary holds. A cross-reference stream indexes it as
    /// <see cref="MemberWhoseLengthLeadsNowhere"/> does, 6's /Length object 5, whose row leads to the catalog's header; or a
    /// classic table that lacks 6 and 7 and names its previous section as a reference. Either holds
    /// <paramref name="trailer"/>. Gives the file and where 21 is.
    /// </summary>
    private static (byte[] Bytes, long Older) TwoTrailersPastTheObjectGuard(bool crossReferenceStream, string trailer)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var page = file.Object(3, Page);
        const string Data = "7 0 (member) ";
        var length = crossReferenceStream ? "5 0 R" : Data.Length.ToString(CultureInfo.InvariantCulture);
        var six = file.Object(6, $"<< /Type /ObjStm /N 1 /First 4 /Length {length} >>\nstream\n{Data}\nendstream");
        var older = 0L;

        foreach (var number in (int[])[20, 22])
        {
            var own = number == 20 ? "/Older" : "/Newer";
            var dictionary = string.Create(CultureInfo.InvariantCulture, $"<< {own} true /Length {number + 1} 0 R >>\nstream\nabc\nendstream");

            file.Raw("trailer\n" + dictionary + "\n");

            var past = file.Object(number + 1, "3 % " + new string('x', 400));
            older = older == 0 ? past : older;
        }

        if (!crossReferenceStream)
        {
            file.Table(8, new Dictionary<int, long> { [1] = catalog, [2] = pages, [3] = page }, $"/Size 8 {trailer} /Prev 1 0 R");
            return (file.Bytes, older);
        }

        file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, catalog, 0),
            [2] = (1, pages, 0),
            [3] = (1, page, 0),
            [5] = (1, catalog, 0),
            [6] = (1, six, 0),
            [7] = (2, 6, 0),
        };
        file.CrossReferenceStream(9, 10, rows, trailer);
        return (file.Bytes, older);
    }

    /// <summary>
    /// A file in which a rebuild's scan for trailers meets a <c>trailer</c> keyword between objects, older than the
    /// table's own trailer and before a stream whose /Length is object 21, which
    /// runs past an object guard of 200 bytes. The stream's dictionary holds <paramref name="entry"/> too, which names
    /// object 12 and which the table's trailer lacks. The table places 21 at the pages' header, so that reading 21 sets the
    /// rebuild off while 21 is being loaded, and names the catalog. Comments pad the file, so that 21 is the only object
    /// past the guard.
    /// </summary>
    private static byte[] AStreamTrailerWhoseLengthRunsPastTheObjectGuard(string entry)
    {
        var file = new HandWrittenFile();
        var padding = "%" + new string('z', 1500) + "\n";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };
        file.Raw(padding);
        rows[12] = file.Object(12, "<< /Producer (p) >>");
        file.Raw(padding);
        file.Object(21, "7 % " + new string('y', 500));
        rows[21] = rows[2];
        file.Raw(padding);
        file.Raw($"trailer\n<< {entry} /Length 21 0 R >>\nstream\nxyz\nendstream\n");
        file.Table(22, rows, "/Size 22 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A file in which a rebuild's scan for trailers meets a <c>trailer</c> keyword between objects, older than the
    /// table's own trailer and followed by a reference to object 10, a dictionary
    /// naming object 12 as /Encrypt, which the table's trailer lacks. The table places 10 at the pages' header, so that
    /// reading 10 sets the rebuild off while 10 is being loaded, and names the catalog. Comments pad the file, so that 10 is
    /// not found near the row that misplaces it. Gives the file and where the reference starts.
    /// </summary>
    private static (byte[] Bytes, long Reference) AReferenceAfterATrailerKeyword()
    {
        var file = new HandWrittenFile();
        var padding = "%" + new string('z', 1500) + "\n";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };
        file.Raw(padding);
        rows[12] = file.Object(12, "<< /Producer (p) >>");
        file.Raw(padding);
        file.Object(10, "<< /Encrypt 12 0 R >>");
        rows[10] = rows[2];
        file.Raw(padding);
        file.Raw("trailer\n");
        var reference = file.Position;
        file.Raw("10 0 R\n");
        file.Table(13, rows, "/Size 13 /Root 1 0 R");
        return (file.Bytes, reference);
    }

    /// <summary>
    /// A file whose table lacks object stream 10, which holds 13, and places object 4 past the end of the file, so that
    /// reading 4, or the start of a validation, rebuilds the index; in which a rebuild's scan for trailers meets a
    /// <c>trailer</c> keyword between objects, followed by a reference to
    /// object 21, a dictionary holding /Info whose comment runs past an object guard of 200 bytes. Comments pad the file,
    /// so that 21 is the only object past the guard. Gives the file and where 21 is.
    /// </summary>
    private static (byte[] Bytes, long Referenced) AReferenceAfterATrailerKeywordPastTheObjectGuard()
    {
        var file = new HandWrittenFile();
        var padding = "%" + new string('z', 600) + "\n";
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = 99_999,
        };
        file.Object(4, "(four)");
        file.ObjectStream(10, [(13, "(member)")]);
        file.Raw(padding);
        var referenced = file.Object(21, "<< /Info 6 0 R % " + new string('y', 400) + "\n>>");
        file.Raw(padding);
        file.Raw("trailer\n21 0 R\n");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        return (file.Bytes, referenced);
    }

    /// <summary>
    /// A file in which a rebuild's scan for trailers meets two <c>trailer</c> keywords between objects, each before a
    /// stream's dictionary, which it parses alone, loading nothing (#171). The first dictionary names /Dup twice, and its
    /// stream's /Length is object 5, a stream whose own /Length its data does not end at; the second's /Length is object 9,
    /// whose comment runs past an object guard of 64 bytes. The table lacks 5 and 9; object 6's row leads into the catalog.
    /// </summary>
    private static byte[] AnObjectTheScanForTrailersParses()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Raw("trailer\n<< /Dup 1 /Dup 2 /Length 5 0 R >>\nstream\nabcdef\nendstream\n");
        file.Object(5, "<< /Length 2 >>\nstream\nabcdef\nendstream");
        file.Raw("trailer\n<< /Length 9 0 R >>\nstream\nabc\nendstream\n");
        file.Object(9, "3 % " + new string('x', 100));
        rows[6] = rows[1];
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A file whose object 4 is defined twice, eighty fillers apart, after the catalog, written first: an object cache of 64
    /// lets the catalog go before a rebuild's finish reads it. Object stream 8 holds 7, and its /Length is object 5, whose
    /// row leads into object 9's string. Gives the file and where the catalog is.
    /// </summary>
    private static (byte[] Bytes, long Catalog) AnObjectDefinedTwiceTheCatalogLetGoByTheCache()
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        rows[1] = (1, catalog, 0);
        file.Object(4, "(first)");

        for (var number = 100; number < 180; number++)
        {
            rows[number] = (1, file.Object(number, "(filler)"), 0);
        }

        rows[2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0);
        rows[3] = (1, file.Object(3, Page), 0);
        rows[4] = (1, file.Object(4, "(second)"), 0);
        const string Data = "7 0 (member) ";
        rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[7] = (2, 8, 0);
        rows[9] = (1, file.Padding(9), 0);
        rows[5] = (1, rows[9].Field2 + 600, 0);
        file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
        return (file.Bytes, catalog);
    }

    /// <summary>
    /// A file whose catalog names object 7, which object stream 8 holds, after object stream 6, which holds 10 and 11; 8's
    /// /Length is object 5, whose row leads to the catalog's header; <paramref name="unindexed"/> objects are written with no
    /// row, and so is object 10, after 5, when <paramref name="tenWrittenDirectly"/> says so. Gives the file and where 5 is.
    /// </summary>
    private static (byte[] Bytes, long Five) TwoObjectStreamsTheSecondOfWhichLeadsNowhere(int unindexed, bool tenWrittenDirectly = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.ObjectStream(6, [(10, "(ten)"), (11, "(eleven)")]), 0),
            [10] = (2, 6, 0),
            [11] = (2, 6, 1),
        };
        const string Data = "7 0 (member) ";
        rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[7] = (2, 8, 0);
        rows[5] = (1, 9, 0);
        rows[9] = (1, file.Padding(9), 0);
        var five = file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));

        if (tenWrittenDirectly)
        {
            file.Object(10, "(direct ten)");
        }

        for (var number = 20; number < 20 + unindexed; number++)
        {
            file.Object(number, "null");
        }

        file.CrossReferenceStream(12, 13, rows, "/Root 1 0 R");
        return (file.Bytes, five);
    }

    /// <summary>
    /// <see cref="TwoObjectStreamsTheSecondOfWhichLeadsNowhere"/>, object stream 6's /Length six bytes short of its data, which
    /// reading 6 reports, and with no object written outside the rows. Gives the file and where 5 is.
    /// </summary>
    private static (byte[] Bytes, long Five) AShortObjectStreamThenOneWhoseLengthLeadsNowhere()
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.Object(6, "<< /Type /ObjStm /N 2 /First 10 /Length 20 >>\nstream\n10 0 11 6 (ten) (eleven) \nendstream"), 0),
            [10] = (2, 6, 0),
            [11] = (2, 6, 1),
        };
        const string Data = "7 0 (member) ";
        rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[7] = (2, 8, 0);
        rows[5] = (1, 9, 0);
        rows[9] = (1, file.Padding(9), 0);
        var five = file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.CrossReferenceStream(12, 13, rows, "/Root 1 0 R");
        return (file.Bytes, five);
    }

    /// <summary>
    /// A file whose streams 4 and 6 both take their /Length from object 5, whose row leads to the catalog's header; 4's data
    /// is 10 bytes long, 6's is <paramref name="six"/>; object 7 is defined again when <paramref name="redefined"/> says so.
    /// </summary>
    private static byte[] TwoStreamsOfOneLength(string six, bool redefined = false)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\n0123456789\nendstream"),
            [6] = file.Object(6, "<< /Length 5 0 R >>\nstream\n" + six + "\nendstream"),
            [5] = 9,
        };
        rows[7] = file.Padding(7);
        file.Object(5, "10");

        if (redefined)
        {
            file.Object(7, "(seven again)");
        }

        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A file whose index of ten numbers fills as a rebuild expands object stream 6, which takes its /Length from object 5,
    /// whose row leads to the catalog's header, and then object stream 8.
    /// </summary>
    private static byte[] TwoObjectStreamsPastAFullIndex()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
        };
        const string Data = "10 0 11 4 12 8 13 12 (a) (b) (c) (d) ";
        rows[6] = file.Object(6, "<< /Type /ObjStm /N 4 /First 20 /Length 5 0 R >>\nstream\n" + Data + "\nendstream");
        rows[8] = file.ObjectStream(8, [(20, "(w)"), (21, "(x)"), (22, "(y)"), (23, "(z)")]);
        rows[7] = file.Padding(7);
        rows[5] = 9;
        file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        return file.Bytes;
    }

    [Theory]
    [InlineData("/N")]
    [InlineData("/Filter")]
    public void An_object_stream_decoded_again_after_a_rebuild_a_load_set_off_reads_what_a_rebuild_run_first_reads(string key)
    {
        // Object stream 10 holds object 11, and takes its /Length from 21, which object stream 20 holds; 20 takes its /N, or its
        // /Filter, from 11, and its /Length from 22, whose row leads nowhere and which only object stream 30 holds. Reading 11
        // decodes 10, then 20, whose /Length rebuilds the index with the three loads in flight; 20 then asks for 11, which is
        // being loaded, and reads it as null. Finished once no load is in flight, the rebuild decodes 20 before 30 gives 22,
        // and does not keep it: 21, read next, decodes 20 again, which reads 11 as the finished index serves it — as a rebuild
        // run first does —, not as the loads in flight read it, which the finish forgets (#257).
        var bytes = LoadsInFlightReadingNull(key);
        using var settled = new PdfReader().Open(bytes);
        settled.Reader.SettleIndex();
        using var document = new PdfReader().Open(bytes);

        document.GetObject(new PdfObjectId(11)).ToString().Should().Be(settled.GetObject(new PdfObjectId(11)).ToString());

        document.WasRepaired.Should().BeTrue();
        var expected = settled.GetObject(new PdfObjectId(21)).Should().BeOfType<PdfInteger>().Subject;
        document.GetObject(new PdfObjectId(21)).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(expected.Value);
    }

    [Theory]
    [InlineData("/N")]
    [InlineData("/Filter")]
    [InlineData("/Length")]
    [InlineData("/Length, with faults")]
    public void A_read_that_sets_a_rebuild_off_while_object_streams_need_each_other_reports_what_a_rebuild_run_first_reports(string key)
    {
        // Object stream 20 takes its /N, its /Filter or its /Length from 11, which object stream 10 holds, and 10 its /Length
        // from 21, which 20 holds. Reading 11 rebuilds the index while 10 and 20 are decoded — 20's /Length names 22, whose
        // row leads nowhere, or 20's own row leads nowhere —, and the loads in flight read 11 as null: they report 20
        // unreadable, or its /Length unreadable, which a rebuild run first does not. The finish withdraws what they
        // reported, and what is read after it reports what a rebuild run first reports, in the same order (#273). With
        // faults, the loads in flight also report what is reported once — a guard, a member a guard cut, a fault of the
        // syntax, of a filter, of a header, a member written as a stream —, which the finish forgets it reported.
        var bytes = key.StartsWith("/Length", StringComparison.Ordinal) ? EachOthersLength(faults: key != "/Length") : LoadsInFlightReadingNull(key);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var settled = new PdfReader(options).Open(bytes);
        settled.Reader.SettleIndex();
        using var document = new PdfReader(options).Open(bytes);

        foreach (var number in new[] { 11, 21 })
        {
            document.GetObject(new PdfObjectId(number)).ToString().Should().Be(settled.GetObject(new PdfObjectId(number)).ToString());
        }

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(settled.Diagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_member_fault_of_the_definition_a_rebuild_serves_is_reported_whatever_was_read_before(bool tooLong)
    {
        // Object stream 6 is defined twice, and member 7 of each is written as a stream, or runs past MaxObjectLength. The
        // chain places 6 at the first; 5's row leads into the catalog's header, and reading it rebuilds the index, which
        // serves the second. A member's fault is reported once for each definition of its stream, keyed by where the
        // definition's data starts: 7 read before the rebuild does not keep the served definition's fault from being said.
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var first = file.ObjectStream(6, [(7, tooLong ? "(" + new string('a', 2000) + ")" : "<< /Length 1 >> stream\nx\nendstream")]);
        file.Padding(9, 200);
        file.ObjectStream(6, [(7, tooLong ? "(" + new string('b', 2000) + ")" : "<< /Length 1 >> stream\ny\nendstream")]);
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, catalog, 0),
            [2] = (1, pages, 0),
            [5] = (1, 9, 0),
            [6] = (1, first, 0),
            [7] = (2, 6, 0),
        };
        file.CrossReferenceStream(20, 21, rows, "/Root 1 0 R");
        var options = tooLong ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } } : PdfReaderOptions.Default;
        var code = tooLong ? PdfDiagnosticCodes.LimitObject : PdfDiagnosticCodes.ObjectStreamMemberStream;
        using var rebuiltFirst = new PdfReader(options).Open(file.Bytes);
        rebuiltFirst.GetObject(new PdfObjectId(5));
        rebuiltFirst.GetObject(new PdfObjectId(7));
        var served = rebuiltFirst.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == code).Which.Position;
        using var chainOnly = new PdfReader(options).Open(file.Bytes);
        chainOnly.GetObject(new PdfObjectId(7));
        var placed = chainOnly.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == code).Which.Position;
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(7));
        document.GetObject(new PdfObjectId(5));
        document.GetObject(new PdfObjectId(7));

        placed.Should().BeGreaterThan(first);
        served.Should().BeGreaterThan(placed);
        document.Diagnostics.Where(diagnostic => diagnostic.Code == code).Select(diagnostic => diagnostic.Position).Should().Equal(placed, served);
    }

    [Fact]
    public void A_member_the_definition_a_rebuild_serves_is_placed_as_its_header_decoded_through_a_later_stream_lists_it()
    {
        // Object stream 6 is defined twice. The chain places 6 at the first, which lists 33 at index 1 while its entry says
        // 0: reading 33 before the rebuild reports the move, keyed by where that definition's data starts. The second's
        // /Filter is object 10, which object stream 30, written after it, holds. The rebuild served the second, expanded
        // before 10 was indexed, its data read as written, where 33 is listed first, and reported a second move once it was
        // read decoded; it now takes in 30 first, the stream written last (#348), and decodes the second through 10, whose
        // header lists 33 at index 1, where it places it: no move is said of the definition it serves.
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var first = file.ObjectStream(6, [(8, "(a)"), (33, "(b)")]);
        file.Padding(9, 200);
        const string Encoded = "33 20 30 20 33 33 20 32 20 35 20 36>";
        var second = file.Object(6, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 2 /First 9 /Filter 10 0 R /Length {Encoded.Length} >>\nstream\n{Encoded}\nendstream"));
        file.ObjectStream(30, [(10, "/ASCIIHexDecode")]);
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, catalog, 0),
            [2] = (1, pages, 0),
            [5] = (1, 9, 0),
            [6] = (1, first, 0),
            [33] = (2, 6, 0),
        };
        file.CrossReferenceStream(20, 34, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(33)).AsText().Should().Be("b");
        document.GetObject(new PdfObjectId(5));
        document.GetObject(new PdfObjectId(33)).AsInteger().Should().Be(6);

        document.Reader.Index.TryGet(33, out var entry).Should().BeTrue();
        entry.Should().Be(XRefEntry.Compressed(6, 1));
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCodes.ObjectStreamMemberMoved)
            .Should().ContainSingle().Which.Position.Should().BeInRange(first, second);
    }

    [Fact]
    public void A_finish_the_source_fails_reports_once_finished_again_what_a_rebuild_run_first_reports()
    {
        // Object stream 8 takes its /Length from 5, whose row leads into the catalog's header: reading 7, which 8 holds,
        // rebuilds the index while 8 is loaded. Object 10 is written directly and in object stream 6, so the finish meets it
        // again. The source fails the finish's read of 5: the read throws, the rebuild is left to the next, and what the
        // failed finish met and reported is withdrawn, so that the finish that completes reports what a rebuild run first
        // reports — the redefinition of 10 once.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.ObjectStream(6, [(10, "(ten)"), (11, "(eleven)")]), 0),
            [10] = (2, 6, 0),
            [11] = (2, 6, 1),
        };
        const string Data = "7 0 (member) ";
        rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[7] = (2, 8, 0);
        rows[5] = (1, 9, 0);
        rows[9] = (1, file.Padding(9), 0);
        var five = file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.Object(10, "(direct ten)");
        file.CrossReferenceStream(12, 13, rows, "/Root 1 0 R");
        using var settled = new PdfReader().Open(file.Bytes);
        settled.Reader.SettleIndex();
        settled.GetObject(new PdfObjectId(7));
        using var source = new FailingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        source.Fail(five, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("member");

        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(settled.Diagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void A_report_made_between_a_finish_the_source_fails_and_the_next_stays()
    {
        // The file above, with stream 14, whose ASCIIHex data lacks its end marker. The source fails the finish, and the
        // caller then decodes 14, which reports the missing marker: what the loads in flight reported was withdrawn once,
        // as the failed finish began, and the finish that completes leaves what was reported since in place.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.ObjectStream(6, [(10, "(ten)"), (11, "(eleven)")]), 0),
            [10] = (2, 6, 0),
            [11] = (2, 6, 1),
        };
        const string Data = "7 0 (member) ";
        rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
        rows[7] = (2, 8, 0);
        rows[5] = (1, 9, 0);
        rows[9] = (1, file.Padding(9), 0);
        var five = file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
        file.Object(10, "(direct ten)");
        rows[14] = (1, file.Object(14, "<< /Filter /ASCIIHexDecode /Length 6 >>\nstream\n414243\nendstream"), 0);
        file.CrossReferenceStream(15, 16, rows, "/Root 1 0 R");
        using var source = new FailingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var hex = document.GetObject(new PdfObjectId(14)).Should().BeOfType<PdfStream>().Subject;
        source.Fail(five, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        hex.Decode().ToArray().Should().Equal((byte)'A', (byte)'B', (byte)'C');
        var decoding = document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.FilterFailed).Subject;
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("member");

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.FilterFailed).Which.Should().Be(decoding);
    }

    [Fact]
    public void Finishing_a_rebuild_a_load_set_off_copies_what_was_reported_once()
    {
        // Members 100 on of object stream 6 are each placed at index 0, and each read reports its move; or each at its own
        // index, and none does. Object 7's stream takes its /Length from 5, whose row leads into the catalog's header:
        // reading 7 sets a rebuild off while 8 loads, finished as the read ends. What that read allocates grows with the
        // members by the rebuild's own work, about 93 bytes a member, and with the moves reported by one copy of what was
        // reported, taken as the rebuild was left, which marks its finish too: about 104 bytes a move, where a second
        // copy, for the finish, took as much again (#273).
        var moves = Slope(moved: true);
        var rebuild = Slope(moved: false);

        (moves - rebuild).Should().BeLessThan(156, "the reports are copied once, not twice ({0} bytes a move, {1} a member without)", moves, rebuild);

        static double Slope(bool moved) => (Finishing(40_000, moved) - Finishing(10_000, moved)) / 30_000.0;

        static long Finishing(int members, bool moved)
        {
            var file = new HandWrittenFile(version: "1.5");
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
            {
                [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
                [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            };
            var packed = new (int Number, string Body)[members];

            for (var member = 0; member < members; member++)
            {
                packed[member] = (100 + member, "1");
                rows[100 + member] = (2, 6, moved ? 0 : member);
            }

            rows[6] = (1, file.ObjectStream(6, packed), 0);
            const string Data = "7 0 (member) ";
            rows[8] = (1, file.Object(8, "<< /Type /ObjStm /N 1 /First 4 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0);
            rows[7] = (2, 8, 0);
            rows[5] = (1, 9, 0);
            file.Object(5, Data.Length.ToString(CultureInfo.InvariantCulture));
            file.CrossReferenceStream(99, 100 + members, rows, "/Root 1 0 R");
            var bytes = file.Bytes;

            var allocated = Allocations.Least(
                () =>
                {
                    var document = new PdfReader().Open(bytes);

                    for (var member = 0; member < members; member++)
                    {
                        document.GetObject(new PdfObjectId(100 + member));
                    }

                    return document;
                },
                document => document.GetObject(new PdfObjectId(7)),
                out var opened,
                out var seven);

            using (opened)
            {
                seven.AsText().Should().Be("member");
                opened.WasRepaired.Should().BeTrue();
            }

            return allocated;
        }
    }

    [Fact]
    public void A_finish_the_source_fails_after_it_reported_withdraws_what_it_reported()
    {
        // Object 4 is defined twice; the catalog, written first, is let go by the object cache of 64 before the finish reads
        // it. Reading 7 rebuilds the index while object stream 8 is loaded, its /Length 5 leading nowhere. The finish
        // reports 4's redefinition, then fails to read the catalog: what it reported is withdrawn, and the finish that
        // completes reports it once, as a rebuild run first does.
        var (bytes, catalog) = AnObjectDefinedTwiceTheCatalogLetGoByTheCache();
        var options = PdfReaderOptions.Default with { ObjectCacheCapacity = 64 };
        using var settled = new PdfReader(options).Open(bytes);
        settled.Reader.SettleIndex();
        settled.GetObject(new PdfObjectId(7));
        using var source = new FailingSource(bytes);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        source.Fail(catalog, 2);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<IOException>();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("member");

        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(settled.Diagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    [Theory]
    [InlineData("a read", 2)]
    [InlineData("a validation", 1)]
    public void A_finish_the_source_fails_withdraws_the_scan_s_reports_unless_a_read_s_loads_waited_for_it(string setOff, int failing)
    {
        // The index has room for thirteen numbers, which the scan fills with six objects written outside it, and reports so.
        // Object stream 8 takes its /Length from 5, whose row leads into the catalog's header: reading 7, which 8 holds, sets
        // the rebuild off while 8 is loaded, and the loads in flight wait for its finish; the start of a validation sets it off
        // with no load in flight, and finishes it at once. Object 10 is written directly and in object stream 6, which the
        // finish reports once it has expanded the object streams. The source fails the finish's read of 5, before that. A
        // finish the read's loads waited for withdraws what was reported since the scan ended, and is run again from the
        // copy of the scan's index they kept: the scan's report stands, and is not made again. A finish run at once
        // withdraws what was reported since the scan began, and the rebuild is run again from its scan. What the rebuild
        // reported as it began stays either way; and what comes next reports what a rebuild run whole reports (#167).
        var (bytes, five) = TwoObjectStreamsTheSecondOfWhichLeadsNowhere(unindexed: 6, tenWrittenDirectly: true);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 13 } };
        using var whole = new PdfReader(options).Open(bytes);
        SetOff(whole);
        using var source = new FailingSource(bytes);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        source.Fail(five, failing);

        FluentActions.Invoking(() => SetOff(document)).Should().Throw<IOException>();
        var waiting = document.Diagnostics.Select(diagnostic => diagnostic.Code).ToList();
        SetOff(document);

        whole.Diagnostics.Select(diagnostic => diagnostic.Code).Should().StartWith(
            [PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.LimitIndexEntries, PdfDiagnosticCodes.ObjectRedefined]);
        waiting.Should().Equal(setOff == "a read"
            ? [PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.LimitIndexEntries]
            : [PdfDiagnosticCodes.XRefRebuilt]);
        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(whole.Diagnostics.Select(diagnostic => diagnostic.ToString()));

        void SetOff(PdfDocument opened)
        {
            if (setOff == "a read")
            {
                _ = opened.GetObject(new PdfObjectId(7));
            }
            else
            {
                _ = new PdfValidator().Validate(opened);
            }
        }
    }

    [Fact]
    public void A_rebuild_whose_scan_for_trailers_meets_a_length_chain_past_the_depth_the_reader_follows_reports_the_depth_once()
    {
        // Streams 100 to 249 each take their /Length from the next, and 101's row leads nowhere: reading 100 rebuilds the
        // index with 100 and 101 in flight. A trailer keyword after stream 150 introduces a dictionary whose /Length is 151:
        // the scan for trailers parses that dictionary alone, and loads nothing of its /Length's chain, which reaches past the
        // depth the reader follows (#171). The finish reads each object again from the finished index, 100 among them, which nests that deep:
        // the depth is reported once (#167).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 100; number < 250; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {number + 1} 0 R >>\nstream\nx\nendstream"));

            if (number == 150)
            {
                file.Raw("trailer\n<< /Length 151 0 R >>\nstream\nx\nendstream\n");
            }
        }

        rows[250] = file.Object(250, "1");
        rows[9] = file.Padding(9);
        rows[101] = rows[9] + 600;
        file.Table(251, rows, "/Size 251 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(100)).Should().BeOfType<PdfStream>();

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitNestedLoads);
    }

    [Fact]
    public void A_read_that_sets_a_rebuild_off_and_nests_too_deep_reports_what_a_rebuild_run_first_reports()
    {
        // Streams 100 to 169 each take their /Length from the next, and 101's row leads nowhere: reading 100 rebuilds the
        // index with 100 and 101 in flight, and the loads in flight reach past the depth the reader follows. The finish
        // withdraws that report and forgets it made it, so that reading 100 again reports it again, as a rebuild run first
        // does (#273): withdrawn but still taken as made, the report would be lost. The report read in flight and the one
        // read again are alike, so the test holds that the report is made again, not that it was withdrawn.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 100; number < 170; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {number + 1} 0 R >>\nstream\nx\nendstream"));
        }

        rows[170] = file.Object(170, "1");
        rows[9] = file.Padding(9);
        rows[101] = rows[9] + 600;
        file.Table(171, rows, "/Size 171 /Root 1 0 R");
        using var settled = new PdfReader().Open(file.Bytes);
        settled.Reader.SettleIndex();
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(100)).ToString().Should().Be(settled.GetObject(new PdfObjectId(100)).ToString());

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitNestedLoads);
        document.Diagnostics.Select(diagnostic => diagnostic.ToString())
            .Should().Equal(settled.Diagnostics.Select(diagnostic => diagnostic.ToString()));
    }

    [Fact]
    public void What_a_caller_s_source_loads_while_a_rebuild_scans_the_file_is_reported_once_however_often_it_is_read_again()
    {
        // Stream 100 takes its /Length from 101, whose row leads nowhere: reading 100 rebuilds the index with both in flight.
        // At the first read once the scan has indexed the file's headers, the caller's own source loads stream 5, whose
        // /Length is wrong, string 6, longer than MaxObjectLength, and stream 200, which a chain of /Length loads leads
        // deeper than the reader follows: each load reads through the index the scan made, as the loads in flight do, and
        // reports what it finds. What is reported while the scan runs is kept through the rebuild's finish, as what the scan
        // itself reports is, and taken as reported (#167): read again by the finish and after it, none of the three is
        // reported again.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "<< /Length 3 >>\nstream\nx\nendstream"),
            [6] = file.Object(6, "(" + new string('x', 2000) + ")"),
            [100] = file.Object(100, "<< /Length 101 0 R >>\nstream\nx\nendstream"),
        };

        file.Object(101, "1");

        for (var number = 200; number < 270; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {number + 1} 0 R >>\nstream\nx\nendstream"));
        }

        rows[270] = file.Object(270, "1");
        rows[9] = file.Padding(9, 600);
        rows[101] = rows[9] + 300;
        file.Table(271, rows, "/Size 271 /Root 1 0 R");
        using var source = new FailingSource(file.Bytes);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var loaded = false;
        source.Reading = () =>
        {
            if (!loaded && document.WasRepaired && document.Reader.Index.TryGet(200, out _))
            {
                loaded = true;
                _ = document.GetObject(new PdfObjectId(5));
                _ = document.GetObject(new PdfObjectId(6));
                _ = document.GetObject(new PdfObjectId(200));
            }
        };

        document.GetObject(new PdfObjectId(100)).Should().BeOfType<PdfStream>();
        source.Reading = null;
        var afterRead = document.Diagnostics.Select(diagnostic => diagnostic.ToString()).ToList();
        _ = document.GetObject(new PdfObjectId(5));
        _ = document.GetObject(new PdfObjectId(6));
        _ = document.GetObject(new PdfObjectId(200));

        loaded.Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        afterRead.Should().OnlyHaveUniqueItems();
        afterRead.Should().ContainSingle(entry => entry.Contains("The stream declared 3 bytes", StringComparison.Ordinal));
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitObject)
            .Which.Position.Should().Be(rows[6]);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitNestedLoads);
        document.Diagnostics.Select(diagnostic => diagnostic.ToString()).Should().Equal(afterRead);
    }

    [Theory]
    [InlineData(false, 8192)]
    [InlineData(false, 64)]
    [InlineData(true, 8192)]
    [InlineData(true, 64)]
    public void An_object_stream_read_where_the_chain_places_it_notes_nothing_of_a_definition_the_reader_no_longer_serves(
        bool servedLacksEndObj, int cache)
    {
        // The shape of #255: the chain's index places object stream 6, holding 7, before a padding object; a second object
        // stream 6 follows, holding another 7. Object 5's row leads into the catalog's header, so the validator rebuilds
        // the index first, which serves the later 6. One of the two lacks its endobj. The walk of the object streams'
        // dependencies reads the chain's 6 where the chain places it, and the probe reads its header there: neither notes
        // anything of number 6, which the reader serves from the later definition. Only the definition the reader serves is
        // judged, whatever the cache let go between three validations: an object cache of 8,192 keeps the served 6, so a
        // note of the chain's would stand; one of 64 lets it go and reads it again, which the validations must survive.
        const string Lacking = "6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 13 >>\nstream\n7 0 (chain)\nendstream\n(stray)\nendobj\n";
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Foo 6 0 R /Bar 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [6] = (1, file.Position, 0),
            [7] = (2, 6, 0),
            [5] = (1, 9, 0),
        };

        long served;

        if (servedLacksEndObj)
        {
            file.ObjectStream(6, [(7, "(chain)")]);
            rows[8] = (1, file.Padding(8), 0);
            served = file.Position;
            file.Raw(Lacking.Replace("(chain)", "(later)", StringComparison.Ordinal));
        }
        else
        {
            file.Raw(Lacking);
            rows[8] = (1, file.Padding(8), 0);
            served = file.ObjectStream(6, [(7, "(later)")]);
        }

        for (var number = 100; number < 300; number++)
        {
            rows[number] = (1, file.Object(number, "(filler)"), 0);
        }

        file.CrossReferenceStream(9, 300, rows, "/Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = cache }).Open(file.Bytes);

        for (var validation = 0; validation < 3; validation++)
        {
            var findings = new PdfValidator().Validate(document).Findings
                .Where(finding => finding.RuleId == PdfValidationRuleIds.ObjectEndObjMissing).ToList();

            document.GetObject(new PdfObjectId(7)).AsText().Should().Be("later");

            if (servedLacksEndObj)
            {
                findings.Should().ContainSingle().Which.Location.Position.Should().Be(served);
            }
            else
            {
                findings.Should().BeEmpty("the chain's 6, which lacks its endobj, is no definition the reader serves");
            }

            for (var number = 100; number < 300; number++)
            {
                document.GetObject(new PdfObjectId(number));
            }
        }
    }

    [Fact]
    public void An_object_stream_the_chain_places_where_the_rebuilt_index_has_no_room_notes_nothing_of_its_number()
    {
        // The chain places object stream 6, holding 7, after forty objects it does not list; 6 lacks its endobj. Object 5's
        // row leads into the catalog's header, so the validator rebuilds the index, which has room for 20 numbers only: it
        // fills before it reaches 6, and serves no 6 at all. The walk of the object streams' dependencies and the probe read
        // 6 where the chain places it: neither notes anything of number 6, which the reader serves from nowhere (#255).
        const string Lacking = "6 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 13 >>\nstream\n7 0 (chain)\nendstream\n(stray)\nendobj\n";
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Foo 6 0 R /Bar 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [7] = (2, 6, 0),
            [5] = (1, 9, 0),
        };

        for (var number = 100; number < 140; number++)
        {
            file.Object(number, "(filler)");
        }

        rows[6] = (1, file.Position, 0);
        file.Raw(Lacking);
        file.CrossReferenceStream(9, 10, rows, "/Root 1 0 R");
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 20 } }).Open(file.Bytes);

        for (var validation = 0; validation < 3; validation++)
        {
            new PdfValidator().Validate(document).Findings
                .Where(finding => finding.RuleId == PdfValidationRuleIds.ObjectEndObjMissing)
                .Should().BeEmpty("the chain's 6, which lacks its endobj, is no definition the reader serves");
        }

        document.Reader.Index.TryGet(6, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("length")]
    [InlineData("cut")]
    public void An_object_stream_read_where_the_chain_places_it_notes_no_fault_of_a_definition_the_reader_no_longer_serves(string fault)
    {
        // The chain's 6 declares a /Length longer than its data, or runs past MaxObjectLength; a later sound 6, which the
        // rebuild serves, holds 7 too. The walk and the probe read the chain's 6 where the chain places it: the length they
        // find wrong, or the cut, is noted of no number, as an endobj missing is not (#255).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Foo 6 0 R /Bar 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [7] = (2, 6, 0),
            [5] = (1, 9, 0),
            [6] = (1, file.Position, 0),
        };
        var pad = fault == "cut" ? "/Pad [" + string.Concat(Enumerable.Repeat("0 ", 3000)) + "] " : string.Empty;
        file.Raw($"6 0 obj\n<< /Type /ObjStm /N 1 /First 4 {pad}/Length {(fault == "length" ? 13 : 11)} >>\nstream\n7 0 (chain)\nendstream\nendobj\n");
        rows[8] = (1, file.Padding(8), 0);
        file.ObjectStream(6, [(7, "(later)")]);

        for (var number = 100; number < 300; number++)
        {
            rows[number] = (1, file.Object(number, "(filler)"), 0);
        }

        file.CrossReferenceStream(9, 300, rows, "/Root 1 0 R");
        var options = fault == "cut" ? PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = 2048 } } : PdfReaderOptions.Default;
        using var document = new PdfReader(options).Open(file.Bytes);

        for (var validation = 0; validation < 3; validation++)
        {
            new PdfValidator().Validate(document);

            document.GetObject(new PdfObjectId(7)).AsText().Should().Be("later");
            document.Reader.TryGetStreamLengthFault(6, out _).Should().BeFalse();
            document.Reader.IsCutAtLimit(6).Should().BeFalse();
        }
    }

    /// <summary>
    /// Writes the shape of #257: object streams 10 and 20 each need an object the other holds, 20 through
    /// <paramref name="key"/>, and 20's <c>/Length</c> names object 22, whose row leads nowhere and which only object stream
    /// 30, written after 20, holds.
    /// </summary>
    private static byte[] LoadsInFlightReadingNull(string key)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var ten = "11 0 " + (key == "/N" ? "1" : "/ASCIIHexDecode") + " ";
        rows[10] = (1, file.Object(10, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 5 /Length 21 0 R >>\nstream\n{ten}\nendstream")), 0);
        rows[11] = (2, 10, 0);
        var twenty = string.Create(CultureInfo.InvariantCulture, $"21 0 {ten.Length} ");
        var (entries, data) = key == "/N"
            ? ("/N 11 0 R /First 5", twenty)
            : ("/N 1 /First 5 /Filter 11 0 R", Convert.ToHexString(Encoding.ASCII.GetBytes(twenty)) + ">");
        rows[20] = (1, file.Object(20, $"<< /Type /ObjStm {entries} /Length 22 0 R >>\nstream\n{data}\nendstream"), 0);
        rows[21] = (2, 20, 0);
        rows[30] = (1, file.ObjectStream(30, [(22, data.Length.ToString(CultureInfo.InvariantCulture))]), 0);
        rows[9] = (1, file.Padding(9), 0);
        rows[22] = (1, rows[9].Field2 + 600, 0);
        file.CrossReferenceStream(40, 41, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes object streams 10 and 20, each of whose <c>/Length</c> is an object the other holds — 10's is 21, 20's is
    /// 11 —, and whose row of 20 leads nowhere. With <paramref name="faults"/>, 10 takes its filters from 12, which runs
    /// past 4 KB, its hexadecimal data holds a byte that encodes nothing, and member 11 decodes past 4 KB; 20 gives /Type
    /// twice, its header lists 1 of its 2 objects, and member 21 is written as a stream.
    /// </summary>
    private static byte[] EachOthersLength(bool faults)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        if (faults)
        {
            var ten = Convert.ToHexString(Compress(Encoding.ASCII.GetBytes("11 0 [" + string.Concat(Enumerable.Repeat("0 ", 2100)) + "]")));
            ten = ten[..8] + "G" + ten[8..] + ">";
            rows[12] = (1, file.Object(12, "[/ASCIIHexDecode /FlateDecode]" + new string(' ', 5000)), 0);
            rows[10] = (1, file.Object(10, $"<< /Type /ObjStm /N 1 /First 5 /Filter 12 0 R /Length 21 0 R >>\nstream\n{ten}\nendstream"), 0);
            rows[9] = (1, file.Padding(9), 0);
            file.Object(20, "<< /Type /ObjStm /Type /ObjStm /N 2 /First 5 /Length 11 0 R >>\nstream\n21 0 << /Length 1 >>\nstream\nx\nendstream\nendstream");
        }
        else
        {
            rows[10] = (1, file.Object(10, "<< /Type /ObjStm /N 1 /First 5 /Length 21 0 R >>\nstream\n11 0 6\nendstream"), 0);
            rows[9] = (1, file.Padding(9), 0);
            file.Object(20, "<< /Type /ObjStm /N 1 /First 5 /Length 11 0 R >>\nstream\n21 0 6\nendstream");
        }

        rows[11] = (2, 10, 0);
        rows[20] = (1, rows[9].Field2 + 600, 0);
        rows[21] = (2, 20, 0);
        file.CrossReferenceStream(40, 41, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>Compresses <paramref name="data"/> as <c>/FlateDecode</c> decodes it.</summary>
    private static byte[] Compress(byte[] data)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return compressed.ToArray();
    }

    /// <summary>Validates <paramref name="document"/> as many times as asked, checks each finds what the first did, and disposes it.</summary>
    private static List<string> Findings(PdfDocument document, int validations)
    {
        using (document)
        {
            var first = new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()).ToList();

            for (var count = 1; count < validations; count++)
            {
                new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString()).Should().Equal(first);
            }

            return first;
        }
    }

    [Fact]
    public void A_stream_read_again_after_a_rebuild_changed_its_length_ends_as_one_read_after_the_rebuild_does()
    {
        // Object 4 lost its endstream, its endobj after its 10 bytes; its /Length, object 5, gives 10 where the table places
        // it, and 3 where a second definition, which only a rebuild finds, gives it. Read before the rebuild, then after it,
        // object 4 was served 3 bytes, taken as the length its endobj follows — what was read of the endobj after the first
        // length was kept with the search. Read again, it ends as it does when first read after the rebuild: where its
        // object's endobj ends it, after 10 bytes (#174).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = file.Position;
        file.Raw("4 0 obj\n<< /Length 5 0 R >>\nstream\nABCDEFGHIJ\nendobj\n");
        rows[5] = file.Object(5, "10");
        rows[7] = file.Padding(7, 2000);
        file.Object(6, "(six)");
        file.Object(5, "3");
        rows[6] = rows[1] + 1;
        file.Table(8, rows, "/Size 8 /Root 1 0 R");

        using var before = new PdfReader().Open(file.Bytes);
        before.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("ABCDEFGHIJ"u8.ToArray());
        before.GetObject(new PdfObjectId(6));
        before.WasRepaired.Should().BeTrue();
        var again = before.GetObject(new PdfObjectId(4)).AsStream().Required();

        using var after = new PdfReader().Open(file.Bytes);
        after.GetObject(new PdfObjectId(6));
        var first = after.GetObject(new PdfObjectId(4)).AsStream().Required();

        first.GetRawBytes().ToArray().Should().Equal("ABCDEFGHIJ"u8.ToArray());
        again.GetRawBytes().ToArray().Should().Equal("ABCDEFGHIJ"u8.ToArray());
        before.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Taken.Should().Be(10);
    }
}
