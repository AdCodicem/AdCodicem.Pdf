using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

public class DocumentReaderTests
{
    [Fact]
    public void Opens_a_document_indexed_by_a_classic_table()
    {
        using var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1));

        document.Version.Should().Be(PdfVersion.Pdf17);
        document.WasRepaired.Should().BeFalse();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Theory]
    [InlineData("%PDF-1.7", "1.7")]
    [InlineData("%PDF-2.0", "2.0")]
    [InlineData("%PDF-1.8", "1.8")]
    [InlineData("%PDF-1.4 ", "1.4")]
    [InlineData("%PDF-1.4\r", "1.4")]
    [InlineData("%PDF-1.4\t", "1.4")]
    [InlineData("%PDF-1.4%comment", "1.4")]
    [InlineData("%XYZ-1.7", null)]
    [InlineData("%PDF-x", null)]
    [InlineData("%PDF-", null)]
    [InlineData("%PDF- 1.7", null)]
    [InlineData("%PDF-1.4.5.6", null)]
    [InlineData("%PDF-1.99999999", null)]
    [InlineData("%PDF-1.7abc", null)]
    [InlineData("%PDF-2.0x", null)]
    [InlineData("%PDF-14", null)]
    [InlineData("%PDF-1.", null)]
    [InlineData("%PDF-.5", null)]
    [InlineData("%PDF-01.4", null)]
    public void The_version_is_the_header_s_when_it_names_one_digit_a_period_and_one_digit(string header, string? version)
    {
        using var document = new PdfReader().Open(PdfTemplate.SoundWith("%PDF-1.7", header));

        (document.Version?.Value).Should().Be(version);
        document.Catalog.Should().NotBeNull("the header names a version or not; the file reads all the same");
    }

    [Fact]
    public void A_version_the_header_search_cuts_is_none()
    {
        // The header's search ends at the 4,096th byte, right after "1.7": what follows it there is not known.
        var file = Encoding.Latin1.GetBytes(new string('%', 4087) + "\n").Concat(PdfTemplate.Build(PdfTemplate.Sound)).ToArray();

        using var document = new PdfReader().Open(file);

        document.Version.Should().BeNull();
        document.Reader.Structure.HeaderVersion.Should().Be("1.7");
        document.Catalog.Should().NotBeNull();
    }

    [Fact]
    public void A_version_the_end_of_the_file_ends_is_one()
    {
        // The header is the file's last bytes: the end of the file ends its version, as white space would.
        var body = PdfTemplate.Build(PdfTemplate.Sound)[9..];
        var file = body.Concat(Encoding.Latin1.GetBytes("%PDF-1.7")).ToArray();

        using var document = new PdfReader().Open(file);

        document.Version.Should().Be(PdfVersion.Pdf17);
        document.Reader.Structure.HeaderVersionCut.Should().BeFalse();
    }

    [Fact]
    public void A_version_that_ends_where_the_header_search_and_the_file_both_end_is_one()
    {
        // 4,096 bytes in all: the version's last digit is the file's last byte and the search window's.
        var body = PdfTemplate.Build(PdfTemplate.Sound)[9..];
        var file = body.Concat(Encoding.Latin1.GetBytes("\n" + new string('%', 4096 - body.Length - 9) + "%PDF-1.7")).ToArray();
        file.Length.Should().Be(4096);

        using var document = new PdfReader().Open(file);

        document.Version.Should().Be(PdfVersion.Pdf17);
    }

    [Theory]
    [InlineData(9, "/1.7", "1.7")]
    [InlineData(9, "(1.7)", "1.4")]
    [InlineData(8, "/1.7", "1.4")]
    public void A_catalog_s_version_written_as_a_reference_is_read_as_the_document_opens(int named, string value, string version)
    {
        var file = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Version {named} 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(9, value)
            .BuildClassic(rootNumber: 1);
        "%PDF-1.4"u8.CopyTo(file);

        using var document = new PdfReader().Open(file);

        (document.Version?.Value).Should().Be(version);
    }

    [Fact]
    public void Without_a_catalog_the_version_is_the_header_s()
    {
        var file = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /Version /1.7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildClassic(rootNumber: 1);
        "%PDF-1.4"u8.CopyTo(file);

        using var document = new PdfReader().Open(file);

        document.Catalog.Should().BeNull("no object is the catalog /Root names");
        document.Version.Should().Be(PdfVersion.Pdf14);
    }

    [Theory]
    [InlineData("%PDF-1.4", "/Version /1.7", "1.7")]
    [InlineData("%PDF-1.3", "/Version /1.6", "1.6")]
    [InlineData("%PDF-1.4", "/Version /2.0", "2.0")]
    [InlineData("%PDF-1.4", "/Version /1.8", "1.8")]
    [InlineData("%PDF-1.7", "/Version /1.4", "1.7")]
    [InlineData("%PDF-1.7", "/Version /1.7", "1.7")]
    [InlineData("%PDF-1.4", "/Version (1.7)", "1.4")]
    [InlineData("%PDF-1.4", "/Version /1.7.1", "1.4")]
    [InlineData("%PDF-1.4", "/Version /17", "1.4")]
    [InlineData("%PDF-1.4", "/Version 1.7", "1.4")]
    [InlineData("%PDF-x", "/Version /1.7", null)]
    [InlineData("%XYZ-1.7", "/Version /1.7", null)]
    public void The_version_is_the_catalog_s_when_it_is_written_as_one_and_later_than_the_header_s(
        string header, string catalog, string? version)
    {
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("%PDF-1.7", header, StringComparison.Ordinal)
            .Replace("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Catalog /Pages 2 0 R " + catalog + " >>", StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        (document.Version?.Value).Should().Be(version);
    }

    [Fact]
    public void Opens_a_document_indexed_by_a_cross_reference_stream()
    {
        using var document = new PdfReader().Open(SampleDocument().BuildWithXRefStream(rootNumber: 1));

        document.WasRepaired.Should().BeFalse();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void Reads_objects_packed_into_an_object_stream()
    {
        var bytes = SampleDocument().BuildWithXRefStream(rootNumber: 1, compressedObjects: [1, 2, 3]);

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeFalse();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        Page(document).GetArray(PdfName.MediaBox).Required().Count.Should().Be(4);
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void Finds_objects_whose_recorded_offsets_are_wrong()
    {
        var bytes = SampleDocument().BuildClassic(rootNumber: 1, offsetError: 3);

        using var document = new PdfReader().Open(bytes);

        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
        document.Diagnostics.Contains(PdfDiagnosticCode.XRefOffsetAdjusted).Should().BeTrue();
    }

    [Theory]
    [InlineData("sv-SE")]
    [InlineData("fa-IR")]
    public void Writes_the_distance_to_an_object_found_before_its_entry_the_same_whatever_the_culture(string name)
    {
        // Every entry points 3 bytes past its object: the report says the object lies before it in words, where it once
        // wrote a minus sign, which Swedish writes as U+2212 and Persian as U+200E U+2212 (#241).
        var bytes = SampleDocument().BuildClassic(rootNumber: 1, offsetError: 3);
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            using var document = new PdfReader().Open(bytes);
            _ = PageContent(document);

            document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.XRefOffsetAdjusted).Should().NotBeEmpty()
                .And.OnlyContain(entry => entry.Message.EndsWith(" was found 3 bytes before where the index said.", StringComparison.Ordinal));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData(1, "1 byte before")]
    [InlineData(3, "3 bytes before")]
    [InlineData(-2, "2 bytes after")]
    [InlineData(-3, "3 bytes after")]
    public void Says_which_way_and_how_far_from_its_entry_each_object_was_found(int offsetError, string found)
    {
        // Every entry points past its object, or before it — one byte before is the end-of-line its header follows,
        // which is read as it stands —: each report says the way in words, and a count of one in the singular (#241).
        using var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1, offsetError: offsetError));
        _ = PageContent(document);

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.XRefOffsetAdjusted).Select(entry => entry.Message)
            .Should().BeEquivalentTo(Enumerable.Range(1, 4).Select(number => $"Object {number} was found {found} where the index said."));
    }

    [Theory]
    [InlineData(100, 500, true)]
    [InlineData(100, 600, false)]
    [InlineData(400, 500, true)]
    [InlineData(400, 505, true)]
    [InlineData(400, 506, false)]
    [InlineData(400, 600, false)]
    [InlineData(513, 505, true)]
    [InlineData(513, 506, false)]
    [InlineData(1400, 500, true)]
    [InlineData(1400, 505, true)]
    [InlineData(1400, 506, false)]
    [InlineData(1400, 600, false)]
    public void An_object_is_found_near_its_entry_only_where_its_header_ends_within_512_bytes_after_it_however_near_the_file_s_start(
        long row, long distance, bool nearby)
    {
        // The page's entry gives an offset before its header, "3 0 obj", in the file's first 512 bytes or past them. The search
        // near the entry finds the header where it lies whole within 512 bytes of the offset, its obj keyword ending 512 bytes
        // after it at most; otherwise the index is rebuilt, which finds it. A window clamped at the file's start once reached up
        // to 1,024 bytes past the offset: one shift was found near the start, and rebuilt past it (#197). An entry 513 bytes in
        // has the window start on the file's second byte, the byte read before it the file's first: it reaches as far.
        using var document = new PdfReader().Open(NearbyFiles.PageNamedAt(row, row + distance));

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>().Which.IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().Be(!nearby);
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(nearby ? PdfDiagnosticCode.XRefOffsetAdjusted : PdfDiagnosticCode.XRefRebuilt);

        if (nearby)
        {
            report.Message.Should().Be($"Object 3 was found {distance} bytes after where the index said.");
        }
    }

    [Theory]
    [InlineData(-500, 500, false)]
    [InlineData(-500, 600, false)]
    [InlineData(-511, 500, false)]
    [InlineData(-511, 600, false)]
    [InlineData(-1, 500, true)]
    [InlineData(-1, 504, true)]
    [InlineData(-1, 505, false)]
    [InlineData(-1, 600, false)]
    [InlineData(-9, 490, true)]
    [InlineData(-9, 500, false)]
    public void An_object_whose_entry_lies_before_the_file_s_start_is_found_near_it_only_where_its_header_ends_within_512_bytes_after_it(
        long row, long at, bool nearby)
    {
        // The page's entry gives a negative offset, and its header, "3 0 obj", starts at 490 to 600 bytes into the file: the
        // search near the entry finds it where its obj keyword ends 512 bytes after the offset at most, as for any other entry,
        // and the index is otherwise rebuilt. A window clamped at the file's start once reached 1,024 bytes into the file
        // whatever the offset, so that an entry of -500 found an object 1,323 bytes after it (#197).
        using var document = new PdfReader().Open(NearbyFiles.PageNamedAt(row, at));

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>().Which.IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().Be(!nearby);
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(
            PdfDiagnosticCode.XRefEntryOutOfRange, nearby ? PdfDiagnosticCode.XRefOffsetAdjusted : PdfDiagnosticCode.XRefRebuilt);

        if (nearby)
        {
            document.Diagnostics[1].Message.Should().Be($"Object 3 was found {at - row} bytes after where the index said.");
        }
    }

    [Theory]
    [InlineData(4, 512, "near", true)]
    [InlineData(4, 513, "near", false)]
    [InlineData(14, 513, "four", false)]
    public void An_object_is_found_near_its_entry_only_where_its_header_starts_within_512_bytes_before_it_whatever_number_the_window_s_start_cuts(
        int number, long before, string served, bool nearby)
    {
        // Object 4's entry gives an offset 512 or 513 bytes past the header of object 4, or 513 bytes past object 14's, whose 4
        // the window the search reads near the entry starts on. The search reads the byte before its window too: a header counts
        // only where its number's first digit lies within the window, and object 14's body, which was served as object 4's with
        // a warning, is not taken for it (#197). Otherwise the index is rebuilt, which finds object 4 where it is.
        const long At = 805;
        using var document = new PdfReader().Open(NearbyFiles.HeaderNear(number, At, At + before));

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(served);
        document.WasRepaired.Should().Be(!nearby);
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(nearby ? PdfDiagnosticCode.XRefOffsetAdjusted : PdfDiagnosticCode.XRefRebuilt);

        if (nearby)
        {
            report.Message.Should().Be("Object 4 was found 512 bytes before where the index said.");
        }
    }

    [Fact]
    public void A_window_that_starts_on_the_file_s_second_byte_reads_its_first_too_and_takes_no_number_it_cuts_for_a_header()
    {
        // The file starts with "14 0 obj", before its header, and object 4's entry gives the offset of the byte 513 bytes into
        // the file: the window the search reads near it starts on the 4 of 14, the file's second byte. It reads the first byte
        // too, as every window that does not start the file does, and object 14 is not taken for object 4 (#197). The index
        // is rebuilt, which finds object 4 where it is.
        using var document = new PdfReader().Open(NearbyFiles.FourNamedPastJunk("14 0 obj\n(fourteen)\nendobj\n", 513));

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Message.StartsWith("Object 4 ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_row_at_the_file_s_second_byte_reads_its_first_too_and_takes_no_number_it_cuts_for_a_header()
    {
        // The file has no header: its offsets count from its first byte, where object 12 starts, as its row gives. Object 2's
        // row gives 1, the 2 of 12. The byte before a row is read with it wherever there is one, by a load and by the
        // validator alike: the first row has none, and names object 12's header exactly; the second cuts a number, and object 2
        // is found near it, where it lies, rather than object 12's body served as object 2's (#171). Read as written, the row
        // holds a header of object 2 glued to the digit before it, which the bytes do not tell from an update's (#353): the
        // validator cannot vouch for the definition taken.
        var file = PdfTemplate.Build("""
            12 0 obj
            (twelve)
            endobj
            2 0 obj
            (two)
            endobj
            1 0 obj
            << /Type /Catalog /Pages 3 0 R >>
            endobj
            3 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            xref
            0 4
            {free}
            {row:1}
            {row:12:0:1}
            {row:3}
            12 1
            {row:12}
            trailer
            << /Size 13 /Root 1 0 R >>
            startxref
            {xref:1}
            %%EOF

            """);
        var two = PdfTemplate.OffsetOf(file, "2 0 obj\n(two)");
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(2)).AsText().Should().Be("two");
        document.GetObject(new PdfObjectId(12)).AsText().Should().Be("twelve");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Position)).Should().Equal(
            (PdfDiagnosticCode.HeaderMissing, 0L), (PdfDiagnosticCode.XRefOffsetAdjusted, two));
        new PdfValidator().Validate(document).Findings.Where(finding => finding.Location.Object is not null)
            .Select(finding => (finding.Location.Object, finding.RuleId, finding.Message)).Should().Equal((
                new PdfObjectId(2),
                PdfValidationRuleId.XRefEntryUnconfirmed,
                string.Create(CultureInfo.InvariantCulture, $"The entry of object 2 gives offset 1, where the object's header is glued to the digits before it, which the reader cannot tell from an offset that cuts another header's number; the reader takes another definition of the object, {two - 1} bytes after it, at offset {two}, which the entries next to it do not confirm.")));
    }

    /// <summary>
    /// Headers of object 4 with comments between their tokens, each after what precedes it on its line, or on the line before
    /// it — which ISO 32000-1 allows (7.2.3), and a load reads (#175).
    /// </summary>
    public static readonly TheoryData<string, string> HeadersHoldingComments = new()
    {
        { string.Empty, "4 % a comment\n0 obj" },
        { string.Empty, "4 0 % a comment\nobj" },
        { string.Empty, "4 % one\n0 % two\nobj" },
        { string.Empty, "4% right after the number\n0 obj" },
        { string.Empty, "4\n% one\n% two\n0\n% three\nobj" },
        { string.Empty, "4 % a comment\r0 obj" },
        { string.Empty, "4 % a comment\r\n0 obj" },
        { string.Empty, "4 0 % a comment\robj" },
        { string.Empty, "4 % 50% done\n0 obj" },
        { string.Empty, "4 %\n0 obj" },
        { "(50%) ", "4 % a comment\n0 obj" },
        { "null ", "4 % a comment\n0 obj" },
        { "(\n", "4 % a comment\n0 obj" },
        { "(\r", "4 % a comment\r0 obj" },
    };

    [Theory]
    [MemberData(nameof(HeadersHoldingComments))]
    public void An_object_whose_header_holds_comments_is_read_where_its_entry_places_it(string before, string header)
    {
        using var document = new PdfReader().Open(NearbyFiles.FourWrittenAs(header, before: before));

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(HeadersHoldingComments))]
    public void An_object_whose_header_holds_comments_is_found_near_an_entry_two_bytes_past_it(string before, string header)
    {
        // The search near an entry reads a header back from its obj keyword: where an end of line lies between its tokens, the
        // line it ends is read as a load reads it, from its start, which tells a comment from a % inside a string, and a line
        // that holds only a comment is passed. It once stopped at the comment, and rebuilt the index, which did not find the
        // object either (#261). What precedes the header on its line is read for what it is, and what a line before it leaves
        // open is not: the header's line is read from its own start.
        using var document = new PdfReader().Open(NearbyFiles.FourWrittenAs(header, shift: 2, before: before));

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        document.WasRepaired.Should().BeFalse();
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.XRefOffsetAdjusted);
        report.Message.Should().Be("Object 4 was found 2 bytes before where the index said.");
    }

    [Theory]
    [MemberData(nameof(HeadersHoldingComments))]
    public void A_rebuild_finds_an_object_whose_header_holds_comments_where_its_number_starts(string before, string header)
    {
        // startxref names the catalog's header, no section: the index is rebuilt as the document opens, and its scan reads a
        // header with comments between its tokens as the search near an entry does (#261).
        var file = NearbyFiles.FourWrittenAs(header, startxrefLost: true, before: before);
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        document.Reader.Index.TryGet(4, out var entry).Should().BeTrue();
        entry.Offset.Should().Be(PdfTemplate.OffsetOf(file, before + header) + before.Length);
    }

    [Theory]
    [InlineData("% a note 4\n0 obj")]
    [InlineData("4 (x) % a comment\nobj")]
    [InlineData("4 0.0 % a comment\nobj")]
    [InlineData("4 -1 % a comment\nobj")]
    [InlineData("4 (open % a comment\n0 obj")]
    [InlineData("/Four 0 % a comment\nobj")]
    [InlineData("x4 % a comment\n0 obj")]
    [InlineData("4\n(x) % a comment\n0 obj")]
    [InlineData("4\n/Four 0 % a comment\nobj")]
    public void Tokens_a_load_takes_for_no_header_are_none_for_a_rebuild_whatever_comments_lie_between_them(string header)
    {
        // Each is no header of object 4 as a load reads it: digits a comment ends with, a string, a real, a negative
        // generation, a string the line does not close, a name, a keyword. The rebuild's scan, which reads the line a comment
        // ends as a load does, takes none for object 4's header, where it once took digits ending a comment for its number.
        using var document = new PdfReader().Open(NearbyFiles.FourWrittenAs(header, startxrefLost: true));

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(4, out _).Should().BeFalse();
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance);
    }

    [Fact]
    public void A_header_after_a_string_holding_a_percent_sign_on_its_line_is_read_by_its_tokens()
    {
        // The line that ends with object 4's number holds a % in a string, and no comment: it is lexed from its start as a
        // load reads it, the string read past, and the number at its end taken, near the entry as by a rebuild (#261).
        using var nearby = new PdfReader().Open(NearbyFiles.FourWrittenAs("4\n0 obj", shift: 2, before: "(50%) "));
        using var rebuilt = new PdfReader().Open(NearbyFiles.FourWrittenAs("4\n0 obj", startxrefLost: true, before: "(50%) "));

        nearby.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        nearby.WasRepaired.Should().BeFalse();
        rebuilt.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("four");
        rebuilt.WasRepaired.Should().BeTrue();
    }

    [Theory]
    [InlineData("4 0 obj", "", true)]
    [InlineData("% 4 0 obj", "", false)]
    [InlineData("4 0 obj", "% a note ", false)]
    [InlineData("4 0 obj", "(a note) ", true)]
    [InlineData("4 0 obj", "(a note ", false)]
    [InlineData("4 0 obj", "(50%) ", true)]
    [InlineData("4 0 obj", "x", false)]
    [InlineData("4 0 obj", "/", false)]
    [InlineData("4 0 obj", "%%EOF", true)]
    [InlineData("4 0 obj", "% %%EOF", false)]
    [InlineData("4 0 obj", "<<", true)]
    [InlineData("4 0 obj", "<<<", false)]
    [InlineData("4 0 obj", "<<<<", true)]
    [InlineData("4 0 obj", "5 0 obj\n(five)<<", true)]
    [InlineData("4 0 obj", "5 0 obj\n(five)<<<", false)]
    [InlineData("4 % c\n0 obj", "<<", true)]
    [InlineData("4 0 obj", "ob", false)]
    [InlineData("4 0 obj", "((\\\n9 0 %\\\n%) trailer \\\nobj ", false)]
    [InlineData("4 0\n%endstream %trailer\nobj", "5 0 obj\n<< /Length 3 >>\nstream\n", true)]
    [InlineData("4 0 obj", "5 0 obj\n<< /Length 6 0 R >>\nstream\n9 0 obj (nine) endobj\n(endstream endobj ", true)]
    public void A_rebuild_reads_the_line_of_a_header_between_objects_as_a_load_lexes_it(string header, string before, bool found)
    {
        // The line a header starts on is lexed as a load lexes it: a header a comment or a string holds is none, nor digits a
        // longer token holds; a string closed before the header ends before it (#171). A dictionary's << is a token of its
        // own, the lexer pairing a run of < from its first — from the end of the object before it, where a load's lexer reads
        // anew —, and a number starts after it, whether or not a comment parts the header's tokens; a < left alone opens a
        // hex string, which holds the digits (#353). The end-of-file marker is the one comment that ends with itself: a writer
        // that appends an update with no end of line after it glues the update's first header to it, as pdfcpu does. A string's
        // parentheses balance, and a backslash carries it past the end of its line: what the lines it crosses seem to hold, a
        // header or a comment, is the string's. In the data of a stream whose length is not confirmed, no comment or string
        // opens: a header that starts there is taken whatever comments its tokens hold; and where the bytes do not give the
        // length — an indirect one whose object the file lacks —, the data runs to its first endstream, and the line after it
        // is read from it.
        var file = NearbyFiles.FourWrittenAs(header, startxrefLost: true, before: before);
        using var document = new PdfReader().Open(file);

        document.Reader.Index.TryGet(4, out _).Should().Be(found);
    }

    [Theory]
    [InlineData("<<", "four")]
    [InlineData("ob", "old four")]
    public void A_number_glued_to_a_byte_that_is_no_digit_is_read_at_its_row_and_a_rebuild_reads_it_as_a_load_lexes_it(
        string glue, string rebuilt)
    {
        // Object 4 is written twice, its second header glued to what precedes it, where its row places it: a dictionary's <<,
        // or the end of a keyword a truncation cut, a writer having appended an update with no end of line to the cut file.
        // The byte before the row is no digit, and the row cuts no number: a load reads the header there, not the older
        // definition a few dozen bytes before it. The rebuild's scan, which has no row, reads the bytes as a load lexes them,
        // and keeps the older definition where the lexer reads no header (#353).
        var before = "4 0 obj\n(old four)\nendobj\n" + glue;
        using var atItsRow = new PdfReader().Open(NearbyFiles.FourWrittenAs("4 0 obj", before: before));
        using var afterRebuild = new PdfReader().Open(NearbyFiles.FourWrittenAs("4 0 obj", startxrefLost: true, before: before));

        atItsRow.GetObject(new PdfObjectId(4)).AsText().Should().Be("four");
        atItsRow.WasRepaired.Should().BeFalse();
        atItsRow.Diagnostics.Should().BeEmpty();
        afterRebuild.GetObject(new PdfObjectId(4)).AsText().Should().Be(rebuilt);
        afterRebuild.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void Digits_a_comment_ends_with_are_no_object_number_for_the_search_near_an_entry()
    {
        // Object 4's entry gives where "% a note 4" starts, a line before "0 obj": a comment, then the header of no object,
        // as a load reads it. The search near the entry once took the 4 for object 4's number, and served what follows as
        // object 4, 9 bytes from its entry (#261); the index is rebuilt, which finds no object 4.
        using var document = new PdfReader().Open(NearbyFiles.FourWrittenAs("% a note 4\n0 obj"));

        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefOffsetAdjusted);
    }

    [Theory]
    [InlineData("x4 0 obj", "x4\n0 obj")]
    [InlineData("-4 0 obj", "-4\n0 obj")]
    public void A_line_end_between_a_header_s_tokens_changes_nothing_where_no_comment_lies_on_its_line(string oneLine, string twoLines)
    {
        // A line that holds no % is read back by its digits, whatever ends it: the rebuild's scan reads a header whose tokens a
        // line end parts as it reads the same header on one line, here digits a regular character or a sign precedes (#171).
        Read(oneLine).Should().Be(Read(twoLines));

        static string Read(string header)
        {
            using var document = new PdfReader().Open(NearbyFiles.FourWrittenAs(header, startxrefLost: true));
            return document.GetObject(new PdfObjectId(4)).ToString() ?? string.Empty;
        }
    }

    /// <summary>
    /// Object 4 written more than once near its row: the body, where the row points, how far the rows of objects 3 and 5 are
    /// shifted from their headers, and the definition served, which a load of it relocates to.
    /// </summary>
    public static readonly TheoryData<string, string, long, long, string, string> DefinitionsNearARow = new()
    {
        { NearbyFiles.OldAndNewFour, "4 0 obj\n(new", 3, 0, "4 0 obj\n(new", "new four" },
        { NearbyFiles.OldAndNewFour, "4 0 obj\n(new", -3, 0, "4 0 obj\n(new", "new four" },
        { NearbyFiles.TiedFours, "4 0 obj\n(before", 33, 0, "4 0 obj\n(before", "before" },
        { NearbyFiles.FoursAmongNeighbors, "4 0 obj\n(first", 100, 100, "4 0 obj\n(first", "first four" },
        { NearbyFiles.FoursAmongNeighbors, "4 0 obj\n(first", 100, 0, "4 0 obj\n(second", "second four" },
        {
            NearbyFiles.FarFourAndFiveRowAtTheEnd(0).Body, "4 0 obj\n(near", 5, NearbyFiles.FarFourAndFiveRowAtTheEnd(0).NeighborShift,
            "4 0 obj\n(near", "near four"
        },
        {
            NearbyFiles.FarFourAndFiveRowAtTheEnd(1).Body, "4 0 obj\n(near", 5, NearbyFiles.FarFourAndFiveRowAtTheEnd(1).NeighborShift,
            "4 0 obj\n(near", "near four"
        },
        { NearbyFiles.FourPastALostEndStream("% "), "% 4 0 obj", 0, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourPastALostEndStream("( "), "( 4 0 obj", 0, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourInAnAttachedPdfFile, "2 0 obj << /Length 5", -1, 0, "4 0 obj (outer", "outer four" },
        { NearbyFiles.FourInAnAttachedFdfFile, "4 0 obj (inner", -40, 0, "4 0 obj (outer", "outer four" },
        { NearbyFiles.FourPastAKeywordInAString, "+4 0 obj", 2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourOnTheLineOfALostEndStream("% "), "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourOnTheLineOfALostEndStream("( "), "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourPastALostEndStream("( endstream \\\n"), "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourInAnAttachedPdfFileWhoseOwnLengthObjectHoldsZero, "4 0 obj (inner", -2, 0, "4 0 obj (outer", "outer four" },
        { NearbyFiles.FourInAnAttachedPdfFileWhoseOwnLengthObjectEndsItAtItsFirstHeader, "4 0 obj (inner", -2, 0, "4 0 obj (outer", "outer four" },
        { NearbyFiles.FourInAnAttachedPdfFileWhoseOwnLengthObjectEndsItAtAnInnerEndObj, "4 0 obj (inner", -2, 0, "4 0 obj (outer", "outer four" },
        { NearbyFiles.FourOnTheLineOfALostEndStream("% ", "9 0 obj (see endobj) endobj\n"), "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourPastTheLengthObjectOnTheLineOfALostEndStream, "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourOnTheLineOfAnAttachedFileThatLostItsEndStream, "4 0 obj (fake", -2, 0, "4 0 obj (real", "real four" },
        { NearbyFiles.FourInAnAttachedPdfFileThatEndsPastItsEndOfFileMarker("\u001a"), "4 0 obj (inner", 10, 0, "4 0 obj (outer", "outer four" },
        {
            NearbyFiles.FourInAnAttachedPdfFileThatEndsPastItsEndOfFileMarker("\n" + new string(' ', 70)), "4 0 obj (inner", 10, 0,
            "4 0 obj (outer", "outer four"
        },
    };

    [Theory]
    [MemberData(nameof(DefinitionsNearARow))]
    public void Of_the_definitions_near_a_row_the_one_the_rows_beside_it_are_shifted_from_is_served_else_the_nearest(
        string body, string anchor, long shift, long neighborShift, string servedAt, string served)
    {
        // The search near a row once served the first header of the number its bytes held: an older definition an update
        // replaced, a few bytes off the newer one's row (#171). It serves the one as far from the row as the headers of the
        // objects beside it are from their own rows, where one is; otherwise the nearest, the one before the row on a tie. A
        // row at the end of the file or past it places no object, and confirms none, whatever header lies as far from it. A
        // definition a load reads in a comment or a string, past where it ends the data of a stream that lost its endstream —
        // on the line of that data's first endstream too, the length's object before it, after it, past an object whose
        // string runs past its end, or on that line, and past an end of line a backslash escapes in that string —, past
        // where it ends an attached file's data too, or in an attached file's data, which an object of its stream's
        // length's number that the file writes itself does not end, or before where it ends such data, past a keyword a
        // string there quotes, is the bytes of another, and the one between objects is served (#365, #366, #372, #392).
        var (file, _) = NearbyFiles.FourNear(body, anchor, shift, neighborShift);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(served);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(
            report => report.Code == PdfDiagnosticCode.XRefOffsetAdjusted && report.Position == PdfTemplate.OffsetOf(file, servedAt));
    }

    [Fact]
    public void Of_the_definitions_near_the_lowest_row_of_the_index_the_nearest_is_served_an_entry_written_minus_one_being_no_row_before_it()
    {
        // Object 4 is written twice before the catalog and the page tree: (near four) 5 bytes before its row, the lowest the
        // index gives in the file, and (far four) 41 bytes past it. No row lies before 4's, and the one after it, the
        // catalog's, has no header at either distance. Object 7's row is written -1, and its header lies 40 bytes into the
        // file, as far past the offset -1 names as (far four) lies past 4's row: -1 is no row, and confirms nothing. The
        // nearer definition is served.
        var file = new HandWrittenFile();
        file.Raw("%" + new string('-', 29) + "\n");
        var seven = file.Object(7, "(seven)");
        var near = file.Object(4, "(near four)");
        var row = near + 5;
        file.Raw("%" + new string('-', (int)(row + seven + 1 - file.Position - "%\n".Length)) + "\n");
        var far = file.Object(4, "(far four)");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = row,
            [7] = -1,
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        (far - row).Should().Be(seven + 1, "-1 names the offset a byte before the header");
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("near four");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(
            report => report.Code == PdfDiagnosticCode.XRefOffsetAdjusted && report.Position == near);
    }

    [Fact]
    public void A_search_near_a_row_that_finds_a_single_header_of_its_object_sorts_none_of_the_index_s_offsets()
    {
        // Twenty thousand objects, each at its row but objects 4 and 5, whose rows lie 5 bytes past their headers. Object 5 is
        // read first, outside the measure: the reader relocates it, and copies the chain's index as it does. The search near
        // 4's row then finds one header of 4, and serves it: with nothing to choose between, the rows beside the entry are not
        // asked whether they are shifted as far, which would sort the offsets of the whole index, 8 bytes each.
        const int Objects = 20_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Objects; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"({number})")) + (number is 4 or 5 ? 5 : 0);
        }

        file.Table(Objects, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Objects} /Root 1 0 R"));
        var bytes = file.Bytes;

        var allocated = Allocations.Least(
            () =>
            {
                var opened = new PdfReader().Open(bytes);
                opened.GetObject(new PdfObjectId(5));
                return opened;
            },
            opened => opened.GetObject(new PdfObjectId(4)),
            out var document,
            out var four);

        using (document)
        {
            four.AsText().Should().Be("4");
            document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.XRefOffsetAdjusted).Select(entry => entry.Position)
                .Should().Equal(rows[5] - 5, rows[4] - 5);
            allocated.Should().BeLessThan(Objects * sizeof(long) / 2, "no offset of the index is sorted");
        }
    }

    /// <summary>
    /// Object 4's row near a header of object 4 inside another object, or a comment, or past where the window's start cuts an
    /// end-of-file marker, or on the line of a string the window's start cuts, or near object 4's own header whose tokens a
    /// comment that holds a <c>trailer</c> keyword or another header parts: the body, where the row points, and the
    /// definition served, or null where the index is rebuilt, with what it serves.
    /// </summary>
    public static readonly TheoryData<string, string, long, string?, string?> HeadersInsideOtherObjects = new()
    {
        { "4 0 obj\n(four)\nendobj\n3 0 obj\n(quoted: 4 0 obj (fake))\nendobj\n", "4 0 obj (fake", 3, "4 0 obj\n(four", "four" },
        { "3 0 obj\n(see\nthe 4 0 obj (fake)\nin the old file)\nendobj\n4 0 obj\n(four)\nendobj\n", "4 0 obj (fake", 2, "4 0 obj\n(four", "four" },
        { "4 % trailer\n0 obj\n(four)\nendobj\n", "4 % trailer", 3, "4 % trailer", "four" },
        { "4 % trailer\n0 obj\n(four)\nendobj\n", "4 % trailer", -3, "4 % trailer", "four" },
        { "4 0 % trailer\nobj\n(four)\nendobj\n", "4 0 % trailer", 3, "4 0 % trailer", "four" },
        { "4 0 % trailer\nobj\n(four)\nendobj\n", "4 0 % trailer", -3, "4 0 % trailer", "four" },
        { "4\n% 9 0 obj\n0 obj\n(four)\nendobj\n", "4\n% 9 0 obj", 3, "4\n% 9 0 obj", "four" },
        { "4\n% 9 0 obj\n0 obj\n(four)\nendobj\n", "4\n% 9 0 obj", -3, "4\n% 9 0 obj", "four" },
        { "% 4 0 obj (fake) endobj\n4 0 obj\n(four)\nendobj\n", "4 0 obj (fake", 3, "4 0 obj\n(four", "four" },
        { "% 4 0 obj (four) endobj\n", "% 4 0 obj", 0, null, null },
        { AttachedFile(41) + "4 0 obj\n(four)\nendobj\n", "4 0 obj\n(attached", 5, "4 0 obj\n(four", "four" },
        { AttachedFile(81) + "4 0 obj\n(four)\nendobj\n", "4 0 obj\n(attached", 5, "4 0 obj\n(four", "four" },
        { AttachedFile(81), "4 0 obj\n(attached", 5, "4 0 obj\n(attached", "attached" },
        { "%%EOF4 0 obj\n(four)\nendobj\n%" + new string('p', 600) + "\n", "4 0 obj\n(four", 512, "4 0 obj\n(four", "four" },
        { "%%EOF4 0 obj\n(four)\nendobj\n%" + new string('p', 600) + "\n", "4 0 obj\n(four", 511, "4 0 obj\n(four", "four" },
        { "%%EOF4 0 obj\n(four)\nendobj\n%" + new string('p', 600) + "\n", "4 0 obj\n(four", 513, null, "four" },
        { NearbyFiles.FourOnTheLineOfAStringThatHoldsAPercentSign(far: false), "4\n0 obj (near", 400, "4\n0 obj (near", "near four" },
        { NearbyFiles.FourOnTheLineOfAStringThatHoldsAPercentSign(far: true), "4\n0 obj (near", 400, "4\n0 obj (near", "near four" },
        { NearbyFiles.FourOnTheLineOfAStringThatHoldsAPercentSign(far: false, tail: 120), "4\n0 obj (near", 400, "4\n0 obj (near", "near four" },
        { "3 0 obj (" + new string('a', 149) + "%)4\n0 obj (near four) endobj\n%" + new string('c', 600) + "\n", "4\n0 obj (near", 512, "4\n0 obj (near", "near four" },
    };

    [Theory]
    [MemberData(nameof(HeadersInsideOtherObjects))]
    public void The_search_near_a_row_takes_only_the_headers_the_rebuild_s_scan_takes(
        string body, string anchor, long shift, string? servedAt, string? served)
    {
        // A header of object 4 in a string, one line or several, in the confirmed data of a stream, or in a comment, is
        // another object's bytes, as the rebuild's scan reads them: the search near the row passes it for the object's own
        // header, or the index is rebuilt where there is none (#171). One in the data of a stream whose length is not
        // confirmed is taken as the bytes give it, after any the scan takes between objects. A header glued to an end-of-file
        // marker that the window's start cuts is found, as the scan finds it, where its number starts within 512 bytes of the
        // row; so is one whose number lies on the line of a string the window's start cuts, whether or not the bytes searched
        // hold the % the string holds, its number the window's first byte as well (#369), and one whose tokens a comment that
        // holds a trailer keyword or another header parts, the scan judging its number from its own line (#358).
        var (file, _) = NearbyFiles.FourNear(body, anchor, shift);
        using var document = new PdfReader().Open(file);

        (document.GetObject(new PdfObjectId(4)) as PdfString)?.ToText().Should().Be(served);
        document.WasRepaired.Should().Be(servedAt is null);

        if (servedAt is not null)
        {
            document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(
                report => report.Code == PdfDiagnosticCode.XRefOffsetAdjusted && report.Position == PdfTemplate.OffsetOf(file, servedAt));
        }
    }

    [Theory]
    [InlineData("4 0 obj\n(real four)\nendobj\n14 0 obj\n(fourteen)\nendobj\n", "14 0 obj", 1, "4 0 obj\n(real", "real four")]
    [InlineData("4 0 obj\n(real four)\nendobj\n15 0 obj\n(fifteen)\nendobj\n", "15 0 obj", 1, "4 0 obj\n(real", "real four")]
    [InlineData("4 0 obj\n(real four)\nendobj\n1+4 0 obj\n(cut)\nendobj\n", "+4 0 obj", 0, "4 0 obj\n(real", "real four")]
    [InlineData("4 0 obj\n(old four)\nendobj\nstartxref\n1234 0 obj\n(new four)\nendobj\n", "4 0 obj\n(new", 0, "4 0 obj\n(old", "old four")]
    [InlineData("3 0 obj\n(three)\nendobj\nstartxref\n1234 0 obj\n(update four)\nendobj\n", "4 0 obj\n(update", 0, null, "update four")]
    [InlineData("14 0 obj\n(fourteen)\nendobj\n", "14 0 obj", 1, null, "fourteen")]
    [InlineData("3 0 obj\n(three)\nendobj4 0 obj\n(glued four)\nendobj\n", "4 0 obj\n(glued", 0, null, "glued four")]
    public void A_row_that_cuts_a_number_is_read_as_written_only_where_no_other_header_of_its_object_lies_near_it(
        string body, string anchor, long shift, string? servedAt, string served)
    {
        // Object 4's row lands on the 4 of 14 0 obj, the 5 of 15 0 obj, or on the sign of 1+4 0 obj: a load lexing from the
        // row read the end of another number for object 4's, and served what follows as object 4 in silence. A digit before
        // the row and a digit or a sign at it cut a number, and object 4 is looked for near the row first (#171). Where no
        // other header of it lies near, the row is read as written, as other readers read it: an update appended with no end
        // of line to a file cut after the digits of its startxref is served, and so is the end of 14 0 obj, which nothing
        // tells from it; where one does, its older definition is served (#353). A header glued to the endobj before it cuts
        // no number, and is read where its row places it.
        var (file, _) = NearbyFiles.FourNear(body, anchor, shift);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(served);
        document.WasRepaired.Should().BeFalse();

        if (servedAt is null)
        {
            document.Diagnostics.Should().BeEmpty();
        }
        else
        {
            document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(
                report => report.Code == PdfDiagnosticCode.XRefOffsetAdjusted && report.Position == PdfTemplate.OffsetOf(file, servedAt));
        }
    }

    [Theory]
    [InlineData("shifted whole", PdfValidationRuleIds.XRefEntryShifted)]
    [InlineData("whose line ends were converted", PdfValidationRuleIds.XRefEntryUnconfirmed)]
    public void A_row_of_a_shifted_table_that_lands_on_the_end_of_another_header_s_number_finds_its_object_near_it(string table, string ruleId)
    {
        // Object 4's row lands on the 4 of 14 0 obj, 28 bytes past object 4's own header: each row lies 28 bytes past its
        // header, as one of a table written before 28 bytes were taken out ahead of the objects; or as many bytes as there are
        // lines before its header, as one of a table written before the file's line ends were converted from CRLF to LF.
        // Object 4 is looked for near its row first, and served from its own header (#171). Where the row before it lies as
        // far past its own header, the file designates that header; elsewhere, the row holding as written a header of object
        // 4 glued to the digits before it, the reader cannot vouch for the one it takes (#353).
        var file = new HandWrittenFile();
        var headers = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        file.Raw(string.Concat(Enumerable.Repeat("%\n", 21)));
        headers[4] = file.Object(4, "(real four)");
        headers[14] = file.Object(14, "(fourteen)");
        var written = file.Bytes;
        var rows = new Dictionary<int, long>();

        foreach (var (number, header) in headers)
        {
            rows[number] = header + (table == "shifted whole" ? 28 : written.AsSpan(0, (int)header).Count((byte)'\n'));
        }

        file.Table(15, rows, "/Size 15 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        (rows[4] - headers[4]).Should().Be(28);
        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("real four");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().Contain(report => report.Code == PdfDiagnosticCode.XRefOffsetAdjusted && report.Position == headers[4]);
        new PdfValidator().Validate(document).Findings.Where(finding => finding.Location.Object == new PdfObjectId(4))
            .Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(ruleId));
    }

    [Theory]
    [InlineData(null, "where it cuts a number")]
    [InlineData(0, "where there is no object header")]
    [InlineData(1, "where there is no object header")]
    public void A_row_whose_read_from_the_byte_before_it_comes_back_short_finds_no_header_there_and_its_object_near_it(int? given, string said)
    {
        // Object 4's row lands on the 5 of 15 0 obj, and its own header lies 28 bytes before it. Read whole, the byte before
        // the row and the byte at it tell that the row cuts a number, which holds no header of object 4. The source gives the
        // reads that start at the byte before the row no byte, or that byte alone, as a caller's may (#52): the reader takes
        // what it is given as all the file holds there, weighs no byte the reads did not give, and finds no header at the row.
        // A load serves object 4 from its own header near the row either way, and the validator calls the entry shifted from
        // what it read there.
        var (file, row) = NearbyFiles.FourNear("4 0 obj\n(real four)\nendobj\n15 0 obj\n(fifteen)\nendobj\n", "15 0 obj", 1);
        var four = PdfTemplate.OffsetOf(file, "4 0 obj\n(real");
        using var source = new ShortCountSource(file, (offset, held) => offset == row - PdfFileReader.ByteBeforeRow && given is { } count ? count : held);
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("real four");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Position)).Should().Equal((PdfDiagnosticCode.XRefOffsetAdjusted, four));
        new PdfValidator().Validate(document).Findings.Where(finding => finding.Location.Object == new PdfObjectId(4))
            .Select(finding => (finding.RuleId, finding.Message)).Should().Equal((
                PdfValidationRuleId.XRefEntryShifted,
                string.Create(CultureInfo.InvariantCulture, $"The entry of object 4 gives offset {row}, {said}; the object starts {row - four} bytes before it, at offset {four}.")));
        (source.ShortReads > 0).Should().Be(given is not null);
    }

    /// <summary>
    /// Object 3, a stream of <paramref name="length"/> declared bytes that holds a small file written as it is, its own
    /// object 4 among it: 41 bytes, which its <c>endstream</c> confirms, or more, which nothing confirms.
    /// </summary>
    private static string AttachedFile(int length) =>
        string.Create(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Length {length} >>\nstream\n%PDF-1.4\n4 0 obj\n(attached)\nendobj\n%%EOF\nendstream\nendobj\n");

    [Fact]
    public void Rebuilds_the_index_of_a_file_that_has_none()
    {
        var bytes = SampleDocument().BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.XRefRebuilt).Should().BeTrue();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void Rebuilds_the_index_of_a_file_whose_tail_was_lost()
    {
        var complete = SampleDocument().BuildClassic(rootNumber: 1);
        var truncated = complete.AsSpan(0, complete.Length - 40).ToArray();

        using var document = new PdfReader().Open(truncated);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.Required();
    }

    [Fact]
    public void Rebuilds_the_index_of_a_file_cut_right_after_its_trailer_keyword()
    {
        var complete = SampleDocument().BuildClassic(rootNumber: 1);
        var keyword = complete.AsSpan().LastIndexOf("trailer"u8);
        var truncated = complete.AsSpan(0, keyword + "trailer".Length).ToArray();

        using var document = new PdfReader().Open(truncated);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.SyntaxTruncatedObject)
            .Which.Position.Should().Be(truncated.Length, "the trailer the keyword announces would start where the file ends");
    }

    [Theory]
    [InlineData("<< /K 1 >>\nstream\n) /Data (\nendstream")]
    [InlineData("[1 << /K 1 >>\nstream\n) /Data (\nendstream 2]")]
    public void A_trailer_a_rebuild_merges_ends_at_a_stream_nested_in_it_noted_its_data_unread(string nested)
    {
        // A rebuild's scan for trailers parses the dictionary after each trailer keyword alone, and reads no stream (#171):
        // a stream nested in it — in a value, or in an array —, which no file may write there, ends the parse at its
        // keyword, with every container open around it. The keys before the one whose value holds it are merged; that
        // key, the stream's data, which spells a key, and the key after it are not. What the rebuild so leaves out is noted
        // once, at the stream's keyword; the data, unread, gives no fault.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var keyword = file.Position;
        file.Raw($"trailer\n<< /Root 1 0 R /Nested {nested} /After 2 >>\n");
        var bytes = file.Bytes;

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().Equal("Root");
        var noted = document.Diagnostics.Should()
            .ContainSingle(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)).Which;
        noted.Code.Should().Be(PdfDiagnosticCode.SyntaxUnexpectedToken);
        noted.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        noted.Position.Should().Be(bytes.AsSpan().IndexOf("stream\n) /Data ("u8));
        noted.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"A stream inside the dictionary after the trailer keyword at offset {keyword} ends what the rebuild merges of it: the key that holds it and the keys after it are not merged."));
    }

    [Fact]
    public void A_trailer_a_rebuild_merges_gives_every_key_of_a_stream_s_dictionary_unnoted_its_data_unread()
    {
        // A stream after the dictionary a trailer keyword introduces, which a cross-reference stream's dictionary after a
        // keyword in a comment is, ends nothing of it: every key is merged, the stream's data, which spells a key, unread,
        // and nothing is noted (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("trailer\n<< /Root 1 0 R /Nested << /K 1 >> /After 2 >>\nstream\n) /Data (\nendstream\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().Equal("Root", "Nested", "After");
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("trailer\n5 0 R\n")]
    [InlineData("trailer % the dictionary follows\n5 0 R\n")]
    public void A_trailer_a_rebuild_merges_is_a_dictionary_not_what_a_reference_after_the_keyword_names_which_is_noted(string tail)
    {
        // A rebuild's scan for trailers parses what follows each trailer keyword as the dictionary alone, and loads nothing
        // (#171): a reference written in the dictionary's place, white space and a comment before it or not, is none, and
        // is not followed, so that what object 5 holds is not merged. The rebuild notes it once, where the reference
        // starts; the catalog, which the trailer then lacks, is searched for and found.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(5, "<< /Root 1 0 R /Marker true >>");
        var keyword = file.Position;
        file.Raw(tail);
        var bytes = file.Bytes;

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().Equal("Root");
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeTrue();
        var noted = document.Diagnostics.Should()
            .ContainSingle(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)).Which;
        noted.Code.Should().Be(PdfDiagnosticCode.SyntaxUnexpectedToken);
        noted.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        noted.Position.Should().Be(bytes.AsSpan().LastIndexOf("5 0 R"u8));
        noted.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The trailer keyword at offset {keyword} is followed by a reference to object 5, not by a dictionary; the rebuild does not follow it."));
    }

    [Theory]
    [InlineData("trailer\n<< /Root 1 0 R /Nested << /K 1 >>\nstream\nabc\nendstream /After 2 >>\n", "stream\nabc")]
    [InlineData("trailer\n5 0 R\n", "5 0 R")]
    public void A_note_the_scan_for_trailers_makes_of_a_trailer_found_in_the_overlap_of_two_windows_is_made_once(
        string tail, string noted)
    {
        // The scan for trailers reads a megabyte at a time, each window overlapping the last by 64 bytes: the trailer keyword
        // lies 40 bytes before the first megabyte ends, so both windows find it, and what follows it, a dictionary a stream
        // nested in it cuts short or a reference in the dictionary's place, is parsed twice. What the parse notes goes with
        // its faults, which are kept once: one note, where the stream's keyword or the reference starts (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(5, "<< /Root 1 0 R /Marker true >>");
        file.Raw("%" + new string('x', (int)((1024 * 1024) - 40 - file.Position - 2)) + "\n");
        var keyword = file.Position;
        file.Raw(tail);
        file.Padding(3, 200);

        using var document = new PdfReader().Open(file.Bytes);

        keyword.Should().Be((1024 * 1024) - 40);
        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().Equal("Root");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal))
            .Which.Position.Should().Be(keyword + tail.IndexOf(noted, StringComparison.Ordinal));
    }

    [Fact]
    public void A_trailer_a_rebuild_merges_keeps_whole_a_reference_its_window_ends_on()
    {
        // A rebuild's scan for trailers parses the dictionary after each trailer keyword through a window of 64 KB, which a
        // longer trailer runs past, what lies past it unread (#49). Here the window ends on the R of the reference /Root
        // holds: the file says what follows it, white space, as it does to a load (#224), so the reference is read whole
        // and the catalog it names is the document's, rather than a number the window's edge made of it and a catalog
        // searched for.
        const string Before = "\n<< /Pad (";
        const string After = ") /Root 1 0 R";
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("trailer" + Before + new string('x', PdfFileReader.XRefWindow - Before.Length - After.Length) + After + " >>\n");

        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerRootRecovered);
    }

    [Theory]
    [InlineData("7 0{gap}obj", false, false)]
    [InlineData("7 0{gap}obj", true, false)]
    [InlineData("7 0{gap}obj", true, true)]
    [InlineData("7 0 obj{gap}", false, false)]
    [InlineData("7 0 obj{gap}", true, false)]
    [InlineData("7 0 obj{gap}", true, true)]
    public void A_cross_reference_stream_a_rebuild_merges_gives_its_trailer_keys_as_far_as_MaxTrailerLength_reads_its_header_and_dictionary(
        string header, bool past, bool raised)
    {
        // A rebuild merges the trailer keys of each cross-reference stream its scan finds, reading the stream's header and
        // dictionary as the chain reads them, from the header up to MaxTrailerLength (#154, #355). White space that carries
        // the obj keyword, or the dictionary, past 64 KB leaves nothing of the stream to merge, and the guard is reported at
        // the header: the trailer lacks /Root, which may lie past the cut, and no catalog is looked for in its place. One
        // space there, or the guard raised, leaves the keys merged.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var gap = new string(' ', past ? PdfFileReader.XRefWindow : 1);
        var stream = file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R /ID [<01> <02>]", header: header.Replace("{gap}", gap, StringComparison.Ordinal));
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n9\n%%EOF\n");
        var limits = raised ? PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 } : PdfReaderLimits.Default;

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(bytes);

        var cut = past && !raised;
        document.WasRepaired.Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.ID).Should().Be(!cut);
        document.Trailer.ContainsKey(PdfName.Root).Should().Be(!cut);
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeFalse();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer)
            .Select(diagnostic => (diagnostic.Position, diagnostic.Message)).Should().Equal(
                cut
                    ? [(stream, "The object read where a cross-reference section may lie runs past 64 KB before it says what it is; only what lies within it was read. Raise PdfReaderLimits.MaxTrailerLength to read past it.")]
                    : []);
        document.Catalog.Should().BeSameAs(cut ? null : document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Theory]
    [InlineData("a bound below the first window", 1024, true, false, false)]
    [InlineData("a bound between two windows", 100_000, true, false, false)]
    [InlineData("a reference the bound's edge parts", 1024, true, false, false)]
    [InlineData("the file's end in the stream's data, where the first window ends", 0, false, true, true)]
    [InlineData("a source that gives the first window short", 0, false, false, true)]
    public void A_rebuild_reports_MaxTrailerLength_at_a_cross_reference_stream_only_where_the_bound_and_not_the_file_s_end_or_its_source_ends_what_it_reads(
        string shape, int bound, bool cut, bool rootMerged, bool found)
    {
        // A rebuild reads a cross-reference stream's header and dictionary through a window of 64 KB from the header, or of
        // MaxTrailerLength where it is lower, grown eightfold up to MaxTrailerLength while they run past it (#355). Only the
        // bound cuts them: /Root, past 2,000 or 120,000 spaces after /ID, or the reference the bound's edge parts, which is
        // dropped (#279), is not merged, the guard is reported at the header, and no catalog is looked for in its place. Where
        // the file ends where a window of 64 KB from the header ends, five bytes into the stream's data, or where the source
        // gives that window short, the bytes read hold the end of the data, as every window does: nothing is reported, the
        // keys read are merged, and a /Root they do not hold is looked for.
        const string Opening = "7 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] ";
        const string Id = "/ID [<01> <02>] ";
        const string Closing = " /Length 56 >>\nstream\n";
        const string Rooted = "/Root 1 0 R " + Id;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var entries = shape switch
        {
            "a bound below the first window" => Id + new string(' ', 2_000) + "/Root 1 0 R",
            "a bound between two windows" => Id + new string(' ', 120_000) + "/Root 1 0 R",
            "a reference the bound's edge parts" => Id + new string(' ', bound - Opening.Length - Id.Length - "/Root 1".Length) + "/Root 1 0 R",
            "a source that gives the first window short" => Id + new string(' ', 1_000) + "/Root 1 0 R",
            _ => Rooted + new string(' ', PdfFileReader.XRefWindow - Opening.Length - Rooted.Length - Closing.Length - 5),
        };
        var stream = (int)file.CrossReferenceStream(7, 8, rows, entries);
        var text = Encoding.Latin1.GetString(file.Bytes);
        text = shape switch
        {
            "the file's end in the stream's data, where the first window ends" => text[..(stream + PdfFileReader.XRefWindow)],
            _ => text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "%" + new string('x', PdfFileReader.XRefWindow) + "\nstartxref\n9\n%%EOF\n",
        };
        var limits = bound > 0 ? PdfReaderLimits.Default with { MaxTrailerLength = bound } : PdfReaderLimits.Default;
        var shortened = shape == "a source that gives the first window short";
        using var source = new ShortCountSource(
            Encoding.Latin1.GetBytes(text), (offset, held) => shortened && offset == stream && held == PdfFileReader.XRefWindow ? 100 : held);

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.ID).Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.Root).Should().Be(rootMerged || found);
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer).Select(diagnostic => diagnostic.Position)
            .Should().Equal(cut ? [stream] : []);
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().Be(found && !rootMerged);
        document.Catalog.Should().BeSameAs(cut ? null : document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Fact]
    public void A_rebuild_looks_for_a_catalog_where_the_root_an_older_trailer_gives_leads_to_none_whatever_a_cut_cross_reference_stream_hides()
    {
        // Two cross-reference streams, which only a rebuild finds, startxref naming no section: the older gives /Root 2 0 R,
        // the page tree, and the newer gives its /Root after an /Index of 9,000 pairs, past the 64 KB MaxTrailerLength lets
        // the rebuild read. The trailer holds the older stream's /Root, which leads to no catalog: the rebuild looks for one,
        // as for any /Root that leads to none. Only a /Root no trailer it merged gives may lie past the cut (#355).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        file.CrossReferenceStream(7, 8, rows, "/Root 2 0 R");
        var newest = file.CrossReferenceStream(8, 9, rows, "/Index [" + string.Concat(Enumerable.Repeat("10000 1 ", 9_000)) + "] /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n9\n%%EOF\n");

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer).Select(diagnostic => diagnostic.Position)
            .Should().Equal([newest]);
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeTrue();
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Theory]
    [InlineData("7 0 obj\n<< /Type /XRef /Size 3 /W [1 4 2] /Root 1 0 R /ID [<01> <02>] /Length 0 >>\nstream\n\nendstream\nendobj\n")]
    [InlineData("trailer\n<< /Size 3 /Root 1 0 R /ID [<01> <02>] >>\n")]
    public void A_trailer_a_rebuild_finds_at_a_headerless_file_s_first_byte_is_merged(string first)
    {
        // A file that lost its header starts with a cross-reference stream's header, or a trailer keyword, and startxref names
        // no section. The rebuild merges the trailer there as any other, no attached file's data lying before it (#354).
        var text = first + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "startxref\n999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.HeaderMissing).Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.ID).Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeFalse();
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Fact]
    public void A_rebuild_the_source_failed_run_again_where_no_guard_cuts_a_cross_reference_stream_looks_for_the_catalog_the_cut_had_hidden()
    {
        // The chain's only section, cross-reference stream 7, gives no /Root, and places object 5 inside object 2's header:
        // the reader takes object 1 for the catalog as the document opens. A read of object 5 rebuilds the index, merging
        // stream 7, then stream 6, whose dictionary lies past 64 KB of white space after its header, which MaxTrailerLength
        // cuts, then the trailer keyword at the file's start, which the source fails to give. The read throws, and the next
        // runs the rebuild again, the source now giving stream 6's window short, which holds the end of the data: no guard
        // cuts it, and the catalog the cut had hidden is looked for, a cut the rebuild met before its source failed standing
        // for nothing (#167, #355).
        var file = new HandWrittenFile(version: "1.5");
        file.Raw("trailer\n<< /Info 3 0 R >>\n");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var older = file.CrossReferenceStream(6, 8, rows, "/Root 1 0 R", header: "6 0 obj" + new string(' ', PdfFileReader.XRefWindow));
        rows[5] = (1, rows[2].Field2 + 2, 0);
        file.CrossReferenceStream(7, 8, rows, "/ID [<01> <02>]");
        var bytes = file.Bytes;
        var keyword = Encoding.Latin1.GetString(bytes).IndexOf("trailer", StringComparison.Ordinal) + "trailer".Length;
        var (armed, failed) = (false, false);
        using var source = new ShortCountSource(bytes, (offset, held) =>
        {
            if (armed && offset == keyword)
            {
                (armed, failed) = (false, true);
                throw new IOException("The source failed.");
            }

            return failed && offset == older && held == PdfFileReader.XRefWindow ? 100 : held;
        });
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.CatalogFoundAs.Should().Be(1);
        armed = true;

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(5))).Should().Throw<IOException>();
        _ = document.GetObject(new PdfObjectId(5));

        document.WasRepaired.Should().BeTrue();
        document.Reader.HasCatalog.Should().BeTrue();
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitTrailer).Should().BeFalse();
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerRootRecovered).Should().BeTrue();
    }

    [Theory]
    [InlineData("<< /K 1 >> ", "streamline", "")]
    [InlineData("<< /K 1 >> ", "streamX", "")]
    [InlineData("[<< /K 1 >> ", "streamline", "]")]
    [InlineData("[<< /K 1 >> ", "streamX", "]")]
    public void A_keyword_longer_than_stream_a_rebuilt_trailer_s_window_cuts_after_a_nested_dictionary_ends_nothing_wherever_the_edge_falls_and_is_not_noted(
        string opening, string word, string closing)
    {
        // A rebuild's scan for trailers parses the dictionary after each trailer keyword through a window of 64 KB, which a
        // longer trailer runs past, what lies past it unread (#49). Here the window's edge falls 5, 6 or 7 bytes into a
        // keyword the file spells longer than stream, after a dictionary /S holds, or an array /S holds starts with. The
        // file says the keyword goes on past the edge: even cut to "stream", it is no stream nested in the trailer, and ends
        // nothing of it. The trailer is the same wherever the edge falls, /S as far as it was read, and what the edge cut
        // short is not noted (#171).
        var held = new List<string>();

        foreach (var inside in (int[])[5, 6, 7])
        {
            var (document, _, _) = OpenTrailerWhoseWindowEndsInside(opening, word, closing, inside);

            using (document)
            {
                document.WasRepaired.Should().BeTrue();
                document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Root", "Pad", "S");
                document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal));
                held.Add(string.Create(CultureInfo.InvariantCulture, $"{document.Trailer.GetRaw(PdfName.Get("S"))}"));
            }
        }

        held.Should().AllBe(held[0], "the edge cuts the keyword 6 bytes in as it does 5 or 7 bytes in");
    }

    [Theory]
    [InlineData("<< /K 1 >> ", "stream\nabc\nendstream", "")]
    [InlineData("[<< /K 1 >> ", "stream abc endstream", "]")]
    public void A_stream_keyword_a_rebuilt_trailer_s_window_ends_on_after_a_nested_dictionary_ends_the_trailer_there_and_is_noted_once(
        string opening, string word, string closing)
    {
        // As above, the window's edge falls 6 bytes into what follows a dictionary /S holds, here the stream keyword itself:
        // the file says the keyword ends there, so that it is the keyword of a stream nested in the trailer, which ends the
        // parse, /S and the keys after it not merged, and is noted once, where the keyword starts (#171).
        var (document, keyword, at) = OpenTrailerWhoseWindowEndsInside(opening, word, closing, 6);

        using (document)
        {
            document.WasRepaired.Should().BeTrue();
            document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Root", "Pad");
            var noted = document.Diagnostics.Should()
                .ContainSingle(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)).Which;
            noted.Code.Should().Be(PdfDiagnosticCode.SyntaxUnexpectedToken);
            noted.Position.Should().Be(at);
            noted.Message.Should().StartWith(string.Create(
                CultureInfo.InvariantCulture,
                $"A stream inside the dictionary after the trailer keyword at offset {keyword} ends what the rebuild merges of it"));
        }
    }

    [Fact]
    public void Prefers_the_newest_definition_after_an_incremental_update()
    {
        var original = SampleDocument().BuildClassic(rootNumber: 1);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(
            original,
            rootNumber: 1,
            [(4, "<< /Length 20 >>\nstream\nBT (Au revoir) Tj ET\nendstream")]);

        using var document = new PdfReader().Open(updated);

        document.WasRepaired.Should().BeFalse();
        PageContent(document).Should().Be("BT (Au revoir) Tj ET");
    }

    [Fact]
    public void Stops_when_the_chain_of_sections_loops()
    {
        var original = SampleDocument().BuildClassic(rootNumber: 1);
        var looping = TestPdfBuilder.AppendIncrementalUpdate(
            original,
            rootNumber: 1,
            [(4, "<< /Length 18 >>\nstream\nBT (Bonjour) Tj ET\nendstream")],
            pointPreviousAtSelf: true);

        using var document = new PdfReader().Open(looping);

        document.Catalog.Required();
        document.Diagnostics.Contains(PdfDiagnosticCode.XRefChainCycle).Should().BeTrue();
    }

    [Theory]
    [InlineData("0000099999")]
    [InlineData("-000000001")]
    public void Reports_an_entry_outside_the_file_with_no_position_and_its_offset_in_the_message(string offset)
    {
        // No position in the file names an entry the index keeps without where it was read (#187).
        var template = PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n" + offset + " 00000 n \n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        using var document = new PdfReader().Open(PdfTemplate.Build(template));
        document.GetObject(new PdfObjectId(4));

        var report = document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.XRefEntryOutOfRange).Which;
        report.Position.Should().Be(-1);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The entry of object 4 places it at offset {long.Parse(offset, CultureInfo.InvariantCulture)}, outside the file."));
    }

    [Fact]
    public void Reads_a_file_that_starts_with_junk_before_the_header()
    {
        var original = SampleDocument().BuildClassic(rootNumber: 1);
        var prefixed = Encoding.ASCII.GetBytes("garbage bytes from a broken download\n").Concat(original).ToArray();

        using var document = new PdfReader().Open(prefixed);

        document.Catalog.Required();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void Refuses_an_encrypted_document_with_a_typed_exception()
    {
        var builder = SampleDocument().WithObject(9, "<< /Filter /Standard /V 1 /R 2 /P -1 >>");
        var bytes = builder.BuildClassic(rootNumber: 1);
        var encrypted = Encoding.Latin1.GetString(bytes)
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Encrypt 9 0 R >>", StringComparison.Ordinal);

        FluentThrow<PdfEncryptedException>(() => new PdfReader().Open(Encoding.Latin1.GetBytes(encrypted)));
    }

    [Fact]
    public void Refuses_an_empty_input()
    {
        FluentThrow<PdfFormatException>(() => new PdfReader().Open(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public void A_reader_handed_an_empty_source_finds_no_header_and_rebuilds_an_index_that_stays_empty()
    {
        // A document refuses an empty input before any reader sees it; handed one all the same, the reader finds
        // neither a header nor a startxref, and says so.
        var diagnostics = new PdfDiagnostics();
        var reader = new PdfFileReader(
            PdfFileSource.FromMemory(ReadOnlyMemory<byte>.Empty),
            diagnostics,
            new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false),
            cacheCapacity: 64,
            ownsSource: true);
        reader.Open();

        reader.ObjectCount.Should().Be(0);
        reader.WasRepaired.Should().BeTrue();
        reader.Structure.StartXRefPosition.Should().Be(-1);
        diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Message, diagnostic.Position)).Should().Equal(
            (PdfDiagnosticCode.HeaderMissing, "The file has no PDF header (%PDF-) in its first 4096 bytes; its offsets were counted from its first byte.", -1L),
            (PdfDiagnosticCode.XRefRebuilt, "The cross-reference index was rebuilt by scanning the file.", -1L));
    }

    [Theory]
    [InlineData("%PDF.1.7\n")]
    [InlineData("")]
    public void A_file_without_a_header_is_read_through_its_table_and_its_header_reported_as_a_repair(string header)
    {
        // Nothing is rebuilt for a missing header: the file's offsets count from its first byte, as from a header
        // there (#187).
        using var document = new PdfReader().Open(PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7\n", header, StringComparison.Ordinal)));

        document.Catalog.Should().NotBeNull();
        document.WasRepaired.Should().BeFalse();
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.HeaderMissing);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
        report.Position.Should().Be(0);
        document.Diagnostics.Contains(PdfDiagnosticCode.XRefRebuilt).Should().Be(document.WasRepaired);
    }

    [Fact]
    public void Does_not_read_stream_data_until_it_is_asked_for()
    {
        var payload = new string('A', 500_000);
        var builder = SampleDocument(content: payload);
        var source = new CountingSource(builder.BuildClassic(rootNumber: 1));

        using var document = new PdfReader().Open(source, ownsSource: false);

        var afterOpen = source.BytesRead;
        afterOpen.Should().BeLessThan(200_000);

        var stream = Page(document).GetStream(PdfName.Contents).Required();
        stream.GetRawBytes().Length.Should().Be(payload.Length);

        source.BytesRead.Should().BeGreaterThan(afterOpen + payload.Length - 1);
    }

    [Fact]
    public void Stream_data_a_file_lost_after_its_dictionary_was_read_is_read_as_far_as_the_file_still_goes()
    {
        // The file is cut five bytes into the page's content once its dictionary is read: the data is those five bytes,
        // not the eighteen its /Length gives with zeros where the rest was.
        var bytes = SampleDocument().BuildClassic(rootNumber: 1);
        var source = new CutShortSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: true);
        var stream = Page(document).GetStream(PdfName.Contents).Required();

        source.CutAt((int)PdfTemplate.OffsetOf(bytes, "BT (Bonjour)") + 5);

        Encoding.ASCII.GetString(stream.GetRawBytes().Span).Should().Be("BT (B");
    }

    public static TheoryData<string, string> StreamKinds()
    {
        var kinds = new[]
        {
            "a memory stream written to", "a memory stream that shows its buffer", "a memory stream that hides its buffer",
            "a memory stream whose buffer starts past an origin", "a stream derived from a memory stream", "a buffered stream",
            "a file stream",
        };
        var data = new TheoryData<string, string>();

        foreach (var kind in kinds)
        {
            foreach (var place in new[] { "at its start", "at its end", "partly read", "past its end" })
            {
                data.Add(kind, place);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(StreamKinds))]
    public void Opens_a_seekable_stream_from_its_start_wherever_it_stands(string kind, string place)
    {
        var bytes = SampleDocument().BuildClassic(rootNumber: 1);
        var path = kind == "a file stream" ? Path.GetTempFileName() : null;

        try
        {
            using var stream = SeekableStream(kind, bytes, path);
            stream.Position = place switch
            {
                "at its start" => 0,
                "at its end" => stream.Length,
                "partly read" => 5,
                _ => stream.Length + 100,
            };

            using var document = new PdfReader().Open(stream);

            PageContent(document).Should().Be("BT (Bonjour) Tj ET");
            document.ObjectCount.Should().Be(5, "objects 1 to 4, and the free head of the table");
            document.Diagnostics.Should().BeEmpty("the stream is the file from its first byte");
        }
        finally
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
    }

    [Theory]
    [InlineData("a memory stream written to")]
    [InlineData("a memory stream that hides its buffer")]
    [InlineData("a file stream")]
    public void A_seekable_stream_holds_what_comes_before_the_header_whatever_was_read_of_it(string kind)
    {
        var bytes = Encoding.Latin1.GetBytes(new string('x', 100) + "\n").Concat(SampleDocument().BuildClassic(rootNumber: 1)).ToArray();
        var path = kind == "a file stream" ? Path.GetTempFileName() : null;

        try
        {
            using var stream = SeekableStream(kind, bytes, path);
            stream.Position = 101;

            using var document = new PdfReader().Open(stream);

            PageContent(document).Should().Be("BT (Bonjour) Tj ET");
            document.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Position))
                .Should().Equal((PdfDiagnosticCode.XRefOffsetAdjusted, 101L));
        }
        finally
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Opens_a_stream_that_cannot_seek_from_where_it_stands(int prefix)
    {
        var file = SampleDocument().BuildClassic(rootNumber: 1);
        var bytes = Encoding.Latin1.GetBytes(new string('x', prefix)).Concat(file).ToArray();
        using var stream = new ForwardOnlyStream(new MemoryStream(bytes));
        stream.ReadExactly(new byte[prefix]);

        using var document = new PdfReader().Open(stream);

        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
        document.Diagnostics.Should().BeEmpty("what was read of it before is not the file's");
    }

    [Fact]
    public void A_seekable_stream_is_copied_into_an_array_of_its_length()
    {
        using var stream = new DerivedMemoryStream();
        stream.Write(new byte[1_000_001]);
        using (PdfFileSource.FromStream(stream))
        {
            // Warmed up first: the pool's buffer for the copy is not what is measured.
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        using var source = PdfFileSource.FromStream(stream);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        source.Length.Should().Be(1_000_001);
        allocated.Should().BeLessThan(1_250_000, "the copy is sized from the stream's length, not grown by doubling");
    }

    [Fact]
    public void A_seekable_stream_longer_than_an_array_holds_is_copied_as_it_reads()
    {
        // A stream that says it is longer than any array: its copy is not sized from what it says.
        using var stream = new OverlongStream(SampleDocument().BuildClassic(rootNumber: 1));

        using var document = new PdfReader().Open(stream);

        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void A_stream_that_cannot_seek_and_was_read_to_its_end_is_empty()
    {
        using var stream = new ForwardOnlyStream(new MemoryStream(SampleDocument().BuildClassic(rootNumber: 1)));
        stream.CopyTo(Stream.Null);

        FluentActions.Invoking(() => new PdfReader().Open(stream))
            .Should().Throw<PdfFormatException>().WithMessage("The input is empty.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_a_memory_stream_itself_is_read_in_its_buffer(bool derived)
    {
        // A derived memory stream may lend its buffer again once disposed, as a pooled one does: it is copied, and what is
        // written over its buffer after the document opened reaches none of the document's objects.
        var bytes = SampleDocument().BuildClassic(rootNumber: 1);
        using var stream = derived ? new DerivedMemoryStream() : new MemoryStream();
        stream.Write(bytes);

        using var document = new PdfReader().Open(stream);
        var content = Page(document).GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>().Subject;
        stream.GetBuffer().AsSpan(0, bytes.Length).Fill((byte)'z');

        (content.Resolve() is PdfStream).Should().Be(derived, "a document read in the caller's buffer reads what is there now");
    }

    private static Stream SeekableStream(string kind, byte[] bytes, string? path)
    {
        switch (kind)
        {
            case "a memory stream written to":
                var written = new MemoryStream();
                written.Write(bytes);
                return written;

            case "a memory stream that shows its buffer":
                return new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: true);

            case "a memory stream that hides its buffer":
                return new MemoryStream(bytes);

            case "a memory stream whose buffer starts past an origin":
                var padded = Encoding.Latin1.GetBytes(new string('x', 37)).Concat(bytes).ToArray();
                return new MemoryStream(padded, 37, bytes.Length, writable: false, publiclyVisible: true);

            case "a stream derived from a memory stream":
                var derived = new DerivedMemoryStream();
                derived.Write(bytes);
                return derived;

            case "a buffered stream":
                return new BufferedStream(new MemoryStream(bytes));

            default:
                File.WriteAllBytes(path!, bytes);
                return new FileStream(path!, FileMode.Open, FileAccess.Read);
        }
    }

    /// <summary>A memory stream of a type derived from it, as a pooled one is.</summary>
    private sealed class DerivedMemoryStream : MemoryStream;

    /// <summary>A memory stream that says it is longer than any array can be.</summary>
    private sealed class OverlongStream(byte[] buffer) : MemoryStream(buffer)
    {
        public override long Length => (long)Array.MaxLength + 1;
    }

    /// <summary>A stream that can be read forward only, as a network response is.</summary>
    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_source_reads_nothing_outside_itself(bool fromFile)
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, "%PDF"u8.ToArray());
            using var source = fromFile ? PdfFileSource.FromFile(path) : PdfFileSource.FromMemory("%PDF"u8.ToArray());
            var buffer = new byte[4];

            source.Read(-1, buffer).Should().Be(0);
            source.Read(4, buffer).Should().Be(0);
            source.Read(1, buffer).Should().Be(3);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(-1, 4)]
    [InlineData(4, 4)]
    [InlineData(0, 0)]
    [InlineData(0, -1)]
    public void A_source_gives_an_empty_window_for_a_range_outside_itself_or_of_no_length(long offset, int length)
    {
        using var source = PdfFileSource.FromMemory("%PDF"u8.ToArray());

        using var window = source.GetWindow(offset, length);

        window.Length.Should().Be(0);
        window.Offset.Should().Be(0);
    }

    [Theory]
    [InlineData(-1, 2, false)]
    [InlineData(0, -1, false)]
    [InlineData(3, 2, false)]
    [InlineData(5, 0, false)]
    [InlineData(1, 3, true)]
    [InlineData(4, 0, true)]
    public void A_source_in_memory_lends_only_a_range_it_holds_whole(long offset, int length, bool lent)
    {
        // A stream's data is lent where it lies in a file in memory (#170). The reader asks only for data that starts in the
        // file and whose length it clamped to the file, which no file can make otherwise: a range before the source, of a
        // negative length, or running past its end is lent nothing, rather than sliced out of bytes the source does not hold.
        // An empty range at its end is lent as empty.
        var data = "%PDF"u8.ToArray();
        using var source = PdfFileSource.FromMemory(data);

        source.TryLend(offset, length, out var memory).Should().Be(lent);
        memory.ToArray().Should().Equal(lent ? data.AsSpan((int)offset, length).ToArray() : []);
    }

    [Fact]
    public void A_stream_s_data_is_read_from_the_file_each_time_it_is_asked_for_and_kept_by_nothing()
    {
        // A stream's data was read once and kept with the stream for as long as the stream was held, by the object cache or
        // by the caller (#170). It is read each time it is asked for: a file in memory lends it where it lies, and any other
        // source is read again.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, string.Empty, new string('A', 20_000))
            .BuildClassic(rootNumber: 1);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();
        var before = source.BytesRead;

        var first = stream.GetRawBytes().ToArray();
        var second = stream.GetRawBytes().ToArray();

        first.Should().Equal(second);
        first.Should().HaveCount(20_000).And.OnlyContain(value => value == (byte)'A');
        (source.BytesRead - before).Should().Be(40_000, "the data is read each time it is asked for");

        using var inMemory = new PdfReader().Open(file);
        var lent = inMemory.GetObject(new PdfObjectId(3)).AsStream().Required().GetRawBytes();
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray(lent, out var segment).Should().BeTrue();
        segment.Array.Should().BeSameAs(file, "a file in memory lends the data where it lies");
    }

    [Fact]
    public void Disposing_a_document_twice_is_harmless()
    {
        var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1));

        document.Dispose();
        FluentActions.Invoking(document.Dispose).Should().NotThrow();
    }

    public static TheoryData<string> Openings() =>
        new("bytes", "a stream it copies", "a memory stream it reads in place", "a path", "a source it does not own");

    [Theory]
    [MemberData(nameof(Openings))]
    public void A_disposed_document_answers_nothing_but_its_diagnostics_nor_does_what_was_taken_from_it(string opening)
    {
        var bytes = HeldObjectsDocument();
        var path = opening == "a path" ? Path.GetTempFileName() : null;

        try
        {
            if (path is not null)
            {
                File.WriteAllBytes(path, bytes);
            }

            using var stream = opening switch
            {
                "a stream it copies" => new MemoryStream(bytes),
                "a memory stream it reads in place" => new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: true),
                _ => null,
            };
            using var source = opening == "a source it does not own" ? new CountingSource(bytes) : null;
            var document = opening switch
            {
                "bytes" => new PdfReader().Open(bytes),
                "a path" => new PdfReader().Open(path!),
                "a source it does not own" => new PdfReader().Open(source!, ownsSource: false),
                _ => new PdfReader().Open(stream!),
            };

            // Taken before: a page, cached; its content stream, cached and its data read; a stream whose data was not
            // read; an object of an object stream read, so cached, and one of the same stream not read. A stream an object
            // stream holds, which ISO 32000-1 forbids, reads as null, as does an array there holding one (#161).
            var page = document.GetObject(new PdfObjectId(3)).AsDictionary().Required();
            var contents = page.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>().Subject;
            var read = contents.Resolve().Should().BeOfType<PdfStream>().Subject;
            read.GetRawBytes().Length.Should().Be(18);
            var unread = document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfStream>().Subject;
            var states = page.GetDictionary(PdfName.Get("Resources")).Required().GetDictionary(PdfName.Get("ExtGState")).Required();
            states.GetDictionary(PdfName.Get("A")).Should().NotBeNull();
            var packed = states.GetRaw(PdfName.Get("A")).Should().BeOfType<PdfReference>().Subject;
            var packedUnread = states.GetRaw(PdfName.Get("B")).Should().BeOfType<PdfReference>().Subject;
            document.GetObject(new PdfObjectId(8)).Should().BeSameAs(PdfNull.Instance);
            document.GetObject(new PdfObjectId(9)).Should().BeSameAs(PdfNull.Instance);
            using var numbers = document.ObjectNumbers.GetEnumerator();
            numbers.MoveNext().Should().BeTrue();

            document.Dispose();

            document.Diagnostics.Select(entry => entry.Code).Should().Equal(
                [PdfDiagnosticCode.ObjectStreamMemberStream, PdfDiagnosticCode.ObjectStreamMemberStream],
                "the record of the reading keeps answering");
            Disposed(() => document.Trailer);
            Disposed(() => document.Catalog);
            Disposed(() => document.Version);
            Disposed(() => document.WasRepaired);
            Disposed(() => document.ObjectCount);
            Disposed(() => document.ObjectNumbers);
            Disposed(() => document.IsEncrypted);
            Disposed(() => document.GetObject(new PdfObjectId(3)));
            Disposed(() => document.GetObject(new PdfObjectId(2)));
            Disposed(() => document.GetObject(3));
            Disposed(() => document.GetObject(2));
            Disposed(() => numbers.MoveNext());
            Disposed(() => contents.Resolve());
            Disposed(() => packed.Resolve());
            Disposed(() => packedUnread.Resolve());
            Disposed(() => states.GetDictionary(PdfName.Get("B")));
            Disposed(() => page.GetStream(PdfName.Contents));
            Disposed(() => read.GetRawBytes());
            Disposed(() => read.Decode(document.Diagnostics));
            Disposed(() => unread.GetRawBytes());

            read.RawLength.Should().Be(18, "what was handed out stays the caller's");
            read.ToString().Should().Be("<<stream of 18 bytes>>");
            page.ToString().Should().Be("<</Type /Page ... 5 entries>>");
            FluentActions.Invoking(document.Dispose).Should().NotThrow();
            source?.Disposals.Should().Be(0, "a source the document did not own stays the caller's");
        }
        finally
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }

        static void Disposed(Func<object?> act) =>
            FluentActions.Invoking(act).Should().Throw<ObjectDisposedException>()
                .Which.ObjectName.Should().Be(typeof(PdfDocument).FullName);
    }

    [Fact]
    public void What_was_taken_from_a_document_read_in_the_caller_s_memory_reads_none_of_what_it_holds_once_disposed()
    {
        // The caller reuses its buffer once the document is disposed, as a pool does: a reference or a stream taken
        // before reads neither the bytes the document was read from nor those the caller wrote since.
        var buffer = HeldObjectsDocument();
        var document = new PdfReader().Open(buffer);
        var contents = document.GetObject(new PdfObjectId(3)).AsDictionary().Required().GetRaw(PdfName.Contents)!;
        var unread = document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfStream>().Subject;

        document.Dispose();
        SampleDocument("BT (Another file) Tj ET").BuildWithXRefStream(rootNumber: 1).CopyTo(buffer, 0);

        FluentActions.Invoking(contents.Resolve).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => unread.GetRawBytes()).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Closing_a_reader_again_does_nothing_more()
    {
        var source = new CountingSource(SampleDocument().BuildClassic(rootNumber: 1));
        var reader = new PdfFileReader(
            source,
            new PdfDiagnostics(),
            new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false),
            cacheCapacity: 64,
            ownsSource: true);
        reader.Open();

        reader.Close();
        var closed = reader.Source;
        reader.Close();

        source.Disposals.Should().Be(1, "the source the reader owns is released once");
        reader.Source.Should().BeSameAs(closed, "a second close changes nothing the first left");
        FluentActions.Invoking(() => reader.GetObject(new PdfObjectId(1))).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void Disposing_lets_go_of_the_index_the_object_streams_and_what_was_noted_of_each_object()
    {
        // A stream whose /Length is wrong and an object that lost its endobj, read before: what the reader noted of
        // them, its index and the object streams it decoded go once the document is disposed.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 99 >>\nstream\nBT (Bonjour) Tj ET\nendstream")
            .WithObject(5, "<< /Type /ExtGState /CA 1 >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5]);
        var damaged = Encoding.Latin1.GetString(file).Replace("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>\nendobj", "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>\n      ", StringComparison.Ordinal);
        var document = new PdfReader().Open(Encoding.Latin1.GetBytes(damaged));
        var reader = document.Reader;

        foreach (var number in document.ObjectNumbers.ToList())
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        reader.TryGetStreamLengthFault(4, out _).Should().BeTrue("the stream's /Length was found wrong");
        reader.IsEndObjMissing(3, out _).Should().BeTrue("the page lost its endobj");
        reader.ObjectStreamBytes.Should().BePositive();

        document.Dispose();

        reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
        reader.IsEndObjMissing(3, out _).Should().BeFalse();
        reader.ObjectStreamBytes.Should().Be(0);
        reader.ObjectCount.Should().Be(0);
        reader.ChainIndex.Required().Count.Should().Be(0, "the copy of the chain's index goes as well");
    }

    [Fact]
    public void Disposing_lets_go_of_the_copy_of_the_chain_s_index()
    {
        // Every row three bytes off: each object is found near it, and the reader keeps the chain's index beside its own.
        var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1, offsetError: 3));
        var reader = document.Reader;

        foreach (var number in document.ObjectNumbers.ToList())
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        document.WasRepaired.Should().BeFalse("each object was found near its row");
        reader.ChainIndex.Should().NotBeSameAs(reader.Index, "the reader corrected its own index");

        document.Dispose();

        reader.ChainIndex.Required().Count.Should().Be(0);
    }

    [Fact]
    public void A_reference_s_source_cannot_close_the_document_s_file()
    {
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, HeldObjectsDocument());
            using var document = new PdfReader().Open(path);
            var page = document.GetObject(new PdfObjectId(3)).AsDictionary().Required();
            var contents = page.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>().Subject;

            (contents.Source as IDisposable)?.Dispose();

            contents.Source.Should().NotBeAssignableTo<IDisposable>("no holder of a reference may close the document's file");
            contents.Resolve().Should().BeOfType<PdfStream>().Which.GetRawBytes().Length.Should().Be(18);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Every_reference_a_document_reads_resolves_through_one_source_that_reads_the_document()
    {
        // A table's trailer, an object written directly, a member of an object stream, and a /Root a rebuild sets: each
        // reference carries the document's own source, never the reader behind it (#191).
        using var packed = new PdfReader().Open(
            new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
                .BuildWithXRefStream(rootNumber: 1, compressedObjects: [1]));
        using var rebuilt = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1, includeXRef: false));

        rebuilt.WasRepaired.Should().BeTrue("a file without a table is rebuilt, and the rebuild sets the trailer's /Root");

        foreach (var document in new[] { packed, rebuilt })
        {
            var root = document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Subject;
            var pages = document.Catalog.Required().GetRaw(PdfName.Pages).Should().BeOfType<PdfReference>().Subject;
            var source = root.Source.Required();

            pages.Source.Should().BeSameAs(source, "one document, one source");
            source.GetType().Name.Should().NotBe("PdfFileReader", "a reference does not hand the reader out");
            source.Should().NotBeAssignableTo<IDisposable>("no holder of a reference may close the document");
            source.GetObject(root.Id).Should().BeSameAs(document.GetObject(root.Id), "the source reads what the document reads");
            pages.Resolve().Should().BeSameAs(document.GetObject(pages.Id));
        }
    }

    [Fact]
    public void The_reader_behind_a_source_is_the_document_s_or_a_reader_read_for_no_document_and_no_other_source_has_one()
    {
        // What the filter chain asks of a reference's source, to learn whether a guard left the object it names unread: a
        // document's source gives the document's reader; a reader built for no document, which its references carry, is
        // its own; any other source, or none, has no reader behind it.
        using var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1));
        var documentSource = document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Subject.Source;
        var reader = new PdfFileReader(
            PdfFileSource.FromMemory(SampleDocument().BuildClassic(rootNumber: 1)),
            new PdfDiagnostics(),
            new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false),
            cacheCapacity: 64,
            ownsSource: true);
        reader.Open();
        var readerSource = reader.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Subject.Source;

        PdfFileReader.Behind(documentSource).Should().BeSameAs(document.Reader);
        readerSource.Should().BeSameAs(reader, "a reader read for no document is its references' source");
        PdfFileReader.Behind(readerSource).Should().BeSameAs(reader);
        PdfFileReader.Behind(Substitute.For<IPdfObjectSource>()).Should().BeNull();
        PdfFileReader.Behind(null).Should().BeNull();
    }

    [Fact]
    public void Disposing_lets_go_of_what_the_document_kept_though_a_reference_taken_from_it_is_held()
    {
        var (held, cached, source) = OpenTakeAndDispose();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        cached.IsAlive.Should().BeFalse("the objects the document cached are let go");
        source.IsAlive.Should().BeFalse("and so is the file it was read from");
        GC.KeepAlive(held);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (PdfObject Held, WeakReference Cached, WeakReference Source) OpenTakeAndDispose()
    {
        var source = PdfFileSource.FromMemory(HeldObjectsDocument());
        var document = new PdfReader().Open(source, ownsSource: true);
        var page = document.GetObject(new PdfObjectId(3));
        var taken = (page.AsDictionary().Required().GetRaw(PdfName.Contents)!, new WeakReference(page), new WeakReference(source));

        document.Dispose();
        return taken;
    }

    /// <summary>
    /// A page whose content stream, a stream beside it, two objects of an object stream, and two streams an object stream
    /// holds, as no file should, are what a caller takes from a document before disposing of it.
    /// </summary>
    private static byte[] HeldObjectsDocument() =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(
                3,
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /ExtGState << /A 5 0 R /B 6 0 R >> >> >>")
            .Stream(4, string.Empty, "BT (Bonjour) Tj ET")
            .WithObject(5, "<< /Type /ExtGState /CA 1 >>")
            .WithObject(6, "<< /Type /ExtGState /CA 0.5 >>")
            .Stream(7, string.Empty, "q Q")
            .WithObject(8, "<< /Length 3 >>\nstream\nabc\nendstream")
            .WithObject(9, "[<< /Length 3 >>\nstream\nxyz\nendstream]")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6, 8, 9]);

    [Fact]
    public void Reads_a_cross_reference_stream_that_leaves_out_the_type_field()
    {
        // /W [0 4 2]: with no type field, every row is an object at an offset (ISO 32000-1, Table 17).
        var file = new List<byte>();
        void Append(string text) => file.AddRange(Encoding.Latin1.GetBytes(text));

        Append("%PDF-1.5\n");
        var catalog = file.Count;
        Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = file.Count;
        Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var stream = file.Count;
        Append("3 0 obj\n<< /Type /XRef /Size 4 /Index [1 3] /W [0 4 2] /Root 1 0 R /Length 18 >>\nstream\n");
        foreach (var offset in new[] { catalog, pages, stream })
        {
            file.AddRange([(byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
        }

        Append($"\nendstream\nendobj\nstartxref\n{stream}\n%%EOF\n");

        using var document = new PdfReader().Open(file.ToArray());

        document.WasRepaired.Should().BeFalse();
        document.Catalog.GetDictionary(PdfName.Pages).IsOfType(PdfName.Pages).Should().BeTrue();
    }

    [Theory]
    [InlineData("/Foo        ", true, 0, "Object stream 4 has data its filters could not decode; none of its objects can be read from it.")]
    [InlineData("[1]         ", true, 0, "Object stream 4 has data its filters could not decode; none of its objects can be read from it.")]
    [InlineData("/Foo        ", true, 90, "Object stream 4 has data its filters could not decode; none of its objects can be read from it.")]
    [InlineData("/Foo        ", false, 0, null)]
    [InlineData("/Foo        ", false, -1, "Object stream 4 has a header that holds something other than an object number and an offset after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it.")]
    public void An_object_stream_whose_filters_decode_nothing_of_its_data_is_reported_so_where_it_lists_none_of_its_objects(
        string filter, bool compressed, int headerChange, string? report)
    {
        // Object stream 4's data is compressed under a filter the library does not know, or an element of /Filter that names
        // none: read as the filters left it, it lists none of its objects — nor holds as many bytes as /First, the header
        // padded —, and the stream is reported as one whose data could not be decoded, not as a header fault (#403). Its
        // data plain, its header reads, and its objects are served, as a filter labeled wrongly gives them; a header that
        // breaks after its first pair serves that pair's object, and is reported as any header fault.
        var written = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildWithXRefStream(
                rootNumber: 1,
                compressedObjects: [2, 3],
                objectStreamHeader: header => headerChange switch { > 0 => header + new string(' ', headerChange), < 0 => header[..6] + "x ", _ => header },
                compressObjectStream: compressed,
                objectStreamEntries: compressed ? null : "/Filter /FlateDecode");
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(written).Replace("/Filter /FlateDecode", "/Filter " + filter, StringComparison.Ordinal)));

        (document.GetObject(new PdfObjectId(2)) is PdfDictionary).Should().Be(!compressed);
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Select(entry => entry.Message).Should().Equal(
            report is null ? [] : [report]);
    }

    [Fact]
    public void Reads_what_an_object_stream_header_lists_before_it_goes_wrong()
    {
        // The header lists object 2, then 3 at an offset that is not a number.
        var file = Packed(header => header[..6] + "x ");
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(2)).AsDictionary().IsOfType(PdfName.Pages).Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(ObjectStreamDataStart(file));
        report.Message.Should().Be(
            "Object stream 4 has a header that holds something other than an object number and an offset after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it.");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.SyntaxUnexpectedToken);
    }

    [Theory]
    [InlineData("4294967298")]
    [InlineData("92233720368547758082")]
    [InlineData("2147483648")]
    [InlineData("0")]
    [InlineData("-2")]
    public void Reads_no_member_an_object_stream_header_numbers_as_no_object_can_be(string number)
    {
        // The header lists object 2 under a number no object has: narrowed to an int, 4294967298 was 2, and
        // 92233720368547758082 wrapped to it (#157). A number past a long is a real, which ends the header as any token
        // other than an integer does.
        var file = Packed(header => number + header[1..]);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(2)).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which;
        report.Position.Should().Be(ObjectStreamDataStart(file));
        report.Message.Should().Be(number.Length > 19
            ? "Object stream 4 has a header that holds something other than an object number and an offset after 0 of the 2 objects its /N declares; none of its objects can be read from it."
            : $"Object stream 4 has a header that lists object {number} at offset 0, which no member can be, after 0 of the 2 objects its /N declares; none of its objects can be read from it.");
    }

    [Fact]
    public void Reads_an_object_stream_header_that_lists_the_largest_number_a_member_can_have()
    {
        // The header is read, whatever the entries then find in it.
        using var document = new PdfReader().Open(Packed(header => "2147483647 0 " + header[4..]));

        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable);
    }

    [Theory]
    [InlineData("6 0 7 0 ", "lists object 7 at offset 0, not past the offset of the object before it, 0")]
    [InlineData("6 6 7 0 ", "lists object 7 at offset 0, not past the offset of the object before it, 6")]
    [InlineData("6 0 7 99 ", "lists object 7 at offset 99, past what its {0} bytes of decoded data hold")]
    [InlineData("6 0 7 13 ", "lists object 7 at offset 13, past what its {0} bytes of decoded data hold")]
    public void Ends_an_object_stream_header_at_a_member_that_starts_before_the_one_before_it_ends_or_past_the_data(string header, string pair)
    {
        // The members are "(six)" at offset 0 and "(sevn)" at offset 6, thirteen bytes with their ends of line. Offsets must
        // increase (7.5.7), so that each member is read to the next one's start; an offset that does not, or a member that
        // would start at or past the end of the data, ends the header as a pair no member can have does (#160, #202).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(6, "(six)")
            .WithObject(7, "(sevn)")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [6, 7], objectStreamHeader: _ => header);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(6)).AsText().Should().Be(header.StartsWith("6 6", StringComparison.Ordinal) ? "sevn" : "six");
        document.GetObject(new PdfObjectId(7)).Should().BeSameAs(PdfNull.Instance);
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.ObjectStreamUnreadable);
        report.Position.Should().Be(ObjectStreamDataStart(file));
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"Object stream 8 has a header that {string.Format(CultureInfo.InvariantCulture, pair, header.Length + 13)}, after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it."));
    }

    [Theory]
    [InlineData("6 13 7 14 ")]
    [InlineData("6 2147483647 7 0 ")]
    public void Reads_none_of_an_object_stream_whose_first_member_starts_past_its_data(string header)
    {
        // Thirteen bytes of members: the first starts at their end, or past what an offset into them can reach.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(6, "(six)")
            .WithObject(7, "(sevn)")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [6, 7], objectStreamHeader: _ => header);
        var offset = header[2..header.IndexOf(" 7", StringComparison.Ordinal)];

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance);
        document.GetObject(new PdfObjectId(7)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"Object stream 8 has a header that lists object 6 at offset {offset}, past what its {header.Length + 13} bytes of decoded data hold, after 0 of the 2 objects its /N declares; none of its objects can be read from it."));
    }

    [Theory]
    [InlineData("/Type /XObj  ")]
    [InlineData("/Kind /ObjStm")]
    public void Reads_none_of_the_members_of_a_stream_that_is_not_of_type_object_stream(string type)
    {
        // The validator and the rebuild read no member from such a stream, nor does the reader (#274). The replacement
        // keeps every offset.
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Packed(header => header)).Replace("/Type /ObjStm", type, StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.Reader.KeptObjectStreamData(4).IsEmpty.Should().BeTrue("the reader keeps the stream as one that serves no object, and no data of it");
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which;
        report.Position.Should().Be(Encoding.Latin1.GetString(file).IndexOf("stream\n", Encoding.Latin1.GetString(file).IndexOf("/N 2", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length);
        report.Message.Should().Be("Object stream 4 is a stream that is not of /Type /ObjStm; none of its objects can be read from it.");
    }

    [Fact]
    public void Finds_an_object_its_entry_misplaces_at_the_first_place_its_object_stream_lists_it()
    {
        // Object 6 is listed twice, at indexes 0 and 1, and its entry gives index 5: it is the first that is read.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(6, "(six)")
            .WithObject(7, "(sevn)")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [6, 7], objectStreamHeader: _ => "6 0 6 6 ");
        var text = Encoding.Latin1.GetString(file);
        var rows = text.IndexOf("stream\n", text.IndexOf("/Type /XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length;
        file[rows + (6 * 7) + 6] = 5;

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(6)).AsText().Should().Be("six");
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "Object 6 is at index 0 of object stream 8, not at index 5, where the cross-reference index places it.");
    }

    [Theory]
    [InlineData(-5L, false)]
    [InlineData(2147483648L, false)]
    [InlineData(4294967296L, true)]
    public void Reads_no_member_an_object_stream_header_places_where_no_member_can_start(long offset, bool fromItsOwn)
    {
        // Object 3's offset, negative, past an int, or its own plus 2^32, which narrowed to an int was its own again.
        var written = 0L;
        var file = Packed(header =>
        {
            var own = long.Parse(header.AsSpan(6, header.Length - 7), CultureInfo.InvariantCulture);
            written = fromItsOwn ? own + offset : offset;
            return string.Create(CultureInfo.InvariantCulture, $"{header[..6]}{written} ");
        });
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(2)).AsDictionary().IsOfType(PdfName.Pages).Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which.Message.Should().Be(
            string.Create(
                CultureInfo.InvariantCulture,
                $"Object stream 4 has a header that lists object 3 at offset {written}, which no member can be, after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it."));
    }

    [Fact]
    public void Reads_an_object_where_its_stream_s_header_lists_it_rather_than_where_the_index_says()
    {
        // The header lists 3 at index 0 and 2 at index 1; the index places 2 at index 0.
        var file = Packed(header => "3" + header[1..4] + "2" + header[5..]);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(2)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamMemberMoved).Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
        report.Position.Should().Be(ObjectStreamDataStart(file));
        report.Message.Should().Be("Object 2 is at index 1 of object stream 4, not at index 0, where the cross-reference index places it.");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.XRefOffsetAdjusted);
    }

    [Fact]
    public void Notes_the_place_a_stream_s_header_lists_a_member_the_index_misplaces_and_none_for_a_member_it_does_not_list()
    {
        // The header lists 3 at index 0 and 2 at index 1, swapped from the index: each read is noted where the header lists it.
        using (var swapped = new PdfReader().Open(Packed(header => "3" + header[1..4] + "2" + header[5..])))
        {
            _ = swapped.GetObject(new PdfObjectId(2));
            swapped.Reader.TryGetMovedMember(2, out var listed).Should().BeTrue();
            listed.Should().Be(1);
        }

        // The header lists 5 in place of 2, and 3 where the index places it: 2 is nowhere to be listed, 3 is where it is.
        using var document = new PdfReader().Open(Packed(header => "5" + header[1..]));
        document.GetObject(new PdfObjectId(2)).Should().BeSameAs(PdfNull.Instance);
        _ = document.GetObject(new PdfObjectId(3));

        document.Reader.TryGetMovedMember(2, out _).Should().BeFalse("the header lists object 2 nowhere, so no place is noted for it");
        document.Reader.TryGetMovedMember(3, out _).Should().BeFalse("object 3 is where the index places it");
    }

    [Fact]
    public void Reads_an_object_whose_index_lies_past_its_stream_s_header_where_the_header_lists_it()
    {
        // The header lists object 3 alone, at index 0, and ends there; the index places 3 at index 1.
        var file = Packed(header => header[4..]);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable)
            .Which.Message.Should().Be(
                "Object stream 4 has a header that ends after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it.");
        var moved = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamMemberMoved).Which;
        moved.Position.Should().Be(ObjectStreamDataStart(file));
        moved.Message.Should().Be("Object 3 is at index 0 of object stream 4, not at index 1, where the cross-reference index places it.");
    }

    [Fact]
    public void Places_a_fault_met_inside_an_object_stream_member_where_the_stream_s_data_starts()
    {
        // A byte of decoded data is no offset in the file: the report is placed at the stream, the byte in its message.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Rotate ) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3]);
        var dataStart = ObjectStreamDataStart(file);
        var stray = Encoding.Latin1.GetString(file).IndexOf(')', (int)dataStart) - dataStart;

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();

        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.SyntaxUnexpectedToken).Which;
        report.Position.Should().Be(dataStart);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"A token was found where a value was expected. It was met in object 3, at byte {stray} of object stream 4's decoded data."));
    }

    [Fact]
    public void Says_that_an_object_stream_s_data_rather_than_the_file_ended_in_the_middle_of_a_member()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Type /Page /Rotate")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3]);
        var dataStart = ObjectStreamDataStart(file);
        var opens = Encoding.Latin1.GetString(file).IndexOf("<< /Type /Page /Rotate", (int)dataStart, StringComparison.Ordinal) - dataStart;

        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(3));

        // The member is a dictionary the data ends inside, after a key: it is placed where the dictionary opens (#119).
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.SyntaxTruncatedObject).Which;
        report.Position.Should().Be(dataStart);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The object stream's decoded data ended inside a dictionary, which was never closed, before the value of its last key. It was met in object 3, at byte {opens} of object stream 4's decoded data."));
    }

    [Theory]
    [InlineData("<< /Length 99 >>\nstream\nabc\nendstream")]
    [InlineData("[1 << /Length 3 >> stream\nabc\nendstream]")]
    [InlineData("<< /Inner << /Length 3 >> stream\nabc\nendstream >>")]
    public void Reads_an_object_written_as_a_stream_inside_an_object_stream_as_null_and_reports_it_once(string member)
    {
        // An object stream cannot hold a stream (7.5.7): the member, or the member holding one, is no value; its data is
        // not read, and nothing of its length reported. Read again once the cache let it go, it is not reported again (#161).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, member);

        for (var number = 10; number < 90; number++)
        {
            builder.WithObject(number, "(filler)");
        }

        var file = builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3]);
        var dataStart = ObjectStreamDataStart(file);
        var opens = Encoding.Latin1.GetString(file).IndexOf(member, (int)dataStart, StringComparison.Ordinal) - dataStart;

        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file);

        for (var round = 0; round < 2; round++)
        {
            document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);

            for (var number = 10; number < 90; number++)
            {
                document.GetObject(new PdfObjectId(number));
            }
        }

        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.ObjectStreamMemberStream);
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(dataStart);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"Object 3, at byte {opens} of object stream 90's decoded data, is written as a stream, which an object stream cannot hold; it reads as null."));
    }

    [Theory]
    [InlineData("/First 4", "has no /N that gives a count of objects; none of its objects can be read from it.")]
    [InlineData("/N -1 /First 4", "has no /N that gives a count of objects; none of its objects can be read from it.")]
    [InlineData("/N 1", "has no /First that gives where its objects start; none of its objects can be read from it.")]
    [InlineData("/N 1 /First -4", "has no /First that gives where its objects start; none of its objects can be read from it.")]
    [InlineData("/N 9 /First 4", "has a header that ends after 1 of the 9 objects its /N declares; only the first 1 of its 9 objects can be read from it.")]
    [InlineData("/N 1 /First 40", "gives in /First an offset, 40, past the end of its decoded data, which is 8 bytes long; none of its objects can be read from it.")]
    [InlineData("/N 2 /First 4", "has a header that ends after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it.")]
    [InlineData("/N 1 /First 0", "has a header that ends after 0 of the 1 object its /N declares; none of its objects can be read from it.")]
    public void Reports_an_object_stream_whose_dictionary_or_header_cannot_be_believed_where_its_data_starts(string entries, string fault)
    {
        // The index is rebuilt, which reads every object stream the file holds: object stream 5 holds object 6.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, $"<< /Type /ObjStm {entries} /Length 8 >>\nstream\n6 0 <<>>\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Position.Should().Be(ObjectStreamDataStart(file));
        report.Message.Should().Be("Object stream 5 " + fault);
    }

    [Fact]
    public void Reports_an_object_stream_whose_header_ends_after_an_object_number_with_no_offset()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /ObjStm /N 2 /First 6 /Length 10 >>\nstream\n6 0 7 <<>>\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfDictionary>();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which.Message.Should().Be(
            "Object stream 5 has a header that ends after 1 of the 2 objects its /N declares; only the first 1 of its 2 objects can be read from it.");
    }

    [Fact]
    public void Leaves_a_first_past_data_a_guard_cut_to_the_guard_s_report()
    {
        // The decoded-stream guard stops the object stream's data before its /First: the stream is not at fault.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3], objectStreamHeader: header => header + new string(' ', 200), compressObjectStream: true);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } };

        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(2)).Should().BeSameAs(PdfNull.Instance);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Theory]
    [InlineData("6 x <<>>", "/N 1 /First 4")]
    [InlineData("/X <<>>", "/N 1 /First 3")]
    public void Reports_an_object_stream_whose_header_starts_with_a_stray_token_as_serving_none_of_its_objects(string data, string entries)
    {
        // A stray object number is the fault, though the header ends right after it.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, $"<< /Type /ObjStm {entries} /Length {data.Length} >>\nstream\n{data}\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Which.Message.Should().Be(
            "Object stream 5 has a header that holds something other than an object number and an offset after 0 of the 1 object its /N declares; none of its objects can be read from it.");
    }

    [Theory]
    [InlineData(64)]
    [InlineData(1_000_000)]
    public void Reports_an_object_at_another_index_of_its_stream_once_however_often_it_is_parsed(int cacheCapacity)
    {
        // The header swaps objects 2 and 3: both entries are wrong. Between two readings of them, a hundred other
        // objects push them out of a cache of 64, which parses them again every time.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

        for (var number = 10; number < 110; number++)
        {
            builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"({number})"));
        }

        var file = builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3], objectStreamHeader: header => "3" + header[1..4] + "2" + header[5..]);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = cacheCapacity }).Open(file);

        for (var round = 0; round < 3; round++)
        {
            document.GetObject(new PdfObjectId(2)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
            document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Pages).Should().BeTrue();

            for (var number = 10; number < 110; number++)
            {
                document.GetObject(new PdfObjectId(number)).Should().BeOfType<PdfString>();
            }
        }

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.ObjectStreamMemberMoved).Select(entry => entry.Message).Should().Equal(
            "Object 2 is at index 1 of object stream 110, not at index 0, where the cross-reference index places it.",
            "Object 3 is at index 0 of object stream 110, not at index 1, where the cross-reference index places it.");
    }

    [Fact]
    public void An_object_its_stream_s_header_does_not_list_is_null()
    {
        using var document = new PdfReader().Open(Packed(header => header.Replace("3 ", "7 ", StringComparison.Ordinal)));

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
    }

    [Fact]
    public void An_object_stream_that_declares_no_object_needs_no_first_and_is_not_reported()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /ObjStm /N 0 /Length 0 >>\nstream\n\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable);
    }

    [Fact]
    public void An_object_stream_that_declares_no_object_serves_none_and_is_not_reported()
    {
        var bytes = Packed(header => header);
        var text = Encoding.Latin1.GetString(bytes);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.Replace("/N 2", "/N 0", StringComparison.Ordinal)));

        document.GetObject(new PdfObjectId(2)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Should().BeEmpty();
    }

    private const string KeptRule =
        " Of each number, the definition kept is the one the file writes last, an object stream's members counting where the stream lies.";

    [Fact]
    public void Reports_an_object_a_rebuild_finds_defined_twice_in_the_file_once_as_information()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(4, "(first)")
            .WithObject(4, "(second)")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("second");
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined).Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Information);
        report.Position.Should().Be(-1);
        report.Message.Should().Be("Rebuilding the index met a second definition of object 4." + KeptRule);
    }

    [Theory]
    [InlineData("a direct definition, then an object stream", "in the object stream")]
    [InlineData("an object stream, then a direct definition", "written directly")]
    [InlineData("two object streams", "in the later object stream")]
    [InlineData("two object streams, the later one's number defined before both", "in the later object stream")]
    [InlineData("one object stream listing it twice", "listed first")]
    [InlineData("a direct definition, then an object stream whose /Predictor an earlier object stream holds", "in the object stream")]
    [InlineData("a direct definition, then an object stream a later one defines again, naming deep in its dictionary an object the file lacks", "written directly")]
    public void A_rebuild_keeps_the_definition_the_file_writes_last_a_member_counting_where_its_stream_lies(string shape, string kept)
    {
        // Object 6 is defined twice; the index is rebuilt. A member of an object stream counts where the stream lies,
        // whatever order the object streams are taken in, which follows where each number was first met (#189). A stream
        // whose decoding reads an object an earlier stream holds is decoded once that stream is taken in; a reference deeper
        // than decoding reads keeps no stream waiting, and an object stream defined again by a later one serves nothing.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        switch (shape)
        {
            case "a direct definition, then an object stream":
                builder.WithObject(6, "(written directly)").WithObject(10, ObjectStreamOf((6, "(in the object stream)")));
                break;
            case "an object stream, then a direct definition":
                builder.WithObject(10, ObjectStreamOf((6, "(in the object stream)"))).WithObject(6, "(written directly)");
                break;
            case "two object streams":
                builder.WithObject(20, ObjectStreamOf((6, "(in the earlier object stream)")))
                    .WithObject(11, ObjectStreamOf((6, "(in the later object stream)")));
                break;
            case "two object streams, the later one's number defined before both":
                builder.WithObject(11, "null")
                    .WithObject(20, ObjectStreamOf((6, "(in the earlier object stream)")))
                    .WithObject(11, ObjectStreamOf((6, "(in the later object stream)")));
                break;
            case "a direct definition, then an object stream whose /Predictor an earlier object stream holds":
                builder.WithObject(6, "(written directly)").WithObject(10, ObjectStreamOf((9, "12")))
                    .WithObject(11, PredictedObjectStreamOf("9 0 R", (6, "(in the object stream)")));
                break;
            case "a direct definition, then an object stream a later one defines again, naming deep in its dictionary an object the file lacks":
                builder.WithObject(6, "(written directly)").WithObject(10, ObjectStreamOf((6, "(in the object stream)")))
                    .WithObject(20, ObjectStreamOf((10, "(ten)")).Replace("/N 1", "/N 1 /Note << /A << /B << /C 99 0 R >> >> >>", StringComparison.Ordinal));
                break;
            default:
                builder.WithObject(10, ObjectStreamOf((6, "(listed first)"), (6, "(listed second)")));
                break;
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, includeXRef: false));

        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(kept);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().StartWith("Rebuilding the index met ").And.EndWith(KeptRule);
    }

    [Fact]
    public void An_object_stream_a_later_object_stream_defines_again_serves_none_of_its_members()
    {
        // Object stream 20, written after object stream 10, holds an object numbered 10: the definition of 10 the file writes
        // last is no object stream, and 5, which only the earlier 10 holds, reads as null, though the rebuild decoded that 10
        // as it took it in (#189).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(10, ObjectStreamOf((5, "(five)")))
            .WithObject(20, ObjectStreamOf((10, "(ten)")))
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(10)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("ten");
        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);

        // The earlier 10's decoded data no longer counts toward what the reader keeps of object streams: 20's alone does,
        // its data and an entry for its one object.
        document.Reader.ObjectStreamBytes.Should().Be(Encoding.ASCII.GetByteCount("10 0 (ten)\n") + 16);
    }

    [Fact]
    public void An_object_stream_defined_again_twice_after_a_read_through_it_found_none_still_opens()
    {
        // Object stream 10 places 20; object streams 11 and 13, written after it, each hold an object numbered 10, and stream
        // 12, between them, takes its /Length from 20: reading 20 through 10, which 11 has replaced, finds no object stream,
        // which the reader keeps as 10's contents. 13 replaces 10 again, and the rebuild lets go of that, holding nothing
        // (#189).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(10, ObjectStreamOf((20, "(member of 10)")))
            .WithObject(11, ObjectStreamOf((10, "42")))
            .WithObject(12, "<< /Length 20 0 R >>\nstream\nabc\nendstream")
            .WithObject(13, ObjectStreamOf((10, "43")))
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(10)).AsInteger().Should().Be(43);
    }

    [Fact]
    public void An_obj_a_regular_byte_follows_where_the_search_near_an_entry_ends_is_not_read()
    {
        // The row of 3 places it where no header is; "3 0 obj", its obj ending where the 512 bytes after the row end, runs into
        // a word longer than MaxObjectLength. The byte past them tells it from a header (#189): it is not read, and reaches no
        // guard; 3 is looked for by rebuilding the index, which finds no header of it either.
        var head = new StringBuilder("%PDF-1.4\n");
        var catalog = head.Length;
        head.Append("1 0 obj <</Type/Catalog/Pages 2 0 R>> endobj\n");
        var pages = head.Length;
        head.Append("2 0 obj <</Type/Pages/Kids[]/Count 0/Extra 3 0 R>> endobj\n%").Append(' ', 600).Append('\n');
        var row = head.Length;
        head.Append("/Pad").Append(' ', row + PdfFileReader.NearbySearchRadius - "3 0 obj".Length - head.Length);
        head.Append("3 0 obj").Append('x', 2048).Append('\n');
        var table = head.Length;
        head.Append(string.Create(CultureInfo.InvariantCulture, $"xref\n0 4\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \n{row:D10} 00000 n \n"));
        head.Append(string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Root 1 0 R /Size 4 >>\nstartxref\n{table}\n%%EOF\n"));

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(
            Encoding.Latin1.GetBytes(head.ToString()));

        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitObject);
    }

    /// <summary>Writes the body of an object stream holding <paramref name="members"/>, uncompressed.</summary>
    private static string ObjectStreamOf(params (int Number, string Body)[] members)
    {
        var header = new StringBuilder();
        var data = new StringBuilder();

        foreach (var (number, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{number} {data.Length} ");
            data.Append(body).Append('\n');
        }

        var content = header.ToString() + data;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /ObjStm /N {members.Length} /First {header.Length} /Length {content.Length} >>\nstream\n{content}\nendstream");
    }

    /// <summary>
    /// Writes the body of an object stream holding <paramref name="member"/>, its data one row behind PNG predictor Up,
    /// compressed and written in hexadecimal, the step's <c>/Predictor</c> being <paramref name="predictor"/>.
    /// </summary>
    private static string PredictedObjectStreamOf(string predictor, (int Number, string Body) member)
    {
        var header = string.Create(CultureInfo.InvariantCulture, $"{member.Number} 0 ");
        var row = Encoding.ASCII.GetBytes(header + member.Body + "\n");
        using var deflated = new MemoryStream();

        using (var zlib = new ZLibStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.WriteByte(2);
            zlib.Write(row);
        }

        var hex = Convert.ToHexString(deflated.ToArray()) + ">";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /ObjStm /N 1 /First {header.Length} /Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor {predictor} /Columns {row.Length} >>] /Length {hex.Length} >>\nstream\n{hex}\nendstream");
    }

    [Theory]
    [InlineData(new[] { 4, 4, 4 }, "met 2 definitions of object numbers it had already found, of object 4.")]
    [InlineData(new[] { 4, 4, 5, 5 }, "met 2 definitions of object numbers it had already found, of objects 4, 5.")]
    [InlineData(
        new[] { 10, 10, 11, 11, 12, 12, 13, 13, 14, 14, 15, 15, 16, 16, 17, 17, 18, 18, 19, 19, 20, 20 },
        "met 11 definitions of object numbers it had already found, among them those of objects 10, 11, 12, 13, 14, 15, 16, 17, 18, 19.")]
    public void Lists_the_first_numbers_a_rebuild_finds_defined_more_than_once(int[] numbers, string met)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        foreach (var number in numbers)
        {
            builder.WithObject(number, "null");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1, includeXRef: false));

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index " + met + KeptRule);
    }

    [Fact]
    public void Reports_no_redefinition_when_a_rebuild_finds_each_number_once()
    {
        using var document = new PdfReader().Open(SampleDocument().BuildClassic(rootNumber: 1, includeXRef: false));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
    }

    [Theory]
    [InlineData("far from the object's header")]
    [InlineData("its obj ending a piece of the scan")]
    [InlineData("its obj ending a piece of the scan, between two objects")]
    public void A_rebuild_takes_no_obj_a_regular_character_follows_for_a_header(string where)
    {
        // Object 9's string holds "7 0 objx", which a load reads as no header: the scan takes it for none either, and object
        // 7 reads as written (#189). The scan reads the file a megabyte at a time: the byte after an obj that ends one piece
        // is the next piece's first. Between object 9 and a stray endobj, no object holds it.
        byte[] Build(int filler) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(7, "(seven)")
            .WithObject(8, "(" + new string('x', filler) + ")")
            .WithObject(9, where.EndsWith("between two objects", StringComparison.Ordinal) ? "null\nendobj\n7 0 objx" : "(7 0 objx)")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var file = Build(600);

        if (where != "far from the object's header")
        {
            var probe = Build(1_000_000);
            file = Build(1_000_000 + (1024 * 1024) - probe.AsSpan().IndexOf("objx"u8) - 3);
            file.AsSpan().IndexOf("objx"u8).Should().Be((1024 * 1024) - 3);
        }

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("seven");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(1)]
    public void A_header_whose_obj_ends_a_piece_of_the_scan_or_runs_into_the_next_is_read_once(int before)
    {
        // The scan reads the file a megabyte at a time, each piece with the byte past it: object 7's obj starts `before`
        // bytes before the first megabyte ends, ending the piece or running into the next one, and is read once (#189).
        byte[] Build(int filler) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(9, "(" + new string('x', filler) + ")")
            .WithObject(7, "(seven)")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var probe = Build(1_000_000);
        var file = Build(1_000_000 + (1024 * 1024) - before - (probe.AsSpan().IndexOf("7 0 obj"u8) + 4));
        file.AsSpan().IndexOf("7 0 obj"u8).Should().Be((1024 * 1024) - before - 4);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("seven");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_cache_keeps_the_last_objects_read_as_many_as_its_capacity(bool replaced)
    {
        // A hundred objects read one after the other leave the last 64 in a cache of 64: the 64th from the last is served
        // from it, the 65th parsed again. Where the rebuild loaded object 6 written directly, then took in object stream 10,
        // written after it, which holds 6 again, the cache let go of the direct 6, and its turn in the cache's queue comes
        // with nothing to let go: the cache still keeps 64 (#189).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (replaced)
        {
            builder.WithObject(6, "(direct)").WithObject(10, ObjectStreamOf((6, "(in the object stream)")));
        }

        for (var number = 100; number < 200; number++)
        {
            builder.WithObject(number, "<< /N " + number.ToString(CultureInfo.InvariantCulture) + " >>");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(
            builder.BuildClassic(rootNumber: 1, includeXRef: !replaced));
        var read = new List<PdfObject>();

        for (var number = 100; number < 200; number++)
        {
            read.Add(document.GetObject(new PdfObjectId(number)));
        }

        document.GetObject(new PdfObjectId(200 - 64)).Should().BeSameAs(read[^64]);
        document.GetObject(new PdfObjectId(200 - 65)).Should().NotBeSameAs(read[^65]);
    }

    [Fact]
    public void A_search_near_an_entry_takes_no_obj_a_regular_character_follows_for_the_object_s_header()
    {
        // The row of 7 falls inside object 6's string; "7 0 objx" lies within 512 bytes of it, before the real header: the
        // search near the row passes it, as a load would, and finds 7 (#189).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [6] = file.Padding(6, 100),
        };
        rows[7] = rows[6] + 50;
        file.Raw("% 7 0 objx\n");
        var seven = file.Object(7, "(seven)");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("seven");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.XRefOffsetAdjusted);
        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Offset.Should().Be(seven);
    }

    [Fact]
    public void Takes_a_header_the_scan_finds_in_the_overlap_of_two_windows_for_one_definition()
    {
        // The scan reads a megabyte at a time, each window overlapping the last by 64 bytes: object 1's header lies
        // 40 bytes before the first megabyte ends, so both windows find it.
        var file = new TestPdfBuilder()
            .WithObject(9, "(" + new string('x', 1_048_503) + ")")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        file.AsSpan().IndexOf("1 0 obj"u8).Should().Be((1024 * 1024) - 40);

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
    }

    [Fact]
    public void Counts_two_definitions_the_scan_finds_in_the_overlap_of_two_windows_as_one_redefinition()
    {
        // Both headers of object 7 lie in the 64 bytes the first and second megabyte's windows share; object 8 takes the
        // file past the first.
        byte[] Build(int filler) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(9, "(" + new string('x', filler) + ")")
            .WithObject(7, "null")
            .WithObject(7, "1")
            .WithObject(8, "(" + new string('y', 200) + ")")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var probe = Build(1_000_000);
        var file = Build(1_000_000 + ((1024 * 1024) - 61) - probe.AsSpan().IndexOf("7 0 obj"u8));
        file.AsSpan().IndexOf("7 0 obj"u8).Should().Be((1024 * 1024) - 61);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(7)).AsInteger().Should().Be(1);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptRule);
    }

    private const string KeptOverNoValue =
        " Of each number, the definition kept is the one the file writes last, an object stream's members counting where the stream lies, but for one that holds no value, which leaves the definition before it kept, as one of object 7 does.";

    [Theory]
    [InlineData("7 5 obj)")]
    [InlineData("7 5 obj")]
    [InlineData("7 5 obj\nendobj")]
    [InlineData("7 5 obj %a comment\n]")]
    [InlineData("7 5 obj >>")]
    [InlineData("7 5 obj }")]
    [InlineData("7 5 obj {")]
    [InlineData("7 5 obj xref")]
    [InlineData("7 5 obj startxref")]
    [InlineData("7 5 obj stream")]
    [InlineData("7 5 obj R")]
    [InlineData("7 5 obj\n8 0 obj (eight) endobj")]
    [InlineData("7 5 obj\n2147483647 0 obj")]
    [InlineData("7 5 obj\n8 65535 obj")]
    public void A_definition_met_again_that_holds_no_value_leaves_the_readable_one_before_it(string later)
    {
        // The file has no table. Object 7's later header is followed by nothing that starts a value — a stray parenthesis,
        // a closing delimiter, a brace, a keyword other than true, false and null, or the trailer —, which a load reads as
        // null, or by another header, whose number a load reads as the value: the rebuild served that over the readable
        // definition before it, and said only that it met a second (#351).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true /Missing 98 0 R >> endobj\n" + new string(' ', 48) + later + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.GetObject(7).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Real")).Should().BeTrue();
        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(3);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptOverNoValue);
    }

    [Theory]
    [InlineData("7 3 obj (seven) endobj\n9 3 obj (nine) endobj\n7 5 obj\n9 5 obj\n", "met 2 definitions of object numbers it had already found, of objects 7, 9.", "as 2 of them do, of objects 7, 9.")]
    [InlineData("7 3 obj (seven) endobj\n7 5 obj\n7 6 obj\n", "met 2 definitions of object numbers it had already found, of object 7.", "as 2 of them do, of object 7.")]
    [InlineData(
        "10 0 obj 0 endobj 11 0 obj 0 endobj 12 0 obj 0 endobj 13 0 obj 0 endobj 14 0 obj 0 endobj 15 0 obj 0 endobj 16 0 obj 0 endobj 17 0 obj 0 endobj 18 0 obj 0 endobj 19 0 obj 0 endobj 20 0 obj 0 endobj\n" +
        "10 1 obj\n11 1 obj\n12 1 obj\n13 1 obj\n14 1 obj\n15 1 obj\n16 1 obj\n17 1 obj\n18 1 obj\n19 1 obj\n20 1 obj\n",
        "met 11 definitions of object numbers it had already found, among them those of objects 10, 11, 12, 13, 14, 15, 16, 17, 18, 19.",
        "as 11 of them do, among them those of objects 10, 11, 12, 13, 14, 15, 16, 17, 18, 19.")]
    public void The_report_of_definitions_met_again_names_those_that_hold_no_value(string objects, string met, string held)
    {
        // Definitions met again that hold no value, of two numbers, twice of one, or of more numbers than the report lists:
        // the report counts and names them apart from the definitions met again, the first ten numbers listed (#351).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            objects + "trailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be(
                "Rebuilding the index " + met + KeptRule[..^1] + ", but for one that holds no value, which leaves the definition before it kept, " + held);
    }

    [Theory]
    [InlineData("-3 0 obj", -3)]
    [InlineData("0 0 obj", 0)]
    [InlineData("8 -1 obj", 8)]
    [InlineData("8 99999 obj", 8)]
    [InlineData("99999999999 0 obj", 99_999_999_999)]
    [InlineData("2147483648 0 obj", 2_147_483_648)]
    [InlineData("8 65536 obj", 8)]
    public void A_definition_met_again_whose_integer_starts_a_pair_the_scan_takes_for_no_header_is_kept(string pair, long value)
    {
        // Object 7's later header is followed by two integers and obj whose number or generation lies outside what a header
        // may give: the scan takes them for no header, a load reads the first integer as the value, and that definition wins
        // over the one before it (#438).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true >> endobj\n7 5 obj " + pair + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.GetObject(7).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(value);
        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(5);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptRule);
    }

    [Theory]
    [InlineData("7 5 obj\n<< /Partial", true)]
    [InlineData("7 5 obj (five)", false)]
    public void A_definition_met_again_whose_value_is_read_in_part_or_whole_is_kept(string later, bool partial)
    {
        // A value read in part — the dictionary the trailer keyword interrupts — is what the newest revision wrote, and wins
        // over the definition before it, as a whole value does (#351).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true >> endobj\n" + later + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        var seven = document.GetObject(7);

        if (partial)
        {
            seven.Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Real")).Should().BeFalse();
        }
        else
        {
            seven.Should().BeOfType<PdfString>().Which.ToText().Should().Be("five");
        }

        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(5);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptRule);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("12")]
    [InlineData("8 obj")]
    [InlineData("8 0 R")]
    [InlineData("1.5")]
    [InlineData("/Name")]
    [InlineData("<41>")]
    [InlineData("[1]")]
    [InlineData("(new)", "")]
    [InlineData("<< /New true >>", "")]
    [InlineData("/Name", "")]
    public void A_definition_met_again_whose_value_is_a_keyword_a_number_a_name_or_an_array_is_kept(string value, string afterObj = " ")
    {
        // A keyword a value is — true, false, null —, an integer that starts no header, a reference, a real, a name, a
        // string or an array is a value the newest revision wrote, and wins over the definition before it (#351): written
        // right after obj too, where the value's first byte is the delimiter that ends the keyword.
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true >> endobj\n7 5 obj" + afterObj + value + " endobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(5);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptRule);
    }

    [Theory]
    [InlineData("7 5 obj")]
    [InlineData("7 5 obj\n8 0 obj")]
    [InlineData("7 5 obj endobj")]
    [InlineData("7 5 obj" + "                                                   " + "endobj")]
    public void A_definition_met_again_that_the_end_of_the_file_follows_holds_no_value(string cut)
    {
        // The file ends right after object 7's later header, after another header, or after an endobj — the last 64 bytes
        // from that header, as many as the scan reads to tell: the end of the file starts no value, and the readable
        // definition before it is kept (#351).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true >> endobj\n" + cut);
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(3);
        document.GetObject(7).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Real")).Should().BeTrue();
    }

    [Theory]
    [InlineData(50, 5)]
    [InlineData(49, 3)]
    public void A_header_after_a_definition_met_again_is_judged_within_the_first_64_bytes(int spaces, int kept)
    {
        // Object 7's later header is followed by white space and another header, whose obj keyword ends 64 bytes from the
        // header's start, or 63: the scan reads 64 bytes, where the keyword may run on past the last, and takes the object
        // for one that holds a value, the later definition kept; a byte sooner, it tells the header there, and the readable
        // definition before it is kept (#351).
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj << /Real true >> endobj\n7 5 obj" + new string(' ', spaces) + "8 0 obj\n(eight)\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(kept);
    }

    [Fact]
    public void A_member_written_after_a_definition_with_no_value_replaces_it_as_any_later_definition_does()
    {
        // Object 3's header, which holds no value, comes first, then object stream 10, which holds object 3: the member is
        // the later definition, and replaces the header as a later one always does. The report counts a second definition,
        // and names none as holding no value, the one replaced being the earlier (#351).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("3 0 obj\nendobj\n");
        file.ObjectStream(10, [(3, "(three)")]);
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("three");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 3." + KeptRule);
    }

    [Theory]
    [InlineData("3 0 obj\n")]
    [InlineData("3 0 obj\nendobj\n")]
    public void An_update_cut_right_after_the_header_of_an_object_an_object_stream_held_leaves_the_member(string cut)
    {
        // Object 3 is a member of object stream 10, which a cross-reference stream indexes; an update writes a long object 9
        // and is cut right after object 3's new header, so that the index is rebuilt. The scan met that header first, and the
        // member, whose stream lies before it, did not replace it: object 3 read as null (#351).
        var file = new HandWrittenFile();
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var ten = file.ObjectStream(10, [(3, "(three)")]);
        file.CrossReferenceStream(11, 12, new() { [1] = (1, one, 0), [2] = (1, two, 0), [3] = (2, 10, 0), [10] = (1, ten, 0) }, "/Root 1 0 R");
        file.Object(9, "(" + new string('x', PdfFileReader.TailSearchLength) + ")");
        file.Raw(cut);
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("three");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be(
                "Rebuilding the index met a second definition of object 3." + KeptRule[..^1] + ", but for one that holds no value, which leaves the definition before it kept, as one of object 3 does.");
    }

    [Fact]
    public void A_definition_with_a_value_after_one_that_holds_none_wins()
    {
        // Object 7 is written three times: readable, then with no value, then readable again. The last with a value wins, and
        // the report counts the two met again, the one with no value named.
        var file = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "7 3 obj (three) endobj\n7 5 obj\nendobj\n7 6 obj (six) endobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var document = new PdfReader().Open(file);

        document.GetObject(7).Should().BeOfType<PdfString>().Which.ToText().Should().Be("six");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be(
                "Rebuilding the index met 2 definitions of object numbers it had already found, of object 7." + KeptOverNoValue);
    }

    [Fact]
    public void An_update_cut_right_after_its_header_leaves_the_definition_the_revision_before_wrote()
    {
        // An incremental update rewrites object 7 after a long object 9, and the file is cut right after 7's header: no
        // startxref lies in the file's last kilobytes, and the index is rebuilt. The cut header holds no value, and the
        // definition the first revision wrote is kept; object 9, whole, is the update's (#351).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [7] = file.Object(7, "<< /Real true >>"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        file.Object(9, "(" + new string('x', PdfFileReader.TailSearchLength) + ")");
        file.Raw("7 0 obj\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Real")).Should().BeTrue();
        document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfString>();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
            .Which.Message.Should().Be("Rebuilding the index met a second definition of object 7." + KeptOverNoValue);
    }

    [Fact]
    public void Reads_a_header_that_straddles_the_start_of_a_scan_window_under_its_own_number()
    {
        // "123 0 obj" starts a byte before the second megabyte's window, which object 8 makes the file reach: that window
        // must not read it as object 23.
        byte[] Build(int filler) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(23, "(the real object 23)")
            .WithObject(9, "(" + new string('x', filler) + ")")
            .WithObject(123, "(object 123)")
            .WithObject(8, "(" + new string('y', 200) + ")")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var probe = Build(1_000_000);
        var file = Build(1_000_000 + ((1024 * 1024) - 65) - probe.AsSpan().IndexOf("123 0 obj"u8));
        file.AsSpan().IndexOf("123 0 obj"u8).Should().Be((1024 * 1024) - 65);

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(23)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("the real object 23");
        document.GetObject(new PdfObjectId(123)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("object 123");
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
    }

    [Fact]
    public void Writes_the_numbers_a_rebuild_finds_redefined_whatever_the_culture()
    {
        // One object stream lists object 6 a thousand and two times, each at its own offset: the 1,001 definitions past
        // the first are counted with the invariant culture's comma, not with the non-breaking space Swedish groups digits
        // with.
        var header = string.Concat(Enumerable.Range(0, 1002).Select(index => string.Create(CultureInfo.InvariantCulture, $"6 {2 * index} ")));
        var data = header + string.Concat(Enumerable.Repeat("1 ", 1002));
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, $"<< /Type /ObjStm /N 1002 /First {header.Length} /Length {data.Length} >>\nstream\n{data}\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var culture = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("sv-SE");
            using var document = new PdfReader().Open(file);

            document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined)
                .Which.Message.Should().Be("Rebuilding the index met 1001 definitions of object numbers it had already found, of object 6." + KeptRule);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    [Theory]
    [InlineData(" 65536 n ")]
    [InlineData(" -0001 n ")]
    public void Serves_no_older_revision_of_an_object_whose_newest_row_is_refused(string row)
    {
        // The update's row for object 3 gives a generation no object in use can have. Refused, it must not let the row
        // of the section the update's /Prev names stand for the object's current revision: the object is the index's to
        // find, and the rebuild finds the last definition written.
        var original = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "(first)")
            .BuildClassic(rootNumber: 1);
        var text = Encoding.Latin1.GetString(TestPdfBuilder.AppendIncrementalUpdate(original, rootNumber: 1, [(3, "(second)")]));
        var second = text.LastIndexOf("3 0 obj", StringComparison.Ordinal);
        var written = string.Create(CultureInfo.InvariantCulture, $"{second:D10} 00000 n ");
        var file = Encoding.Latin1.GetBytes(text.Replace(written, string.Create(CultureInfo.InvariantCulture, $"{second:D10}") + row, StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("second");
    }

    [Fact]
    public void Indexes_no_member_a_rebuild_finds_listed_under_a_number_no_object_can_have()
    {
        // Two object streams list -5: the rebuild once indexed it, and met it twice (#157). The stream written last is taken in
        // first, and reported first (#348).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /ObjStm /N 1 /First 5 /Length 10 >>\nstream\n-5 0 (one)\nendstream")
            .WithObject(7, "<< /Type /ObjStm /N 1 /First 5 /Length 10 >>\nstream\n-5 0 (two)\nendstream")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(file);

        document.ObjectNumbers.Should().OnlyContain(number => number > 0);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectRedefined);
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable).Select(entry => entry.Message)
            .Should().Equal(
                "Object stream 7 has a header that lists object -5 at offset 0, which no member can be, after 0 of the 1 object its /N declares; none of its objects can be read from it.",
                "Object stream 5 has a header that lists object -5 at offset 0, which no member can be, after 0 of the 1 object its /N declares; none of its objects can be read from it.");
    }

    [Fact]
    public void Drops_what_parsing_meets_where_a_guard_cut_an_object_stream_s_data()
    {
        // The data is cut right after object 3's /Parent key: what the parser makes of the end is the guard's.
        const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
        const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>";
        var header = string.Create(CultureInfo.InvariantCulture, $"2 0 3 {Pages.Length + 1} ");
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, Pages)
            .WithObject(3, Page)
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3], compressObjectStream: true);
        var cut = header.Length + Pages.Length + 1 + "<< /Type /Page /Parent".Length;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = cut } };

        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void Rebuilds_an_index_whose_objects_lie_past_the_first_megabyte()
    {
        // The scan reads the file a megabyte at a time: the catalog and the page lie in the second.
        var bytes = new TestPdfBuilder()
            .WithObject(9, "(" + new string('x', 1_100_000) + ")")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT (Bonjour) Tj ET")
            .BuildClassic(rootNumber: 1, includeXRef: false);

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        PageContent(document).Should().Be("BT (Bonjour) Tj ET");
    }

    [Fact]
    public void An_object_a_rebuild_does_not_find_either_is_null()
    {
        // The last row is malformed, which leaves the index incomplete: asking for an object it lacks rebuilds it.
        using var document = new PdfReader().Open(PdfTemplate.SoundWith("{row:3}", "0000000abc 00000 n "));
        document.WasRepaired.Should().BeFalse();

        document.GetObject(new PdfObjectId(99)).Should().BeSameAs(PdfNull.Instance);

        document.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void A_reference_the_chain_cannot_read_rebuilds_nothing_while_the_chain_is_read()
    {
        // Two cross-reference streams, each header one a rebuild's scan does not find (ChainFiles.HiddenHeader). The newer
        // declares rows its data lacks, leaving the index incomplete; the older, which its /Prev names, numbers its rows from
        // object 9, which the index lacks. Resolving it once rebuilt the index before any of its rows was read, and the
        // chain's empty index asked for a rebuild once more (#182). Nothing is loaded while the chain is read: the reference
        // names nothing the chain can read, the older stream is malformed, and the empty index the chain leaves is rebuilt
        // once. The newer stream, read only in part, is reported first (#210).
        const string Template = """
            %PDF-1.5
            {seven}
            << /Type /XRef /W [1 2 0] /Index [0 2] /Prev 00000 /Length 0 >>
            stream

            endstream
            endobj
            {eight}
            << /Type /XRef /W [1 2 0] /Index [9 0 R 1] /Length 0 >>
            stream

            endstream
            endobj
            startxref
            10
            %%EOF

            """;
        var text = Template.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("{seven}", ChainFiles.HiddenHeader(7), StringComparison.Ordinal)
            .Replace("{eight}", ChainFiles.HiddenHeader(8), StringComparison.Ordinal);
        var older = text.IndexOf(ChainFiles.HiddenHeader(8), StringComparison.Ordinal) + ChainFiles.HiddenHeaderLead;
        var file = Encoding.ASCII.GetBytes(text.Replace("/Prev 00000", string.Create(CultureInfo.InvariantCulture, $"/Prev {older:D5}"), StringComparison.Ordinal));
        var diagnostics = new PdfDiagnostics();

        var reader = new PdfFileReader(
            PdfFileSource.FromMemory(file),
            diagnostics,
            new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: false),
            cacheCapacity: 64,
            ownsSource: true);
        reader.Open();

        reader.ObjectCount.Should().Be(0);
        reader.WasRepaired.Should().BeTrue();
        reader.Structure.ChainRead.Should().BeFalse();
        reader.Structure.Sections[1].Fault.Should().Be("its /Index holds the reference 9 0 R, which no section read before it places where it can be read");
        diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt);
        diagnostics[0].Message.Should().StartWith(
            "The cross-reference stream startxref names at offset 10 was read only in part: it holds 0 rows where its /Index and /Size declare 2;");
        diagnostics[2].Message.Should().Be("The cross-reference index was rebuilt by scanning the file.");
    }

    [Fact]
    public void Reads_a_cross_reference_stream_whose_length_only_it_indexes_as_its_direct_twin()
    {
        // ISO 32000-1 lets a stream's /Length be indirect, a cross-reference stream's too. Object 4, which only the stream
        // indexes, cannot be read while the chain is: the data is taken up to its endstream, and the length read and checked
        // once the chain is read. Nothing is reported, and object 4 reads what it holds — it was once kept as null, with a
        // /Length said to name an object the file lacks (#182).
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLength());

        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        document.GetObject(new PdfObjectId(4)).AsInteger().Should().Be(42);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData(4, "The stream declared 46 bytes but ended after 42.")]
    [InlineData(-4, "The stream declared 38 bytes but ended after 42.")]
    [InlineData(-41, "The stream declared 1 byte but ended after 42.")]
    [InlineData(1, null)]
    public void Checks_a_deferred_length_against_the_data_once_the_chain_is_read(int lengthOff, string? message)
    {
        // Object 4 gives a length of 46, 38 or 1 where the data holds 42 bytes: the length is reported once the chain is
        // read, as any stream's is, one byte in the singular (#241). One that counts the end-of-line before endstream is
        // confirmed by it, as the parser takes any stream's, and says nothing. (The data's last bytes are zeros, which PDF
        // counts as white space: a length that leaves them out is confirmed as well.)
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLength(lengthOff));

        document.WasRepaired.Should().BeFalse();

        if (message is null)
        {
            document.Diagnostics.Should().BeEmpty();
            return;
        }

        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.StreamLengthInvalid);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("4 0 obj\n42\n", "4 0 obj\n/F\n", "The /Length of cross-reference stream 5 names object 4 0, which holds the name /F, not a length; the chain took its data up to its endstream, after 42 bytes.")]
    [InlineData("4 0 obj\n42\n", "4 0 obj\n-1\n", "The /Length of cross-reference stream 5 names object 4 0, which holds the integer -1, not a length; the chain took its data up to its endstream, after 42 bytes.")]
    [InlineData("/Length 4 0 R", "/Length 9 0 R", "The /Length of cross-reference stream 5 names object 9 0, which the file lacks; the chain took its data up to its endstream, after 42 bytes.")]
    [InlineData("/Length 4 0 R", "/Length 4 1 R", "The /Length of cross-reference stream 5 names object 4 1, which the file lacks; the chain took its data up to its endstream, after 42 bytes.")]
    [InlineData("4 0 obj\n42\n", "4 0 xbj\n42\n", "The stream's /Length names object 4 0, which could not be read; its data ends after 42 bytes.")]
    public void Reports_a_deferred_length_that_gives_no_length_once_the_chain_is_read(string written, string replacement, string message)
    {
        // Object 4 holds a name, or a negative integer; the /Length names an object no section indexes, or object 4
        // under a generation it does not carry (#185); object 4's header is misspelled, which no search near its entry
        // nor any rebuild then finds — the rebuild its load sets off parses the stream again, and the parser reports
        // the length first: the stream is reported once. Each replacement keeps every offset.
        var file = Encoding.Latin1.GetBytes(
            Encoding.Latin1.GetString(ChainFiles.AloneWithIndirectLength()).Replace(written, replacement, StringComparison.Ordinal));
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Be(message);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void A_deferred_length_under_a_generation_its_object_does_not_carry_names_what_the_file_lacks_whatever_a_guard_cut()
    {
        // The cross-reference stream's /Length names object 4 under generation 1; object 4 is written 4 0 obj, 3,000 spaces
        // after its value, which MaxObjectLength, lowered to 1 KB, cuts. A length a guard cut is the guard's, unreported; this
        // one names an object the file does not define, whatever the guard did to object 4 (#185).
        var file = Encoding.Latin1.GetBytes(
            Encoding.Latin1.GetString(ChainFiles.AloneWithIndirectLength(lengthTail: 3000)).Replace("/Length 4 0 R", "/Length 4 1 R", StringComparison.Ordinal));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file);

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().StartWith("The /Length of cross-reference stream 5 names object 4 1, which the file lacks;");
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public void A_deferred_length_whose_chain_ends_under_another_generation_names_the_link_the_file_lacks()
    {
        // The cross-reference stream's /Length names object 4, which holds 3 1 R; object 3 is written 3 0 obj. The chain's
        // last link is what the file lacks, which the report names, not the object the /Length names (#185).
        var file = Encoding.Latin1.GetBytes(
            Encoding.Latin1.GetString(ChainFiles.AloneWithIndirectLength(lengthTail: 3)).Replace("4 0 obj\n42   ", "4 0 obj\n3 1 R", StringComparison.Ordinal));
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().StartWith("The /Length of cross-reference stream 5 names object 3 1, which the file lacks;");
    }

    [Theory]
    [InlineData(false, true, "\n")]
    [InlineData(false, true, "\r\n")]
    [InlineData(false, false, "\r\n")]
    [InlineData(true, false, "\r\n")]
    public void Reads_every_row_of_a_cross_reference_stream_whose_data_a_deferred_length_leaves_to_its_end_of_line(
        bool compressed, bool endingInCarriageReturn, string endOfLine)
    {
        // The data's last byte is a carriage return — object 6's row, free with generation 13 —, or the end-of-line before
        // endstream is one. Taken as part of that end-of-line, the last byte was once lost with the last row, and the
        // length said to disagree with the data. The chain keeps the carriage return; the length, read once the chain is,
        // says how much of it is data, and an end-of-line it leaves out of the data is no fault.
        var file = ChainFiles.AloneWithIndirectLength(compressed: compressed, endingInCarriageReturn: endingInCarriageReturn, endOfLine: endOfLine);
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        document.Reader.Index.TryGet(6, out var six).Should().Be(endingInCarriageReturn);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9_500)]
    public void Rows_that_spell_endstream_after_the_length_s_own_row_are_read_as_the_length_gives(int padding)
    {
        // Two rows of reserved types spell an endstream after an end-of-line, a few bytes in or past the first 64 KB: the
        // chain, which could not read the /Length, took the data up to it, and read the rows before it alone — once with a
        // report, the section said to lack rows. The stream's own row for object 4 lies among them: the object it places
        // gives the length, which the endstream after it confirms, and the data is taken again to it (#220). The two rows
        // that spell it, of reserved types, read as the null object, their numbers indexed as free ones, and are reported
        // (#221).
        var file = ChainFiles.AloneWithIndirectLength(spellingEndStream: true, padding: padding);
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Contain(string.Create(
            CultureInfo.InvariantCulture,
            $" gives 2 rows a reserved type: the row for object {6 + padding} gives it type 10, the first of them. "));
        document.WasRepaired.Should().BeFalse();
        document.Reader.Index.Count.Should().Be(8 + padding);
        document.Reader.Structure.Sections.Should().ContainSingle().Which.Incomplete.Should().BeFalse();
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.XRefEntryTypeReserved);
    }

    [Fact]
    public void Rows_that_spell_endstream_in_an_update_leave_none_of_its_objects_to_the_revision_it_supersedes()
    {
        // The update's stream indexes its /Length, object 4, and object 8 after rows that spell an endstream: read up to it,
        // the stream held object 4's row alone, and object 8 read as the first revision wrote it, a valid file said to have
        // a malformed section. The update's rows are read whole, and object 8 reads as it does in its direct twin (#220),
        // whose rows for objects 5 and 6 are free where the spelling rows are of reserved types, read as free ones and
        // reported (#221).
        using var document = new PdfReader().Open(ChainFiles.UpdateWithIndirectLength(spellingEndStream: true));
        using var twin = new PdfReader().Open(ChainFiles.UpdateWithIndirectLength(spellingEndStream: false));

        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        twin.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        twin.Diagnostics.Should().BeEmpty();
        document.Reader.Index.Count.Should().Be(twin.Reader.Index.Count);
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.XRefEntryTypeReserved);
    }

    [Fact]
    public void A_deferred_length_is_not_taken_again_when_the_row_the_section_keeps_for_it_is_of_a_reserved_type()
    {
        // The stream's /Index numbers its /Length, object 4, first in a row of a reserved type whose fields give where object
        // 4 lies, then in a row that places it, before rows that spell an endstream. The first row is the one the reading of
        // the rows keeps, a reference to the null object as ISO 32000-1 reads it (#221): it places no length, whatever its
        // fields give, and the data stays as the chain took it, up to the spelled endstream, the section lacking the rows past
        // it, the page's among them, which a rebuild finds. The row after it, skipped as the first, once took the data again
        // to the length (#220).
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLengthBeforeSpelledRows(reservedRowFirst: true));

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefEntryReserved, PdfDiagnosticCode.StreamLengthInvalid);
        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;
        section.Incomplete.Should().BeTrue();
        section.ReservedRow.Should().Be("the row for object 4 gives it type 3");
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeTrue();
    }

    [Fact]
    public void A_deferred_length_is_taken_again_by_a_row_with_no_type_field()
    {
        // With no type field, every row is of type 1: the section's row for its /Length, before rows that spell an endstream,
        // places it, and the data is taken again to the length it gives (#220).
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLengthAndNoTypeField());

        document.Reader.Structure.Sections.Should().ContainSingle().Which.Incomplete.Should().BeFalse();
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Theory]
    [InlineData(32)]
    [InlineData(33)]
    public void A_deferred_length_is_taken_again_through_as_many_references_as_the_parse_resolves_a_length_through_and_no_more(int objects)
    {
        // Stream 7's /Length names object 4, which only its own row places, before rows that spell an endstream; object 4
        // names object 100, which names the next, and so on, the newer table placing them, to the last, which holds the
        // length. Through 32 objects, as far as the parse resolves a /Length, the data is taken again to that length, and
        // every row is read. Through one more, the chain reaches no length, as a whole read of the stream reaches none: the
        // data is left as the chain took it, up to the spelled endstream, and the rows past it are the file's to lack — the
        // section incomplete, the length reported once the chain is read, the index rebuilt to find the page (#220).
        var file = ChainFiles.UpdatePlacingAPaddedLengthChain(objects, ownRow: true);
        using var document = new PdfReader().Open(file);
        var section = document.Reader.Structure.Sections[1];

        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();

        if (objects == 32)
        {
            // The rows that spell the endstream, of reserved types, are read, and reported (#221).
            section.Incomplete.Should().BeFalse();
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
            return;
        }

        section.Incomplete.Should().BeTrue();
        section.Fault.Should().Be("it holds 5 rows where its /Index and /Size declare 8");
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Which.Message.Should().Be(
            "The /Length of cross-reference stream 7 names object 4 0, whose chain of references reaches no value within the 32 a resolution follows; the chain took its data up to its endstream, after 35 bytes.");
    }

    [Fact]
    public void A_deferred_length_a_newer_section_refused_takes_no_data_again()
    {
        // A third revision's table refuses the row it gives object 4, the update's /Length: no row of the update's stream
        // stands for it then, and the data is left as the chain took it, up to the endstream its rows spell (#220).
        var file = ChainFiles.UpdateWithIndirectLength(spellingEndStream: true);
        var text = Encoding.Latin1.GetString(file);
        var startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var second = text[startxref..text.IndexOf('\n', startxref)];
        var update = string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n4 1\n0000000010 99999 n\r\ntrailer\n<< /Size 11 /Root 1 0 R /Prev {second} >>\nstartxref\n{file.Length}\n%%EOF\n");
        using var document = new PdfReader().Open(file.Concat(Encoding.ASCII.GetBytes(update)).ToArray());

        var sections = document.Reader.Structure.Sections;
        sections[0].RefusedRow.Should().NotBeNull();
        sections[1].Incomplete.Should().BeTrue();
        sections[1].Fault.Should().Be("it holds 1 row where its /Index and /Size declare 5");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deferred_length_is_not_checked_against_data_a_guard_cut(bool decoding)
    {
        // The stream's data, taken up to the endstream its rows spell, runs past MaxStreamLength: decoding cut it, and the
        // length, read once the chain is, was checked against it, the guard's cut reported as the file's (ADR 34). Or the
        // data, compressed in stored blocks that show the rows as written, decodes past MaxDecodedStreamLength, which kept
        // it from being taken again to its length.
        var file = ChainFiles.AloneWithIndirectLengthBeforeSpelledRows(reservedRowFirst: false, stored: decoding);
        var limits = decoding
            ? PdfReaderLimits.Default with { MaxDecodedStreamLength = 30 }
            : PdfReaderLimits.Default with { MaxStreamLength = 30 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);
        using var whole = new PdfReader().Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            decoding ? PdfDiagnosticCode.LimitDecodedStream : PdfDiagnosticCode.LimitStreamLength);
        document.Reader.Structure.Sections.Should().ContainSingle().Which.CutByLimit.Should().BeTrue();

        // Read whole, the rows that spell the endstream, of reserved types, are read, and reported (#221).
        whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
    }

    [Fact]
    public void A_filter_guard_that_keeps_a_deferred_length_s_data_from_being_taken_again_leaves_no_filter_fault()
    {
        // The stream's data, taken up to the endstream its rows spell, is compressed twice in stored blocks, and
        // MaxFilterChainLength lets the first Flate alone run: over data cut short at the spelled endstream, it failed, and
        // the guard, which kept the data from being taken again to its length, left that failure to the file (#220).
        var file = ChainFiles.AloneWithIndirectLengthBeforeSpelledRows(reservedRowFirst: false, stored: true, layers: 2);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 } }).Open(file);

        // Read whole, the rows that spell the endstream, of reserved types, are read, and reported (#221).
        whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitFilterChain);
        document.Diagnostics.Should().NotContain(entry => entry.Code.Value.StartsWith("filter.", StringComparison.Ordinal));

        // The guard's report stands once, however often the stream is decoded again.
        document.GetObject(new PdfObjectId(5)).AsStream().Required().Decode();
        new PdfValidator().Validate(document);
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitFilterChain).Should().Be(1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void A_guard_s_report_the_capacity_drops_beside_a_deferred_length_s_decoding_is_counted(int capacity)
    {
        // As above, under a capacity with room for one report, or none: the guard's report, which the capacity dropped, went
        // with the decoding's other reports, neither kept nor counted (#220).
        var file = ChainFiles.AloneWithIndirectLengthBeforeSpelledRows(reservedRowFirst: false, stored: true, layers: 2);
        var limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 };
        using var full = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits, DiagnosticCapacity = capacity }).Open(file);

        document.Diagnostics.Should().Equal(full.Diagnostics.Take(capacity));
        (document.Diagnostics.Count + document.Diagnostics.SuppressedCount).Should().Be(full.Diagnostics.Count);
    }

    [Theory]
    [InlineData(nameof(PdfReaderLimits.MaxFilterChainLength), "An ASCIIHex stream holds a byte that encodes nothing, at byte 1 of its 108; it was passed over.", "An ASCIIHex stream holds a byte that encodes nothing in the part of its data read, at byte 1; it was passed over.")]
    [InlineData(nameof(PdfReaderLimits.MaxDecodedStreamLength), "An ASCIIHex stream holds a byte that encodes nothing before decoding stopped at the bound, at byte 1; it was passed over.", null)]
    [InlineData(nameof(PdfReaderLimits.MaxStreamLength), "An ASCIIHex stream holds a byte that encodes nothing in the part of its data read, at byte 1; it was passed over.", null)]
    public void A_fault_a_deferred_length_s_data_holds_before_a_guard_stops_it_is_the_file_s_as_for_a_direct_one(
        string limit, string directFault, string? deferredFault)
    {
        // Stream 5's hexadecimal data starts with a stray x, which encodes nothing, and its rows spell no endstream. Read
        // whole, the fault is the file's, whether the /Length names object 4, which only the stream places, or is written
        // direct. Under a guard on decoding, or MaxStreamLength, only the guard's report stood when the /Length waited for
        // the chain: but the fault lies before the guard stops, where the whole data meets it, and only how the data ends is
        // the guard's to hide (#220). Where MaxFilterChainLength kept the deferred data from being taken again to its
        // length, its end is the guard's, and the report gives no length, as for data a guard cut (#283).
        var limits = limit switch
        {
            nameof(PdfReaderLimits.MaxFilterChainLength) => PdfReaderLimits.Default with { MaxFilterChainLength = 1 },
            nameof(PdfReaderLimits.MaxDecodedStreamLength) => PdfReaderLimits.Default with { MaxDecodedStreamLength = 20 },
            _ => PdfReaderLimits.Default with { MaxStreamLength = 40 },
        };
        using var direct = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(ChainFiles.UpdateOverAStrayHexByte(deferred: false));
        using var deferred = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(ChainFiles.UpdateOverAStrayHexByte(deferred: true));

        Faults(direct).Should().Equal(directFault);
        Faults(deferred).Should().Equal(deferredFault ?? directFault);

        static string[] Faults(PdfDocument document) =>
            [.. document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fault_before_the_bound_in_a_deferred_length_s_data_is_reported_once_however_much_of_it_is_decoded(bool deferred)
    {
        // Stream 5's hexadecimal data starts with a stray x; its rows spell an endstream past those of objects 4, 5 and 0,
        // where the deferred search stops, and MaxDecodedStreamLength stops the hex within the first row. The fault was
        // reported at opening "of its 43", the data up to the spelled endstream, and again "of its 97" once the stream,
        // loaded with its length, was decoded: a report that gives no length after the bound reads the same however much of
        // the data was taken, and the document holds it once (#283, #144).
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 14 } };
        using var document = new PdfReader(options).Open(ChainFiles.AloneOverAStrayHexByteBeforeASpelledEndStream(deferred));
        var five = document.GetObject(new PdfObjectId(5)).AsStream().Required();
        five.Decode();
        five.Decode();

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message).Should().Equal(
            "An ASCIIHex stream holds a byte that encodes nothing before decoding stopped at the bound, at byte 1; it was passed over.");
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream).Should().Be(1);
    }

    [Theory]
    [InlineData("own row", "\r\n", 1)]
    [InlineData("own row", "\r\n", 5)]
    [InlineData("older section", "\r\n", 1)]
    [InlineData("own row", "\r\n", 2)]
    [InlineData("own row", "\n", 1)]
    [InlineData("own row", "\n", 2)]
    [InlineData("older section", "\r\n", 2)]
    [InlineData("older section", "\n", 1)]
    public void A_deferred_length_s_data_is_decoded_without_the_carriage_return_its_length_leaves_out_as_its_direct_twin_s(
        string placedBy, string endOfLine, int dropped)
    {
        // The stream's rows are compressed in a stored block that lacks one or two of its checksum's bytes, or, with five,
        // the last row's last byte too. Its /Length names an object the stream's own row places, or an older section, and
        // the chain took the data up to its endstream, the carriage return of an end-of-line kept, as a row's last byte. It
        // was decoded as data: a byte of the checksum, which then disagreed, or the last row's, object 5 indexed with
        // generation 13. Once the length is known, the data is decoded without it, as its direct twin's, whose /Length
        // leaves it out (#288). With a lone line feed, or two bytes dropped, the twins read alike already.
        var file = placedBy == "own row"
            ? ChainFiles.AloneWithIndirectLength(compressed: true, dropped: dropped, endOfLine: endOfLine)
            : ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, dropped, endOfLine);
        var twin = placedBy == "own row"
            ? ChainFiles.AloneWithIndirectLength(compressed: true, dropped: dropped, endOfLine: endOfLine, direct: true)
            : ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: false, dropped, endOfLine);
        var stream = new PdfObjectId(placedBy == "own row" ? 5 : 10);
        using var document = new PdfReader().Open(file);
        using var direct = new PdfReader().Open(twin);

        string[] expected = dropped > 4
            ? ["Warning filter.failed: A Flate stream ends before its data does; what decoded before the end was kept.", "Warning xref.section-unreadable"]
            : ["Repair filter.failed: A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it."];
        direct.Diagnostics.Select(entry => entry.Code == PdfDiagnosticCode.FilterFailed ? $"{entry.Severity} {entry.Code}: {entry.Message}" : $"{entry.Severity} {entry.Code}")
            .Should().Equal(expected);
        document.Diagnostics.Should().Equal(direct.Diagnostics);
        document.Reader.Index.Count.Should().Be(direct.Reader.Index.Count);
        document.Reader.Index.TryGet(stream.Number, out _).Should().Be(dropped <= 4);

        // Decoded again, the stream reports nothing more.
        document.GetObject(stream).AsStream().Required().Decode();
        direct.GetObject(stream).AsStream().Required().Decode();
        document.Diagnostics.Should().Equal(direct.Diagnostics);
        document.Diagnostics.Count(entry => entry.Code.Value.StartsWith("filter.", StringComparison.Ordinal)).Should().Be(1);
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)]
    [InlineData(true, 97)]
    public void A_deferred_length_past_the_endstream_its_rows_spell_reports_what_its_data_holds_once_as_a_load_of_the_stream_does(bool deferred, int? maxStreamLength)
    {
        // Stream 5's hexadecimal data starts with a stray x, and its rows spell an endstream before the row of object 4,
        // which holds its /Length — or the length is written direct. The chain took the data up to the spelled endstream and
        // reported the stray byte "of its 29", and an end marker missing that the whole data has; once the length is read,
        // the data is decoded again at it, its reports taking the place of the first decoding's, and a load of the stream
        // reports nothing more (#401). A MaxStreamLength the length reaches, not passes, cuts nothing.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = maxStreamLength ?? PdfReaderLimits.Default.MaxStreamLength } };
        using var document = new PdfReader(options).Open(ChainFiles.AloneOverAStrayHexByteBeforeASpelledEndStream(deferred, lengthPast: true));
        string[] expected = ["An ASCIIHex stream holds 6 bytes that encode nothing, the first at byte 1 of its 97; they were passed over."];

        Faults(document).Should().Equal(expected);
        document.Diagnostics[0].Code.Should().Be(PdfDiagnosticCode.FilterFailed);
        document.GetObject(new PdfObjectId(5)).AsStream().Required().Decode();
        Faults(document).Should().Equal(expected);

        static string[] Faults(PdfDocument document) =>
            [.. document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)];
    }

    [Theory]
    [InlineData(false, 50)]
    [InlineData(true, 28)]
    public void A_deferred_length_past_max_stream_length_leaves_what_its_data_holds_to_a_load_of_the_stream(bool oddDigit, int maxStreamLength)
    {
        // As above, under a MaxStreamLength the 97 bytes the length gives pass: the reports of the decoding the chain made,
        // up to the spelled endstream, are withdrawn once the length is read, and a load of the stream reports its data as
        // the guard cuts it, as its direct twin's (#401). So are they where the 28 bytes the chain took end in an odd digit,
        // which completes its last row, and which the data the guard cuts there drops, holding a row fewer.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = maxStreamLength } };
        using var document = new PdfReader(options).Open(ChainFiles.AloneOverAStrayHexByteBeforeASpelledEndStream(deferred: true, lengthPast: true, oddDigit));
        using var direct = new PdfReader(options).Open(ChainFiles.AloneOverAStrayHexByteBeforeASpelledEndStream(deferred: false, lengthPast: true, oddDigit));

        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.FilterFailed);
        document.GetObject(new PdfObjectId(5)).AsStream().Required().Decode();
        direct.GetObject(new PdfObjectId(5)).AsStream().Required().Decode();
        Faults(document).Should().Equal(Faults(direct)).And.ContainSingle();

        static string[] Faults(PdfDocument document) =>
            [.. document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)];
    }

    [Fact]
    public void A_deferred_length_s_data_whose_carriage_return_completes_a_row_keeps_the_reports_of_the_decoding_its_rows_were_read_from()
    {
        // Stream 10's rows are compressed in a stored block that lacks its checksum and the last row's last byte; its /Length
        // names object 4, which only the older section places. The chain took the data with the carriage return of the
        // end-of-line, which completes the last row: the index holds object 10 at generation 13. The data at the length
        // holds one row fewer, which the rows read do not show: the reports stay those of the decoding the rows were read
        // from (#402).
        using var document = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, dropped: 5, endOfLine: "\r\n"));

        document.Diagnostics.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.FilterFailed, "A Flate stream ends before its checksum does; its data decoded whole, unchecked."));
        document.Reader.Index.TryGet(10, out var ten).Should().BeTrue();
        ten.Generation.Should().Be(13);
    }

    [Fact]
    public void A_deferred_length_s_data_whose_carriage_return_completes_a_row_its_index_does_not_declare_is_decoded_again_without_it()
    {
        // As above, but stream 10's /Index declares object 8's row alone: the row the carriage return completes is none the
        // chain read. The data at the length holds every row read, and is decoded again without the carriage return once
        // the length is read, its reports those of its direct twin (#402).
        using var document = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, dropped: 5, endOfLine: "\r\n", index: "[8 1]"));
        using var direct = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: false, dropped: 5, endOfLine: "\r\n", index: "[8 1]"));

        document.Diagnostics.Should().Equal(direct.Diagnostics).And.NotBeEmpty();
    }

    [Fact]
    public void A_deferred_length_s_data_decoded_again_without_its_carriage_return_reports_where_its_first_decoding_did()
    {
        // As above, with one checksum byte dropped, stream 7's /Length three bytes past its data: the chain reports stream
        // 10's decoding, then stream 7's length. Decoded again without the carriage return once the chain is read, stream
        // 10's data reports where its first decoding did, as its direct twin's (#402).
        using var document = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, dropped: 1, endOfLine: "\r\n", olderLengthOff: 3));
        using var direct = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: false, dropped: 1, endOfLine: "\r\n", olderLengthOff: 3));

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.StreamLengthInvalid);
        document.Diagnostics.Should().Equal(direct.Diagnostics);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    public void A_deferred_length_that_is_no_length_leaves_the_carriage_return_before_the_endstream_to_the_end_of_line(string endOfLine)
    {
        // Stream 10's /Length names object 4, which holds a string; its stored block lacks a checksum byte, and a carriage
        // return and a line feed come before its endstream. The chain took the data with the carriage return, as the
        // checksum's last byte, which then disagreed; a load of the stream, its length no length, strips the end-of-line and
        // reports the checksum missing. Once the length is read, the data is decoded as the load decodes it: one report, as
        // its direct twin's (#402). With a line feed alone, the data the chain took is the data, decoded as taken.
        using var document = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, dropped: 1, endOfLine: endOfLine, lengthValue: "(none)"));
        using var direct = new PdfReader().Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: false, dropped: 1, endOfLine: endOfLine));
        document.GetObject(new PdfObjectId(10)).AsStream().Required().Decode();

        Filters(document).Should().Equal(Filters(direct)).And.ContainSingle();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid);

        static (PdfDiagnosticCode Code, string Message)[] Filters(PdfDocument document) =>
            [.. document.Diagnostics.Where(entry => entry.Code.Value.StartsWith("filter.", StringComparison.Ordinal)).Select(entry => (entry.Code, entry.Message))];
    }

    [Fact]
    public void A_deferred_length_s_data_that_is_only_the_carriage_return_its_length_leaves_out_holds_no_row()
    {
        // Stream 5, the newest section, numbers object 4 alone, in rows of one byte, /W [0 1 0]. Its data is a carriage
        // return, then a line feed and its endstream: read as a row, it would place object 4 at offset 13, where object 4
        // is. Its /Length names object 4, which holds 0: the carriage return is the end-of-line's, the data empty, and the
        // section holds none of the row it declares, which the rebuild looks for (#288).
        var text = new StringBuilder("%PDF-1.5\n%ab\n");
        text.Append("4 0 obj\n0\nendobj\n");
        var one = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var two = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var table = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f\r\n{one:D10} 00000 n\r\n{two:D10} 00000 n\r\ntrailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var five = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Type /XRef /Size 6 /Index [4 1] /W [0 1 0] /Root 1 0 R /Prev {table} /Length 4 0 R >>\nstream\n\r\nendstream\nendobj\nstartxref\n{five}\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text.ToString()));

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt);
        document.Diagnostics[0].Message.Should().Contain("it holds 0 rows where its /Index and /Size declare 1");
    }

    [Fact]
    public void A_deferred_length_that_is_no_length_over_data_shorter_than_a_row_is_decoded_again_without_its_carriage_return()
    {
        // Stream 5, the newest section, numbers object 4 alone, in rows of seven bytes. Its data is two bytes and a carriage
        // return, then a line feed and its endstream: no row whole. Its /Length names object 4, which no section indexes and
        // which holds a string: once the chain is read, the data is decoded again without the carriage return, as a load of
        // the stream takes it, and a section that holds no row says nothing of how many rows that data holds: the document
        // opens, its index rebuilt (#402).
        var text = new StringBuilder("%PDF-1.5\n%ab\n");
        text.Append("4 0 obj\n(none)\nendobj\n");
        var one = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var two = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var table = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f\r\n{one:D10} 00000 n\r\n{two:D10} 00000 n\r\ntrailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var five = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Type /XRef /Size 6 /Index [4 1] /W [1 4 2] /Root 1 0 R /Prev {table} /Length 4 0 R >>\nstream\nAB\r\nendstream\nendobj\nstartxref\n{five}\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text.ToString()));

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Fact]
    public void A_deferred_length_that_is_no_length_over_rows_of_one_byte_the_carriage_return_completes_keeps_the_reports_of_the_decoding_they_were_read_from()
    {
        // Stream 5 numbers objects 6 and 7 in rows of one byte, /W [0 1 0], compressed in a stored block that lacks its
        // checksum and whose last byte is the carriage return before the line feed and the endstream. Its /Length names
        // object 4, which no section indexes and which holds a string. The chain read both rows, the carriage return the
        // second: the data without it holds one row, which the rows read do not show, and the reports stay those of the
        // decoding the rows were read from (#402).
        var text = new StringBuilder("%PDF-1.5\n%ab\n");
        text.Append("4 0 obj\n(none)\nendobj\n");
        var one = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var two = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var table = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f\r\n{one:D10} 00000 n\r\n{two:D10} 00000 n\r\ntrailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var five = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Type /XRef /Size 8 /Index [6 2] /W [0 1 0] /Filter /FlateDecode /Root 1 0 R /Prev {table} /Length 4 0 R >>\nstream\n");
        text.Append("\x78\x01\x01\x02\x00\xFD\xFF\x00\r\nendstream\nendobj\n");
        text.Append(CultureInfo.InvariantCulture, $"startxref\n{five}\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.ToString()));

        document.Diagnostics.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.FilterFailed, "A Flate stream ends before its checksum does; its data decoded whole, unchecked."),
            (PdfDiagnosticCode.StreamLengthInvalid, "The /Length of cross-reference stream 5 names object 4 0, which the file lacks; the chain took its data up to its endstream, after 9 bytes."));
    }

    [Fact]
    public void A_deferred_length_a_byte_short_of_data_that_ends_in_no_carriage_return_is_reported_short()
    {
        // Stream 5's rows are followed by an x, then a line feed alone and its endstream. Its /Length names object 4, which
        // its own row places, and gives one byte less than the data the chain took up to the endstream: the byte it leaves
        // out, the x, is no carriage return an end-of-line keeps, nor white space, and no endstream confirms it (#288).
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLength(lengthOff: -1, tail: "x"));

        document.Diagnostics.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.StreamLengthInvalid, "The stream declared 42 bytes but ended after 43."));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deferred_length_s_data_a_guard_on_decoding_stops_past_every_row_is_decoded_again_without_the_carriage_return_its_length_leaves_out(
        bool direct)
    {
        // Stream 5's rows are a RunLength literal run, then runs of 512 zeros, stored in a Flate block that lacks the last
        // byte of its checksum, and a carriage return and a line feed come before its endstream; its /Length names object 4,
        // which its own row places, or is written direct. MaxDecodedStreamLength stops the RunLength output past every row: no
        // row is missing. The data, decoded with the carriage return the chain kept as the checksum's last byte, which then
        // disagreed, is decoded again without it once the length is read, as its direct twin's: the guard's report stays
        // where it stood, the guard reached either way (#288, #402).
        var file = ChainFiles.AloneWithIndirectLength(
            dropped: 1,
            endOfLine: "\r\n",
            filters: "[/FlateDecode /RunLengthDecode]",
            encode: rows => Stored([(byte)(rows.Length - 1), .. rows, 129, 0, 129, 0, 129, 0, 129, 0, 128]),
            direct: direct);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } }).Open(file);

        document.Diagnostics.Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.FilterFailed, "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it."),
            (PdfDiagnosticCode.LimitDecodedStream, "The /RunLengthDecode data decodes to more than 100 bytes; decoding stopped there. Raise PdfReaderLimits.MaxDecodedStreamLength to read past it."));

        static byte[] Stored(byte[] data)
        {
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
            {
                zlib.Write(data);
            }

            return output.ToArray();
        }
    }

    [Fact]
    public void A_deferred_length_s_data_whose_carriage_return_alone_reaches_a_guard_on_decoding_keeps_the_guard_s_report()
    {
        // As above, but the stored block lacks its whole checksum and its last byte, the 13 of a RunLength run the carriage
        // return stands for: decoded with it, the data runs to 426 bytes, past MaxDecodedStreamLength; without it, to 298.
        // Every row comes first, read either way. Decoded again without the carriage return once the length is read, the data
        // reaches no guard, but the guard the first decoding reached stays reached, and its report with it (#402).
        var file = ChainFiles.AloneWithIndirectLength(
            dropped: 5,
            endOfLine: "\r\n",
            filters: "[/FlateDecode /RunLengthDecode]",
            encode: rows => Stored([(byte)(rows.Length - 1), .. rows, 129, 0, 129, 0, 129, 13]));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 350 } }).Open(file);

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream);

        static byte[] Stored(byte[] data)
        {
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
            {
                zlib.Write(data);
            }

            return output.ToArray();
        }
    }

    [Fact]
    public void A_deferred_length_s_data_decoded_again_without_its_carriage_return_withdraws_every_report_of_the_first_decoding()
    {
        // Stream 10's /Length names object 4, which only the older section places: its data, taken with the carriage return
        // before its endstream, the checksum's last byte, is decoded again without it once the length is read (#288). It
        // passes through 1,001 /Crypt filters, each given an integer for parameters, before its Flate filter: the first
        // decoding reports 1,002 faults, more than a PdfDiagnostics keeps by default, and each is withdrawn before the
        // decoding without the carriage return reports: each element's fault once, and the checksum short, not disagreeing.
        var entries = "/Filter [" + string.Concat(Enumerable.Repeat("/Crypt ", 1001)) + "/FlateDecode] /DecodeParms [" +
            string.Concat(Enumerable.Repeat("5 ", 1001)) + "null]";
        var options = new PdfReaderOptions { DiagnosticCapacity = 10_000, Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 2_000 } };
        using var document = new PdfReader(options).Open(ChainFiles.UpdateWithALengthAnOlderSectionPlaces(deferred: true, 1, "\r\n", entries));

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterParametersInvalid).Select(entry => entry.Message)
            .Should().OnlyHaveUniqueItems().And.HaveCount(1001);
        document.Diagnostics.Where(entry => entry.Code != PdfDiagnosticCode.FilterParametersInvalid).Select(entry => (entry.Code, entry.Message)).Should().Equal(
            (PdfDiagnosticCode.FilterFailed, "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it."));
    }

    [Fact]
    public void A_deferred_length_s_data_MaxStreamLength_cuts_past_every_row_is_read_once_though_its_length_leaves_out_its_carriage_return()
    {
        // Stream 5's rows, 42 bytes, are followed by a carriage return and a line feed before its endstream; its /Length
        // names object 4, which its own row places and which gives 42. The chain took 43 bytes, the carriage return kept,
        // and MaxStreamLength cut them at 42, past every row. Once the length is read, the data is not decoded again without
        // the carriage return: what data a guard cut holds is the guard's, and its bytes are read once, by the chain (#288).
        var file = ChainFiles.AloneWithIndirectLength(endOfLine: "\r\n");
        var dataStart = Encoding.Latin1.GetString(file).IndexOf("stream\n", StringComparison.Ordinal) + "stream\n".Length;
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = 42 } }).Open(
            source, ownsSource: false);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitStreamLength);
        source.Reads.GetValueOrDefault(dataStart).Should().Be(1, "the data a guard cut is decoded once");
    }

    [Fact]
    public void A_deferred_length_s_object_is_read_once_where_the_data_holds_every_row_and_ends_in_no_carriage_return()
    {
        // Stream 5's /Length names object 4, which its own row places; its data holds every row the section declares and
        // ends in a zero, no carriage return an end-of-line would have kept. The data is not taken again to the length:
        // object 4 is read once, when the length is checked once the chain is read (#288). A load starts reading on the
        // end-of-line before an object, which the count takes in.
        var file = ChainFiles.AloneWithIndirectLength();
        var text = Encoding.Latin1.GetString(file);
        var four = text.IndexOf("4 0 obj", StringComparison.Ordinal);
        var end = text.IndexOf("endobj", four, StringComparison.Ordinal);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);

        document.Diagnostics.Should().BeEmpty();
        source.Reads.Where(read => read.Key >= four - 1 && read.Key < end).Sum(read => read.Value).Should().Be(1);
    }

    [Fact]
    public void A_deferred_length_s_empty_data_is_checked_for_a_carriage_return_without_a_read_before_it()
    {
        // Stream 5 declares no row, /Size 0, and its data is empty: its endstream follows the line feed that ends its stream
        // keyword. Its /Length names object 9, which nothing places. Whether data that holds every row ends in a carriage
        // return the end-of-line kept is asked of its last byte, which empty data has none of: the line feed before it, the
        // keyword's end-of-line, is not read for it (#288).
        var text = new StringBuilder("%PDF-1.5\n%ab\n");
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var five = text.Length;
        text.Append("5 0 obj\n<< /Type /XRef /Size 0 /W [1 4 2] /Root 1 0 R /Length 9 0 R >>\nstream\n");
        var dataStart = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"endstream\nendobj\nstartxref\n{five}\n%%EOF\n");
        using var source = new OffsetCountingSource(Encoding.ASCII.GetBytes(text.ToString()));
        using var document = new PdfReader(new PdfReaderOptions()).Open(source, ownsSource: false);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.StreamLengthInvalid);
        source.Reads.Should().NotContainKey(dataStart - 1);
    }

    [Fact]
    public void A_deferred_length_s_data_whose_last_digit_alone_crosses_MaxDecodedStreamLength_is_cut_as_its_direct_twin_s()
    {
        // Stream 5's hexadecimal rows spell an endstream after the digits of 14 bytes and one more, where the deferred search
        // stops: the lone digit makes a fifteenth byte, past MaxDecodedStreamLength. Decoded once more as data a guard cut,
        // the digit was dropped and the data fit: the rows past the spelled endstream were charged to the file, the
        // section rebuilt, where the direct twin's are the guard's. A hidden end silences what decoding says of the end,
        // and changes nothing it decodes (#220, #224).
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 14 } };
        using var direct = new PdfReader(options).Open(ChainFiles.UpdateOverHexRows(deferred: false, compressed: false));
        using var deferred = new PdfReader(options).Open(ChainFiles.UpdateOverHexRows(deferred: true, compressed: false));

        direct.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        deferred.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        deferred.WasRepaired.Should().BeFalse();
        deferred.Reader.Structure.Sections[^1].CutByLimit.Should().BeTrue();
        deferred.Reader.Structure.Sections[^1].Incomplete.Should().BeFalse();
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void Deferred_lengths_followed_by_long_white_space_have_it_read_on_once_however_their_data_ends(string endOfLine)
    {
        // Thirty revisions, each a cross-reference stream whose /Length only its own rows place, its endstream followed by
        // 65,472 spaces before endobj. With a carriage return before the line feed, which a deferred length's data keeps, the
        // search's end and the length's lie apart before one keyword, and each read on through the spaces: the file's
        // searches read close to four times its length, the most they may, where twice is said (#174, #220).
        var file = ChainFiles.UpdatesWithDeferredLengthsBeforeWhiteSpace(30, 65_472, endOfLine);
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.EndStreamSearchBytes.Should().BeLessThan(2L * file.Length + 1024);
    }

    [Theory]
    [InlineData("A85 RL RL RL")]
    [InlineData("A85 RL RL Fl")]
    [InlineData("A85 RL Fl RL")]
    public void Data_whose_end_a_guard_hides_holds_no_more_rows_than_its_direct_twin_through_four_filters(string chain)
    {
        // As below, through four filters: the second, given less, wrote less, and left the third more room than the direct
        // twin's decoding did, which read on, and the last read rows past where the direct twin stopped at the bound — the
        // page indexed beside a guard, or rows and no rebuild where the direct twin rebuilds (#220).
        var direct = ChainFiles.RowsThroughFilters(deferred: false, chain.Split(' '));
        var deferred = ChainFiles.RowsThroughFilters(deferred: true, chain.Split(' '));

        for (var bound = 1; bound <= 1500; bound++)
        {
            var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = bound } };
            using var directDocument = new PdfReader(options).Open(direct);
            using var deferredDocument = new PdfReader(options).Open(deferred);

            Read(deferredDocument).Should().Be(Read(directDocument), $"MaxDecodedStreamLength is {bound}");
        }

        static string Read(PdfDocument document) => string.Join(
            ' ',
            document.WasRepaired,
            document.Reader.Structure.Sections[^1].CutByLimit,
            document.GetObject(new PdfObjectId(1)) is PdfDictionary,
            document.GetObject(new PdfObjectId(39)) is PdfDictionary,
            document.Reader.ChainIndex?.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Data_whose_end_a_guard_hides_leaves_the_filters_after_a_dropped_group_the_room_its_direct_twin_s_have(bool hex)
    {
        // Stream 5's rows pass through three filters, the first lacking its end marker and ending inside a unit. Decoded once
        // more knowing its end hidden, the first filter drops the unit, whose bytes counted against MaxDecodedStreamLength
        // but not against what the filters before the last share: the filter after it was given more room than the direct
        // twin's, and read a row past where it stopped — the page indexed beside a guard where the direct twin leaves it out,
        // or a row and no rebuild where the direct twin rebuilds (#220).
        var direct = ChainFiles.RowsThroughThreeFilters(deferred: false, hex);
        var deferred = ChainFiles.RowsThroughThreeFilters(deferred: true, hex);

        for (var bound = 1; bound <= 400; bound++)
        {
            var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = bound } };
            using var directDocument = new PdfReader(options).Open(direct);
            using var deferredDocument = new PdfReader(options).Open(deferred);

            Read(deferredDocument).Should().Be(Read(directDocument), $"MaxDecodedStreamLength is {bound}");
        }

        static string Read(PdfDocument document) => string.Join(
            ' ',
            document.WasRepaired,
            document.Reader.Structure.Sections[^1].CutByLimit,
            document.GetObject(new PdfObjectId(1)) is PdfDictionary,
            document.GetObject(new PdfObjectId(39)) is PdfDictionary,
            document.Reader.ChainIndex?.Count);
    }

    [Fact]
    public void A_deferred_length_s_data_that_holds_every_row_under_a_guard_on_decoding_is_checked_against_its_length()
    {
        // Stream 5's RunLength runs hold its Flate rows and zero bytes, then the bytes of a spelled endstream, where the
        // deferred search stops; MaxDecodedStreamLength stops the Flate output past every row. Nothing would take the data
        // again, and the RunLength run the spelled endstream parts is reported as read whole, but the length, which says the
        // chain took the data short, was not checked under the guard: the run-out stood as the file's fault alone (#220).
        var file = ChainFiles.UpdateOverRunsSpellingAnEndStream(deferred: true);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } }).Open(file);

        whole.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid);
        document.Diagnostics.Select(entry => entry.Code).Where(code => code != PdfDiagnosticCode.LimitDecodedStream)
            .Should().Equal(whole.Diagnostics.Select(entry => entry.Code));
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(50, true)]
    [InlineData(49, false)]
    public void A_deferred_length_s_data_MaxStreamLength_cuts_past_every_row_is_checked_against_its_length(int bound, bool everyRow)
    {
        // As above, MaxStreamLength cutting the data past every row, from 50 bytes on — a RunLength byte, 7 of the stored
        // block's header and 42 of rows —: the run the cut parts is the guard's, but the length, checked against where the
        // search found the endstream, which no cut moves, says the chain took the data short, as read whole. It was left
        // unchecked, as data a guard cut that lacks rows is, which the cut keeps from being taken again (#220). The Flate data
        // is stored: compressed, where a cut parts it depended on the platform's zlib, which zlib-ng writes otherwise.
        var file = ChainFiles.UpdateOverRunsSpellingAnEndStream(deferred: true, stored: true);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = bound } }).Open(file);
        var invalid = whole.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Which;

        document.Diagnostics.Should().Equal(everyRow ? [document.Diagnostics[0], invalid] : [document.Diagnostics[0]]);
        document.Diagnostics[0].Code.Should().Be(PdfDiagnosticCode.LimitStreamLength);
        document.Reader.Structure.Sections[^1].CutByLimit.Should().BeTrue();
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void A_deferred_length_s_data_whose_rows_a_guard_on_decoding_holds_all_of_reports_its_filters_ends(string endOfLine)
    {
        // Stream 5's rows and 30 zero bytes, compressed, are written in hexadecimal with no ">", and MaxDecodedStreamLength
        // stops the Flate output past every row the section declares: no row is missing, so nothing would take the data
        // again, and the endstream it was taken to ends it whatever the guard does. Its missing ">" is the file's, as for
        // the direct twin (#220). The carriage return a length leaves out is not decoded again past the guard (#288).
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 50 } };
        using var direct = new PdfReader(options).Open(ChainFiles.UpdateOverHexRows(deferred: false, compressed: true, padding: 30, endOfLine));
        using var deferred = new PdfReader(options).Open(ChainFiles.UpdateOverHexRows(deferred: true, compressed: true, padding: 30, endOfLine));

        direct.Diagnostics.Should().Contain(entry => entry.Message.StartsWith("An ASCIIHex stream ends without its > end marker", StringComparison.Ordinal));
        deferred.Diagnostics.Select(entry => entry.Message).Should().Equal(direct.Diagnostics.Select(entry => entry.Message));
    }

    [Fact]
    public void A_deferred_length_whose_reference_leads_to_an_object_only_its_own_section_places_is_read_once_the_chain_is()
    {
        // The cross-reference stream's /Length, object 5, which the newer table places, holds a reference to object 6, which
        // only the stream indexes: the chain read object 5 alone, and judged the length as holding null (#182).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "6 0 R", compressed: false, predicted: false, placed: true, six: "56");
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().OnlyContain(section => section.State == IO.XRef.XRefSectionState.Read);
    }

    [Theory]
    [InlineData("9 0 R", "The /Length of cross-reference stream 5 names object 9 0, which the file lacks; the chain took its data up to its endstream, after 1 byte.")]
    [InlineData("4 0 R", "The /Length of cross-reference stream 5 gives 13 bytes, which an endstream confirms; the chain, which could not read it, took the data up to an endstream 1 byte in, and read no row past it.")]
    public void A_deferred_length_the_chain_read_one_byte_of_data_without_says_so_in_the_singular(string length, string message)
    {
        // The stream's one row is one byte, after which its data spells an endstream: the chain takes that byte. The length,
        // read once the chain is, names an object the file lacks, or gives the whole data, which the stream's own endstream
        // confirms (#241).
        using var document = new PdfReader().Open(ChainFiles.OneByteRowBeforeASpelledEndStream(length));

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Which.Message.Should().Be(message);
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Fact]
    public void Reports_the_rows_a_deferred_length_shows_the_chain_did_not_read()
    {
        // The rows spell an endstream before the stream's own row for its /Length, the last: what the chain read holds no
        // row to place it by. The length, read once the chain is, gives 21 bytes more, which the endstream after them
        // confirms: what the chain left unread is reported, and the section's missing rows set off a rebuild.
        var file = ChainFiles.AloneWithIndirectLength(spellingEndStream: true, lengthLast: true);
        using var document = new PdfReader().Open(file);

        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Which;
        report.Position.Should().Be(PdfTemplate.OffsetOf(file, "stream\n", 1) + "stream\n".Length);
        report.Message.Should().Be(
            "The /Length of cross-reference stream 5 gives 63 bytes, which an endstream confirms; the chain, which could not read it, took the data up to an endstream 42 bytes in, and read no row past it.");
        document.Reader.Structure.Sections.Should().ContainSingle().Which.Incomplete.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void Reports_a_deferred_length_that_gives_data_past_the_endstream_the_chain_took_the_rows_and_a_carriage_return_up_to()
    {
        // Stream 5's data holds every row the section declares, then a carriage return, a line feed, an endstream and more.
        // Its own row places its /Length, object 4, which gives the whole data, 61 bytes, which an endstream after them
        // confirms. The chain took the data up to the first endstream, the carriage return kept, 43 bytes: a length past
        // them is checked once the chain is read, as where no carriage return ends the data, and the data is not taken
        // again to it, the rows it holds the section's (#288).
        var file = ChainFiles.AloneWithIndirectLength(tail: "\r\nendstream\r\n%%tail");
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Select(entry => (entry.Code, entry.Message)).Should().Equal((
            PdfDiagnosticCode.StreamLengthInvalid,
            "The /Length of cross-reference stream 5 gives 61 bytes, which an endstream confirms; the chain, which could not read it, took the data up to an endstream 43 bytes in, and read no row past it."));
    }

    [Theory]
    [InlineData("generation")]
    [InlineData("object stream")]
    [InlineData("name")]
    [InlineData("short")]
    [InlineData("unconfirmed")]
    [InlineData("unreadable")]
    [InlineData("superseded")]
    public void A_length_row_that_does_not_stand_leaves_the_data_up_to_the_endstream_the_rows_spell(string fault)
    {
        // The stream's row for object 4 places it under another generation, or in an object stream; object 4 holds a name;
        // it gives no more than the data taken, or more that no endstream confirms; its header is misspelled; an update
        // gives object 4 a place that holds nothing. None says where the data ends: the rows before the endstream they
        // spell are all the section holds, as the chain took them (#220).
        var file = ChainFiles.AloneWithIndirectLength(
            spellingEndStream: true, lengthOff: fault switch { "short" => -14, "unconfirmed" => 3, _ => 0 });
        var row = (int)PdfTemplate.OffsetOf(file, "stream\n", 1) + "stream\n".Length + (4 * 7);

        switch (fault)
        {
            case "generation":
                file[row + 6] = 1;
                break;
            case "object stream":
                file[row] = 2;
                break;
            case "name":
            case "unreadable":
                var replaced = Encoding.Latin1.GetString(file).Replace(
                    "4 0 obj\n56\n", fault == "name" ? "4 0 obj\n/F\n" : "4 0 xbj\n56\n", StringComparison.Ordinal);
                file = Encoding.Latin1.GetBytes(replaced);
                break;
            case "superseded":
                file = WithUpdatePlacingFourOutside(file);
                break;
        }

        using var document = new PdfReader().Open(file);

        document.Reader.Structure.Sections[^1].Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[^1].Fault.Should().Be("it holds 6 rows where its /Index and /Size declare 8");

        static byte[] WithUpdatePlacingFourOutside(byte[] file)
        {
            var stream = PdfTemplate.OffsetOf(file, "5 0 obj");
            var update = string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n4 1\n0000099999 00000 n\r\ntrailer\n<< /Size 8 /Root 1 0 R /Prev {stream} >>\nstartxref\n{file.Length}\n%%EOF\n");
            return [.. file, .. Encoding.Latin1.GetBytes(update)];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rows_that_spell_endstream_in_an_older_section_are_read_as_its_length_gives(bool twin)
    {
        // The older section's /Length names object 4, which only it indexes, and two of its rows spell an endstream: the
        // search for it stops at the update's first object, past them. Its data is taken again to the length object 4
        // gives, as the newest section's is (#220).
        // The rows that spell it, of reserved types, are reported at the older section (#221).
        var file = ChainFiles.OlderWithIndirectLength(spellingEndStream: !twin);
        using var document = new PdfReader().Open(file);
        string[] reported = twin ? [] : [PdfDiagnosticCodes.XRefEntryReserved];
        string[] found = twin ? [] : [PdfValidationRuleIds.XRefEntryTypeReserved];

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(reported);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => !section.Incomplete);
        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId.Value).Should().Equal(found);
    }

    [Fact]
    public void Updates_each_with_a_long_deferred_length_are_all_searched()
    {
        // Five revisions, each a cross-reference stream of 70,000 bytes of rows whose /Length only it indexes: each is
        // searched for its endstream past the first window, up to the next object the newer sections place or the end of
        // the file. Together they read about the file once, and one read past each: no search is left undone for want of
        // what the document's searches may read (EndStreamSearchPasses).
        var file = ChainFiles.UpdatesWithIndirectLengths(count: 5, padding: 10_000);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(5).And.OnlyContain(section => section.State == XRefSectionState.Read && !section.Incomplete);
        document.Reader.Index.Count.Should().Be(4 + (5 * 10_002));
        source.BytesRead.Should().BeLessThan(3L * file.Length);
    }

    [Theory]
    [InlineData(1, "\n")]
    [InlineData(5, "\n")]
    [InlineData(5, "")]
    public void Reports_the_data_a_deferred_length_gives_past_the_chain_s_endstream_once_the_searches_have_read_all_they_may(int sections, string endOfLine)
    {
        // Cross-reference streams written one after the other, with no endstream of their own, share 512 KB of data and the
        // endstream after it, which four zero bytes and a second endstream follow; each one's /Length names an object only
        // the oldest section, a classic table, places. Each is searched past its window up to the first endstream, and five
        // such searches read more than the four times the file the document's searches may (EndStreamSearchPasses). The
        // newest one's length, read once the chain is, gives the data up to the second endstream: what the chain did not read
        // is reported, as for one such stream alone, though the file may no longer be read to find where the first starts.
        var file = SectionsSharingTheirData(sections, 512 * 1024, newestExtra: 14, endOfLine);
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().HaveCount(sections + 1).And.OnlyContain(section => section.State == XRefSectionState.Read);
        (document.Reader.EndStreamSearchBytes >= PdfFileReader.EndStreamSearchPasses * file.Length).Should().Be(sections == 5);
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.StreamLengthInvalid);
        report.Position.Should().Be(PdfTemplate.OffsetOf(file, ">>\nstream\n", sections) + ">>\nstream\n".Length);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The /Length of cross-reference stream {40 + sections} gives 524305 bytes, which an endstream confirms; the chain, which could not read it, took the data up to an endstream 524291 bytes in, and read no row past it."));
    }

    [Theory]
    [InlineData(1, "\n")]
    [InlineData(5, "\n")]
    [InlineData(5, "\r\n")]
    [InlineData(5, "\r")]
    public void A_deferred_length_counting_the_end_of_line_before_the_chain_s_endstream_says_nothing_once_the_searches_have_read_all_they_may(
        int sections, string endOfLine)
    {
        // As above, but the newest length counts the end-of-line before the endstream the chain stopped at: the stream's own,
        // which says nothing. Once the searches had read all they may, where that keyword starts was asked of them, which
        // gave no answer, and the data's end was taken for it: the length was reported as giving data past it (#293).
        var file = SectionsSharingTheirData(sections, 512 * 1024, newestExtra: endOfLine.Length, endOfLine);
        using var document = new PdfReader().Open(file);

        (document.Reader.EndStreamSearchBytes >= PdfFileReader.EndStreamSearchPasses * file.Length).Should().Be(sections == 5);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(sections + 1).And.OnlyContain(section => section.State == XRefSectionState.Read);
    }

    [Fact]
    public void A_deferred_length_counting_the_end_of_line_says_nothing_when_the_read_past_the_chain_s_data_gives_the_line_feed_alone()
    {
        // One stream sharing its data, its length counting the line feed before the endstream the chain stopped at. The read
        // of where that keyword starts gives the line feed alone, as a caller's source may (#52): the keyword is not read
        // past it, and the searches, which may still read, find it there. The length is the stream's own, and says nothing.
        var file = SectionsSharingTheirData(1, 512 * 1024, newestExtra: 1);
        var lineFeed = PdfTemplate.OffsetOf(file, "\nendstream");
        using var source = new ShortCountSource(
            file, (offset, held) => offset == lineFeed && held == "\nendstream".Length ? 1 : held);
        using var document = new PdfReader().Open(source, ownsSource: false);

        source.ShortReads.Should().Be(1);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => section.State == XRefSectionState.Read);
    }

    [Theory]
    [InlineData(false, false, "\n")]
    [InlineData(true, false, "\n")]
    [InlineData(false, true, "\r\n")]
    public void A_cross_reference_stream_whose_length_only_it_indexes_is_read_past_the_first_window_as_its_direct_twin(
        bool compressed, bool endingInCarriageReturn, string endOfLine)
    {
        // 70,000 bytes of rows, past the 64 KB the chain's window first holds: the data, whose /Length object 4 gives and
        // only the stream indexes, was searched for its endstream within the window alone, which grew to MaxTrailerLength,
        // reported reached, and 9,350 of 10,000 rows were read. It is searched in the file, as any stream's whose length is
        // not confirmed, and read whole — its last byte a carriage return too (#220).
        var file = ChainFiles.AloneWithIndirectLength(padding: 10_000, compressed: compressed, endingInCarriageReturn: endingInCarriageReturn, endOfLine: endOfLine);
        var options = new PdfReaderOptions { ThrowOnLimit = true };
        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        document.Reader.Index.Count.Should().Be(10_006 + (endingInCarriageReturn ? 1 : 0));
        document.Reader.Structure.Sections.Should().ContainSingle().Which.CutByLimit.Should().BeFalse();
    }

    [Fact]
    public void A_deferred_length_s_data_is_read_once_more_than_its_direct_twin_s()
    {
        // The search reads the data to its endstream, and the decoding reads it again: the file is read once more than its
        // direct twin, whose /Length, written in place of "4 0 R", takes as many bytes, and not a byte past the next read.
        var file = ChainFiles.AloneWithIndirectLength(padding: 10_000);
        var text = Encoding.Latin1.GetString(file);
        var twin = Encoding.Latin1.GetBytes(text.Replace("/Length 4 0 R", "/Length 70042", StringComparison.Ordinal));
        twin.Length.Should().Be(file.Length);

        var read = BytesReadOpening(file);
        var twinRead = BytesReadOpening(twin);

        read.Should().BeInRange(twinRead, twinRead + 70_042 + PdfFileReader.EndStreamSearchChunk);

        static long BytesReadOpening(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            document.Diagnostics.Should().BeEmpty();
            return source.BytesRead;
        }
    }

    [Fact]
    public void Rows_that_spell_an_object_header_do_not_end_a_deferred_length_s_data()
    {
        // Rows of reserved types spell "1 0 obj" past the first 64 KB: a header the bytes hold ends a search for a stream's
        // endstream, but not one whose /Length the chain could not read, whose rows may spell anything (#220). Those two rows
        // read as the null object, their numbers indexed as free ones, and are reported (#221).
        using var document = new PdfReader().Open(ChainFiles.AloneWithIndirectLength(padding: 10_000, spellingHeader: true));

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        document.Reader.Index.Count.Should().Be(10_008);
    }

    [Fact]
    public void A_deferred_length_s_data_with_no_endstream_before_the_end_of_the_file_makes_its_section_malformed()
    {
        // The stream's endstream is misspelled: its data, which no length the chain could read ends, ends nowhere, and the
        // section is not read — once, the rest of the file was taken for its data (#220). The index is rebuilt.
        var file = ChainFiles.AloneWithIndirectLength(padding: 10_000);
        var at = (int)PdfTemplate.OffsetOf(file, "endstream");
        file[at] = (byte)'x';
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;
        section.State.Should().Be(XRefSectionState.Malformed);
        section.Fault.Should().Be(
            "its /Length is the reference 4 0 R, which no section read before it places where it can be read, and no endstream follows its data before the end of the file");
        document.Diagnostics.Select(entry => entry.Code).Should().NotContain(code => code.Value.StartsWith("limit.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/W [1 4 2]", "/W [1 4 /]", "its /W gives a field a width that is not an integer", 0)]
    [InlineData("/W [1 4 2]", "/W [1 4 /]", "its /W gives a field a width that is not an integer", 1200)]
    [InlineData("/Root 1 0 R", "/Index [0 ]", "its /Index holds 1 value, not pairs of a first object number and a count of rows", 0)]
    [InlineData("/Root 1 0 R", "/Index [0 ]", "its /Index holds 1 value, not pairs of a first object number and a count of rows", 1200)]
    [InlineData("/Size 9 ", "/Size/X ", "it has no /Index, and its /Size gives no count of objects", 0)]
    [InlineData("/Size 9 ", "/Size/X ", "it has no /Index, and its /Size gives no count of objects", 1200)]
    public void A_cross_reference_stream_an_update_names_that_cannot_be_read_is_reported_where_it_is_however_near_the_update(
        string written, string faulty, string fault, int gap)
    {
        // The older stream's /W, /Index or /Size is written so that no row can be read, in place, and the newer stream, which
        // names it through /Prev, lies within 512 bytes of it, or past a comment of 1,200 bytes. The newer stream was taken
        // for the older moved, read again and named the older once more: a loop, a rebuild, and the older stream never said
        // to be malformed (#281). It declares itself a cross-reference stream: it is reported where it is, as out of reach,
        // and what only it indexes is found by rebuilding the index.
        var sound = ChainFiles.UpdateWithIndirectLength(spellingEndStream: false, gap: gap);
        var older = PdfTemplate.OffsetOf(sound, "7 0 obj");
        var text = Encoding.Latin1.GetString(sound);
        var at = text.IndexOf(written, StringComparison.Ordinal);
        at.Should().BeGreaterThan((int)older).And.BeLessThan((int)PdfTemplate.OffsetOf(sound, "stream\n"), "the older stream's dictionary holds it");
        var file = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, at), faulty, text.AsSpan(at + written.Length)));

        using (var whole = new PdfReader().Open(sound))
        {
            whole.Diagnostics.Should().BeEmpty();
            whole.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => section.State == XRefSectionState.Read);
        }

        using var document = new PdfReader().Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.ObjectRedefined);
        document.Diagnostics[0].Position.Should().Be(older);
        document.Diagnostics[0].Message.Should().StartWith(string.Create(
            CultureInfo.InvariantCulture, $"The cross-reference stream /Prev names at offset {older} is there but cannot be read: {fault}."));
        document.Reader.Structure.Sections.Should().HaveCount(2);
        document.Reader.Structure.Sections[1].State.Should().Be(XRefSectionState.Malformed);
        document.Reader.Structure.Sections[1].Offset.Should().Be(older);
        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void A_deferred_length_s_data_with_no_endstream_before_the_next_object_makes_its_section_malformed()
    {
        // The older stream's /Length names object 9, which only it indexes, and its endstream is misspelled: the search for
        // it stops at the update's first object the newer section places (#220).
        var file = ChainFiles.UpdateWithIndirectLength(spellingEndStream: false, olderIndirect: true);
        var at = (int)PdfTemplate.OffsetOf(file, "endstream");
        file[at] = (byte)'x';
        var next = PdfTemplate.OffsetOf(file, "8 0 obj\n(new)");
        using var document = new PdfReader().Open(file);

        document.Reader.Structure.Sections[1].Fault.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"its /Length is the reference 9 0 R, which no section read before it places where it can be read, and no endstream follows its data before the next object, at {next}"));
    }

    [Fact]
    public void A_deferred_length_s_data_the_searches_could_no_longer_read_makes_its_section_malformed_and_says_why()
    {
        // Six revisions, newest first in the file, each a cross-reference stream whose /Length only its own rows place, and
        // whose data runs over the streams after it and 500,000 spaces to the endstream they share at the end of the file:
        // the first five are each searched for it past their first window, and read the file about once each, more than
        // four times in all — as much as the document's searches may (EndStreamSearchPasses). The sixth's data is searched
        // in the bytes read with its object alone, which hold no endstream: it ends nowhere the section says, and the fault
        // says the search was not made, not that no endstream follows the data (#220).
        var file = ChainFiles.UpdatesSpendingTheSearches(spenders: 6, padding: 500_000, cutTarget: false);
        using var document = new PdfReader().Open(file);

        var sections = document.Reader.Structure.Sections;
        sections.Should().HaveCount(6);
        sections.Take(5).Should().OnlyContain(section => section.State == XRefSectionState.Read && !section.Incomplete);
        sections[5].State.Should().Be(XRefSectionState.Malformed);
        sections[5].CutByLimit.Should().BeFalse();
        const string Fault =
            "its /Length is the reference 30 0 R, which no section read before it places where it can be read, and its data was not searched for its endstream, the document's searches for endstream having read as much of the file as they may";
        sections[5].Fault.Should().Be(Fault);
        document.Reader.EndStreamSearchBytes.Should().BeGreaterThanOrEqualTo(PdfFileReader.EndStreamSearchPasses * file.Length);
        document.Diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(diagnostic =>
            diagnostic.Code == PdfDiagnosticCode.XRefSectionUnreadable && diagnostic.Position == sections[5].Offset &&
            diagnostic.Message.Contains(Fault, StringComparison.Ordinal));
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void A_deferred_length_read_once_the_chain_is_says_what_its_chain_leads_to()
    {
        // Stream 7's /Length names object 5, which the newer table places, and which holds 6 0 R, which only stream 7 places:
        // the length waits for the chain, then resolves to a name, which is said, as the parse says what it resolves to — not
        // the reference object 5 holds (#220).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "6 0 R", compressed: false, predicted: false, placed: true, six: "/Foo");
        using var document = new PdfReader().Open(file);

        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "The /Length of cross-reference stream 7 names object 5 0, which holds the name /Foo, not a length; the chain took its data up to its endstream, after 56 bytes.");
    }

    [Theory]
    [InlineData(31, false)]
    [InlineData(32, false)]
    [InlineData(33, true)]
    [InlineData(34, true)]
    public void A_deferred_length_whose_chain_is_too_long_to_follow_is_reported_at_opening_as_a_later_load_reads_it(int objects, bool tooLong)
    {
        // Stream 7's /Length names object 5, which the newer table places, and which names object 100, the next, and so on;
        // the last holds 56, and none is cut. The chain read follows as many objects as the parse resolves a /Length through,
        // and reads a longer chain as null, as a later load of stream 7 does: the length is reported at opening, with the
        // chain (#173), and the load adds nothing. Once, the parse resolved the reference the chain read gave back, took 56, and the report waited for
        // the load (#220, #224).
        var placed = new Dictionary<int, string>();
        var last = 100 + objects - 2;

        for (var number = 100; number <= last; number++)
        {
            placed[number] = number < last ? string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R") : "56";
        }

        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "100 0 R", compressed: false, predicted: false, placed: true, placedToo: placed);
        string[] expected = tooLong ? [PdfDiagnosticCodes.ObjectReferenceChainCut, PdfDiagnosticCodes.StreamLengthInvalid] : [];
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(expected);

        document.GetObject(new PdfObjectId(7)).AsStream().Required().GetRawBytes().Length.Should().Be(56);
        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(expected);
    }

    [Fact]
    public void A_deferred_length_s_fault_names_the_reference_at_the_end_of_its_chain()
    {
        // As above, the update placing object 9, which holds the reference 11 0 R, which no section places: the fault names
        // the link the chain could not read, not the first, which it read (#220).
        var file = ChainFiles.UpdateWithIndirectLength(spellingEndStream: false, olderIndirect: true, nine: "11 0 R");
        var at = (int)PdfTemplate.OffsetOf(file, "endstream");
        file[at] = (byte)'x';
        var next = PdfTemplate.OffsetOf(file, "8 0 obj\n(new)");
        using var document = new PdfReader().Open(file);

        document.Reader.Structure.Sections[1].Fault.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"its /Length holds the reference 11 0 R, which no section read before it places where it can be read, and no endstream follows its data before the next object, at {next}"));
    }

    [Theory]
    [MemberData(nameof(ChainFiles.Keys), MemberType = typeof(ChainFiles))]
    public void Changes_nothing_of_the_index_while_the_chain_is_read(string key)
    {
        // #182: a value the older stream refers to, object 5, which the newer table places outside the file. Loading it as
        // the chain was read rebuilt the index, and the rebuilt one was served as the chain's. Whatever reads object 5 now
        // does so once the chain is read — the catalog looked for, the /Length checked —, behind a copy of the index as the
        // file wrote it; a /Type the rows are read without needs nothing read.
        using var document = new PdfReader().Open(ChainFiles.UnderAnUpdate(key, placed: false));

        document.WasRepaired.Should().Be(key != "Type");
        document.Reader.Structure.ChainRead.Should().BeTrue();
        document.Reader.ChainIndex!.TryGet(5, out var written).Should().BeTrue();
        written.Offset.Should().Be(99999);

        if (document.WasRepaired)
        {
            document.Reader.ChainIndex.Should().NotBeSameAs(document.Reader.Index);
        }
    }

    [Fact]
    public void A_value_the_chain_reads_that_a_guard_cuts_leaves_the_section_whole()
    {
        // #182: object 5, the older stream's /Length, runs past MaxObjectLength, padded with white space. Its load, as the
        // chain was read, reached the guard and marked the section cut, which silenced what the rules found of it. The
        // chain leaves it unread; the stream's data is taken up to its endstream, and the guard reached, and reported at
        // object 5, when the length is read once the chain is.
        var file = ChainFiles.UnderAnUpdate("Length", placed: true, padding: 3000);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };

        using var document = new PdfReader(options).Open(file);

        document.Reader.Structure.Sections.Should().OnlyContain(section => !section.CutByLimit);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject)
            .Which.Position.Should().Be(PdfTemplate.OffsetOf(file, "\n5 0 obj") + 1);
    }

    [Fact]
    public void A_guard_a_deferred_length_reaches_throws_once_the_chain_is_read_when_asked_to()
    {
        // The guard left the length unread as the chain was read; read once the chain is, it is reached as any load
        // reaches it, and thrown when the caller asked for it.
        var file = ChainFiles.UnderAnUpdate("Length", placed: true, padding: 3000);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 }, ThrowOnLimit = true };

        var opening = () => new PdfReader(options).Open(file);

        opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cross_reference_stream_whose_dictionary_the_trailer_guard_cuts_before_it_declares_itself_reaches_the_guard(bool throwOnLimit)
    {
        // Where the chain names a section, a dictionary the guard cuts is the guard's to report, whatever the cut part
        // holds — not yet /Type, nor /W. Only a place the section may have been moved to is a guess, left in silence.
        var file = ChainFiles.UnderAnUpdate(
            "/Producer (" + new string('x', 400) + ") /Type /XRef /Size 8 /W [1 4 2] /Length {length}", "0", compressed: false, predicted: false, placed: true);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 256 }, ThrowOnLimit = throwOnLimit };

        if (throwOnLimit)
        {
            var opening = () => new PdfReader(options).Open(file);
            opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxTrailerLength));
            return;
        }

        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer)
            .Which.Position.Should().Be(PdfTemplate.OffsetOf(file, "\n7 0 obj") + 1);
    }

    [Theory]
    [InlineData("<< /A 1 /B >>", 64 * 1024)]
    [InlineData("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /Foo /DW 1000 /W [0 [500] 1 [500] 2 [500] 3 [500] 4 [500] 5 [500] 6 [500] 7 [500] 8 [500] 9 [500] 10 [500] 11 [500] 12 [500] 13 [500] 14 [500] 15 [500] 16 [500] 17 [500] 18 [500] 19 [500] 20 [500] 21 [500] 22 [500] 23 [500] 24 [500] 25 [500] 26 [500] 27 [500] 28 [500] 29 [500]] >>", 128)]
    public void A_place_a_section_may_have_moved_to_that_holds_another_object_leaves_nothing_of_its_reading(string six, int maxTrailerLength)
    {
        // /Prev names a place 2 bytes into object 6, just before the older stream: object 6, nearer, is tried first, and is
        // no section — a dictionary with a key short of a value, or a CIDFont's, whose /W gives its glyphs' widths, which the
        // trailer guard cuts past its /Type /Font. Neither its syntax fault nor the guard is reported: it was read as a
        // section, and is read as itself when asked for. The font, once taken for the moved section, ended the chain as the
        // guard's.
        var built = ChainFiles.UnderAnUpdate("/Type /XRef /Size 8 /W [1 4 2] /Length {length}", "0", compressed: false, predicted: false, placed: true, six: six);
        var stream = PdfTemplate.OffsetOf(built, "\n7 0 obj") + 1;
        var named = PdfTemplate.OffsetOf(built, "\n6 0 obj") + 3;
        var prev = string.Create(CultureInfo.InvariantCulture, $"/Prev {named}");
        prev.Length.Should().Be(string.Create(CultureInfo.InvariantCulture, $"/Prev {stream}").Length, "no offset moves");
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(built).Replace(
            string.Create(CultureInfo.InvariantCulture, $"/Prev {stream}"), prev, StringComparison.Ordinal));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = maxTrailerLength } };

        using var document = new PdfReader(options).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted);
        document.GetObject(new PdfObjectId(6)).Should().NotBeSameAs(PdfNull.Instance);
    }

    [Theory]
    [InlineData("<< /Producer (an object longer than the trailer guard allows, which a place the section was moved to is only a guess at; it is read as itself when it is asked for, under the guard that bounds objects) >>")]
    [InlineData("<< /Subtype /CIDFontType2 /W [0 [500] 1 [500] 2 [500] 3 [500] 4 [500] 5 [500] 6 [500] 7 [500] 8 [500] 9 [500] 10 [500] 11 [500] 12 [500] 13 [500] 14 [500] 15 [500] 16 [500] 17 [500] 18 [500] 19 [500] 20 [500] 21 [500] 22 [500] 23 [500] 24 [500] 25 [500] 26 [500] 27 [500] 28 [500] 29 [500]] /Type /Font >>")]
    public void A_place_a_section_may_have_moved_to_whose_dictionary_a_guard_cuts_before_it_says_what_it_is_ends_the_search_for_the_guard(string six)
    {
        // Object 6, nearer than the older stream, is a dictionary the trailer guard cuts before it gives a /Type: one that
        // gives none, or a CIDFont that writes its /Type past a /W the guard cuts. What lies past the cut may make it the
        // section moved there — a /W, a /Type /XRef — or no section, a /Type /Font: the guard's, reported, and the search
        // ends there, the section the guard's where the /Prev names it, the chain ending at it. The search went on past the
        // guard to the older stream, which then stood for what object 6 may hold, the guard dropped with the first and
        // reported with the second (#263, #429, ADR 34).
        var built = ChainFiles.UnderAnUpdate("/Type /XRef /Size 8 /W [1 4 2] /Length {length}", "0", compressed: false, predicted: false, placed: true, six: six);
        var stream = PdfTemplate.OffsetOf(built, "\n7 0 obj") + 1;
        var object6 = PdfTemplate.OffsetOf(built, "\n6 0 obj") + 1;
        var named = object6 + 2;
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(built).Replace(
            string.Create(CultureInfo.InvariantCulture, $"/Prev {stream}"),
            string.Create(CultureInfo.InvariantCulture, $"/Prev {named}"),
            StringComparison.Ordinal));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 128 } };

        using var document = new PdfReader(options).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(diagnostic => (diagnostic.Code, diagnostic.Position)).Should().Equal((PdfDiagnosticCode.LimitTrailer, object6));
        document.Reader.Structure.Sections[^1].Should().BeEquivalentTo(
            new { NamedBy = "/Prev", State = XRefSectionState.Malformed, CutByLimit = true, Offset = named });
        document.Reader.ChainStoppedByGuard.Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance, "only the older stream, past the guard, indexes object 6");
    }

    [Fact]
    public void What_a_place_the_search_drops_for_the_guard_read_through_another_guard_is_forgotten_with_it()
    {
        // The /Prev names the white space after object 7's header. Object 7 is a dictionary the trailer guard leaves open,
        // whose /Type is a reference: resolving it reads object 9, which the object guard cuts past a whole value. The place
        // ends the search for the trailer guard, and what its reading read through goes with it: object 9 is no value the
        // chain holds, so the opening loads nothing more and reports the trailer guard alone.
        var text = new StringBuilder("%PDF-1.4\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var nine = text.Length;
        text.Append("9 0 obj\n10 0 R\n").Append(' ', 400).Append("\nendobj\n");
        var seven = text.Length;
        text.Append("7 0 obj\n<< /Type 9 0 R /W [1 2 1] /Size 11").Append(' ', 400).Append(">>\nendobj\n");
        var table = text.Length;
        static string Row(int offset) => offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n";
        const string Free = "0000000000 00001 f \n";
        text.Append("xref\n0 11\n0000000000 65535 f \n").Append(Row(catalog)).Append(Row(pages));
        text.Append(Free).Append(Free).Append(Free).Append(Free).Append(Row(seven)).Append(Free).Append(Row(nine)).Append(Free);
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 11 /Root 1 0 R /Prev {seven + 8} >>\nstartxref\n{table}\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 100, MaxObjectLength = 128 } };

        using var document = new PdfReader(options).Open(Encoding.ASCII.GetBytes(text.ToString()));

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.LimitTrailer);
        document.Reader.Structure.Sections[^1].Should().BeEquivalentTo(
            new { NamedBy = "/Prev", State = XRefSectionState.Malformed, CutByLimit = true, Offset = seven + 8L });
    }

    [Fact]
    public void Reads_a_value_the_chain_refers_to_past_the_window_it_starts_with()
    {
        // Object 5, the older stream's /Index, runs past the 8 KB the reading starts with, padded with white space: the
        // window grows, as a load's does, up to MaxObjectLength.
        using var document = new PdfReader().Open(ChainFiles.UnderAnUpdate("Index", placed: true, padding: 3 * PdfFileReader.InitialObjectWindow));

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void Finds_an_object_whose_entry_points_past_the_end_of_the_file()
    {
        using var document = new PdfReader().Open(PdfTemplate.SoundWith("{row:3}", "0009999999 00000 n "));

        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
    }

    [Fact]
    public void A_rebuild_finds_a_header_with_the_largest_generation_an_object_in_use_may_have()
    {
        const string Objects = """
            1 0 obj
            << /Type /Catalog /Pages 2 65535 R >>
            endobj
            2 65535 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            %%EOF

            """;

        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes("%PDF-1.7\n" + Objects));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(2).AsDictionary().IsOfType(PdfName.Pages).Should().BeTrue();
        document.Reader.Index.TryGet(2, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(65535, "the rebuilt entry records the generation its header gives (#118)");
    }

    [Theory]
    [InlineData("3 1 obj", "3 1 R", 1)]
    [InlineData("3 0001 obj", "3 1 R", 1)]
    [InlineData("3\t\r\n2\0\f obj", "3 2 R", 2)]
    [InlineData("3 00000000000000000000002 obj", "3 2 R", 2)]
    public void A_rebuilt_entry_records_the_generation_its_header_gives(string header, string reference, int generation)
    {
        // #118: the scan read the generation's digits to know a header from the obj of an endobj, and recorded every object
        // at generation 0 all the same. It records the generation as the parser reads it, white space and zeros aside.
        var objects = string.Create(
            CultureInfo.InvariantCulture,
            $"1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [{reference}] /Count 1 >>\nendobj\n{header}\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes("%PDF-1.7\n" + objects));

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(3, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(generation);
        document.GetObject(new PdfObjectId(3, generation)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData("4 0 obj", "4 1 obj", 1)]
    [InlineData("4 2 obj", "4 1 obj", 1)]
    public void A_rebuild_keeps_the_last_definition_of_a_number_under_the_generation_its_header_gives(string first, string last, int generation)
    {
        // An update that wrote object 4 again under a new generation, or a later definition under a lower one: the last
        // definition wins, as it did — which one a rebuild keeps is #189's —, and its entry records its own generation.
        var objects = string.Create(
            CultureInfo.InvariantCulture,
            $"1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n{first}\n(older)\nendobj\n{last}\n(newer)\nendobj\n%%EOF\n");
        var file = Encoding.ASCII.GetBytes("%PDF-1.7\n" + objects);
        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(4, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(generation);
        entry.Offset.Should().Be(PdfTemplate.OffsetOf(file, last));
        document.GetObject(new PdfObjectId(4, generation)).AsText().Should().Be("newer");
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 0)]
    [InlineData(1, 7)]
    [InlineData(0, 0)]
    [InlineData(0, 1)]
    [InlineData(2, 2)]
    [InlineData(2, 0)]
    public void A_relocated_entry_records_the_generation_its_header_gives_whatever_reference_found_it(int row, int asked)
    {
        // #118: object 3's row lies 4 bytes past its header, written 3 1 obj. The relocation recorded the generation of the
        // reference that asked first, so the index depended on the order objects were asked for, and a finding could name a
        // generation that neither the row nor the header gives. The chain's index keeps the row's, which the rules judge.
        var template = PdfTemplate.Sound
            .Replace("3 0 obj", "3 1 obj", StringComparison.Ordinal)
            .Replace("/Kids [3 0 R]", "/Kids [3 1 R]", StringComparison.Ordinal)
            .Replace("{row:3}", string.Create(CultureInfo.InvariantCulture, $"{{row:3:{row}:4}}"), StringComparison.Ordinal);
        using var document = new PdfReader().Open(PdfTemplate.Build(template));

        // Asked under a generation other than the header's, the reference names an object the file does not define (#185).
        var read = document.GetObject(new PdfObjectId(3, asked));

        if (asked == 1)
        {
            read.AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        }
        else
        {
            read.Should().BeSameAs(PdfNull.Instance);
        }

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefOffsetAdjusted);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch).Should().Be(asked == 1 ? 0 : 1);
        document.Reader.Index.TryGet(3, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(1);
        document.Reader.ChainIndex!.TryGet(3, out var written).Should().BeTrue();
        written.Generation.Should().Be(row);
    }

    [Theory]
    [InlineData("row")]
    [InlineData("shifted")]
    [InlineData("rebuilt")]
    [InlineData("row of another generation")]
    public void A_catalog_found_by_its_type_is_named_under_the_generation_it_carries(string layout)
    {
        // #118: the trailer's /Root names nothing, and the reader finds the catalog, written 1 1 obj, among the objects the
        // index holds — through a row of 1, through a row of 0 a few bytes off, which the catalog's own load relocates, in
        // a rebuilt index, or through a row of 2 at its header. It once put 1 0 R in the trailer, so that a report named the
        // catalog both 1 1 and 1 0; the row's generation would name an object the file does not define (#185).
        using var document = new PdfReader().Open(CatalogWrittenUnderGeneration1(layout));

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerRootRecovered);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
        document.WasRepaired.Should().Be(layout == "rebuilt");
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1, 1));
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    /// <summary>
    /// The sound document with its catalog written <c>1 1 obj</c> and a trailer whose <c>/Root</c> names nothing: the
    /// catalog's row gives generation 1 (<c>row</c>), or 0 a few bytes past its header (<c>shifted</c>), or 2 at its
    /// header (<c>row of another generation</c>), or <c>startxref</c> names nothing and the index is rebuilt
    /// (<c>rebuilt</c>). <paramref name="catalog"/> replaces the catalog's entries.
    /// </summary>
    internal static byte[] CatalogWrittenUnderGeneration1(string layout, string catalog = "/Type /Catalog /Pages 2 0 R")
    {
        var template = PdfTemplate.Sound
            .Replace("1 0 obj", "1 1 obj", StringComparison.Ordinal)
            .Replace("/Type /Catalog /Pages 2 0 R", catalog, StringComparison.Ordinal)
            .Replace("/Root 1 0 R", "/Root 9 0 R", StringComparison.Ordinal)
            .Replace("{row:1}", layout switch { "shifted" => "{row:1:0:4}", "row of another generation" => "{row:1:2}", _ => "{row:1:1}" }, StringComparison.Ordinal);

        return PdfTemplate.Build(layout == "rebuilt" ? template.Replace("startxref\n{xref:1}", "startxref\n999999", StringComparison.Ordinal) : template);
    }

    [Fact]
    public void A_rebuild_finds_a_header_whose_number_and_generation_zeros_lead()
    {
        // Eleven digits each, which the parser reads as 2 and 0: the rebuild's scan judges each run by its value, as the
        // parser does, not by how many digits it has.
        const string Objects = """
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            00000000002 00000000000 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            %%EOF

            """;

        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes("%PDF-1.7\n" + Objects));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).AsDictionary().IsOfType(PdfName.Pages).Should().BeTrue();
    }

    [Fact]
    public void A_rebuild_ignores_object_headers_numbered_zero_or_beyond_what_an_object_number_holds()
    {
        const string Objects = """
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            %%EOF

            """;
        const string Bogus = """
            0 0 obj
            (zero)
            endobj
            9999999999 0 obj
            (too large)
            endobj
            5 99999999999999999999 obj
            (a generation past what a long holds)
            endobj

            """;

        using var sound = new PdfReader().Open(Encoding.ASCII.GetBytes("%PDF-1.7\n" + Objects));
        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes("%PDF-1.7\n" + Bogus + Objects));

        document.WasRepaired.Should().BeTrue();
        document.ObjectCount.Should().Be(sound.ObjectCount);
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Fact]
    public void A_rebuild_finds_a_header_of_the_largest_object_number_and_generation()
    {
        // The largest number an object can have, 2,147,483,647, under the largest generation, 65,535, is a header the scan
        // takes, as the parser does.
        const string Text = """
            %PDF-1.7
            2147483647 65535 obj
            (largest)
            endobj
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [] /Count 0 >>
            endobj
            %%EOF

            """;

        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(Text));

        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(PdfObjectId.MaxNumber, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(PdfObjectId.MaxGeneration);
    }

    [Theory]
    [InlineData(LargeIndex.ClassicTable, 300_000, 12_610_000)]
    [InlineData(LargeIndex.CrossReferenceStream, 300_002, 23_640_000)]
    public void Opening_an_index_of_three_hundred_thousand_objects_stays_within_its_memory_budget(
        string shape, int entries, long budget)
    {
        // M01's file of several hundred thousand objects (#193). Opening allocates the reader's index, which the section
        // sizes before its rows are read to its 300,000 rows, 36 bytes each and a slot of 4 for each number, made once,
        // and a cross-reference stream's rows decoded besides. Measured twice on 2026-10-28, after a warm-up: 12,004,632
        // bytes for the table, 22,507,624 for the stream, whose rows Flate stores uncompressed so that no runtime's zlib
        // moves the figure — 16,875,928 and 27,378,920 on main at e3e2034, the same day, with the map of 324,449 slots of
        // 52 bytes the index was before #155, and 32,572,336 and 43,075,328 when that map grew by doubling (#164). The
        // budget is 5 % over each.
        var file = LargeIndexFile(shape);
        using (new PdfReader().Open(file))
        {
            // The first opening pays what any first call does once: what the reader's statics and names cost.
        }

        var started = ThreadCpuTime.Used;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var document = new PdfReader().Open(file);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var used = ThreadCpuTime.Used - started;

        document.ObjectCount.Should().Be(entries, "the file holds what its index says, and the reader read it whole");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
        allocated.Should().BeLessThan(budget, $"opening {shape} of {entries:N0} entries holds the index of them and little else");

        // A bound, not a throughput: what a regression that allocates nothing, such as a quadratic search, would pass. It holds
        // the thread's processor time, which waiting for a core does not add to, though contention from elsewhere for the
        // caches and the memory can add up to about a quarter (#342).
        used.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Opening_a_chain_of_a_thousand_sections_resizes_the_index_no_more_often_than_doubling_it()
    {
        // Each section makes room for its rows, and never by less than the index holds already: room made for each in
        // turn would copy the index at every section. Once a doubling comes within a doubling of what the newest /Size
        // numbers, room is made for it at once. A thousand sections of 300 rows: 24,231,088 bytes allocated, measured
        // twice on 2026-10-28 after a warm-up, where the map the index was before #155 allocated 30,571,304, growth
        // 33,196,448 and doubling alone 44,621,888 (2026-10-14). The newest sections number the highest objects, and the
        // room made counts toward the numbers the index keeps a slot for. The budget is 5 % over.
        var file = ChainOfSections(sections: 1000, rows: 300);
        using (new PdfReader().Open(file))
        {
            // The first opening pays what any first call does once.
        }

        var started = ThreadCpuTime.Used;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var document = new PdfReader().Open(file);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        var used = ThreadCpuTime.Used - started;

        document.ObjectCount.Should().Be(300_000);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Should().BeEmpty();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        allocated.Should().BeLessThan(25_450_000, "the room doubles at most, section after section, and lands on the newest /Size");
        used.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void A_newest_size_far_past_the_room_made_so_far_is_not_made_room_for_at_once()
    {
        // The newest section's /Size claims 100,000 objects; its rows and the older section's hold 2,000. Room is made for
        // the size at once only when a doubling would come within a doubling of it, four times what the index held.
        var text = Encoding.Latin1.GetString(ChainOfSections(sections: 2, rows: 1000));
        var newest = text.LastIndexOf("/Size 2000 ", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, newest), "/Size 100000 ", text.AsSpan(newest + "/Size 2000 ".Length)));

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(2000);
        document.Reader.Index.Capacity.Should().BeLessThan(4000, "the room doubles once from the newest section's rows, to 2,004 entries");
    }

    [Theory]
    [InlineData("3000")]
    [InlineData("3000.0")]
    public void An_update_s_rows_and_the_original_s_make_room_for_the_objects_the_newest_size_numbers(string size)
    {
        // The update rewrites a thousand of the original's 3,000 objects: the original's rows for them supersede nothing,
        // and room made for all its rows on top of the update's doubled the map. The newest /Size numbers every object,
        // written direct, as an integer or as a real with no fractional part, which the reader reads as the integer it is.
        var built = TestPdfBuilder.AppendIncrementalUpdate(
            ChainOfSections(sections: 1, rows: 3000),
            rootNumber: 1,
            [.. Enumerable.Range(3, 1000).Select(number => (number, "(updated)"))]);
        var text = Encoding.Latin1.GetString(built);
        var newest = text.LastIndexOf("/Size 3000", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, newest), "/Size " + size, text.AsSpan(newest + "/Size 3000".Length)));

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(3000);
        document.Reader.Index.Capacity.Should().BeLessThan(4000, "3,000 objects take room for 3,000 entries, and 6,000 doubled");
    }

    [Fact]
    public void A_table_of_many_subsections_makes_room_for_its_rows_once()
    {
        // Three hundred subsections of ten rows each: room made for each in turn doubled the map from 11 slots, to 4,861.
        var file = ChainOfSections(sections: 1, rows: 3000);
        var text = Encoding.Latin1.GetString(file);
        var rows = text.IndexOf("xref\n0 3000\n", StringComparison.Ordinal) + "xref\n".Length;
        var table = new StringBuilder();
        var lines = text[(rows + "0 3000\n".Length)..text.IndexOf("trailer", StringComparison.Ordinal)].Split("\r\n");

        for (var first = 0; first < 3000; first += 10)
        {
            table.Append(CultureInfo.InvariantCulture, $"{first} 10\n");

            for (var number = first; number < first + 10; number++)
            {
                table.Append(lines[number]).Append("\r\n");
            }
        }

        // The table follows the objects, so that the rows written in subsections move no offset.
        var split = string.Concat(text.AsSpan(0, rows), table.ToString(), text.AsSpan(text.IndexOf("trailer", StringComparison.Ordinal)));
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(split));

        document.ObjectCount.Should().Be(3000);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.Index.Capacity.Should().BeLessThan(4000, "room is made once, for the 3,278 rows the table's bytes hold");
    }

    [Fact]
    public void A_table_read_again_in_a_larger_window_makes_room_for_its_rows_once()
    {
        // The trailer keyword starts four bytes before the first window's end, which cuts it: the rows are read again in a
        // larger window, and room was made for them again on top of those the index held, which doubled the map to 7,013.
        var file = ChainOfSections(sections: 1, rows: 3276);
        var table = PdfTemplate.OffsetOf(file, "xref\n");
        PdfTemplate.OffsetOf(file, "trailer").Should().Be(table + (64 * 1024) - 4);

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(3276);
        document.Reader.Index.Capacity.Should().BeLessThan(4000, "room is made once, for the 3,278 rows the window holds");
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r")]
    public void Rows_written_a_byte_short_make_room_for_each_of_them(string end)
    {
        // Rows ended by one byte, as some producers write them: room made for as many 20-byte rows as their bytes hold fell
        // short of the count, and the map doubled past it, to 156,437 slots for 76,000 objects, as it does when it grows.
        var text = Encoding.Latin1.GetString(ChainOfSections(sections: 1, rows: 76_000));
        var rows = text.IndexOf("xref\n", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, rows), text[rows..].Replace("\r\n", end, StringComparison.Ordinal)));
        file.Length.Should().Be(text.Length - 76_000);

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(76_000);
        document.Reader.Index.Capacity.Should().BeLessThan(100_000, "76,000 rows take room for 76,000 entries");
    }

    [Fact]
    public void A_newest_size_an_update_did_not_raise_makes_room_for_the_objects_its_rows_add()
    {
        // The update adds a hundred objects past those the original numbers, and keeps the original's /Size: room made for
        // no more than the /Size fell short of the count, and the map doubled past it.
        var original = ChainOfSections(sections: 1, rows: 62_800);
        var updates = new (int Number, string Body)[100];

        for (var i = 0; i < updates.Length; i++)
        {
            updates[i] = (62_800 + i, "null");
        }

        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(TestPdfBuilder.AppendIncrementalUpdate(original, rootNumber: 1, updates))
            .Replace("/Size 62900", "/Size 62800", StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(62_900);
        document.Reader.Index.Capacity.Should().BeLessThan(80_000, "62,900 entries take room for as many");
    }

    [Fact]
    public void Older_sections_numbering_past_a_stale_size_make_room_by_doubling_not_one_entry_at_a_time()
    {
        // The newest section indexes objects 1 to 100,000 under a /Size of 1, and each of a thousand older sections one
        // number past the highest read so far. The stale size capped the room at one past that number: each older section made
        // room for one entry more, and copied the index whole, 3,616,173,432 bytes in all. A size the sections read past
        // caps nothing, and the room doubles: 12,895,048 bytes, the least of three measures, the same to the byte in every
        // run on 2026-11-30, alone and beside the rest of the class, where the map the index was before #155 grew by .NET's
        // primes, about 1.2 times a step, to 6,166,336. The budget is 5 % over. The least of the measures leaves out what the
        // first opening pays once, and what a collection another test triggers adds to the thread's count (#342).
        const int Newest = 100_000;
        const int Older = 1000;
        var file = StaleSizeChain(Newest, Older);

        var allocated = Allocations.Least(() => new PdfReader().Open(file), out var opened);
        using var document = opened;

        document.ObjectCount.Should().Be(Newest + Older);
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        allocated.Should().BeLessThan(13_540_000, "a size the sections read past caps no room");

        static byte[] StaleSizeChain(int newest, int older)
        {
            var file = new StringBuilder("%PDF-1.7\n");
            var catalog = file.Length;
            file.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            var pages = file.Length;
            file.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
            long previous = -1;

            for (var k = older; k >= 1; k--)
            {
                var at = file.Length;
                file.Append(CultureInfo.InvariantCulture, $"xref\n{newest + k} 1\n0000000000 00001 f\r\ntrailer\n<< /Size 1 /Root 1 0 R");
                file.Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous}")).Append(" >>\n");
                previous = at;
            }

            var table = file.Length;
            file.Append(CultureInfo.InvariantCulture, $"xref\n1 {newest}\n{catalog:D10} 00000 n\r\n{pages:D10} 00000 n\r\n");

            for (var number = 3; number <= newest; number++)
            {
                file.Append("0000000000 00001 f\r\n");
            }

            file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 1 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n");
            return Encoding.ASCII.GetBytes(file.ToString());
        }
    }

    [Theory]
    [InlineData(StaleChain.Alternating, 100_500, 13_540_000)]
    [InlineData(StaleChain.StreamsPast, 101_000, 15_690_000)]
    [InlineData(StaleChain.TablesPast, 101_000, 15_490_000)]
    public void Older_sections_that_once_numbered_past_a_stale_size_leave_it_bounding_nothing(StaleChain shape, int objects, long budget)
    {
        // Under a /Size of 1, every other older section numbers one past the highest read and the rest number nothing; or
        // each older section's /XRefStm stream numbers one past it while its table numbers below; or each table numbers
        // past it while its stream numbers nothing. Once one has, the stale size bounds the room no more for the rest of
        // the chain: bounding it again after a section or a stream that numbers nothing, or never seeing a stream number
        // past it, made room one entry at a time, copying the index whole each time — 1.8 GB, 3.6 GB and 3.6 GB. Measured
        // on 2026-11-30 as the least of three measures, the same to the byte in every run, alone and beside the rest of the
        // class: 12,894,976, 14,937,904 and 14,745,352 bytes. The budget is 5 % over.
        var file = StaleSizeChainOf(newest: 100_000, older: 1000, shape);

        var allocated = Allocations.Least(() => new PdfReader().Open(file), out var opened);
        using var document = opened;

        document.ObjectCount.Should().Be(objects);
        document.Diagnostics.Should().BeEmpty();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        allocated.Should().BeLessThan(budget, "a stale size bounds no room once an older section has numbered past the newer ones");

        static byte[] StaleSizeChainOf(int newest, int older, StaleChain shape)
        {
            var hybrid = shape != StaleChain.Alternating;
            var file = new StringBuilder("%PDF-1.7\n");
            var catalog = file.Length;
            file.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
            var pages = file.Length;
            file.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
            long previous = -1;

            // Written oldest first, so that the chain reads section k = 1 right after the newest.
            for (var k = older; k >= 1; k--)
            {
                var stream = file.Length;

                if (shape == StaleChain.StreamsPast)
                {
                    file.Append(CultureInfo.InvariantCulture, $"{newest + k} 0 obj\n<< /Type /XRef /Size {newest + k + 1} /Index [{newest + k} 1] /W [1 1 1] /Length 3 >>\nstream\n");
                    file.Append("\0\0\u0001\nendstream\nendobj\n");
                }
                else if (shape == StaleChain.TablesPast)
                {
                    file.Append(CultureInfo.InvariantCulture, $"{newest + older + k} 0 obj\n<< /Type /XRef /Size 0 /W [1 1 1] /Length 0 >>\nstream\n\nendstream\nendobj\n");
                }

                var at = file.Length;
                file.Append(shape switch
                {
                    StaleChain.StreamsPast => "xref\n3 1\n0000000000 00001 f\r\n",
                    StaleChain.TablesPast => string.Create(CultureInfo.InvariantCulture, $"xref\n{newest + k} 1\n0000000000 00001 f\r\n"),
                    _ when k % 2 == 1 => string.Create(CultureInfo.InvariantCulture, $"xref\n{newest + ((k + 1) / 2)} 1\n0000000000 00001 f\r\n"),
                    _ => "xref\n0 0\n",
                });
                file.Append("trailer\n<< /Size 1 /Root 1 0 R");
                file.Append(hybrid ? string.Create(CultureInfo.InvariantCulture, $" /XRefStm {stream}") : string.Empty);
                file.Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous}")).Append(" >>\n");
                previous = at;
            }

            var table = file.Length;
            file.Append(CultureInfo.InvariantCulture, $"xref\n1 {newest}\n{catalog:D10} 00000 n\r\n{pages:D10} 00000 n\r\n");

            for (var number = 3; number <= newest; number++)
            {
                file.Append("0000000000 00001 f\r\n");
            }

            file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 1 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(file.ToString());
        }
    }

    [Theory]
    [InlineData(3, 60_000)]
    [InlineData(520, 300)]
    public void A_stale_size_only_the_newest_section_numbers_past_makes_room_up_to_the_highest_number_read(int sections, int rows)
    {
        // Every trailer keeps the oldest section's /Size, as an updater that never raised it would, padded so that no
        // offset moves, and the newest section numbers the highest objects, as updates do. One past the highest number the newest section gave stands for the
        // size, which the older sections, numbering below it, never pass: room is made for every object and no more. Taken
        // as bounding nothing, the room doubled past the count, to 240,008 entries for 180,000 and 309,248 for 156,000.
        var text = Encoding.Latin1.GetString(ChainOfSections(sections, rows));
        var file = Encoding.Latin1.GetBytes(Regex.Replace(text, @"/Size \d+", size => $"/Size {rows}".PadRight(size.Length)));

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(sections * rows);
        document.Diagnostics.Should().BeEmpty();
        document.Reader.Index.Capacity.Should().Be(sections * rows, "one past the highest number read numbers every object");
    }

    [Fact]
    public void A_lowered_entry_guard_reads_a_table_in_no_larger_window_than_its_room_needs()
    {
        // The window grew until it held the rows' end before any row was read: for a guard of a thousand entries, a window
        // of 16 MB for a table of 300,000 rows. The rows past the thousandth are searched for the trailer a megabyte at a
        // time.
        var file = ChainOfSections(sections: 1, rows: 300_000);
        using var source = new CountingSource(file);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 1000 } };

        using var document = new PdfReader(options).Open(source, ownsSource: false);

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries);
        document.Trailer.GetRaw(PdfName.Root).Should().NotBeNull();
        source.LargestRead.Should().BeLessThanOrEqualTo(1024 * 1024);
    }

    [Fact]
    public void A_subsection_claiming_millions_of_rows_makes_room_for_the_rows_its_bytes_hold()
    {
        // A table at the file's start claims three million rows and holds four, then its trailer; the file goes on for 2 MB.
        // Room was made for as many rows as the bytes to the file's end hold: 100,000.
        const string Header = "%PDF-1.7\n";
        const string Catalog = "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n";
        const string Pages = "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n";
        string Table(int first) => string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 3000000\n0000000000 65535 f\r\n{first:D10} 00000 n\r\n{first + Catalog.Length:D10} 00000 n\r\n{first + Catalog.Length + Pages.Length:D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\n");
        var objects = Header.Length + Table(0).Length;
        var text = Header + Table(objects) + Catalog + Pages + $"3 0 obj\n({new string('x', 2 * 1024 * 1024)})\nendobj\n"
            + string.Create(CultureInfo.InvariantCulture, $"startxref\n{Header.Length}\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Reader.Index.Capacity.Should().BeLessThan(64, "the table holds four rows");
    }

    /// <summary>The chains of a stale <c>/Size</c> whose older sections number past the newer ones.</summary>
    public enum StaleChain
    {
        /// <summary>Every other older section numbers one past the highest read, and the rest number nothing.</summary>
        Alternating,

        /// <summary>Each older section's table numbers below the highest read, and its /XRefStm stream one past it.</summary>
        StreamsPast,

        /// <summary>Each older section's table numbers one past the highest read, and its /XRefStm stream nothing.</summary>
        TablesPast,
    }

    /// <summary>The ways <see cref="LargeIndexFile"/> indexes its objects.</summary>
    private static class LargeIndex
    {
        public const string ClassicTable = "a classic table";
        public const string CrossReferenceStream = "a cross-reference stream";
    }

    /// <summary>A catalog, a page tree of one page, and nulls up to object 299,999, indexed the way the shape says.</summary>
    private static byte[] LargeIndexFile(string shape)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

        for (var number = 4; number < 300_000; number++)
        {
            builder.WithObject(number, "null");
        }

        return shape == LargeIndex.ClassicTable
            ? builder.BuildClassic(rootNumber: 1)
            : builder.BuildWithXRefStream(rootNumber: 1, compressXRefStream: true, compressionLevel: CompressionLevel.NoCompression);
    }

    /// <summary>
    /// A catalog, an empty page tree and nulls, indexed by a chain of <paramref name="sections"/> classic sections of
    /// <paramref name="rows"/> rows, each written after the objects it adds, its /Size counting every object up to them
    /// and its /Prev naming the section before it.
    /// </summary>
    private static byte[] ChainOfSections(int sections, int rows)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var offsets = new long[sections * rows];
        long previous = -1;

        for (var section = 0; section < sections; section++)
        {
            var first = section * rows;

            for (var number = Math.Max(first, 1); number < first + rows; number++)
            {
                offsets[number] = file.Length;
                file.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n").Append(number switch
                {
                    1 => "<< /Type /Catalog /Pages 2 0 R >>",
                    2 => "<< /Type /Pages /Kids [] /Count 0 >>",
                    _ => "null",
                }).Append("\nendobj\n");
            }

            var at = file.Length;
            file.Append(CultureInfo.InvariantCulture, $"xref\n{first} {rows}\n");

            for (var number = first; number < first + rows; number++)
            {
                file.Append(number == 0 ? "0000000000 65535 f\r\n" : string.Create(CultureInfo.InvariantCulture, $"{offsets[number]:D10} 00000 n\r\n"));
            }

            file.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {first + rows} /Root 1 0 R");
            file.Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous}")).Append(" >>\n");
            previous = at;
        }

        file.Append(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(file.ToString());
    }

    /// <summary>
    /// A classic table placing the catalog, an empty page tree and objects 31 onward, then <paramref name="count"/>
    /// cross-reference streams, 41 onward, each naming the one before it, the oldest the table, written one after the other
    /// with no <c>endstream</c> of its own: the data of each, its one free row first, runs through the streams after it and
    /// <paramref name="padding"/> bytes of <c>x</c> to the <c>endstream</c> they share, which four zero bytes and a second
    /// <c>endstream</c> follow. Each stream's <c>/Length</c> is the object the table places for it, 31 onward, which gives
    /// its data up to the first <c>endstream</c>; the newest one's gives <paramref name="newestExtra"/> bytes more.
    /// </summary>
    private static byte[] SectionsSharingTheirData(int count, int padding, int newestExtra, string endOfLine = "\n")
    {
        // Each length is written in ten digits: the offsets the first pass finds hold for the second, which writes them.
        var lengths = new long[count];
        var bytes = Array.Empty<byte>();

        for (var pass = 0; pass < 2; pass++)
        {
            var file = new HandWrittenFile(version: "1.5");
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };

            for (var i = 0; i < count; i++)
            {
                rows[31 + i] = file.Object(31 + i, lengths[i].ToString("D10", CultureInfo.InvariantCulture));
            }

            var previous = file.Table(31 + count, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {31 + count} /Root 1 0 R"));
            var dataStarts = new long[count];

            for (var i = 0; i < count; i++)
            {
                var at = file.Position;
                file.Raw(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{41 + i} 0 obj\n<< /Type /XRef /Size 60 /W [1 1 1] /Index [{51 + i} 1] /Root 1 0 R /Prev {previous} /Length {31 + i} 0 R >>\nstream\n"));
                dataStarts[i] = file.Position;
                file.Raw("\0\0\0");
                previous = at;
            }

            file.Raw(new string('x', padding));
            var dataEnd = file.Position;
            file.Raw(endOfLine + "endstream\0\0\0\0\nendstream\nendobj\n");
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n"));
            bytes = file.Bytes;

            for (var i = 0; i < count; i++)
            {
                lengths[i] = dataEnd - dataStarts[i] + (i == count - 1 ? newestExtra : 0);
            }
        }

        return bytes;
    }

    /// <summary>
    /// Opens a file of the catalog and an empty page tree, with no table, whose trailer is <c>&lt;&lt; /Root 1 0 R /Pad (…)
    /// /S</c>, then <paramref name="opening"/>, <paramref name="word"/> and <paramref name="closing"/>, then
    /// <c>/Info 2 0 R &gt;&gt;</c>, the string as long as it takes for the window the scan for trailers parses it through to
    /// end <paramref name="inside"/> bytes into <paramref name="word"/>: the document, where the trailer keyword starts, and
    /// where <paramref name="word"/> does.
    /// </summary>
    private static (PdfDocument Document, long Keyword, long Word) OpenTrailerWhoseWindowEndsInside(
        string opening, string word, string closing, int inside)
    {
        const string Before = "\n<< /Root 1 0 R /Pad (";
        var after = ") /S " + opening;
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var keyword = file.Position;
        file.Raw("trailer" + Before + new string('x', PdfFileReader.XRefWindow - inside - Before.Length - after.Length) + after);
        var at = file.Position;
        file.Raw(word + closing + " /Info 2 0 R >>\n");

        at.Should().Be(keyword + "trailer".Length + PdfFileReader.XRefWindow - inside);
        return (new PdfReader().Open(file.Bytes), keyword, at);
    }

    /// <summary>Where the data of the file's object stream starts.</summary>
    private static long ObjectStreamDataStart(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var dictionary = text.IndexOf("/Type /ObjStm", StringComparison.Ordinal);
        return text.IndexOf("stream\n", dictionary, StringComparison.Ordinal) + "stream\n".Length;
    }

    /// <summary>The catalog, and the page tree and the page packed in object stream 4, its header rewritten.</summary>
    private static byte[] Packed(Func<string, string> header) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [2, 3], objectStreamHeader: header);

    private static TestPdfBuilder SampleDocument(string content = "BT (Bonjour) Tj ET") =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>")
            .Stream(4, string.Empty, content);

    private static PdfDictionary Page(PdfDocument document) =>
        document.Catalog
            .GetDictionary(PdfName.Pages)
            .Required()
            .GetArray(PdfName.Kids)
            .Required()
            .Resolved(0)
            .AsDictionary()
            .Required();

    private static string PageContent(PdfDocument document)
    {
        var stream = Page(document).GetStream(PdfName.Contents).Required();
        return Encoding.ASCII.GetString(stream.Decode(document.Diagnostics).Span);
    }

    [Theory]
    [InlineData("%\n", false, false)]
    [InlineData("t ", true, false)]
    [InlineData("<a", true, false)]
    [InlineData("%\n", false, true)]
    public void The_search_for_the_trailer_past_rows_left_unread_reads_the_file_once(string hit, bool stray, bool full)
    {
        // The search took one comment, or one candidate past a stray byte, a window at a time, and read a megabyte again for
        // each: hours for a file a little past the default bound, opened from a path. A two-megabyte comment before
        // startxref keeps each window a megabyte long.
        var builder = new TestPdfBuilder();

        for (var number = 1; number <= 10; number++)
        {
            builder.WithObject(number, number switch
            {
                1 => "<< /Type /Catalog /Pages 2 0 R >>",
                2 => "<< /Type /Pages /Kids [] /Count 0 >>",
                _ => "null",
            });
        }

        var text = Encoding.Latin1.GetString(builder.BuildClassic(rootNumber: 1));
        var hits = (stray ? "x " : string.Empty) + string.Concat(Enumerable.Repeat(hit, 10_000)) + "\n";
        text = text
            .Replace("trailer\n", hits + "trailer\n", StringComparison.Ordinal)
            .Replace("startxref", "%" + new string('-', 2 * 1024 * 1024) + "\nstartxref", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(text);
        var limits = full
            ? PdfReaderLimits.Default with { MaxIndexEntries = 4 }
            : PdfReaderLimits.Default with { MaxXRefSectionLength = 64 };
        using var source = new CountingSource(file);

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(source, ownsSource: false);

        document.Trailer.GetRaw(PdfName.Root).Should().NotBeNull();
        source.BytesRead.Should().BeLessThan(2L * file.Length);
    }

    [Theory]
    [InlineData("stream data whose direct /Length endstream confirms", false)]
    [InlineData("a string that holds the header within a line", false)]
    [InlineData("a string that holds the header at a line's start", true)]
    [InlineData("a string that holds endobj", true)]
    [InlineData("a string the end of the file leaves open", true)]
    [InlineData("a string a comment holding the word obj comes before", true)]
    [InlineData("a comment between objects", false)]
    [InlineData("a comment the end-of-file marker opens before a stream's endstream", false)]
    [InlineData("stream data whose /Length is an object", false)]
    [InlineData("stream data whose /Length is an object that holds it past a note", true)]
    [InlineData("stream data whose direct /Length is wrong", true)]
    [InlineData("a comment after stream data whose direct /Length is wrong, the end of the scan's piece parting its endstream", false)]
    [InlineData("nothing: written between objects", true)]
    public void A_rebuild_takes_no_header_another_object_holds(string where, bool injected)
    {
        // The file's startxref names nothing, and its index is rebuilt as it opens. A second page tree, object 2 again,
        // marked /Injected, lies where the case says. The scan delimits each object it takes, as a load reads it: a header
        // inside another object's value, or inside data its length confirms — a direct one, or an indirect one whose object
        // the scan finds in the file's bytes (#363) —, is none, nor one a comment holds; object 2 is then the file's own page
        // tree. Where the length is not confirmed — an indirect one whose object holds a note before it, which the scan
        // reads within 64 bytes of the object's header alone —, the data ends at the next header, as a load's search ends
        // it, and the header there is taken, the last definition winning (#171); past its endstream, wherever the end of the
        // scan's piece parts the keyword, a comment hides one again. A string that holds endobj, or a header at a line's start
        // (#357), or one the end of the file leaves open, runs past its object's end, as one an unbalanced parenthesis runs on
        // does, and delimits nothing: the header on the line after its start is taken as the bytes give it. So it is where a
        // comment that holds the word obj comes between the object's header and its value.
        const string Injected = "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 /Injected true >>\nendobj\n";
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>");
        var length = Injected.Length.ToString(CultureInfo.InvariantCulture);

        switch (where)
        {
            case "stream data whose direct /Length endstream confirms":
                file.Object(5, $"<< /Length {length} >>\nstream\n{Injected}\nendstream");
                break;
            case "a string that holds the header within a line":
                file.Object(5, "(\nquoted: " + Injected[..Injected.IndexOf("endobj", StringComparison.Ordinal)] + ")");
                break;
            case "a string that holds the header at a line's start":
                file.Object(5, "(\n" + Injected[..Injected.IndexOf("endobj", StringComparison.Ordinal)] + ")");
                break;
            case "a string that holds endobj":
                file.Object(5, $"(\nsee {Injected})");
                break;
            case "a string the end of the file leaves open":
                file.Raw("5 0 obj\n(\nsee " + Injected[..Injected.IndexOf("endobj", StringComparison.Ordinal)]);
                break;
            case "a string a comment holding the word obj comes before":
                file.Object(5, "% the value of obj 5\n(\nsee " + Injected[..Injected.IndexOf("endobj", StringComparison.Ordinal)] + ")");
                break;
            case "a comment between objects":
                file.Raw("% " + Injected.Replace("\n", " ", StringComparison.Ordinal) + "\n");
                break;
            case "a comment the end-of-file marker opens before a stream's endstream":
                file.Object(5, "<< /Length 4 >>\nstream\nabcd\n%%EOF " + Injected.Replace("\n", " ", StringComparison.Ordinal) + "\nendstream");
                break;
            case "stream data whose /Length is an object":
                file.Object(5, $"<< /Length 6 0 R >>\nstream\n{Injected}\nendstream");
                file.Object(6, length);
                break;
            case "stream data whose /Length is an object that holds it past a note":
                file.Object(5, $"<< /Length 6 0 R >>\nstream\n{Injected}\nendstream");
                file.Object(6, "% the length of object 5's data, which its writer filled in once it had written it\n" + length);
                break;
            case "stream data whose direct /Length is wrong":
                file.Object(5, $"<< /Length 3 >>\nstream\n{Injected}\nendstream");
                break;
            case "a comment after stream data whose direct /Length is wrong, the end of the scan's piece parting its endstream":
                file.Raw("%" + new string('-', (1024 * 1024) - 200 - (int)file.Position) + "\n5 0 obj\n<< /Length 3 >>\nstream\n");
                file.Raw(new string('d', (1024 * 1024) - 5 - (int)file.Position) + "\nendstream\nendobj\n% " + Injected.Replace("\n", " ", StringComparison.Ordinal) + "\n");
                break;
            default:
                file.Raw(Injected);
                break;
        }

        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).AsDictionary().Required().ContainsKey(PdfName.Get("Injected")).Should().Be(injected);
    }

    [Theory]
    [InlineData("a string object an unbalanced parenthesis runs on")]
    [InlineData("a string in a dictionary an unbalanced parenthesis runs on to a stray one")]
    [InlineData("a string a cut leaves open, an update after it")]
    [InlineData("a hexadecimal string a cut leaves open, an update after it")]
    public void A_string_that_runs_past_its_object_s_end_hides_no_header_after_it(string shape)
    {
        // Some writers leave a parenthesis in a string unescaped. An unbalanced one runs the string, as a load lexes it, past
        // its object's end: to a stray parenthesis further on, or to the end of the file. A file cut inside a string and
        // updated after leaves it open the same way. Such a string delimits nothing: the objects after it, each on a line
        // of its own, are the file's, and the index rebuilt as the file opens takes them (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");

        switch (shape)
        {
            case "a string object an unbalanced parenthesis runs on":
                file.Object(5, "(Report :-( draft)");
                break;
            case "a string in a dictionary an unbalanced parenthesis runs on to a stray one":
                file.Object(5, "<< /Title (Report :-( draft) >>");
                break;
            case "a string a cut leaves open, an update after it":
                file.Raw("5 0 obj\n(lorem-ip\n");
                break;
            default:
                file.Raw("5 0 obj\n<48656C6C6F\n");
                break;
        }

        // A hexadecimal string runs to the next '>': object 6, which holds none, lies within it with its endobj.
        file.Object(6, "(six)");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>");
        file.Object(7, "<< /Contents (Done :-)) >>");
        file.Object(8, "(eight)");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).AsDictionary().Required().GetArray(PdfName.Kids).Required().Count.Should().Be(1);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsDictionary().Should().NotBeNull();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be("six");
        document.GetObject(new PdfObjectId(8)).AsText().Should().Be("eight");
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.TrailerRootRecovered);
    }

    [Theory]
    [InlineData("(lorem-ip")]
    [InlineData("<")]
    public void A_string_a_cut_leaves_open_hides_no_object_an_update_after_it_starts_a_line_with(string opening)
    {
        // The file is cut inside object 22's string, and an update is appended after it: object stream 9, which holds the
        // new catalog, its data a stray parenthesis among it, as binary data holds one. The literal string runs through the
        // update's header and dictionary and closes at that parenthesis, the hexadecimal one at the end of the dictionary,
        // before any endobj. A string that holds an object header at a line's start runs past its object's end (#357): the
        // update's object stream is taken, and the catalog it holds served.
        const string Members = "1 0 )<< /Type /Catalog /Pages 2 0 R /Updated true >>";
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("22 0 obj\n" + opening);
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"\n9 0 obj\n<< /Type /ObjStm /N 1 /First 5 /Length {Members.Length} >>\nstream\n"));
        file.Raw(Members + "\nendstream\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.Required().ContainsKey(PdfName.Get("Updated")).Should().BeTrue();
    }

    [Theory(Timeout = 60_000)]
    [InlineData("[ true (\nsee {2}\n) ]", false)]
    [InlineData("<< /Flag true /Odd ) /Note (\nsee {2}\n) >>", false)]
    [InlineData("(\nsee {2}\nendobjects)", false)]
    [InlineData("(\nsee {2}\nsendobj)", false)]
    [InlineData("<< % objects\n/Note (\nsee {2}\n) >>", false)]
    [InlineData("<< % subobj\n/Note (\nsee {2}\n) >>", false)]
    [InlineData("(\n% {2}\n)", false)]
    [InlineData("(\n{2}\n)", true)]
    [InlineData("( \n \t{2}\n)", true)]
    [InlineData("(\r{2}\r)", true)]
    [InlineData("<\n{2}\n>", true)]
    [InlineData("(endobj\nsee {2}\n)", true)]
    [InlineData("(\nsee {2}\nendobj)", true)]
    [InlineData("true (\n{2}\n)", true)]
    [InlineData(">> (\n{2}\n)", true)]
    [InlineData("1 2 (\n{2}\n)", true)]
    [InlineData(") (\n{2}\n)", true)]
    [InlineData("<< % obj\n/Note (\nsee {2}\n) >>", true)]
    [InlineData("[ (\nsee 6 0 obj (six\nsee {2}\n)\n) stream ]", true)]
    // A header whose number is the string's first byte starts no line there.
    [InlineData("(2\n0 obj\n<< /Type /Pages /Kids [] /Count 0 /Injected true >>\n)", false)]
    public async Task A_rebuild_delimits_an_object_as_a_load_lexes_its_value(string value, bool injected)
    {
        // Object 5's value holds, on a line inside a string, a second page tree, object 2 again, marked /Injected. The scan
        // delimits object 5 as a load lexes it: a keyword or a stray parenthesis inside a container is one of its tokens, and
        // endobj inside a string a word only where no regular character runs into it, so the string, delimited, hides the
        // header a word comes before on its line. A string that holds endobj as a word, or a header at a line's start, past
        // white space alone, as the next object's header ends a container a value leaves open (#357), runs past its object's
        // end and delimits nothing; a value that ends with its first token — true, a stray >>, an integer that a second one
        // follows, then neither R nor obj — leaves the string after it between objects, and one no load reads, a stray
        // parenthesis, has what follows its header read as the bytes give it: the header on its own line is taken (#171).
        // A comment inside a container is read to its end of line, past the obj of a longer word; one that holds obj
        // as a word, which the scan may take for a header's, leaves the value undelimited too. So does the keyword stream
        // inside a container: a header within what the lexing read, object 6's, is taken undelimited, its own string, which
        // holds object 2's header, hiding nothing, for no byte is lexed for one object after another.
        const string Injected = "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 /Injected true >>";
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>");
        file.Object(5, value.Replace("{2}", Injected, StringComparison.Ordinal));
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = await Task.Run(() => new PdfReader().Open(file.Bytes), TestContext.Current.CancellationToken);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).AsDictionary().Required().ContainsKey(PdfName.Get("Injected")).Should().Be(injected);
    }

    [Fact]
    public void A_header_whose_line_starts_in_a_stream_s_data_is_read_from_the_stream_s_end_wherever_the_piece_starts()
    {
        // Stream 4's data ends its line with a comment, " % def", and its line goes on past the data: " endstream endobj 5",
        // object 5's generation and obj on the next line. The scan read the line of object 5's number from its start inside
        // stream 4's data, where the comment took the number, and lost object 5 — unless stream 4 crossed the end of a piece,
        // where the line was read from the stream's end and object 5 taken. A header is read from where the object before it
        // ends, in a piece as from further back (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("4 0 obj\n<< /Length 206 >>\nstream\n" + new string('x', 200) + " % def endstream endobj 5\n0 obj\n(five)\nendobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("five");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(70)]
    public void A_header_glued_to_a_stream_s_endstream_is_none_however_much_white_space_comes_before_the_keyword(int spaces)
    {
        // Stream 4's direct length is confirmed by the endstream after it, and object 5's header is glued to the keyword:
        // "endstream5 0 obj". A load's lexer reads "endstream5" as one token, and the number is no header's. The scan ended
        // the stream past the whole token when a first read saw it, and past the keyword alone when white space ran past a
        // first read, where the digits after it read as object 5. It ends the stream past the whole token either way, and
        // object 5 is the one written before (#171, #327).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(5, "(old five)");
        file.Raw("4 0 obj\n<< /Length 10 >>\nstream\n0123456789" + new string(' ', spaces) + "endstream5 0 obj\n(new five)\nendobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("old five");
    }

    [Fact]
    public void A_string_that_runs_past_MaxObjectLength_is_read_as_any_object_past_it_wherever_its_piece_ends()
    {
        // Object 5's string holds endobj and runs 6 KB, past a MaxObjectLength of 4 KB; a line inside it, "% 9 0 obj", a
        // comment between objects once object 5 is not delimited. The scan read what a runaway string runs into as the bytes
        // give it when its piece held the string whole, and the header in the comment defined object 9 again; when the piece
        // cut it, the string ran past the bound and the comment hid the header. A string past the bound is read as any
        // object past it, wherever its piece ends (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "(real nine)");
        file.Object(5, "(a endobj " + new string('x', 6000) + "\n% 9 0 obj\n(inner)\nendobj\n" + new string('x', 100) + ")");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(9)).AsText().Should().Be("real nine");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_past_MaxObjectLength_is_let_go_at_the_bound_wherever_its_piece_ends(bool nearThePieceEnd)
    {
        // Object 5's string runs about 4.5 KB, past a MaxObjectLength of 4 KB, and holds past the bound a stream 2 whose data,
        // its length confirmed, spells object 3 again. The scan took the headers within what it had lexed of object 5
        // undelimited: as far as the string's end where the piece held it, where stream 2's header lay, and object 3 was
        // defined again; only to the bound where the piece cut it. It lexes no more than the bound wherever the piece ends:
        // stream 2 is delimited, and its data hides object 3's header (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(3, "(real three)");

        if (nearThePieceEnd)
        {
            file.Raw("%" + new string('-', (1024 * 1024) - 1000 - (int)file.Position) + "\n");
        }

        file.Object(5, "(" + new string('x', 4200) + "\n2 0 obj << /Length 23 >> stream\n3 0 obj (inner) endobj\nendstream\n" + new string('x', 200) + ")");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("real three");
    }

    [Fact]
    public void A_stream_whose_endstream_a_long_run_of_letters_follows_is_confirmed_as_a_load_confirms_it()
    {
        // Stream 4's direct length is right, and "endstream" is glued to sixty letters: a load lexes them as one token after
        // the data, and confirms the length. The scan gave up on a token longer than its read and left the length
        // unconfirmed, and the header the data spells replaced the catalog. It reads the token to its end (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("4 0 obj\n<< /Length 32 >>\nstream\n1 0 obj << /Type /Fake >> endobj\nendstream" + new string('X', 60) + "\nendobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Fact]
    public void An_object_a_piece_cuts_is_delimited_under_a_MaxObjectLength_smaller_than_a_first_window()
    {
        // Object 5, a string of 2 KB that holds a second object 9 on a line, after a word, starts a thousand bytes before the
        // end of the scan's first piece, under a MaxObjectLength of 4 KB. The scan gave a value its piece cuts up before
        // reading any window, as though the window it was about to read reached the bound: object 5 was not delimited, and
        // object 9 defined again. It reads from the header as far as the bound, and object 5, within it, hides the header
        // (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "(real nine)");
        file.Raw("%" + new string('-', (1024 * 1024) - 1000 - (int)file.Position) + "\n");
        file.Object(5, "(" + new string('x', 900) + "\nquoted: 9 0 obj\n(inner)\n" + new string('x', 1000) + ")");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(9)).AsText().Should().Be("real nine");
    }

    [Fact]
    public void Objects_written_on_the_line_of_a_string_an_unbalanced_parenthesis_runs_on_are_the_file_s()
    {
        // Object 5's string leaves a parenthesis open, and the objects after it are written on the same line. The string runs
        // past object 5's end and delimits nothing; the sweep that hides a header in a string between objects then read the
        // rest of the line as that string, and hid them. What a runaway string runs into is read as the bytes give it (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Raw("5 0 obj (Report :-( draft) endobj 2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj "
            + "3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >> endobj 6 0 obj (six) endobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).AsDictionary().Required().GetArray(PdfName.Kids).Required().Count.Should().Be(1);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be("six");
    }

    [Fact]
    public void What_the_scan_reads_past_declared_lengths_leaves_the_loads_their_searches_for_endstream()
    {
        // Thousands of stream headers of object 9, each with a direct /Length ending at a different offset of one run of
        // spaces, follow stream 3, whose /Length says 5 of its 100,000 bytes. The scan read the white space after each length
        // with the loads' searches for endstream, and spent what they may read: stream 3 then kept its declared length
        // unsearched. The scan's reads past declared lengths are bounded apart, and stream 3 is searched to its endstream
        // (#171).
        var text = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        text.Append("3 0 obj\n<< /Length 5 >>\nstream\n").Append('d', 100_000).Append("\nendstream\nendobj\n");

        for (var i = 0; i < 5000; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"9 0 obj<</Length {200_000 + (i * 37):D10}>>stream\n");
        }

        text.Append(' ', 256 * 1024).Append("x\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text.ToString()));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfStream>().Which.Data.Length.Should().Be(100_000);
    }

    [Theory]
    [InlineData(0, "real seven")]
    [InlineData(70, "inner")]
    public void A_run_of_letters_glued_to_an_endstream_confirms_no_length_once_the_scan_has_read_what_it_may_past_lengths(int headers, string seven)
    {
        // Stream headers of object 9, each with a direct /Length ending in one run of 12,000 spaces that a letter and an
        // endstream follow, come before stream 4, whose length is right and whose endstream is glued to 300,000 letters, its
        // data spelling an endstream and object 7 again. Alone, stream 4 is confirmed, the run read to its end. After the
        // headers, the scan's reads past declared lengths reach what they may while they read the run: the length is not
        // confirmed, the data is read up to its first endstream, and the header past it is taken (#361), the guard reported.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(7, "(real seven)");

        for (var i = 0; i < headers; i++)
        {
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"9 0 obj<</Length {headers * 36:D10}>>stream\n"));
        }

        file.Raw(new string(' ', 12_000) + "x\nendstream\nendobj\n4 0 obj\n<< /Length 33 >>\nstream\nendstream\n7 0 obj (inner) endobj\nendstream" +
            new string('X', 300_000));
        file.Raw("\nendobj\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be(seven);
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitRebuildReads).Should().Be(headers > 0);
    }

    [Theory(Timeout = 60_000)]
    [InlineData(false, "real seven")]
    [InlineData(true, "inner")]
    public async Task A_run_of_letters_glued_to_an_endstream_confirms_a_length_where_it_ends_the_file_not_where_its_source_stops_giving_it(
        bool cutShort, string seven)
    {
        // Stream 4 ends the file: its length is right, its endstream is glued to 300 letters that run to the end of the
        // file, and its data spells object 7 again. A load lexes the letters as one token the end of the file ends, and
        // confirms the length; the scan reads the run as far, and confirms it too. Where the source gives no byte past the
        // first hundred letters, as one another process cuts short may (#52), the scan cannot tell where the run ends: it
        // asks no more, leaves the length unconfirmed, and takes the header the data spells.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(7, "(real seven)");
        file.Raw("trailer\n<< /Root 1 0 R >>\n4 0 obj\n<< /Length 23 >>\nstream\n7 0 obj (inner) endobj\nendstream" + new string('X', 300));
        var bytes = file.Bytes;
        var cut = bytes.Length - (cutShort ? 200 : 0);
        var source = new ShortCountSource(bytes, (offset, held) => (int)Math.Clamp(cut - offset, 0, held));

        using var document = await Task.Run(
            () => new PdfReader().Open(source, ownsSource: true), TestContext.Current.CancellationToken);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be(seven);
        (source.ShortReads > 0).Should().Be(cutShort);
    }

    [Theory]
    [InlineData(1, "real seven")]
    [InlineData(100, "inner")]
    public void Once_the_scan_has_read_what_it_may_past_lengths_only_a_first_read_confirms_a_length(int blanks, string seven)
    {
        // Twenty stream headers of object 9, each with a direct /Length ending in one run of 12,000 spaces that a letter and
        // an endstream follow, spend what the scan's reads past declared lengths may read before stream 4, which ends the
        // file, its data spelling an endstream and object 7 again. An endstream the first read past its length reaches with
        // the end of the file confirms it; white space longer than that read leaves it unconfirmed, its data read up to its
        // first endstream, and the header past it is taken (#361). No read asks for a byte the file lacks.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(7, "(real seven)");
        file.Raw("trailer\n<< /Root 1 0 R >>\n");

        for (var i = 0; i < 20; i++)
        {
            file.Raw("9 0 obj<</Length 0000000720>>stream\n");
        }

        file.Raw(new string(' ', 12_000) + "x\nendstream\nendobj\n4 0 obj\n<< /Length 33 >>\nstream\nendstream\n7 0 obj (inner) endobj\n" +
            new string(' ', blanks) + "endstream");
        using var document = new PdfReader().Open(new StrictCountingSource(file.Bytes), ownsSource: true);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be(seven);
    }

    [Theory]
    [InlineData(4096, null)]
    [InlineData(16 * 1024 * 1024, "nine")]
    public void A_header_whose_tokens_run_back_past_MaxObjectLength_from_its_obj_is_none(int maxObjectLength, string? nine)
    {
        // Object 9's number lies more than a megabyte of spaces before its generation, past the start of the scan's piece:
        // the scan reads it again from further back, no further than MaxObjectLength from its obj, as a load reads an
        // object no further. Under the default it is object 9; under 4 KB it is none, unreported (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("9" + new string(' ', 1100 * 1024) + "0 obj\n(nine)\nendobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = maxObjectLength } };
        using var document = new PdfReader(options).Open(file.Bytes);

        var text = (document.GetObject(new PdfObjectId(9)) as PdfString)?.ToText();

        document.WasRepaired.Should().BeTrue();
        text.Should().Be(nine);
    }

    [Theory]
    [InlineData(1017, false, false, true)]
    [InlineData(1018, false, false, false)]
    [InlineData(1019, false, false, false)]
    [InlineData(1017, true, false, true)]
    [InlineData(1018, true, false, false)]
    [InlineData(1018, true, true, true)]
    [InlineData(1019, true, true, false)]
    [InlineData(4000, false, false, false)]
    [InlineData(4000, true, false, false)]
    public void A_header_a_load_from_its_number_cannot_read_whole_within_MaxObjectLength_is_the_guard_s_not_the_rebuilt_index_s(
        int beforeObj, bool acrossPiece, bool endsFile, bool indexed)
    {
        // Under a MaxObjectLength of 1 KB, a load of object 9 reads 1,024 bytes from its number, and reads its header where
        // they hold its obj and the byte after it, or the end of the file there: an obj that starts 1,020 bytes past the
        // number, or 1,021 where it ends the file, and the load's window with it. The rebuild's scan indexes no header a load
        // cannot read so, in its piece or across a piece's start, and reports the guard there, as a load that reached it there
        // would (#432); a load of one it indexes reads the header, and reaches the guard on the value past it, where there is
        // one.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var header = "9 0" + new string(' ', beforeObj) + "obj";
        const string Trailer = "trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n";

        if (endsFile)
        {
            file.Raw(Trailer);
        }

        // Across a piece's start, the obj starts 100 bytes past the first megabyte, the number before the second piece.
        if (acrossPiece)
        {
            file.Raw("%" + new string('-', (1024 * 1024) + 100 + 3 - header.Length - (int)file.Position - 2) + "\n");
        }

        file.Raw(header + (endsFile ? string.Empty : "\n(nine)\nendobj\n" + Trailer));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        _ = document.GetObject(new PdfObjectId(9));

        (Encoding.Latin1.GetString(file.Bytes).IndexOf(header, StringComparison.Ordinal) + header.Length - 3 >= 1024 * 1024).Should().Be(acrossPiece);
        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(9, out _).Should().Be(indexed);
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Select(diagnostic => diagnostic.Position)
            .Should().Equal(indexed && endsFile ? [] : [PdfTemplate.OffsetOf(file.Bytes, header)]);
    }

    [Fact]
    public void A_rebuild_opened_to_throw_on_a_guard_throws_MaxObjectLength_where_it_leaves_out_a_header_a_load_could_not_read()
    {
        // Object 9's obj starts 1,022 bytes past its number, past what a load reads within a MaxObjectLength of 1 KB: the
        // rebuild's scan leaves it out of the index, and a document opened to throw on a guard throws there, as a load that
        // reached the guard there would (#432). Opened without, the scan goes on past it, and indexes object 10.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var header = file.Position;
        file.Raw("9 0" + new string(' ', 1019) + "obj\n(nine)\nendobj\n10 0 obj\n(ten)\nendobj\n");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 };

        var opening = () => new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = limits }).Open(file.Bytes);
        using var twin = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        twin.WasRepaired.Should().BeTrue();
        twin.GetObject(new PdfObjectId(10)).AsText().Should().Be("ten");
        twin.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Select(diagnostic => diagnostic.Position)
            .Should().Equal(header);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(7)]
    public void A_rebuild_names_the_first_header_it_leaves_out_under_MaxObjectLength_whatever_was_read_before_it(int first)
    {
        // Objects 8 and 9 each put their obj 1,022 bytes past their number, past what a load reads within a MaxObjectLength of
        // 1 KB, and the table places each exactly; object 7's row places object 1's header. Read first, object 8's load reaches
        // the guard at its header, then rebuilds the index; object 7's load rebuilds it at once. The rebuild leaves both
        // headers out, and the guard is named at the first alone, whichever read named it there (#432).
        var (file, rows) = TwoHeadersPastTheObjectGuard();
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file);

        document.GetObject(new PdfObjectId(first)).Should().BeOfType<PdfNull>();
        document.GetObject(new PdfObjectId(15 - first)).Should().BeOfType<PdfNull>();

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Select(diagnostic => diagnostic.Position)
            .Should().Equal(rows[8]);
    }

    [Fact]
    public void A_lookup_of_an_object_the_rebuilt_index_lacks_throws_where_it_left_out_a_header_under_MaxObjectLength()
    {
        // Objects 8 and 9 each put their obj 1,022 bytes past their number, past what a load reads within a MaxObjectLength of
        // 1 KB; object 7's row places object 1's header. Opened to throw on a guard, a load of 7 rebuilds the index, which
        // leaves both headers out and throws at the first once it is whole (#432). A later lookup of an object the index
        // lacks, 9 or one the file never wrote, may be such an object: it throws there again, as one the index had no room
        // for does.
        var (file, rows) = TwoHeadersPastTheObjectGuard();
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(file);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(7))).Should().Throw<PdfLimitExceededException>()
            .Which.Position.Should().Be(rows[8]);

        foreach (var number in (int[])[9, 5000])
        {
            var thrown = FluentActions.Invoking(() => document.GetObject(new PdfObjectId(number))).Should().Throw<PdfLimitExceededException>().Which;
            (thrown.LimitName, thrown.Position).Should().Be((nameof(PdfReaderLimits.MaxObjectLength), rows[8]));
        }

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(2)).Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rebuild_names_the_first_header_it_leaves_out_under_MaxObjectLength_at_the_file_s_first_byte_where_it_lies(bool throwOnLimit)
    {
        // Object 8's header is the file's first byte, which no %PDF- line precedes, and object 9's lies further on, each
        // putting its obj 1,022 bytes past its number, past what a load reads within a MaxObjectLength of 1 KB; object 7's
        // row places object 2's header, more than the search near a row reaches from either. A load of 7 rebuilds the
        // index, which leaves both headers out and names the guard at the first alone, at offset 0; opened to throw on a
        // guard, a lookup of an object the index lacks throws there (#432).
        var text = new StringBuilder("8 0" + new string(' ', 1019) + "obj\n(8)\nendobj\n");
        var rows = new Dictionary<int, long>();
        rows[3] = Append(text, "3 0 obj\n(" + new string('x', 700) + ")\nendobj\n");
        rows[1] = Append(text, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        rows[2] = Append(text, "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        rows[4] = Append(text, "4 0 obj\n(" + new string('x', 700) + ")\nendobj\n");
        rows[7] = rows[2];
        text.Append("9 0" + new string(' ', 1019) + "obj\n(9)\nendobj\n");
        var table = Append(text, "xref\n0 10\n0000000000 65535 f \n");

        for (var number = 1; number < 10; number++)
        {
            text.Append(rows.TryGetValue(number, out var row) ? string.Create(CultureInfo.InvariantCulture, $"{row:D10} 00000 n \n") : "0000000000 00000 f \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 10 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        var options = new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(Encoding.Latin1.GetBytes(text.ToString()));

        if (throwOnLimit)
        {
            foreach (var number in (int[])[7, 9, 5000])
            {
                var thrown = FluentActions.Invoking(() => document.GetObject(new PdfObjectId(number))).Should().Throw<PdfLimitExceededException>().Which;
                (thrown.LimitName, thrown.Position).Should().Be((nameof(PdfReaderLimits.MaxObjectLength), 0L));
            }
        }
        else
        {
            document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfNull>();
            document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Select(diagnostic => diagnostic.Position)
                .Should().Equal(0L);
        }

        document.WasRepaired.Should().BeTrue();

        // Appends text, and gives where it starts.
        static long Append(StringBuilder text, string appended)
        {
            var at = text.Length;
            text.Append(appended);
            return at;
        }
    }

    /// <summary>
    /// A file whose objects 8 and 9 put their <c>obj</c> 1,022 bytes past their number, which its table places exactly, and
    /// whose row of object 7 places object 1's header; with where its table places each object.
    /// </summary>
    private static (byte[] File, Dictionary<int, long> Rows) TwoHeadersPastTheObjectGuard()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[7] = rows[1];

        foreach (var number in (int[])[8, 9])
        {
            rows[number] = file.Position;
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"{number} 0{new string(' ', 1019)}obj\n({number})\nendobj\n"));
        }

        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        return (file.Bytes, rows);
    }

    [Theory]
    [InlineData(64 * 1024, "injected six")]
    [InlineData(16 * 1024 * 1024, "six")]
    public void An_object_longer_than_MaxObjectLength_delimits_nothing(int maxObjectLength, string six)
    {
        // Object 5, an array of 100 KB that the end of the scan's first piece cuts, holds inside a string, after a word on its
        // line, a second object 6. The scan reads a value its piece cuts again from its header, in windows eight times larger
        // each time, within MaxObjectLength: under the default, object 5 is delimited and hides the header; under 64 KB it is
        // not, and what follows its header is read as the bytes give it: object 6 is defined again (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(6, "(six)");
        file.Raw("%" + new string('-', (1024 * 1024) - 300 - (int)file.Position) + "\n");
        file.Object(5, "[ (\nsee 6 0 obj\n(injected six)\n) " + string.Concat(Enumerable.Repeat("1 ", 50 * 1024)) + "]");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = maxObjectLength } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be(six);
    }

    [Fact]
    public void A_value_its_piece_cuts_is_read_again_from_its_header_once_where_twice_what_the_piece_held_holds_it()
    {
        // Object 5, an array of 100 KB that a later definition replaces, so that no load reads it, starts 80 KB before the end
        // of the scan's first piece, which cuts it. The scan reads it again from its header in a window twice what the piece
        // held of it, which holds it: once, and not first in a window no larger than what the piece held, which cuts it
        // again (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('-', (1024 * 1024) - (80 * 1024) - (int)file.Position) + "\n");
        var five = file.Object(5, "[ " + string.Concat(Enumerable.Repeat("1 ", 50 * 1024)) + "]");
        file.Object(5, "null");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var source = new CountingSource(file.Bytes);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        source.Offsets.Should().ContainSingle(offset => offset == five);
    }

    [Theory]
    [InlineData("<< /S ({x}\nsee 9 0 obj\n(inner nine)\n) >>\n", 0, "nine")]
    [InlineData("<< /S ({x}\nsee 9 0 obj\n(inner nine)\n) >>\n", -1, "inner nine")]
    [InlineData("<< /S ({x}\nsee 9 0 obj\n(inner nine)\n) >>\nstream\n", 0, "nine")]
    [InlineData("<< /S ({x}\nsee 9 0 obj\n(inner nine)\n) >>\nstream\n", -1, "inner nine")]
    [InlineData("<< /S ({x}\n8 0 obj (eight\nsee 9 0 obj\n(inner nine)\n)\n) >>\n", -1, "inner nine")]
    // A comment that holds the word obj ends the file inside the dictionary, which it leaves undelimited.
    [InlineData("<< /S ({x}\nsee 9 0 obj\n(inner nine)\n) % obj", 100, "inner nine")]
    public void An_object_that_ends_the_file_is_delimited_under_a_MaxObjectLength_as_long_as_it(string value, int slack, string nine)
    {
        // Object 5, the last in a file cut after its dictionary, or after the stream keyword that follows it, holds inside a
        // string, after a word on its line, a second object 9. Under a MaxObjectLength as long as object 5, the scan lexes it
        // to the end of the file and delimits it, a stream whose data starts where the file ends too: it hides the header. A
        // byte shorter, object 5 runs past the bound, and object 9 is defined again: what the scan lexed of object 5 is taken
        // as the bytes give it, no header there delimited, so that object 8's string, which holds object 9's header there,
        // hides nothing (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "(nine)");
        file.Raw("trailer\n<< /Root 1 0 R >>\n");
        var five = file.Position;
        file.Raw("5 0 obj\n" + value.Replace("{x}", new string('x', 200), StringComparison.Ordinal));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = (int)(file.Position - five) + slack } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(9)).AsText().Should().Be(nine);
    }

    [Fact]
    public void A_stream_whose_tail_MaxObjectLength_ends_on_is_confirmed_from_the_bytes_the_scan_lexed()
    {
        // Stream 4's data ends as many bytes short of MaxObjectLength from its header as the bytes after a stream's data a
        // load reads to tell its endstream: the scan reads them in what it lexed of the object, as under the default, and
        // the rebuild reads the file no more (#171).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var four = file.Position;
        file.Raw("4 0 obj\n<< /Length 10000 >>\nstream\n");
        var tail = (int)(file.Position - four) + 10_000 + PdfObjectParser.EndObjLookahead;
        file.Raw(new string('d', 10_000) + "\nendstream\nendobj\n");
        file.Object(6, "(six)");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");

        Read(PdfReaderLimits.Default with { MaxObjectLength = tail }).Should().Be(Read(PdfReaderLimits.Default));

        long Read(PdfReaderLimits limits)
        {
            using var source = new CountingSource(file.Bytes);
            using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(source, ownsSource: false);
            document.WasRepaired.Should().BeTrue();
            return source.BytesRead;
        }
    }

    [Fact]
    public void An_obj_that_starts_the_data_has_no_header_before_it()
    {
        // Bytes before the file's header open with "obj": the scan meets it at the very start of the data, where no number
        // lies before it, and takes no header there; the objects after are the file's (#171).
        var file = new HandWrittenFile(prefix: "obj\n");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5000)]
    public void A_header_whose_line_starts_in_the_object_before_it_is_read_from_where_that_object_ends(int spaces)
    {
        // Stream 4's data runs on one line, longer than MaxObjectLength, lowered to 4 KB, and past the scan's first piece,
        // and its line goes on past the data: " endstream endobj 5", object 5's generation and obj on the next line. The
        // scan, which goes on past stream 4 from the next piece, read a header back from its obj as far as the line its
        // number ends starts, which lies in stream 4's data: in windows eight times larger each time up to MaxObjectLength,
        // then gave the header up, and object 5 was lost. A header starts no further back than where the object before it
        // ends, from where a load's lexer reads tokens anew: the line is read from there (#171), in the piece that holds
        // it, however many spaces part the number from the stream's end, more than MaxObjectLength too.
        var data = new string('x', 1100 * 1024);
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"4 0 obj\n<< /Length {data.Length} >>\nstream\n{data} endstream endobj{new string(' ', spaces)}5\n0 obj\n(five)\nendobj\n"));
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 4096 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("five");
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfStream>().Which.Data.Length.Should().Be(data.Length);
    }

    [Theory]
    [InlineData("stream data", false)]
    [InlineData("a string", false)]
    [InlineData("a comment between objects", false)]
    [InlineData("the end of a name between objects", false)]
    [InlineData("nothing: written between objects", true)]
    public void A_rebuild_merges_no_trailer_another_object_or_a_comment_holds(string where, bool merged)
    {
        // The file's startxref names nothing, and its trailer gives /Root alone. A trailer keyword, or a name that ends with
        // its letters, lies where the case says, before a dictionary that gives /Info and /Encrypt. A trailer a stream's
        // data, a string or a comment holds is none, nor a name's last letters: the rebuild merges nothing of it, and the
        // document is not encrypted (#171, #154).
        const string Dictionary = "<< /Info 4 0 R /Encrypt << /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >> >>";
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(4, "<< /Title (info) >>");
        var keyword = "trailer\n" + Dictionary;

        switch (where)
        {
            case "stream data":
                file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Length {keyword.Length} >>\nstream\n{keyword}\nendstream"));
                break;
            case "a string":
                file.Object(5, "(" + keyword + ")");
                break;
            case "a comment between objects":
                file.Raw("% trailer " + Dictionary + "\n");
                break;
            case "the end of a name between objects":
                file.Raw("/Mytrailer " + Dictionary + "\n");
                break;
            default:
                file.Raw(keyword + "\n");
                break;
        }

        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.Info).Should().Be(merged);
        document.IsEncrypted.Should().Be(merged);
    }

    [Theory]
    [InlineData("4 0 obj", true)]
    [InlineData("4 +0 obj", true)]
    [InlineData("4 -0 obj", true)]
    [InlineData("+4 0 obj", true)]
    [InlineData("++4 0 obj", true)]
    [InlineData("+-4 0 obj", true)]
    [InlineData("-4 0 obj", false)]
    [InlineData("-+4 0 obj", false)]
    [InlineData("4 -1 obj", false)]
    public void A_header_whose_numbers_carry_signs_is_read_as_the_lexer_reads_them_at_its_row_and_by_a_rebuild(string header, bool four)
    {
        // ISO 32000-1 lets an integer carry a sign (7.3.3), and the lexer reads a run of signs with the number, the first sign
        // deciding. A load at the row, the search near it and the rebuild's scan read a header so: 4 +0 obj and +4 0 obj are
        // object 4's, -4 0 obj is none, its number below 1, nor the 4 0 obj after its sign (#327).
        using var atItsRow = new PdfReader().Open(NearbyFiles.FourWrittenAs(header));
        using var rebuilt = new PdfReader().Open(NearbyFiles.FourWrittenAs(header, startxrefLost: true));

        Text(atItsRow).Should().Be(four ? "four" : null);
        atItsRow.Diagnostics.Contains(PdfDiagnosticCode.XRefOffsetAdjusted).Should().BeFalse();
        Text(rebuilt).Should().Be(four ? "four" : null);
        rebuilt.WasRepaired.Should().BeTrue();

        static string? Text(PdfDocument document) => document.GetObject(new PdfObjectId(4)) is PdfString text ? text.ToText() : null;
    }

    /// <summary>Gives the dictionary entries and orders of <see cref="ExpansionShapes.StreamNumberListedLater"/>.</summary>
    public static TheoryData<string, string> StreamNumberListedLater() => ExpansionShapes.StreamNumberListedLaterCases();

    [Theory]
    [MemberData(nameof(StreamNumberListedLater))]
    public void A_rebuild_takes_no_member_from_an_object_stream_whose_number_a_later_object_stream_lists(string entries, string order)
    {
        // Object 6 is written directly, then in object stream 10, and object stream 20, written after both, lists an object
        // 10: 10 is no object stream of the rebuilt index, and 6 is the one written directly. Object 7 is in object stream 30,
        // then in 10: 30's. Taken in as their numbers were met, 10's members kept their place once 20 replaced it, and read as
        // null; and where 20's number came first, 10 was skipped, so that the result followed the order the numbers were met
        // in. The rebuild takes the streams in from the last written (#348). A stream whose dictionary names an object the
        // file lacks, 99, waited for the others, and 10's members were taken in before 20 replaced it: object 6 read as null
        // where the reference lay within the levels the wait looked through, and as written directly deeper (#356). An earlier
        // definition of each number, written first in the order given, makes it the order the numbers are met in.
        using var document = new PdfReader().Open(ExpansionShapes.StreamNumberListedLater(entries, order));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be("six written directly");
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be("seven in 30");
        document.GetObject(new PdfObjectId(10)).AsText().Should().Be("ten in 20");
    }

    /// <summary>Gives each shape of <see cref="ExpansionShapes"/> with each order its numbers can be met in.</summary>
    public static TheoryData<string, string> ValuesTakenFromMembers() => ExpansionShapes.WithOrders();

    [Theory]
    [MemberData(nameof(ValuesTakenFromMembers))]
    public void A_rebuild_reads_what_a_stream_takes_from_an_object_stream_s_member_as_the_index_it_rebuilt_serves_it(string shape, string order)
    {
        // Stream 20's /N, /First, /Filter or /Type, or stream 8's /Length, is a member of object stream 10, written before it
        // or after it, directly or through object 12, written directly; and object 5, which 10 defines again, is written
        // directly before 10. The rebuild told the object streams before it took any member in, decoded 20 before 10 took in
        // the member 20 reads, and kept what it read: 20's members as the definition written directly gave them, or none, 8's
        // data found by its endstream, and a fault reported of each. What a stream read is read again once the member it
        // reads is taken in, and only what that reading reports is reported (#356).
        using var document = new PdfReader().Open(ExpansionShapes.File(shape, order));

        document.WasRepaired.Should().BeTrue();

        if (shape == "a stream's /Length")
        {
            document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfStream>().Which.Data.Length.Should().Be(10);
            document.Reader.TryGetStreamLengthFault(8, out _).Should().BeFalse();
        }
        else
        {
            document.GetObject(new PdfObjectId(30)).AsText().Should().Be("thirty");
            document.GetObject(new PdfObjectId(31)).AsText().Should().Be("thirty-one");
        }

        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().BeSubsetOf(
            [PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.ObjectRedefined]);
    }

    [Fact]
    public void No_round_of_a_rebuild_s_taking_in_of_the_object_streams_holds_more_numbers_than_MaxIndexEntries()
    {
        // Object stream 20, written last, takes its /N from object 60, which object stream 10 holds with 61; the index has
        // room for two numbers past the scan's. The first round decodes 20 before 10 takes 60 and 61 in, which fill the
        // room; the second decodes 20 through 60 and takes 70 and 71 in while 60 and 61 were still indexed, the index holding
        // two numbers past the bound until the round gave them back. A table places object 4 at the catalog's header, so that
        // reading 4 rebuilds the index while the document watches it (#356).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = rows[1];
        file.ObjectStream(10, [(60, "2"), (61, "(sixty-one)")]);
        const string Data = "70 0 71 5 (a1) (a2)";
        file.Object(20, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 60 0 R /First 10 /Length {Data.Length} >>\nstream\n{Data}\nendstream"));
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var source = new WatchingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 6 } }).Open(source, ownsSource: false);
        source.Watch = () => document.ObjectCount;

        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfNull>();

        document.WasRepaired.Should().BeTrue();
        source.Most.Should().Be(6);
        document.ObjectCount.Should().Be(6);
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitIndexEntries);
    }

    [Fact]
    public void A_rebuild_s_index_is_full_only_where_the_round_that_leaves_it_fills_it()
    {
        // Object stream 20, written last, takes its /N from 50, which object stream 30 holds, and lists object stream 10's
        // number; 10, written first, holds 70 and 71; the index has room for two numbers past the scan's. The first round
        // takes 50 and 70 in, has no room for 71, then decodes 20 again, which gives 10 another entry; the second takes 50
        // alone in, and gives 70 back: the index it leaves is not full, and no guard is reported (#356).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.ObjectStream(10, [(70, "(seventy)"), (71, "(seventy-one)")]);
        file.ObjectStream(30, [(50, "1")]);
        const string Data = "10 0 (ten in 20)";
        file.Object(20, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 50 0 R /First 5 /Length {Data.Length} >>\nstream\n{Data}\nendstream"));
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 7 } }).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(10)).AsText().Should().Be("ten in 20");
        document.GetObject(new PdfObjectId(70)).Should().BeOfType<PdfNull>();
        document.Reader.ObjectsLeftOutByGuard.Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData("3")]
    [InlineData("10")]
    public void A_rebuild_reads_a_replaced_definition_that_names_its_own_number_as_the_round_that_told_it_read_it(string member)
    {
        // Stream 9's /Length names 9 itself, and object stream 20, written after it, holds an object 9: telling 9, the rebuild
        // read its length as null, 9 being loaded, and 20's 9, which replaces it, took a second round, which read 9's
        // definition again outside a load of 9, its length 20's 9 this time: what it reported depended on that member, and on
        // whether a second round ran (#356).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "<< /Length 9 0 R >>\nstream\n0123456789\nendstream");
        file.ObjectStream(20, [(9, member)]);
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(9)).AsInteger().Should().Be(int.Parse(member, CultureInfo.InvariantCulture));
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Contain("names object 9 0, which could not be read");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(9)]
    public void A_rebuild_takes_in_a_chain_of_object_streams_each_decoded_through_a_member_of_the_stream_written_before_it(int length)
    {
        // Each object stream of the chain takes its /N from a member of the stream written before it, the first written
        // giving its own: taken in from the last written, each stream was decoded before the member it reads, and the
        // rounds took the chain in one stream a round, so that a chain longer than they are lost the members of the stream
        // written last, 30 and 31, and kept what a round that read through them reported. A stream whose decoding read what
        // a stream taken in after it changed is decoded again in the round (#356).
        using var document = new PdfReader().Open(ExpansionShapes.Chain(length));

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(30)).AsText().Should().Be("thirty");
        document.GetObject(new PdfObjectId(31)).AsText().Should().Be("thirty-one");
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().BeSubsetOf(
            [PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.ObjectRedefined]);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void A_rebuild_tells_a_chain_of_object_streams_each_typed_by_a_member_of_the_one_before_one_stream_a_round(int length, bool taken)
    {
        // Object stream 50 has a direct /Type and holds 70, /ObjStm; each stream 50 + k after it takes its /Type from 69 + k,
        // which the stream before it holds, and the last holds 30, which stream 9's /Length reads. Each round tells one
        // stream more, whose /Type the round before took in: a chain of three is told whole in the expansion's fourth and
        // last round, which lets go of what it read before it took 30 in, stream 9 read again whole after; the last stream of
        // a chain of four, which a fifth round would tell, is left out of the index the rounds leave (#356).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "<< /Length 30 0 R >>\nstream\nxx endstream yy\nendstream");
        file.ObjectStream(50, [(70, "/ObjStm")]);

        for (var k = 1; k <= length; k++)
        {
            var data = k == length ? "30 0 15 " : string.Create(CultureInfo.InvariantCulture, $"{70 + k} 0 /ObjStm ");
            var first = data.IndexOf(' ', data.IndexOf(' ', StringComparison.Ordinal) + 1) + 1;
            file.Object(
                50 + k,
                string.Create(CultureInfo.InvariantCulture, $"<< /Type {69 + k} 0 R /N 1 /First {first} /Length {data.Length} >>\nstream\n{data}\nendstream"));
        }

        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        (document.GetObject(new PdfObjectId(30)) is PdfInteger { Value: 15 }).Should().Be(taken);
        document.GetObject(new PdfObjectId(9)).AsStream().Required().GetRawBytes().Length.Should().Be(taken ? 15 : 3);
    }

    [Fact]
    public void A_rebuild_takes_in_an_object_stream_whose_load_a_guard_cut_under_ThrowOnLimit_through_a_definition_it_replaces()
    {
        // Object stream 20 takes its /Length from object 9, written directly past MaxObjectLength, then again, as the length,
        // in object stream 30, written after both; the table's /Prev names no section. Opened to throw, a lookup of object
        // 5000 rebuilds the index: telling the object streams apart, the rebuild loads 20, which throws through 9, and judged
        // it no object stream for good, so that 21, which it holds, was not indexed. Told again once 30 is taken in, 20 is
        // read through 30's 9, and 21 is indexed; 9's definition written directly, which the index no longer serves, is read
        // for what it meets as the first telling read it, and its guard is the one thrown (#356).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        const string Data = "21 0 (twenty-one) ";
        file.Object(9, "(" + new string('x', 2000) + ")");
        file.Object(20, $"<< /Type /ObjStm /N 1 /First 5 /Length 9 0 R >>\nstream\n{Data}\nendstream");
        file.ObjectStream(30, [(9, Data.Length.ToString(CultureInfo.InvariantCulture))]);
        file.Table(3, rows, "/Size 3 /Root 1 0 R /Prev 1 0 R");
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(5000))).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObject);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(21)).AsText().Should().Be("twenty-one");
        document.GetObject(new PdfObjectId(9)).AsInteger().Should().Be(Data.Length);
    }

    [Fact]
    public void A_guard_an_object_stream_s_load_reaches_under_ThrowOnLimit_as_the_rebuild_takes_it_in_leaves_the_index_whole()
    {
        // Object 6 is written directly, then in object stream 40; object 51 is written directly, then in object stream 50,
        // after them, which takes its /Length from object 99, which the file lacks; 70 objects follow, past the 64 the cache
        // keeps, then object stream 60, whose members fill the index at MaxIndexEntries. Opened to throw, a lookup of object
        // 5000 rebuilds the index: 60 fills it, and 50, which the cache let go since it was told, is loaded again, its lookup
        // of 99 throwing the guard on the full index, which hides 50. That load lay outside what caught the guard, and the
        // expansion stopped there: 40 was never taken in, and 6 read as written directly. The rebuild finishes the index
        // first, and throws after (#356).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        const string Data = "51 0 (fifty-one) ";
        file.Object(6, "(six written directly)");
        file.ObjectStream(40, [(6, "(six in 40)")]);
        file.Object(51, "(fifty-one written directly)");
        file.Object(50, $"<< /Type /ObjStm /N 1 /First 5 /Length 99 0 R >>\nstream\n{Data}\nendstream");

        for (var number = 100; number < 170; number++)
        {
            file.Object(number, "null");
        }

        file.ObjectStream(60, [(61, "(sixty-one)"), (62, "(sixty-two)")]);
        file.Table(3, rows, "/Size 3 /Root 1 0 R /Prev 1 0 R");
        var options = new PdfReaderOptions { ThrowOnLimit = true, ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxIndexEntries = 78 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(5000))).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitIndexEntries);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be("six in 40");
        document.GetObject(new PdfObjectId(51)).AsText().Should().Be("fifty-one written directly");
        document.GetObject(new PdfObjectId(61)).AsText().Should().Be("sixty-one");
    }

    [Fact]
    public void A_stream_whose_length_names_an_object_a_later_object_stream_defines_again_is_read_with_the_length_the_rebuild_serves()
    {
        // Stream 8's /Length is object 9, written directly as 3, then again, as 10, in object stream 20, written after it. The
        // expansion loads stream 8, to tell whether it is an object stream, before 20 replaces 9: read through the definition
        // it replaces, 8 stayed cached with 3 bytes of its 10, and its fault reported. What was read through a replaced
        // definition is read again from the rebuilt index (#348), and what it reported withdrawn (#356).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "3");
        file.Object(8, "<< /Length 9 0 R >>\nstream\n0123456789\nendstream");
        file.ObjectStream(20, [(9, "10")]);
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfStream>().Subject;

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(9)).AsInteger().Should().Be(10);
        stream.Data.Length.Should().Be(10);
        document.Reader.TryGetStreamLengthFault(8, out _).Should().BeFalse();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Theory]
    [InlineData("endstream", "before it")]
    [InlineData("endstream", "after it")]
    [InlineData("endstreem", "before it")]
    [InlineData("endstreem", "after it")]
    public void A_rebuild_reads_an_object_stream_whose_length_another_object_stream_holds_with_that_length(string end, string lengthWritten)
    {
        // Object stream 60's /Length is object 28, which object stream 4 holds, a placement ISO 32000-1 (7.5.7) forbids. The
        // expansion loaded 60, to tell it an object stream, before 4's members were in the index, and reported its length
        // unreadable, whether or not an endstream ends its data (#393): only a misspelled endstream is reported.
        const string Data = "61 0 (sixty-one) ";
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (lengthWritten == "before it")
        {
            file.ObjectStream(4, [(28, Data.Length.ToString(CultureInfo.InvariantCulture))]);
        }

        file.Object(60, $"<< /Type /ObjStm /N 1 /First 5 /Length 28 0 R >>\nstream\n{Data}\n{end}");

        if (lengthWritten == "after it")
        {
            file.ObjectStream(4, [(28, Data.Length.ToString(CultureInfo.InvariantCulture))]);
        }

        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(61)).AsText().Should().Be("sixty-one");
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid).Select(diagnostic => diagnostic.Message)
            .Should().AllSatisfy(message => message.Should().Contain("no endstream follows them")).And.HaveCount(end == "endstream" ? 0 : 1);
    }

    [Theory]
    [InlineData("/N", 0, false)]
    [InlineData("/N", 1, false)]
    [InlineData("/Filter", 0, false)]
    [InlineData("/Filter", 0, true)]
    public void A_rebuild_takes_in_an_object_stream_s_members_through_the_value_a_stream_it_expands_later_gives_its_dictionary(
        string entry, int index, bool throwOnLimit)
    {
        // Object stream 6 takes its /N or /Filter from object 11, written directly, then again in object stream 8, past it;
        // the cross-reference stream places 7 at index 0 or 1 of 6, and object 9 outside the file, so that reading 9 rebuilds
        // the index. Taken in first, 6 was decoded through the definition of 11 written directly: one member short, or, under
        // MaxFilterChainLength 1, hidden by the guard, which reported a chain the stream does not have, and 7 read as null
        // (#405). The definition of 6 that takes the /Filter lists 7 at index 1, where the chain does not place it. A document
        // opened to throw on a guard throws none, the guard being reached only through the definition 8 replaces.
        (int Number, string Body)[] members = index == 0 ? [(7, "(seven)")] : [(12, "(twelve)"), (7, "(seven)")];
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (2, 6, index),
            [9] = (1, 999_999, 0),
        };

        if (entry == "/N")
        {
            file.Object(11, index.ToString(CultureInfo.InvariantCulture));
            file.ObjectStream(8, [(11, (index + 1).ToString(CultureInfo.InvariantCulture))]);
            var header = string.Concat(members.Select((member, at) => string.Create(CultureInfo.InvariantCulture, $"{member.Number} {9 * at} ")));
            var data = header + string.Concat(members.Select(member => member.Body.PadRight(9)));
            var body = string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 11 0 R /First {header.Length} /Length {data.Length} >>");
            rows[6] = (1, file.Object(6, $"{body}\nstream\n{data}\nendstream"), 0);
        }
        else
        {
            file.Object(11, "[/ASCIIHexDecode /ASCIIHexDecode]");
            rows[6] = (1, file.ObjectStream(6, [(7, "(seven)")]), 0);
            file.ObjectStream(8, [(11, "[]")]);
            file.ObjectStream(6, [(13, "(thirteen)"), (7, "(seven, again)")], "/Filter 11 0 R ");
        }

        file.CrossReferenceStream(20, 21, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(9)).Should().BeSameAs(PdfNull.Instance);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(7)).AsText().Should().Be(entry == "/N" ? "seven" : "seven, again");
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().BeSubsetOf(
            [PdfDiagnosticCode.XRefEntryOutOfRange, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.ObjectRedefined]);
    }

    [Theory]
    [InlineData("a long comment")]
    [InlineData("white space after a stream's direct length")]
    [InlineData("a run of letters glued to the endstream after a stream's direct length")]
    [InlineData("data that no endstream ends after a stream's indirect length")]
    [InlineData("one line holding a header at each piece's start")]
    public void A_rebuild_reads_a_file_in_pieces_no_larger_than_a_megabyte(string shape)
    {
        // The scan read each megabyte with the byte past it, which a file source rents from a pool that rounds 1,048,577 up
        // to 2 MiB (#350). It reads a piece of a megabyte, the byte past what it searches its last. The white space after a
        // stream's direct length was read in one window as long as it ran, and the line of a header found further back than
        // its piece in one window as long as the line: memory followed the file. Both are read as a piece or less at a time,
        // the white space as a load reads it, and so is a run of letters glued to the endstream after a length (#171). The
        // search for the endstream of a stream whose length is not confirmed reads twice as much each time, up to a piece.
        var text = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        switch (shape)
        {
            case "a long comment":
                text.Append('%').Append('-', 3 * 1024 * 1024).Append('\n');
                break;
            case "white space after a stream's direct length":
                text.Append("3 0 obj\n<< /Length 4 >>\nstream\nabcd").Append(' ', 3 * 1024 * 1024).Append('\n');
                break;
            case "a run of letters glued to the endstream after a stream's direct length":
                text.Append("3 0 obj\n<< /Length 4 >>\nstream\nabcdendstream").Append('X', 4 * 1024 * 1024).Append("\nendobj\n");
                break;
            case "data that no endstream ends after a stream's indirect length":
                text.Append("3 0 obj\n<< /Length 9 0 R >>\nstream\n").Append('x', 5 * 1024 * 1024).Append("\nendobj\n");
                break;
            default:
                // Each piece starts most likely between a number and its obj, a thousand spaces apart, on one line.
                while (text.Length < 6 * 1024 * 1024)
                {
                    text.Append("9 ").Append(' ', 1000).Append("0 obj > ");
                }

                text.Append('\n');
                break;
        }

        text.Append("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var source = new CountingSource(Encoding.Latin1.GetBytes(text.ToString()));

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        source.LargestRead.Should().BeLessThanOrEqualTo(1024 * 1024);
        source.BytesRead.Should().BeLessThan(8L * source.Length);
    }

    [Fact(Timeout = 60_000)]
    public async Task A_rebuild_goes_on_where_the_source_gives_no_byte_of_what_its_scan_sweeps_again_from_an_earlier_piece()
    {
        // The trailer keyword lies past a comment longer than the scan's piece: to tell whether a comment holds it, the scan
        // sweeps the bytes before its piece from where it last stood, past object 2. The source gives no byte of that read,
        // as a caller's may (#52): the sweep stands where it was, and the scan goes on rather than asking again forever.
        var text = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "%" + new string('-', 3 * 1024 * 1024) + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n";
        var two = text.IndexOf("2 0 obj", StringComparison.Ordinal);
        var source = new ShortCountSource(Encoding.Latin1.GetBytes(text), (offset, held) => offset > two && offset < two + 4096 ? 0 : held);

        using var document = await Task.Run(
            () => new PdfReader().Open(source, ownsSource: true), TestContext.Current.CancellationToken);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.GetRaw(PdfName.Root).Should().NotBeNull();
        document.Diagnostics.Should().NotContain(d => d.Code == PdfDiagnosticCode.TrailerRootRecovered);
        source.ShortReads.Should().BePositive();
    }

    [Theory]
    [InlineData("small streams whose length is an object")]
    [InlineData("headers inside one string left open")]
    [InlineData("headers whose lengths end in one run of white space")]
    [InlineData("streams that lost their endstream, each with its length's object first in its data")]
    public void A_rebuild_reads_the_file_a_few_times_at_most_whatever_its_objects_repeat(string shape)
    {
        // Each stream whose length the scan cannot confirm read a megabyte from the file to find its endstream however near
        // it lay; each header inside a string left open had its value lexed, from the file, in windows up to MaxObjectLength;
        // each stream whose direct length ends in a run of white space read the whole run; each stream that lost its
        // endstream, the object its length names the first header its data holds, read the file from there to the endstream
        // that ends the file's streams, up to a megabyte, to tell whether a stream keyword starts before it. Each read again
        // what the one before had read, and a file of 256 KB read gigabytes. The scan searches the bytes it holds first,
        // lexes no byte for one object after another, and reads the white space after a length as a load does, once for each
        // place, with the searches for endstream: what it reads follows the file (#171). The lengths name nine objects in
        // turn, so that none is among the last values the scan passed.
        var text = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var (unit, until, tail) = shape switch
        {
            "small streams whose length is an object" =>
                ("3 0 obj <</Length 4 0 R>>stream\nx\nendstream\nendobj\n4 0 obj 1 endobj\n", 256 * 1024, string.Empty),
            "headers inside one string left open" => ("3 0 obj [(\n", 1024 * 1024, new string('x', 2 * 1024 * 1024)),
            "streams that lost their endstream, each with its length's object first in its data" => (
                string.Concat(Enumerable.Range(4, 9).Select(n => string.Create(CultureInfo.InvariantCulture, $"3 0 obj <</Length {n} 0 R>>stream\nABCDEFGH\n{n} 0 obj 2 endobj\n"))),
                256 * 1024,
                "5 0 obj <</Length 3>>stream\nabc\nendstream\nendobj"),
            _ => ("3 0 obj << /Length 262144 >>\nstream\n", 256 * 1024, new string(' ', 512 * 1024)),
        };

        // The headers inside one string left open end the first piece, which the string runs past.
        if (until > 256 * 1024)
        {
            text.Append('%').Append('-', until - (16 * 1024)).Append('\n');
        }

        while (text.Length < until)
        {
            text.Append(unit);
        }

        text.Append(tail).Append("\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var source = new CountingSource(Encoding.Latin1.GetBytes(text.ToString()));

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).Should().NotBeNull();
        source.BytesRead.Should().BeLessThan(8L * source.Length);
    }

    [Theory]
    [InlineData("a comment", 6)]
    [InlineData("a comment whose word trailer ends two bytes before the bytes searched end", 2)]
    public void Each_piece_of_the_scan_reads_again_only_the_lead_before_where_the_search_of_the_piece_before_stopped(string shape, int resumed)
    {
        // The scan's first piece holds the file's first megabyte and searches it but for its last byte. The next piece's
        // search resumes `resumed` bytes before the bytes searched end, at the first place a keyword that runs past them may
        // start: a trailer keyword's length but one, or, past the word trailer that ends two bytes before their end, where
        // that word ends, an obj able to start there. The piece starts the 64 bytes a short header's walk back reads before
        // that place, and reads again nothing before them.
        const int Searched = (1024 * 1024) - 1;
        var text = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n%");

        if (shape != "a comment")
        {
            text.Append('-', Searched - 2 - "trailer".Length - text.Length).Append("trailer");
        }

        text.Append('-', (1024 * 1024) + (64 * 1024) - text.Length).Append("\ntrailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var source = new CountingSource(Encoding.Latin1.GetBytes(text.ToString()));

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
        source.Offsets.Should().ContainSingle(offset => offset > Searched - 1024 && offset <= Searched)
            .Which.Should().Be(Searched - resumed - 64);
    }

    [Fact]
    public void A_rebuild_goes_on_past_a_stream_whose_data_runs_past_a_piece_its_source_gives_short()
    {
        // The source gives at most 10,000 bytes a read from the file's start, as one over a store of blocks may: the scan's
        // first piece holds those, and ends inside stream 3's data. A piece shorter than asked holds the end of the data, but
        // the stream's direct length, which its endstream confirms past the piece, takes the scan on past it, to object 7.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, string.Empty, new string('x', 20_000))
            .WithObject(7, "(seven)")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var source = new ShortCountSource(file, (offset, held) => offset == 0 ? Math.Min(held, 10_000) : held);

        using var document = new PdfReader().Open(source, ownsSource: true);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("seven");
        source.ShortReads.Should().BePositive();
    }

    [Theory]
    [InlineData(null, "six")]
    [InlineData(0, "injected six")]
    [InlineData(2, "injected six")]
    [InlineData(6, "injected six")]
    public void A_value_its_piece_cuts_delimits_nothing_where_the_read_again_from_its_header_gives_less_than_the_header(
        int? given, string six)
    {
        // Object 5, an array of 100 KB that the end of the scan's first piece cuts, holds inside a string, after a word on its
        // line, a second object 6. The scan reads the value again from its header, and the source gives that read no byte,
        // "5 " or "5 0 ob", as a caller's may (#52): the reader takes them as all the file holds there, where no header a load
        // reads lies. Object 5 is not delimited, and what follows its header is read as the bytes give it: object 6 is
        // defined again. Given whole, the read holds the header and the array, which hides object 6's header.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(6, "(six)");
        file.Raw("%" + new string('-', (1024 * 1024) - 300 - (int)file.Position) + "\n");
        var five = file.Object(5, "[ (\nsee 6 0 obj\n(injected six)\n) " + string.Concat(Enumerable.Repeat("1 ", 50 * 1024)) + "]");
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        using var source = new ShortCountSource(file.Bytes, (offset, held) => offset == five ? given ?? held : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).AsText().Should().Be(six);
        (source.ShortReads > 0).Should().Be(given is not null);
    }

    [Fact]
    public void A_rebuild_reads_a_file_cut_short_at_the_same_places_whether_the_cut_ends_an_object_s_value_or_falls_past_it()
    {
        // Another process has cut the file right after object 3's value, or a byte later: the scan's piece comes back short,
        // holding the end of the data, which the object's value ends or not. The scan stops there either way, and reads no
        // piece more.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "(three)")
            .WithObject(4, "(" + new string('x', 5000) + ")")
            .BuildClassic(rootNumber: 1, includeXRef: false);
        var end = PdfTemplate.OffsetOf(file, "(three)") + "(three)".Length;

        List<long> ReadsCutAt(long cut)
        {
            var reads = new List<long>();
            using var source = new ShortCountSource(file, (offset, held) =>
            {
                reads.Add(offset);
                return (int)Math.Clamp(cut - offset, 0, held);
            });
            using var document = new PdfReader().Open(source, ownsSource: false);
            document.Catalog.IsOfType(PdfName.Catalog).Should().BeTrue();
            return reads;
        }

        ReadsCutAt(end).Should().Equal(ReadsCutAt(end + 1));
    }

    [Theory(Timeout = 60_000)]
    [InlineData(false, "real nine")]
    [InlineData(true, "inner")]
    public async Task An_object_the_scan_s_piece_cuts_is_read_again_as_the_file_cut_where_its_source_stops_giving_bytes(
        bool cutInsideTheString, string nine)
    {
        // Object 5, a string of 2 KB that holds a second object 9 after a word on its line, starts a thousand bytes before the
        // end of the scan's first piece, which the source gives whole. Past the piece, it gives no byte past object 5's
        // value, or past a point inside its string, as one another process cuts short may (#52): the read again from object
        // 5's header comes back shorter than asked, and holds the end of the data, as the same bytes cut there do. Where the
        // value is whole, object 5 is delimited and hides the header it holds; where the string runs to the end of the data,
        // it delimits nothing, and that header is object 9.
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, "(real nine)");
        file.Raw("trailer\n<< /Root 1 0 R >>\n");
        file.Raw("%" + new string('-', (1024 * 1024) - 1000 - (int)file.Position) + "\n");
        var value = "(" + new string('x', 900) + "\nsee 9 0 obj\n(inner)\n" + new string('x', 1000) + ")";
        var cut = (int)file.Object(5, value) + "5 0 obj\n".Length + value.Length - (cutInsideTheString ? 500 : 0);
        var bytes = file.Bytes;
        var source = new ShortCountSource(bytes, (offset, held) => (int)Math.Clamp(cut - offset, 0, held));

        static string? Nine(PdfFileSource from)
        {
            using var document = new PdfReader().Open(from, ownsSource: true);
            document.WasRepaired.Should().BeTrue();
            return (document.GetObject(new PdfObjectId(9)) as PdfString)?.ToText();
        }

        var read = await Task.Run(() => Nine(source), TestContext.Current.CancellationToken);

        read.Should().Be(nine);
        Nine(PdfFileSource.FromMemory(bytes.AsMemory(0, cut))).Should().Be(nine);
        source.ShortReads.Should().BePositive();
    }

    /// <summary>A file in memory that notes, at each read, the most a value it watches gave.</summary>
    private sealed class WatchingSource(byte[] data) : PdfFileSource
    {
        /// <summary>Gets or sets what each read asks; null to ask nothing.</summary>
        public Func<int>? Watch { get; set; }

        /// <summary>Gets the most <see cref="Watch"/> gave.</summary>
        public int Most { get; private set; }

        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (Watch is { } watch)
            {
                Most = Math.Max(Most, watch());
            }

            var count = (int)Math.Min(buffer.Length, data.Length - offset);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            return count;
        }
    }

    private sealed class CountingSource : PdfFileSource
    {
        private readonly PdfFileSource _inner;

        public CountingSource(byte[] data) => _inner = FromMemory(data);

        public long BytesRead { get; private set; }

        public int LargestRead { get; private set; }

        public List<long> Offsets { get; } = [];

        public int Disposals { get; private set; }

        public override long Length => _inner.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var read = _inner.Read(offset, buffer);
            Offsets.Add(offset);
            BytesRead += read;
            LargestRead = Math.Max(LargestRead, read);
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Disposals++;
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    [Theory]
    [InlineData(28, 12)]
    [InlineData(21, 12)]
    [InlineData(49, 12)]
    [InlineData(56, 12)]
    [InlineData(21, 2)]
    [InlineData(28, 2)]
    public void Reads_a_cross_reference_stream_whose_length_row_a_spelled_endstream_parts_the_predicted_row_of(int columns, int predictor)
    {
        // Stream 7's /Length names object 5, which only its own row places, and its rows spell an endstream right after that
        // row, which parts the predicted row it lies in: the data up to it decodes, as data whose end the file gives, to the
        // rows before that one, the parted one dropped — or, the first parted, to data the PNG predictor leaves as decoded,
        // its tag bytes in the rows; or, under the TIFF predictor, to that row still differenced —, and the row for the
        // /Length was not found, or found garbled. The section was charged with the rows it lacked and the index rebuilt
        // (#220).
        // The rows that spell the endstream, of reserved types, are read once the data is, and reported (#221).
        var file = ChainFiles.DeferredLengthRowPartedBySpelledEndStream(columns, predictor);

        using var document = new PdfReader().Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        document.WasRepaired.Should().BeFalse();
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(6)]
    public void Reads_a_cross_reference_stream_whose_rows_a_length_it_places_runs_past_spell_an_endstream_before_the_first(int prefix)
    {
        // Stream 7's /Length names object 5, which only its own row places, and its data spells an endstream before its first
        // row: the data up to it holds no whole row, which the row for the /Length cannot lie in, nor a predicted row undone,
        // and the section lacks every row, the file's, which is reported (#210). Asked to look for that row again, the reader
        // would divide by the length of a row it took to be none.
        var file = ChainFiles.DeferredLengthEndStreamSpelledBeforeRows(prefix);

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_decoding_guard_a_deferred_length_s_data_reaches_once_its_predicted_row_is_undone_is_reached_as_read_whole(bool rowBefore)
    {
        // Stream 7's /Length names object 5, which only its own row places, 1,820 bytes or more into the rows a RunLength step
        // decodes after a predicted Flate one; its rows spell an endstream that parts a predicted row, past object 5's row or
        // before it. MaxDecodedStreamLength, 1,100 bytes, stops the RunLength step read whole, the rows past it the guard's.
        // The data up to the endstream, its end the file's, decodes within the bound; decoded again, its predicted row undone
        // as far as it goes, to look for the /Length's row, it reached the bound, which the reader dropped with what that
        // decoding reported: the section was charged with the rows it lacked and the index rebuilt, where ThrowOnLimit threw.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1100 } };

        using (var whole = new PdfReader(options).Open(ChainFiles.DeferredLengthRowPastRunLengthRuns(rowBefore, direct: true)))
        {
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
            whole.WasRepaired.Should().BeFalse();
        }

        var file = ChainFiles.DeferredLengthRowPastRunLengthRuns(rowBefore);

        // Unbounded, the row before the endstream is found in the data decoded again, which is taken again to the length; one
        // past it is not among the rows the data holds, which a length checked once the chain is read says (#220).
        using (var unbounded = new PdfReader().Open(file))
        {
            unbounded.WasRepaired.Should().Be(!rowBefore);
        }

        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeTrue();
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();

        var throwing = () => new PdfReader(options with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxDecodedStreamLength));
    }

    [Fact]
    public void Rows_a_decoding_guard_stops_once_a_parted_predicted_row_is_undone_are_read_as_far_as_the_guard_lets_them()
    {
        // As above, but the page, object 155, has its row in the predicted row the spelled endstream parts, the 152nd, 1,057
        // bytes into the rows, within the 1,100 bytes MaxDecodedStreamLength lets the RunLength step decode, and object 5's
        // row past them. Read whole, the rows past the bound are the guard's, the page's row read. The data decoded again,
        // its predicted row undone as far as it goes, stops at the bound short of the /Length's row: where the rows end is
        // the guard's, the rows it holds read — not only those the decoding before, which dropped the parted row, held.
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1100 } };

        using (var whole = new PdfReader(options).Open(ChainFiles.DeferredLengthPageRowInPartedRunLengthRow(direct: true)))
        {
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
            whole.GetObject(new PdfObjectId(155)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        }

        var file = ChainFiles.DeferredLengthPageRowInPartedRunLengthRow();

        // Unbounded, every row is read, those that spell the endstream, of reserved types, reported (#221).
        using (var unbounded = new PdfReader().Open(file))
        {
            unbounded.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        }

        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        document.WasRepaired.Should().BeFalse();
        document.GetObject(new PdfObjectId(155)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void A_deferred_length_no_row_numbers_is_not_looked_for_in_data_decoded_again()
    {
        // Stream 7's /Length names object 5, which no section places and no subsection of its own numbers, and its rows spell
        // an endstream that parts its only predicted row. The data up to it, its end the file's, shorter than the row, is
        // left as decoded and decodes within the 1,100 bytes MaxDecodedStreamLength lets the RunLength step decode; decoded
        // again, the row undone as far as it goes, it would pass them, but no row could give the length there: what is read
        // is what an unbounded reading reads, no guard reached.
        var file = ChainFiles.DeferredLengthNoRowNumbersPastRunLengthRuns();
        string[] unboundedCodes;

        using (var unbounded = new PdfReader().Open(file))
        {
            unboundedCodes = [.. unbounded.Diagnostics.Select(entry => entry.Code.Value)];
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1100 } }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(unboundedCodes).And.NotContain(PdfDiagnosticCodes.LimitDecodedStream);

        // Decoded at its length once the chain is read, the data passes the bound: that decoding is left to a load of the
        // stream, and opening throws nothing when the caller asked for the guard to throw (#401).
        var throwing = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1100 }, ThrowOnLimit = true };
        using var thrown = new PdfReader(throwing).Open(file);
        thrown.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(unboundedCodes);
    }

    [Theory]
    [InlineData(1500)]
    [InlineData(0)]
    public void A_catalog_whose_own_load_rebuilds_the_index_is_found_by_the_search_the_rebuild_runs(int shift)
    {
        // /Root names object 4, which is no catalog. Searching the index, the reader loads object 1, the catalog, whose row is
        // 1,500 bytes off, past the search near a row: the load rebuilds the index, and the rebuild's own search, run once the
        // load returns, takes it; the search the load interrupted stops there. Reported once either way (#229).
        var template = """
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
            << /Foo 1 ) >>
            endobj

            """ + "%" + new string('c', 2000) + "\n" + """
            xref
            0 5
            {free}
            {row:1:0:SHIFT}
            {row:2}
            {row:3}
            {row:4}
            trailer
            << /Size 5 /Root 4 0 R >>
            startxref
            {xref:1}
            %%EOF

            """;
        var file = PdfTemplate.Build(template.Replace("SHIFT", shift.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        document.WasRepaired.Should().Be(shift > 0);
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.TrailerRootRecovered).Should().ContainSingle()
            .Which.Message.Should().EndWith("the catalog was found as object 1.");
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
        new PdfValidator().Validate(document).Findings.Single(finding => finding.RuleId == PdfValidationRuleId.FileRootInvalid)
            .Message.Should().EndWith("The reader took object 1, which is one, for the catalog.");
    }
}
