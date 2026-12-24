using System.Buffers;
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
using AdCodicem.Pdf.Validation.Rules;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A PDF is an untrusted input. These tests assert the only two acceptable outcomes for a hostile one:
/// a usable result, or a typed failure — never a hang, a crash, or an allocation the file chose.
/// </summary>
public class HostileInputTests
{
    [Theory]
    [InlineData("[3 0 R /Fit]")]
    [InlineData("<< /D [3 0 R /Fit] >>")]
    [InlineData("9 0 R")]
    public void Named_destinations_cycling_through_more_leaves_than_the_cache_holds_read_each_leaf_about_once(string destination)
    {
        // 65 leaves of 500 named destinations each, opened with a cache of 64 objects, and 20,000 references that name them
        // leaf after leaf: reading a leaf again for each reference would cost their count times a leaf's length. The walk
        // judges each destination once, when its key is read, and keeps the verdict (#575).
        const int Leaves = 65;
        const int Pairs = 500;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 10 0 R >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [4 0 R] >>")
            .WithObject(9, "[3 0 R /Fit]")
            .WithObject(10, "<< /Kids [" + string.Join(' ', Enumerable.Range(11, Leaves).Select(number => number + " 0 R")) + "] >>");

        for (var leaf = 0; leaf < Leaves; leaf++)
        {
            var names = string.Join(' ', Enumerable.Range(0, Pairs).Select(pair => string.Create(CultureInfo.InvariantCulture, $"(k{leaf:D2}_{pair:D3}) {destination}")));
            builder.WithObject(11 + leaf, "<< /Limits [(a) (z)] /Names [" + names + "] >>");
        }

        var actions = string.Join(string.Empty, Enumerable.Range(0, 20_000).Select(index => string.Create(CultureInfo.InvariantCulture, $"<< /S /GoTo /D (k{index % Leaves:D2}_{index / Leaves % Pairs:D3}) >>")));
        builder.WithObject(4, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D (k00_000) /Next [" + actions + "] >> >>");
        var file = builder.BuildClassic(rootNumber: 1);
        using var source = new CountingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var pages = PageTreeWalk.Run(document);
        var before = source.BytesRead;

        var walk = NavigationWalk.Run(document, pages);

        walk.UnresolvedNames.Total.Should().Be(0);
        walk.InvalidTargets.Total.Should().Be(0);
        (source.BytesRead - before).Should().BeLessThan(8L * file.Length, "the walk reads each leaf about once, and the link with its 20,000 actions a few times");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Destinations_going_to_more_large_objects_than_the_cache_holds_resolve_each_object_once(bool named)
    {
        // 65 dictionaries of 1,000 entries each, no page, opened with a cache of 64 objects, and 20,000 destinations that go
        // to them one after another: named in the tree and never referenced but once, or explicit in a link's actions.
        // Resolving the object a destination goes to for each destination cost their count times an object's length; each is
        // resolved once, however many destinations go to it (#575).
        const int Objects = 65;
        const int Destinations = 20_000;
        var builder = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [4 0 R] >>");
        var entries = string.Join(' ', Enumerable.Range(0, 1_000).Select(index => string.Create(CultureInfo.InvariantCulture, $"/K{index} {index}")));

        for (var number = 100; number < 100 + Objects; number++)
        {
            builder.WithObject(number, "<< " + entries + " >>");
        }

        var targets = Enumerable.Range(0, Destinations).Select(index => string.Create(CultureInfo.InvariantCulture, $"[{100 + index % Objects} 0 R /Fit]")).ToList();

        if (named)
        {
            var names = string.Join(' ', targets.Select((target, index) => string.Create(CultureInfo.InvariantCulture, $"(k{index:D5}) {target}")));
            builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 10 0 R >> >>")
                .WithObject(10, "<< /Names [" + names + "] >>")
                .WithObject(4, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (k00000) >>");
        }
        else
        {
            builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(4, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /A << /S /GoTo /D [3 0 R /Fit] /Next [" + string.Join(string.Empty, targets.Select(target => "<< /S /GoTo /D " + target + " >>")) + "] >> >>");
        }

        var file = builder.BuildClassic(rootNumber: 1);
        using var source = new CountingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var pages = PageTreeWalk.Run(document);
        var before = source.BytesRead;

        var walk = NavigationWalk.Run(document, pages);

        walk.InvalidTargets.Total.Should().Be(named ? 1 : Destinations);
        (source.BytesRead - before).Should().BeLessThan(8L * file.Length, "each object a destination goes to is resolved once");
    }


    /// <summary>
    /// The longest a read of a hostile input may take, in the processor time of the thread that reads it, which waiting for
    /// a core does not add to, though contention from elsewhere can add up to about a quarter (#342,
    /// <see cref="ThreadCpuTime"/>).
    /// </summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);


    [Theory]
    [InlineData("/A 1 ")]
    [InlineData("/A null ")]
    public void A_dictionary_that_gives_one_key_a_million_times_reads_in_time_and_keeps_a_bounded_report(string entry)
    {
        // Each repeat is a report: the first thousand are kept, the rest counted, and none past the capacity is formatted.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< " + string.Concat(Enumerable.Repeat(entry, 1_000_000)) + ">>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var value = Measure(() => document.GetObject(new PdfObjectId(3)).AsDictionary().Required());
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        value.Should().HaveCount(entry.Contains("null", StringComparison.Ordinal) ? 0 : 1);
        allocated.Should().BeLessThan(150L * 1024 * 1024, "a repeat past the capacity is counted, its message not built");
        document.Diagnostics.Should().HaveCount(document.Diagnostics.Capacity)
            .And.OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.SyntaxKeyRepeated);
        document.Diagnostics.SuppressedCount.Should().Be(999_999 - document.Diagnostics.Capacity);
    }

    [Fact]
    public void A_dictionary_of_distinct_keys_each_given_null_reads_in_time()
    {
        // A key given null makes no entry, and is remembered in case it is given again: two hundred thousand of them read in
        // a time that grows with their number, not with its square.
        using var keyNames = new ForgottenNames("K", 200_000);
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< " + string.Concat(Enumerable.Range(0, 200_000).Select(i => $"/K{i} null ")) + ">>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        Measure(() => document.GetObject(new PdfObjectId(3)).AsDictionary().Required()).Should().BeEmpty();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_string_that_never_closes_takes_the_end_of_the_file_and_is_reported_once_where_it_opens()
    {
        // #172's file: object 4's string opens a parenthesis it never closes, and takes endobj, object 5, the table and the
        // trailer with it, to the end of the file. Its value is kept as read, object 5 is still read where the table places
        // it, and the string is reported where it opens.
        var file = PdfTemplate.Build("""
            %PDF-1.7
            1 0 obj
            << /Type /Catalog /Pages 2 0 R /Test 4 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [3 0 R] /Count 1 >>
            endobj
            3 0 obj
            << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>
            endobj
            4 0 obj (abc(def) endobj
            5 0 obj null endobj
            xref
            0 6
            {free}
            {row:1}
            {row:2}
            {row:3}
            {row:4}
            {row:5}
            trailer
            << /Size 6 /Root 1 0 R >>
            startxref
            {xref:1}
            %%EOF

            """);
        var opens = PdfTemplate.OffsetOf(file, "(abc(def)");
        using var document = new PdfReader().Open(file);

        var swallowed = document.GetObject(new PdfObjectId(4)).AsString().Required();

        swallowed.Length.Should().Be(file.Length - (int)opens - 1);
        swallowed.ToText().Should().StartWith("abc(def) endobj\n5 0 obj null endobj\nxref").And.EndWith("%%EOF\n");
        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);
        var report = document.Diagnostics.Should().ContainSingle().Subject;
        report.Code.Should().Be(PdfDiagnosticCode.SyntaxTruncatedObject);
        report.Position.Should().Be(opens);
        report.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The file ended inside a literal string, which takes the {file.Length - opens} bytes from where it opens to that end."));
    }

    [Fact]
    public void Refuses_an_input_that_contains_no_objects()
    {
        var noise = Encoding.ASCII.GetBytes("%PDF-1.7\n" + new string('x', 5000));

        FluentThrow<PdfFormatException>(() => new PdfReader().Open(noise));
    }

    [Fact]
    public void Ignores_a_stream_length_larger_than_the_file()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 2147483647 >>\nstream\nshort\nendstream")
            .BuildClassic(rootNumber: 1);

        using var document = Measure(() => new PdfReader().Open(bytes));

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();
        stream.GetRawBytes().Length.Should().BeLessThan(bytes.Length);
    }

    [Fact]
    public void An_object_stream_that_claims_more_objects_than_it_could_hold_serves_those_it_lists_and_allocates_nothing_for_the_rest()
    {
        // A billion objects in /N, and a header of four bytes: the tables grow with the pairs read, not with /N — what a /N
        // of one allocates (#160). That they start no larger than the header can hold, the header's own test holds.
        var allocated = Allocations.Least(
            () => new PdfReader().Open(Claiming(1_000_000_000)),
            document => Measure(() => document.GetObject(new PdfObjectId(6))),
            out var document,
            out var six);
        var honest = Allocations.Least(() => new PdfReader().Open(Claiming(1)), document => Measure(() => document.GetObject(new PdfObjectId(6))), out var opened, out _);
        opened.Dispose();

        using (document)
        {
            six.Should().BeOfType<PdfDictionary>();
            allocated.Should().BeLessThan(honest + 4096, "the header lists one pair, whatever its /N says");
            document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
                "Object stream 5 has a header that ends after 1 of the 1000000000 objects its /N declares; only the first 1 of its 1000000000 objects can be read from it.");
        }
    }

    [Fact]
    public void An_object_stream_header_s_tables_start_no_larger_than_its_bytes_can_hold()
    {
        // A header of four bytes and a /N of a billion: the header holds one pair at most, so the tables start at one, not
        // at 1,024 (#160).
        var data = Encoding.ASCII.GetBytes("6 0 <<>>");

        var allocated = Allocations.Least(() => ObjectStreamHeader.Read(data, 1_000_000_000, 4, cutByGuard: false), out var read);

        read.Count.Should().Be(1);
        read.Fault.Should().Be(ObjectStreamHeaderFault.Ended);
        allocated.Should().BeLessThanOrEqualTo(2 * (sizeof(int) + 32), "two tables of one pair each");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_000)]
    [InlineData(1_000_000)]
    public void A_length_the_file_cannot_hold_is_settled_by_the_endstream_found_without_reaching_a_guard(int dataLength)
    {
        // "/Length 2147483647", the data, its endstream, then an object of 17 MB: the window grew to MaxObjectLength to
        // settle a length the file cannot hold, read 21.5 MB, reported limit.object and marked the object cut, though its
        // data was found whole, and threw under ThrowOnLimit (#174). The endstream found settles it, the data read once.
        var data = dataLength == 0 ? "short" : new string('d', dataLength);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Length 2147483647 >>\nstream\n" + data + "\nendstream")
            .WithObject(6, "(" + new string('p', 17 * 1024 * 1024) + ")")
            .BuildClassic(rootNumber: 1);

        foreach (var throwOnLimit in new[] { false, true })
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = throwOnLimit }).Open(source, ownsSource: false);
            var opened = source.BytesRead;
            var stream = document.GetObject(new PdfObjectId(5)).AsStream().Required();

            stream.Data.Length.Should().Be(data.Length);
            document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
                string.Create(CultureInfo.InvariantCulture, $"The stream declared 2147483647 bytes but ended after {data.Length}."));
            document.Reader.IsCutAtLimit(5).Should().BeFalse();
            (source.BytesRead - opened).Should().BeLessThan(data.Length + (4L * PdfFileReader.InitialObjectWindow), "the data, read once");
        }
    }

    [Fact]
    public void Many_lengths_the_file_cannot_hold_read_the_file_once_not_once_each()
    {
        // Fifty such streams before an object of 17 MB: each grew its window to MaxObjectLength, and the reader read the
        // file sixty times over (#174).
        const int Streams = 50;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var k = 0; k < Streams; k++)
        {
            builder.WithObject(10 + k, "<< /Length 2147483647 >>\nstream\nshort\nendstream");
        }

        var file = builder.WithObject(100, "(" + new string('p', 17 * 1024 * 1024) + ")").BuildClassic(rootNumber: 1);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        for (var k = 0; k < Streams; k++)
        {
            document.GetObject(new PdfObjectId(10 + k)).AsStream().Required().Data.Length.Should().Be(5);
        }

        (source.BytesRead - opened).Should().BeLessThan(Streams * 2L * PdfFileReader.InitialObjectWindow, "a window and a few bytes for each");
        document.Diagnostics.Should().HaveCount(Streams).And.OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Fact]
    public void A_stream_whose_endobj_follows_its_length_without_endstream_reads_no_further_than_its_window_whatever_follows()
    {
        // iPRES's t02-05-01-014 before an object of 20 MB: no endstream after the data, which the window held, so it grew to
        // MaxObjectLength looking for one, took 16 MB as the data of a 68-byte stream, reported limit.object and marked the
        // object cut (#174). Its endobj plays the endstream's part.
        var data = new string('d', 68);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Length 68 >>\nstream\n" + data + "\r\n\n")
            .WithObject(6, "(" + new string('p', 20 * 1024 * 1024) + ")")
            .BuildClassic(rootNumber: 1);

        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        document.GetObject(new PdfObjectId(5)).AsStream().Required().Data.Length.Should().Be(68);

        (source.BytesRead - opened).Should().BeLessThanOrEqualTo(
            PdfFileReader.InitialObjectWindow + PdfFileReader.ByteBeforeRow, "the window holds the object and what follows it");
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.StreamTruncated);
        document.Reader.IsCutAtLimit(5).Should().BeFalse();
    }

    [Fact]
    public void A_length_the_file_cannot_hold_with_no_endstream_takes_the_rest_of_the_file_without_reaching_a_guard()
    {
        // "/Length 2147483647" and 20 MB of data to the end of the file, with no endstream and no endobj: the window grew to
        // MaxObjectLength and the guard was reported (#174). The data runs to the end of the file, the object without its
        // endobj, as for any stream the end of the file cuts.
        var text = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n" +
            "5 0 obj\n<< /Length 2147483647 >>\nstream\n";
        var file = Encoding.ASCII.GetBytes(text + new string('d', 20 * 1024 * 1024));

        using var document = new PdfReader().Open(file);
        var stream = document.GetObject(new PdfObjectId(5)).AsStream().Required();

        stream.Data.Length.Should().Be(20 * 1024 * 1024);
        document.Diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.StreamTruncated).Which.Message.Should().Be(
            "The stream declared 2147483647 bytes, and no endstream follows its data before the end of the file; the 20971520 bytes to the end of the file are taken as its data.");
        document.Diagnostics.Should().NotContain(d => d.Code.Value.StartsWith("limit.", StringComparison.Ordinal));
        document.Reader.IsCutAtLimit(5).Should().BeFalse();
        document.Reader.IsEndObjMissing(5, out _).Should().BeTrue();
    }

    [Fact]
    public void Sections_whose_lengths_name_one_object_a_guard_cut_read_it_once()
    {
        // A hundred cross-reference streams, chained by /Prev, each with /Length 5 0 R and rows that spell an endstream
        // first; the newest table places object 5, which holds 28 then a string of 2,000,000 spaces, past MaxObjectLength:
        // the cut falls in the string, the 28 before it whole and no reference's number, which a cut in white space after it
        // would drop (#262). Each section takes its data again to the 28 the cut left, which an endstream confirms, and the
        // chain goes on: the cut object was read again for each section, and opening read the file several times over
        // (#224). Each section's rows that spell the endstream, of reserved types, are reported once for it (#221).
        const int Sections = 100;
        var file = new HandWrittenFile(version: "1.5");
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var five = file.Object(5, "28 (" + new string(' ', 2_000_000) + ")");
        var rows = Row(1, one) + Row(1, two);
        long previous = -1;

        for (var k = 0; k < Sections; k++)
        {
            var at = file.Position;
            var prev = previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous}");
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"{100 + k} 0 obj\n<< /Type /XRef /Size 200 /W [1 4 2] /Index [8 2 1 2] /Root 1 0 R /Length 5 0 R{prev} >>\nstream\n"));
            file.Raw("\nendstream\0\0\0\0" + rows + "\nendstream\nendobj\n");
            previous = at;
        }

        var table = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{five:D10} 00000 n\r\ntrailer\n<< /Size 200 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 64 * 1024 } };

        using var document = new PdfReader(options).Open(source, ownsSource: false);

        document.Reader.Structure.Sections.Should().HaveCount(Sections + 1).And.OnlyContain(section => !section.CutByLimit);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            [.. Enumerable.Repeat(PdfDiagnosticCode.XRefEntryReserved, Sections), PdfDiagnosticCode.LimitObject]);
        source.BytesRead.Should().BeLessThan(bytes.Length);

        static string Row(int type, long offset) => string.Concat(
            (char)type, (char)((offset >> 24) & 0xFF), (char)((offset >> 16) & 0xFF), (char)((offset >> 8) & 0xFF), (char)(offset & 0xFF), '\0', '\0');
    }

    [Fact]
    public void A_deferred_length_s_data_with_no_endstream_makes_its_section_malformed_reading_the_file_a_few_times()
    {
        // A cross-reference stream whose /Length only it indexes, 3 MB of rows, and its endstream misspelled: its search
        // reads the data to the end of the file, and its section is malformed — the file's fault, no guard's (#220). The
        // rebuild scans the file, and its stream, its length read then, is searched again: the file is read about four
        // times, as its sound twin is twice — the search and the decoding.
        var file = ChainFiles.AloneWithIndirectLength(padding: 450_000);
        file[(int)PdfTemplate.OffsetOf(file, "endstream")] = (byte)'x';
        using var source = new StrictCountingSource(file);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.Reader.Structure.Sections.Should().ContainSingle().Which.State.Should().Be(XRefSectionState.Malformed);
        document.Diagnostics.Should().NotContain(d => d.Code.Value.StartsWith("limit.", StringComparison.Ordinal));
        source.BytesRead.Should().BeLessThan(5L * file.Length);
    }

    [Theory]
    [InlineData("streams")]
    [InlineData("object streams")]
    [InlineData("rows at a space before each header")]
    [InlineData("rows at a comment before each header")]
    [InlineData("rows at a comment longer than a first read before each header")]
    [InlineData("rows at a header's digits after a letter")]
    [InlineData("a row inside a number before each header")]
    [InlineData("rows a byte before each header")]
    [InlineData("a row where no header starts before each header")]
    [InlineData("65 rows where no header starts before each header")]
    public void Streams_whose_data_share_a_stretch_of_a_file_read_it_a_bounded_number_of_times(string shape)
    {
        // Two hundred streams, each header inside the data of the one before, every /Length confirmed by the one endstream
        // a megabyte on: reading each one's raw data from a file read the whole stretch again, 199 times the file, and
        // validating two hundred object streams so nested read it 387 times (#280). Once the lengths taken unread have kept
        // as much of the file as they may, each one's data ends at the first of the places the index gives inside it that a
        // header starts at, or at the first, and the last, which holds none, reads empty. Whatever lies at the place, the
        // data ends there: rows at white space or a comment before each header, at its digits a letter goes before, a byte
        // before it, or rows of numbers no object has before it — inside another number, or where no header starts — each
        // kept every stream whole, the stretch read once for each, and nothing said, where a header at the first place alone
        // counted.
        const int Streams = 200;
        var (lead, rowShift, decoys, decoyAt) = shape switch
        {
            "rows at a space before each header" => ("  ", -2, 0, 0),
            "rows at a comment before each header" => ("%c\n", -3, 0, 0),
            "rows at a comment longer than a first read before each header" => ("%" + new string('c', 80) + "\n", -82, 0, 0),
            "rows at a header's digits after a letter" => ("x", 0, 0, 0),
            "a row inside a number before each header" => ("98 0 obj ", 0, 1, 1),
            "rows a byte before each header" => ("", -1, 0, 0),
            "a row where no header starts before each header" => ("y ", 0, 1, 0),
            "65 rows where no header starts before each header" => (new string('y', 65) + " ", 0, 65, 0),
            _ => ("", 0, 0, 0),
        };
        var objectStreams = shape == "object streams";
        var file = Overlapping(
            Streams, filler: 1024 * 1024, objectStreams, lead: lead, rowShift: rowShift, decoys: decoys, decoyAt: decoyAt);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        if (objectStreams)
        {
            new PdfValidator().Validate(document);
        }
        else
        {
            for (var k = 0; k < Streams; k++)
            {
                document.GetObject(new PdfObjectId(3 + k)).AsStream().Required().GetRawBytes();
            }
        }

        (source.BytesRead - opened).Should().BeLessThan(
            ((PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + 1) * file.Length) + (4L * Streams * PdfFileReader.InitialObjectWindow),
            "the data of the streams read before the reader looks and of those kept overlapping, and a few windows for each object");
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Fact]
    public void Streams_whose_length_a_guard_cut_and_whose_data_share_a_stretch_of_a_file_read_it_a_bounded_number_of_times()
    {
        // A hundred streams, each header a space past where the data of the one before starts, each /Length object 999, which
        // MaxObjectLength cuts in a string after the integer it starts with, 256 KB, whole and no reference's number, that
        // each stream's own endstream follows: the integer was taken for each stream's length unchecked, and reading each
        // one's raw data read the stretch again, 90 times the file. It is a declared length, the cut object holding it whole
        // (#425), weighed as one is: past what the lengths taken unread may keep, the data ends at the header the index places
        // inside it, which is said; the last, inside whose data the index places nothing, reads empty (#280).
        const int Streams = 100;
        const int Length = 256 * 1024;
        var file = OverlappingWithCutLength(Streams, Length);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 16 * 1024 } };
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;
        var streams = new PdfStream[Streams];

        for (var k = 0; k < Streams; k++)
        {
            streams[k] = document.GetObject(new PdfObjectId(3 + k)).AsStream().Required();
            streams[k].GetRawBytes();
        }

        (source.BytesRead - opened).Should().BeLessThan(
            ((PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + 1) * file.Length) + (4L * Streams * PdfFileReader.InitialObjectWindow),
            "the data of the streams read before the reader looks and of those kept overlapping, and a few windows for each object");
        var first = Array.FindIndex(streams, stream => stream.Data.Length != Length);
        first.Should().BePositive();
        streams[first..^1].Should().OnlyContain(stream => stream.Data.Length == 1 && !stream.Data.CutByGuard, "the last holds no other header");
        streams[^1].Data.Length.Should().Be(0);
        streams[..first].Should().OnlyContain(stream => !stream.Data.EndUnproven);
        streams[first..].Should().OnlyContain(stream => stream.Data.EndUnproven);
        var at = streams[first].Data.Position;
        var lastAt = streams[^1].Data.Position;
        var reports = document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.StreamLengthInvalid).ToList();
        reports.Should().HaveCount(Streams - first)
            .And.ContainSingle(d => d.Position == at).Which.Message.Should().Be(string.Create(
                CultureInfo.InvariantCulture,
                $"The stream declared {Length} bytes, which an endstream follows, but the index places an object inside the data, at {at + 1}, and the 1 byte up to it is taken as the stream's data, the streams that overlap having kept as much of the file as they may."));
        reports.Should().ContainSingle(d => d.Position == lastAt).Which.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The stream declared {Length} bytes, which an endstream follows, but the stream's data reads empty, the streams that overlap having kept as much of the file as they may."));
        document.Reader.TryGetStreamLengthFault(3 + first, out var fault).Should().BeTrue();
        fault.Should().Be(new StreamLengthFault
        {
            Form = StreamLengthForm.Integer,
            Reference = new PdfObjectId(999),
            Declared = Length,
            Taken = 1,
            Found = Length,
            EndStream = EndStreamState.PastPlacedObject,
            NextObject = at + 1,
            DataStart = at,
        });
    }

    [Theory]
    [InlineData("rows past the file, so that a rebuild places the streams")]
    [InlineData("lengths a rebuild lengthens once the streams were counted short")]
    [InlineData("headers in a string of the dictionary before")]
    [InlineData("lengths no endstream follows, kept without a search")]
    [InlineData("lengths a guard cut, the data to the end of the file taken without a search")]
    [InlineData("an object placed near the far endstream")]
    [InlineData("headers on one comment line before one body")]
    public void Streams_whose_lengths_are_taken_unread_and_whose_data_share_a_stretch_read_it_a_bounded_number_of_times(string shape)
    {
        // Two hundred streams whose data each run to one endstream a megabyte on, every length taken without reading where
        // the data ends — confirmed by that endstream, or kept without a search once the searches read as much of the file as
        // they may. Reading each one's raw data read the stretch again, about 200 times the file, where nothing the reader
        // weighed placed an object inside the data: an index rebuilt after the chain was read, a length counted short that a
        // rebuild lengthened, headers that all lie before the first data start, one body that many headers name, lengths
        // taken without a search; or where one object placed inside every stream's data, near its end, let each keep nearly
        // all of it. Each length is counted once for each object and place its data starts at, whatever the indexes place:
        // past what such streams may keep whole, the data ends at a header placed inside it while what it keeps fits a
        // second allowance, or reads empty, and says so (#280). Headers nested in strings are written short enough that each
        // dictionary closes within the window its load starts with, which reads it whole whatever rows it holds (#387).
        const int Streams = 200;
        const int Filler = 1024 * 1024;
        var first = 10;
        var junk = 0;
        var lengthened = shape.StartsWith("lengths a rebuild", StringComparison.Ordinal);
        var guarded = shape.Contains("guard", StringComparison.Ordinal);
        var file = shape switch
        {
            "rows past the file, so that a rebuild places the streams" => OverlappingRebuilt(Streams, Filler),
            "headers in a string of the dictionary before" => NestedInStrings(Streams, Filler, lengthDigits: 7),
            "lengths no endstream follows, kept without a search" => NestedInStrings(Streams, Filler, shortBy: 1, lengthDigits: 7),
            "an object placed near the far endstream" => NestedInStrings(Streams, Filler, placedFromEnd: 100, lengthDigits: 7),
            "headers on one comment line before one body" => HeadersOnOneCommentLine(Streams, Filler),
            _ when guarded => NestedInStrings(Streams, Filler, lengthObject: "5" + new string(' ', 20_000)),
            _ => OverlappingLengthened(Streams, Filler, out first, out junk),
        };
        var options = guarded ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 16 * 1024 } } : null;
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        if (lengthened)
        {
            // Six streams over the whole stretch start the count; the others, read with their short lengths, are counted so;
            // a load of a number whose row places another object rebuilds the index, which keeps the last definition of each
            // length, up to the far endstream.
            for (var number = 3; number < first - 6; number++)
            {
                document.GetObject(new PdfObjectId(number)).AsStream().Required().GetRawBytes();
            }

            for (var k = 0; k < Streams; k++)
            {
                document.GetObject(new PdfObjectId(first + k)).AsStream().Required().GetRawBytes();
            }

            document.GetObject(new PdfObjectId(junk));
            document.Reader.WasRepaired.Should().BeTrue();
        }

        for (var k = 0; k < Streams; k++)
        {
            document.GetObject(new PdfObjectId(first + k)).AsStream().Required().GetRawBytes();
        }

        (source.BytesRead - opened).Should().BeLessThan(
            ((PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + PdfFileReader.OverlapCutPasses + PdfFileReader.EndStreamSearchPasses + 2) * file.Length) +
                (4L * Streams * PdfFileReader.InitialObjectWindow),
            "the data served before the reader counts, kept whole and kept up to a header, what the searches and a rebuild read, and a few windows for each object");
        document.Diagnostics.Should().Contain(d => d.Code == PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Theory]
    [InlineData("a wrong length, the endstream found", 200)]
    [InlineData("a wrong length, the endstream found", 800)]
    [InlineData("no length, the endstream found", 200)]
    [InlineData("a length a guard cut, the endstream found", 200)]
    [InlineData("a length its object's endobj follows, no endstream", 200)]
    [InlineData("a short length, its object's endobj ending the data before the next object", 200)]
    [InlineData("a length no endstream nor endobj follows", 200)]
    [InlineData("a length a guard cut, no endstream before a header the data holds", 200)]
    [InlineData("no length nor endstream, the data to the end of the file", 200)]
    public void One_body_that_many_numbers_read_through_one_search_serves_a_bounded_multiple_of_the_file_and_says_so(string shape, int headers)
    {
        // Many headers on one comment line, every number's load reading the one body after it, whose /Length is wrong, absent
        // or cut by a guard, or which lost its endstream: where its data ends is searched once, for the first number read, and
        // every other number took that search's answer, the whole stretch — 198 times the file served for 200 headers. For
        // any number but the one it was made for, that answer is a length taken without reading where the data ends, counted
        // as the others are: past what such lengths may keep, the data reads empty, which is said once, besides what the
        // search found; the number that searched keeps its data, parsed again once the cache let it go too (#280).
        const int Filler = 1024 * 1024;
        var lengthObject = "5" + new string(' ', 20_000);
        var file = shape switch
        {
            "a wrong length, the endstream found" => HeadersOnOneCommentLine(headers, Filler, "/Length 7"),
            "no length, the endstream found" => HeadersOnOneCommentLine(headers, Filler, string.Empty),
            "a length a guard cut, the endstream found" => HeadersOnOneCommentLine(headers, Filler, "/Length 999 0 R", lengthObject: lengthObject),
            "a length its object's endobj follows, no endstream" => HeadersOnOneCommentLine(headers, Filler, tail: "\nendobj\n"),
            "a short length, its object's endobj ending the data before the next object" =>
                HeadersOnOneCommentLine(headers, Filler, "/Length 7", "\nendobj\n", placedAfter: true),
            "a length no endstream nor endobj follows" => HeadersOnOneCommentLine(headers, Filler, tail: "\n"),
            "a length a guard cut, no endstream before a header the data holds" =>
                HeadersOnOneCommentLine(headers, Filler, "/Length 999 0 R", "\n9 0 obj\n[1]\nendobj\n", lengthObject),
            _ => HeadersOnOneCommentLine(headers, Filler, string.Empty, "\n"),
        };
        var nine = Encoding.Latin1.GetString(file).IndexOf("\n9 0 obj", StringComparison.Ordinal) + 1;
        var declared = string.Create(CultureInfo.InvariantCulture, $"The stream declared {Filler} bytes");
        const string Guard = "The stream's /Length names object 999 0, which one of the reader's limits cut";
        var expected = shape switch
        {
            "a wrong length, the endstream found" => Found("The stream declared 7 bytes"),
            "no length, the endstream found" => Found("The stream has no /Length"),
            "a length a guard cut, the endstream found" => Found(Guard),
            "a length its object's endobj follows, no endstream" => Missing(declared, "before the end of the file"),
            "a short length, its object's endobj ending the data before the next object" =>
                Missing("The stream declared 7 bytes", string.Create(CultureInfo.InvariantCulture, $"before the next object, at {nine}")),
            "a length no endstream nor endobj follows" => Missing(declared, "before the end of the file"),
            "a length a guard cut, no endstream before a header the data holds" =>
                Missing(Guard, string.Create(CultureInfo.InvariantCulture, $"before the next object, at {nine}")),
            _ => Missing("The stream has no /Length", "before the end of the file"),
        };
        var guarded = shape.Contains("guard", StringComparison.Ordinal);
        var options = PdfReaderOptions.Default with
        {
            ObjectCacheCapacity = 4,
            Limits = guarded ? PdfReaderLimits.Default with { MaxObjectLength = 16 * 1024 } : PdfReaderLimits.Default,
        };
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;
        var streams = new PdfStream[headers];
        long served = 0;

        for (var k = 0; k < headers; k++)
        {
            streams[k] = document.GetObject(new PdfObjectId(10 + k)).AsStream().Required();
            served += streams[k].GetRawBytes().Length;
        }

        var bound = ((PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + PdfFileReader.OverlapCutPasses + PdfFileReader.EndStreamSearchPasses + 2) * file.Length) +
            (4L * headers * PdfFileReader.InitialObjectWindow);
        served.Should().BeLessThan(bound, "the data served before the reader counts, kept whole and kept up to a header, and what the searches read");
        (source.BytesRead - opened).Should().BeLessThan(bound, "the data served, and a few windows for each object");
        streams[0].Data.Length.Should().BeGreaterThanOrEqualTo(Filler, "the number that searched read where its data ends");
        streams[^1].Data.Length.Should().Be(0);
        streams[^1].Data.EndUnproven.Should().BeTrue();
        streams[0].Data.EndUnproven.Should().Be(!shape.EndsWith("the endstream found", StringComparison.Ordinal));
        document.Reader.IsEndObjMissing(10 + headers - 1, out _).Should().BeFalse("where the object ends is unknown");
        var reports = document.Diagnostics.Where(d => d.Position == streams[0].Data.Position).ToList();
        reports.Should().HaveCount(guarded ? 1 : 2, "what the search found is said, but of a length a guard hid, and so is the first data read empty");
        reports[^1].Code.Should().Be(PdfDiagnosticCode.StreamLengthInvalid);
        reports[^1].Message.Should().Be(expected);
        var again = document.GetObject(new PdfObjectId(10)).AsStream().Required();
        again.Should().NotBeSameAs(streams[0], "the cache let it go, and it was parsed again");
        again.Data.Length.Should().Be(streams[0].Data.Length, "the number the search was made for read where its data ends");

        static string Found(string described) => string.Create(
            CultureInfo.InvariantCulture,
            $"{described}; an endstream ends its data after {Filler} bytes, but the stream's data reads empty, the streams that overlap having kept as much of the file as they may.");

        static string Missing(string described, string where) =>
            $"{described}, and no endstream follows its data {where}, but the stream's data reads empty, the streams that overlap having kept as much of the file as they may.";
    }

    [Fact]
    public void Object_streams_that_many_numbers_read_as_one_body_through_one_search_validate_reading_a_bounded_multiple_of_the_file()
    {
        // Two hundred headers on one comment line, each an object stream of one member a cross-reference stream places, every
        // number's load reading the one body after them, which has no /Length: its search was made once, and validating the
        // file decoded the whole stretch for every number, 190 times the file read. Past what lengths taken unread may keep,
        // a number's data reads empty, and its member null (#280).
        const int Headers = 200;
        const int Filler = 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var origin = file.Position;
        var text = new StringBuilder();

        for (var k = 0; k < Headers; k++)
        {
            rows[10 + k] = (1, origin + text.Length, 0);
            rows[5000 + k] = (2, 10 + k, 0);
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 % ");
        }

        const string Member = "5000 0 ";
        text.Append(CultureInfo.InvariantCulture, $"\nobj << /Type /ObjStm /N 1 /First {Member.Length} >> stream\n")
            .Append(Member).Append("<< >>").Append(' ', Filler).Append("\nendstream\nendobj\n");
        file.Raw(text.ToString());
        file.CrossReferenceStream(9000, 9001, rows, "/Root 1 0 R");
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        new PdfValidator().Validate(document);

        (source.BytesRead - opened).Should().BeLessThan(
            ((PdfFileReader.UncountedUnreadPasses + PdfFileReader.OverlapKeptPasses + PdfFileReader.OverlapCutPasses + PdfFileReader.EndStreamSearchPasses + 2) * bytes.Length) +
                (4L * Headers * PdfFileReader.InitialObjectWindow),
            "the data decoded before the reader counts, kept whole and kept up to a header, what the searches read, and a few windows for each object");
        document.Diagnostics.Should().Contain(d =>
            d.Code == PdfDiagnosticCode.StreamLengthInvalid && d.Message.EndsWith("the streams that overlap having kept as much of the file as they may.", StringComparison.Ordinal));
    }

    [Fact]
    public void An_object_stream_header_s_tables_grow_no_larger_than_its_bytes_can_hold()
    {
        // 1,100 pairs, each of object 1, and a /N of a billion: the header's 6,590 bytes hold 1,647 pairs at most, so the
        // tables grow from 1,024 to that, not to 2,048, before they are trimmed to the pairs read (#160).
        var header = new StringBuilder();

        for (var pair = 0; pair < 1100; pair++)
        {
            header.Append(CultureInfo.InvariantCulture, $"1 {pair} ");
        }

        var data = Encoding.ASCII.GetBytes(header.ToString() + new string(' ', 1100));
        var first = header.Length;
        var room = (first + 1) / 4;
        room.Should().BeInRange(1101, 2047);

        var allocated = Allocations.Least(() => ObjectStreamHeader.Read(data, 1_000_000_000, first, cutByGuard: false), out var read);

        read.Count.Should().Be(1100);
        read.Fault.Should().Be(ObjectStreamHeaderFault.Ended);
        allocated.Should().BeLessThanOrEqualTo((2L * (1024 + room + 1100) * sizeof(int)) + (6 * 32), "the tables are 1,024, then the header's room, then the pairs read");
    }

    [Fact]
    public void An_object_stream_whose_N_its_blank_header_cannot_hold_allocates_no_table_for_it()
    {
        // Four megabytes of blanks before /First, and a /N of a million: the reader and the validator read no pair, and
        // allocate what decoding the stream takes, as for a /N of one, not tables sized by /N (#160).
        const int First = 4 * 1024 * 1024;
        var lying = BlankHeader(First, (First / 4) + 1);
        var honest = BlankHeader(First, 1);

        var reading = Allocations.Least(() => new PdfReader().Open(lying), Read, out var opened, out var six);
        var readingHonest = Allocations.Least(() => new PdfReader().Open(honest), Read, out var openedHonest, out _);
        var validating = Allocations.Least(() => new PdfReader().Open(lying), Validate, out var validated, out var report);
        var validatingHonest = Allocations.Least(() => new PdfReader().Open(honest), Validate, out var validatedHonest, out _);

        using (opened)
        using (openedHonest)
        using (validated)
        using (validatedHonest)
        {
            six.Should().BeSameAs(PdfNull.Instance);
            reading.Should().BeLessThan(readingHonest + (64 * 1024), "nothing is allocated in proportion to /N");
            validating.Should().BeLessThan(validatingHonest + (64 * 1024), "the validator reads the header as the reader does");
            report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeTrue();
        }

        static PdfObject Read(PdfDocument document) => Measure(() => document.GetObject(new PdfObjectId(6)));

        static PdfValidationReport Validate(PdfDocument document) => Measure(() => new PdfValidator().Validate(document));

        static byte[] BlankHeader(int first, int count)
        {
            var file = new HandWrittenFile(version: "1.5");
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
            {
                [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
                [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            };
            var data = Compress(Encoding.ASCII.GetBytes(new string(' ', first) + "<<>>"));
            rows[5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {count} /First {first} /Filter /FlateDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
            rows[6] = (2, 5, 0);
            file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R");
            return file.Bytes;
        }
    }

    [Fact]
    public void An_object_stream_that_lists_one_offset_over_and_over_keeps_one_member()
    {
        // A million pairs "1 0 ", every member at the same offset: the header ends at the second, whose offset does not
        // follow the first's, and the stream weighs its data and one pair, not a million (#160).
        const int Pairs = 1_000_000;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var decoded = string.Concat(Enumerable.Repeat("1 0 ", Pairs)) + "<<>>";
        var data = Compress(Encoding.ASCII.GetBytes(decoded));
        rows[5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {Pairs} /First {4 * Pairs} /Filter /FlateDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
        rows[6] = (2, 5, 0);
        file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);

        Measure(() => document.GetObject(new PdfObjectId(6))).Should().BeSameAs(PdfNull.Instance);
        document.Reader.ObjectStreamBytes.Should().Be(decoded.Length + 16);
        document.Diagnostics.Should().ContainSingle().Which.Message.Should().Be(
            "Object stream 5 has a header that lists object 1 at offset 0, not past the offset of the object before it, 0, after 1 of the 1000000 objects its /N declares; only the first 1 of its 1000000 objects can be read from it.");
    }

    [Fact]
    public void A_member_of_millions_of_arrays_is_read_no_further_than_MaxObjectLength()
    {
        // Eight megabytes of "[]" in one member, from a file of a few kilobytes: read whole, it allocated some 370 MB. Read
        // to a bound of 256 KB, it allocates in proportion to the bound, and the guard says so (#160).
        const int Pairs = 4 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var decoded = new byte[4 + 1 + (2 * Pairs) + 1];
        "4 0 ["u8.CopyTo(decoded);

        for (var i = 5; i < decoded.Length - 1; i += 2)
        {
            decoded[i] = (byte)'[';
            decoded[i + 1] = (byte)']';
        }

        decoded[^1] = (byte)']';
        var data = Compress(decoded);
        rows[5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
        rows[4] = (2, 5, 0);
        file.CrossReferenceStream(6, 7, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 * 1024 } };

        var allocated = Allocations.Least(
            () => new PdfReader(options).Open(file.Bytes),
            document => Measure(() => document.GetObject(new PdfObjectId(4))),
            out var opened,
            out var four);

        using (opened)
        {
            four.AsArray().Required().Count.Should().BeLessThanOrEqualTo(128 * 1024, "the bound holds 128 Ki pairs, the last one cut");
            allocated.Should().BeLessThan(128L * 1024 * 1024, "the stream is decoded, and its member read to the bound, not whole");
            opened.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject);
        }
    }

    [Fact]
    public void A_stream_inside_an_object_stream_is_not_decoded_whatever_it_would_decode_to()
    {
        // A member written as a stream whose data inflates to 50 MB: under a bound of 1 MB and ThrowOnLimit, it decoded whole,
        // with no report, under the default guard, once a caller decoded what the reader served. It now reads as null, and
        // its data is never decoded (#161).
        var zeros = Compress(new byte[50 * 1024 * 1024]);
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Big 7 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var data = Compress(Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"7 0 << /Filter /FlateDecode /Length {zeros.Length} >>stream\n{Encoding.Latin1.GetString(zeros)}\nendstream")));
        rows[5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
        rows[7] = (2, 5, 0);
        file.CrossReferenceStream(6, 8, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 * 1024 } };

        var allocated = Allocations.Least(
            () => new PdfReader(options).Open(file.Bytes),
            document => Measure(() =>
            {
                // A caller decodes the stream it is given: that is where a member's data was decoded.
                var value = document.GetObject(new PdfObjectId(7));
                _ = (value as PdfStream)?.Decode();
                return value;
            }),
            out var opened,
            out var seven);

        using (opened)
        {
            seven.Should().BeSameAs(PdfNull.Instance);
            allocated.Should().BeLessThan(4L * 1024 * 1024, "the object stream is decoded, and its member's data is not");
            opened.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.ObjectStreamMemberStream);
        }
    }

    [Fact]
    public void An_object_stream_of_members_one_byte_apart_reads_each_to_the_next_one_s_start_in_time()
    {
        // A hundred and sixty thousand members, each an open bracket the next one's start closes: read to the end of the
        // data, they took a minute together (#200). Each is reported, and the report formats a message only while the
        // diagnostics keep it.
        const int Members = 160_000;
        var file = MembersOneByteApart(Members);
        using var document = new PdfReader().Open(file);

        var arrays = Measure(() =>
        {
            var read = 0;

            for (var i = 0; i < Members; i++)
            {
                read += document.GetObject(new PdfObjectId(1000 + i)) is PdfArray { Count: 0 } ? 1 : 0;
            }

            return read;
        });

        arrays.Should().Be(Members);
        document.Diagnostics.Should().OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.SyntaxTruncatedObject);
        document.Diagnostics[0].Message.Should().StartWith("The next member of the object stream started inside an array, which was never closed.");
    }

    [Fact]
    public void The_object_stream_budget_weighs_the_header_tables_with_the_data()
    {
        // Each member costs its number and its offset, and its place in the lookup an entry's wrong index builds (#160).
        const int Members = 1000;
        var file = ObjectStreams(streams: 1, decodedLength: 0, objectsPerStream: Members, everyIndexWrong: false);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(PackedNumber(0, 0, Members))).AsDictionary().Required();

        var decoded = document.GetObject(new PdfObjectId(StreamNumber(0))).AsStream().Required().Decode().Length;
        document.Reader.ObjectStreamBytes.Should().Be(decoded + (16L * Members));
    }

    [Fact]
    public void Reads_streams_whose_length_names_a_name_of_millions_of_characters_within_an_allocation_budget()
    {
        // #159's shape, scaled down: an object stream inflates to a name of 4M characters, and four streams take it as
        // their /Length. Each report quotes the name's first 127 bytes, never a copy of the whole.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "/" + new string('A', 4 * 1024 * 1024))
            .WithObject(6, "<< /Length 5 0 R >>\nstream\nabc\nendstream")
            .WithObject(7, "<< /Length 5 0 R >>\nstream\nabc\nendstream")
            .WithObject(8, "<< /Length 5 0 R >>\nstream\nabc\nendstream")
            .WithObject(9, "<< /Length 5 0 R >>\nstream\nabc\nendstream")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5], compressObjectStream: true);
        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(5));

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        Measure(() =>
        {
            for (var number = 6; number <= 9; number++)
            {
                _ = document.GetObject(new PdfObjectId(number));
            }

            return 0;
        });
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        allocated.Should().BeLessThan(2 * 1024 * 1024, "a report quotes 127 bytes of the name, whatever its length");
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.StreamLengthInvalid).Should().HaveCount(4)
            .And.OnlyContain(d => d.Message.Contains(" (the first 127 of 4194304 bytes)", StringComparison.Ordinal));
    }

    [Fact]
    public void Reads_fifty_streams_whose_length_names_one_long_name_within_an_allocation_budget()
    {
        // A diagnostic capacity of one keeps no message: what reading the streams costs is all that is left to bound.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "/" + new string('A', 1_000_000));

        for (var number = 6; number < 56; number++)
        {
            builder.WithObject(number, "<< /Length 5 0 R >>\nstream\nabc\nendstream");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { DiagnosticCapacity = 1 }).Open(builder.BuildClassic(rootNumber: 1));
        _ = document.GetObject(new PdfObjectId(5));

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var number = 6; number < 56; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        allocated.Should().BeLessThan(4 * 1024 * 1024, "no stream copies the name it takes for its length");

        // What the reader keeps of each stream's fault for the document's life is the name itself, not words about it.
        var name = document.GetObject(new PdfObjectId(5));
        for (var number = 6; number < 56; number++)
        {
            document.Reader.TryGetStreamLengthFault(number, out var fault).Should().BeTrue();
            fault.Kind.Should().Be("a name");
            fault.Value.Should().BeSameAs(name);
        }
    }

    [Fact]
    public void Decodes_a_stream_under_a_filter_name_of_a_million_characters_a_hundred_times_within_a_budget()
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.Get(new string('X', 1_000_000)));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory("abc"u8.ToArray()));
        var diagnostics = new PdfDiagnostics();
        _ = stream.Decode(diagnostics);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var time = 0; time < 100; time++)
        {
            _ = stream.Decode(diagnostics);
        }

        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        allocated.Should().BeLessThan(1024 * 1024, "each report quotes 127 bytes of the filter's name");
        diagnostics[0].Message.Should().StartWith("The filter /" + new string('X', 127) + " (the first 127 of 1000000 bytes)");
    }

    [Fact]
    public void Quotes_a_keyword_of_ten_megabytes_where_a_subsection_should_start_by_its_first_bytes()
    {
        // The table's window grows until it holds the keyword whole; what the section's fault keeps of it, and the
        // finding repeats, is 127 bytes and its length.
        var keyword = new string('k', 10 * 1024 * 1024);
        var file = PdfTemplate.SoundWith("{row:3}\ntrailer", "{row:3}\n" + keyword + "\ntrailer");

        using var document = new PdfReader().Open(file);
        var finding = new PdfValidator().Validate(document).Findings.Single(f => f.RuleId == PdfValidationRuleId.XRefSectionMalformed);

        finding.Message.Length.Should().BeLessThan(512);
        finding.Message.Should().Contain("it holds the keyword " + new string('k', 127) + " (the first 127 of 10485760 bytes) at offset ");
    }

    [Fact]
    public void Validating_an_object_whose_key_path_holds_megabyte_keys_stays_within_an_allocation_budget()
    {
        // Ten keys of a megabyte each lead to a reference to nothing. The finding names the path by its first and last
        // four keys, each quoted by its first 127 bytes, never by copies of the ten megabytes.
        var keys = new string[10];
        var value = new StringBuilder("99 0 R");

        for (var index = keys.Length - 1; index >= 0; index--)
        {
            keys[index] = new string((char)('A' + index), 1024 * 1024);
            value.Insert(0, "<< /" + keys[index] + " ").Append(" >>");
        }

        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 3 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, value.ToString())
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);
        _ = document.GetObject(new PdfObjectId(3));

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var findings = new PdfValidator().Validate(document).Findings;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        allocated.Should().BeLessThan(4 * 1024 * 1024, "a path quotes 127 bytes of each of the eight keys it keeps");
        var quoted = "/" + new string('A', 127) + " (the first 127 of 1048576 bytes)";
        findings.Single(f => f.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Message
            .Should().Contain("under " + quoted).And.Contain(" (2 steps) /" + new string('G', 127));
    }

    [Fact]
    public void Formats_no_message_for_the_faults_of_an_object_stream_member_once_the_diagnostics_are_full()
    {
        // A member of a million stray tokens meets a fault at each. Past the thousand entries kept, each is counted and
        // dropped, and its message, which names the member and the byte, is not built for nothing.
        var member = "[" + string.Concat(Enumerable.Repeat(") ", 1_000_000)) + "]";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, member)
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [3]);
        using var document = new PdfReader().Open(file);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var array = Measure(() => document.GetObject(new PdfObjectId(3)).AsArray().Required());
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        array.Count.Should().Be(1_000_000);
        document.Diagnostics.SuppressedCount.Should().BeGreaterThan(990_000);
        allocated.Should().BeLessThan(64 * 1024 * 1024, "a message is built only for an entry the diagnostics keep");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Quotes_no_number_beyond_what_a_real_can_hold_once_the_diagnostics_are_full(bool packed)
    {
        // Twenty thousand numbers of 310 digits, each read as null and reported. Past the thousand entries kept, each is
        // counted and dropped, and the quote of its first 127 bytes is not built for nothing: quoted, they allocated 24 and
        // 31 MB, against 4 and 8 MB once only the kept ones are.
        var numbers = "[" + string.Concat(Enumerable.Repeat("1" + new string('0', 309) + " ", 20_000)) + "]";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, numbers);
        using var document = new PdfReader().Open(packed ? builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [3]) : builder.BuildClassic(rootNumber: 1));

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var array = Measure(() => document.GetObject(new PdfObjectId(3)).AsArray().Required());
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        array.Count.Should().Be(20_000);
        document.Diagnostics.SuppressedCount.Should().BeGreaterThan(18_000);
        allocated.Should().BeLessThan(16 * 1024 * 1024, "a number is quoted only for an entry the diagnostics keep");
    }

    [Theory]
    [InlineData(false, "number")]
    [InlineData(true, "number")]
    [InlineData(false, "repeated key")]
    [InlineData(true, "repeated key")]
    [InlineData(false, "name")]
    [InlineData(true, "name")]
    [InlineData(false, "hexadecimal string")]
    [InlineData(true, "hexadecimal string")]
    [InlineData(false, "endobj")]
    public void Quotes_nothing_once_the_document_s_diagnostics_are_full_however_many_objects_hold_the_faults(bool packed, string fault)
    {
        // Twenty thousand objects, each holding a fault whose report quotes or counts something: a number of 310 digits, a
        // key given again, a name whose number sign is no escape, a hexadecimal string with stray bytes, an array an endobj
        // ends. Past the thousand entries the document keeps, each report is counted and dropped, and neither its quote nor
        // its message is built, whichever object makes it: built for each object, the numbers' allocated about 16 MB more than
        // objects as long without the fault. Each fault is set against the same object written soundly.
        var (faulty, sound) = fault switch
        {
            "number" => ("[1" + new string('0', 309) + "]", "[1" + new string(' ', 309) + "]"),
            "repeated key" => ("<< /LongerKeyName 1 /LongerKeyName 2 >>", "<< /LongerKeyName 1 /LongerKeyNamf 2 >>"),
            "name" => ("[/LongerName#zzWithASign]", "[/LongerName#20WithASign]"),
            "hexadecimal string" => ("[<41x42y43z44>]", "[<41 42 43 44>]"),
            _ => ("[1 2 3 ", "[1 2 3]"),
        };
        var extra = AllocatedReadingEveryObject(ManyObjects(packed, faulty)) - AllocatedReadingEveryObject(ManyObjects(packed, sound));

        extra.Should().BeLessThan(4 * 1024 * 1024, "a report the document's diagnostics drop is formatted for no object");
    }

    [Theory]
    [InlineData("trailer 5 0 R\n", "trailer 5 0\n")]
    [InlineData("trailer << /A << >>\nstream\nx\nendstream >>\n", "trailer << /A 1 >>\n")]
    public void Quotes_nothing_in_what_a_rebuild_s_scan_for_trailers_notes_once_the_diagnostics_are_full_however_many_keywords_make_a_note(string noted, string control)
    {
        // Twenty thousand trailer keywords and no table: opening rebuilds the index, whose scan for trailers parses what
        // follows each keyword, here a reference in the dictionary's place, or a dictionary a stream nested in it cuts
        // short, and notes it. Past the ten entries the document keeps, each note is counted and dropped, and neither the
        // keyword's offset nor the object's number is quoted for it: quoted for every keyword, the notes allocated some 310
        // and 330 bytes a keyword more than as many keywords followed by what makes no note, an integer or a sound
        // dictionary, where they now allocate some 30 bytes more and 30 fewer (#171).
        const int Keywords = 20_000;
        var options = PdfReaderOptions.Default with { DiagnosticCapacity = 10 };

        var allocated = AllocatedOpening(Keywords, noted, options, out var report);
        var extra = allocated - AllocatedOpening(Keywords, control, options, out var sound);

        sound.Should().NotContain(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal));
        report.SuppressedCount.Should().BeGreaterThanOrEqualTo(Keywords - 10);
        report.Where(diagnostic => diagnostic.Code.Value.StartsWith("syntax.", StringComparison.Ordinal)).Should().NotBeEmpty()
            .And.OnlyContain(diagnostic => diagnostic.Message.Contains("trailer keyword at offset ", StringComparison.Ordinal));
        extra.Should().BeLessThan(128L * Keywords, "a note the document's diagnostics drop is formatted for no keyword");
    }

    [Theory]
    [InlineData("/W [99 99 99]", "is malformed: it holds 0 rows where its /Index and /Size declare 5.")]
    [InlineData("/W [1 2147483647 2147483647]", "is malformed: it holds 0 rows where its /Index and /Size declare 5.")]
    [InlineData("/W [1 4294967300 2]", "is malformed: it holds 0 rows where its /Index and /Size declare 5.")]
    [InlineData("/W [9223372036854775807 9223372036854775807 9223372036854775807]", "is malformed: it holds 0 rows where its /Index and /Size declare 5.")]
    [InlineData("/W [1 -4294967300 2]", "cannot be read: its /W gives a field a negative width.")]
    [InlineData("/W [-9223372036854775808 4 2]", "cannot be read: its /W gives a field a negative width.")]
    public void Survives_a_cross_reference_stream_with_impossible_field_widths(string widths, string fault)
    {
        // The stream startxref names, so that its widths are read. Believed, [1 2147483647 2147483647] made a row length
        // that wrapped to -1, and slicing a row threw; narrowed to an int, 4294967300 was 4, and the rows read as [1 4 2] in
        // silence; summed in a long, three widths of 2^63 - 1 wrap. Each width is narrowed only once it is known to be
        // within the decoded data, and a row longer than the data is one the data does not hold: the section holds none of
        // the rows it declares, and the index is rebuilt. A negative width is no width (#158, #216).
        var sound = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildWithXRefStream(rootNumber: 1);
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(sound).Replace("/W [1 4 2]", widths, StringComparison.Ordinal));

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.Catalog.Required();
        document.WasRepaired.Should().BeTrue();
        new PdfValidator().Validate(document).Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.XRefSectionMalformed)
            .Which.Message.Should().EndWith(fault);
    }

    [Fact]
    public void A_cross_reference_stream_of_one_byte_rows_decoding_to_the_bound_indexes_no_more_entries_than_the_guard_allows()
    {
        // #164: /W [0 1 0] makes a row of one byte, an object at the offset that byte gives, and two Flate filters let a
        // few hundred bytes decode to the 256 MB bound itself, which no guard reports: 268,435,456 rows. Unguarded, the
        // index took one entry a row, 20 GB and more, and the process ran out of memory. The guard, lowered here to keep the
        // test light, stops the index at its bound, reported once, at the section. Decoding the 256 MB is what the rest
        // of the allocation is, whatever the guard.
        var file = OneByteRows(256 * 1024 * 1024, out var section);
        var limits = PdfReaderLimits.Default with { MaxIndexEntries = 1_000_000 };
        file.Length.Should().BeLessThan(2048);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var document = Measure(() => new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file));
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        document.ObjectCount.Should().Be(1_000_000);
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        var report = document.Diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.LimitIndexEntries);
        report.Position.Should().Be(section);
        report.Message.Should().Be(
            "The index reached 1000000 entries; the objects past them were not indexed. Raise PdfReaderLimits.MaxIndexEntries to read past it.");
        // Measured at 575,312,600 bytes twice on 2026-10-28, 5 % above: the index sized once for the guard's entries,
        // where the map it was before #155 took 595,837,384 sized once and 675,532,296 grown by doubling.
        allocated.Should().BeLessThan(604_080_000, "the index holds the guard's entries, and the decoded rows are read once");
    }

    [Fact]
    public void Blank_lines_among_a_table_s_rows_make_room_for_no_more_rows_than_their_bytes_hold()
    {
        // A table's rows are counted by their lines, and a line can be a single byte: two million line feeds among four
        // rows made room for two million entries, 104 MB, where their bytes hold 110,000 rows of 19 bytes.
        var text = Encoding.Latin1.GetString(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "null")
            .BuildClassic(rootNumber: 1));
        var file = Encoding.Latin1.GetBytes(text.Replace("trailer\n", new string('\n', 2_000_000) + "trailer\n", StringComparison.Ordinal));

        using var document = new PdfReader().Open(file);

        document.ObjectCount.Should().Be(4);
        document.Reader.Index.Capacity.Should().BeLessThan(200_000);
    }

    [Theory]
    [InlineData(DeclaredSize.Stream, 8_000_000)]
    [InlineData(DeclaredSize.Stream, 268_435_456)]
    [InlineData(DeclaredSize.Table, 8_000_000)]
    [InlineData(DeclaredSize.Chain, 8_000_000)]
    public void A_declared_size_far_past_the_rows_a_file_holds_makes_room_for_no_more_than_they_hold(string shape, int declared)
    {
        // #164: the index makes room for a section's rows before it reads them, and for a chain's objects once its newest
        // section is read. A count the file declares is its claim: a few hundred bytes claiming eight million objects made
        // room for them, 416 MB, before anything was read. Room is made for no more rows than the data holds, or the bytes
        // hold at a classic table's 20 bytes a row.
        var file = SizeClaimed(shape, declared);
        file.Length.Should().BeLessThan(1024);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var document = Measure(() => new PdfReader().Open(file));
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.ObjectCount.Should().BeLessThan(6);
        allocated.Should().BeLessThan(64 * 1024, "room is made for the rows the file holds, not for those it claims");
    }

    [Fact]
    public void Rows_of_a_reserved_type_take_no_more_entries_than_the_guard_allows()
    {
        // A row of a reserved type reads as a reference to the null object, its number indexed as a free one's is (#221):
        // such rows take entries as free rows do, and the guard bounds them. Eight million rows of type 3 decode from 16 KB;
        // under a guard of a million entries, the index fills at the millionth number, which is reported, and is sized for
        // a million. They once indexed nothing, and the room they asked for was bounded by the guard all the same.
        var file = ReservedTypeRows(8_000_000);
        var limits = PdfReaderLimits.Default with { MaxIndexEntries = 1_000_000 };
        file.Length.Should().BeLessThan(32 * 1024);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        using var document = Measure(() => new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file));
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        document.ObjectCount.Should().Be(1_000_000);
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitIndexEntries, PdfDiagnosticCode.XRefEntryReserved);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.XRefEntryReserved).Which.Message.Should().Contain(
            " gives 999997 rows a reserved type: the row for object 4 gives it type 3, the first of them. ");
        // Measured at 119,845,568 to 119,853,680 bytes on 2026-11-04, 5 % above: 16 MB of rows decoded, and the index sized
        // for a million entries, its slots with them, where it would be for eight million past the guard; 119,843,360 and
        // 119,851,472 on 2026-10-28, when the rows took no entry; 140,272,056 with the map it was before #155.
        allocated.Should().BeLessThan(125_850_000, "the room made for rows of a reserved type is bounded by the guard");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rebuild_that_leaves_out_headers_a_load_cannot_read_whole_reports_the_first_and_keeps_nothing_for_the_others(bool throwOnLimit)
    {
        // A hundred thousand headers of object 1 whose obj lies 65 bytes past their number, past what a load reads within a
        // MaxObjectLength of 64 bytes, and no table: the rebuild's scan leaves each out of the index (#432). It kept a report
        // of each, and threw and caught one exception each for a document opened to throw, some 650 bytes a header. It now
        // reports the first, which says the later ones are left out too, and throws once the index is whole.
        const int Copies = 100_000;
        var header = "1 0" + new string(' ', 62) + "obj\n";
        var prefix = Encoding.ASCII.GetBytes("%PDF-1.7\n" + string.Concat(Enumerable.Repeat(header, Copies)));
        byte[] file =
        [
            .. prefix,
            .. "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"u8,
            .. "trailer\n<< /Root 1 0 R >>\nstartxref\n999999999\n%%EOF\n"u8,
        ];
        var options = new PdfReaderOptions { ThrowOnLimit = throwOnLimit, Limits = PdfReaderLimits.Default with { MaxObjectLength = 64 } };
        PdfLimitExceededException? thrown = null;

        var allocated = Allocations.Least(
            () => Measure(() =>
            {
                try
                {
                    return new PdfReader(options).Open(file);
                }
                catch (PdfLimitExceededException exception)
                {
                    thrown = exception;
                    return null;
                }
            }),
            out var document);

        using (document)
        {
            allocated.Should().BeLessThan(1024 * 1024, "a header left out after the first is neither reported nor thrown for");

            if (throwOnLimit)
            {
                document.Should().BeNull();
                thrown!.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
            }
            else
            {
                document!.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
                document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitObject).Which.Should().Match<PdfDiagnostic>(entry =>
                    entry.Position == "%PDF-1.7\n".Length &&
                    entry.Message.StartsWith("The header of object 1 runs past 64 bytes from its number; the rebuilt index leaves it out, and any later header as long.", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Rows_a_section_refuses_count_toward_the_entries_the_index_may_hold()
    {
        // A refused row keeps its number out of the index, so that no older section's row stands for it: the reader holds
        // that number all the same, and a section of refused rows alone would fill memory the index never shows. Object
        // 0 and the three objects of the file are indexed; the rows for 4 to 53 give offsets past what a long holds.
        var file = RefusedRows(50, out var section);

        using (var guarded = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 20 } }).Open(file))
        {
            guarded.ObjectCount.Should().Be(4);
            guarded.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
            guarded.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries)
                .Which.Position.Should().Be(section);
        }

        using var whole = new PdfReader().Open(file);
        whole.ObjectCount.Should().Be(4);
        whole.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries);
    }

    [Fact]
    public void Rows_past_a_full_index_are_not_read_so_that_one_refused_there_marks_nothing_damaged()
    {
        // The index fills at the stream's third row; the rows past it can only repeat numbers it holds, and are not read.
        // Read, a row refused there marked the index damaged, and the next lookup of an object past the bound rebuilt it.
        var file = RefusedRows(50, out _);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 2 } };

        using var document = new PdfReader(options).Open(file);

        document.GetObject(new PdfObjectId(10)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitIndexEntries);
    }

    [Fact]
    public void The_numbers_a_stream_refuses_cost_no_more_than_a_map_of_them_to_an_int()
    {
        // Each of 100,000 rows gives an offset past what a long holds, and is refused: its number is held apart while the
        // chain is read, so that no older section's row stands for it, with the ordinal of the reading that refused it, which
        // tells a row a section refused itself from one a newer section refused (#210). Held with the section's record
        // instead, each number took 8 bytes more, which the set's growth doubles. Beside the same stream whose rows stand,
        // the refused numbers cost what a map of them to an int costs, filled one at a time, and a few kilobytes more.
        const int Rows = 100_000;
        var refused = RefusedRows(Rows, out _);
        var standing = RefusedRows(Rows, out _, offset: 10);

        var refusing = Allocations.Least(() => Opened(refused), out var refusedCodes);
        var placing = Allocations.Least(() => Opened(standing), out var standingCodes);
        var map = Allocations.Least(() => Map(Rows), out var mapped);

        refusedCodes.Should().Equal(PdfDiagnosticCodes.XRefSectionUnreadable);
        standingCodes.Should().BeEmpty();
        mapped.Should().Be(Rows);
        (refusing - placing).Should().BeLessThan(map + (16 * 1024), "each number refused is held with an int beside it, not a reference");

        static string[] Opened(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return [.. document.Diagnostics.Select(entry => entry.Code.Value)];
        }

        static int Map(int count)
        {
            var numbers = new Dictionary<int, int>();

            for (var number = 4; number < count + 4; number++)
            {
                numbers.Add(number, 1);
            }

            return numbers.Count;
        }
    }

    [Fact]
    public void Serves_no_object_under_a_number_past_a_long_that_once_wrapped_to_its_number()
    {
        // #157: 92233720368547758082 wrapped at its 19th digit to 2, so /Pages led to object 2, and the header written
        // with that number, where the index places object 2, was taken for object 2's, with nothing reported. It is a
        // real: /Pages reads as one, the "0 R" after it is reported, and no object 2 is there.
        var template = PdfTemplate.Sound
            .Replace("/Pages 2 0 R", "/Pages 92233720368547758082 0 R", StringComparison.Ordinal)
            .Replace("\n2 0 obj\n", "\n2 00000000000000000000 obj\n", StringComparison.Ordinal);
        var bytes = Encoding.Latin1.GetBytes(
            Encoding.Latin1.GetString(PdfTemplate.Build(template))
                .Replace("2 00000000000000000000 obj", "92233720368547758082 0 obj", StringComparison.Ordinal));

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.Catalog.GetRaw(PdfName.Pages).Should().BeOfType<PdfReal>().Which.Value.Should().Be(92233720368547758082d);
        document.GetObject(new PdfObjectId(2)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.SyntaxUnexpectedToken).Select(entry => entry.Position)
            .Should().Contain(PdfTemplate.OffsetOf(bytes, "/Pages 92233720368547758082 0 R") + "/Pages 92233720368547758082 ".Length);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.SyntaxNumberOutOfRange);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0.")]
    public void Reads_a_number_fifteen_million_digits_long_in_time(string lead)
    {
        // Within MaxObjectLength, 16 MiB, so that the parser meets the digits rather than the object's limit. As an
        // integer, it is past the largest a real can hold, and reads as null; as a real below 1, it reads 7/9.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "[" + lead + new string('7', 15_000_000) + "]")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        var value = Measure(() => document.GetObject(new PdfObjectId(3)).AsArray().Required()[0]);

        if (lead.Length == 0)
        {
            value.Should().BeSameAs(PdfNull.Instance);
            document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.SyntaxNumberOutOfRange);
        }
        else
        {
            value.Should().BeOfType<PdfReal>().Which.Value.Should().Be(0.7777777777777778);
        }
    }

    [Fact]
    public void Survives_an_object_whose_length_refers_to_itself()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Length 3 0 R >>\nstream\nloop\nendstream")
            .BuildClassic(rootNumber: 1);

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.GetObject(new PdfObjectId(3)).Required();
    }

    [Fact]
    public void Opening_a_chain_whose_value_leads_through_lengths_longer_than_the_stack_is_deep_reads_a_bounded_amount()
    {
        // The older stream's /Index is object 5, a stream whose /Length is the next stream's, 50,000 times over, each
        // placed by the newer table. A stream is no value the chain reads, but each is parsed to be known as one, its
        // /Length read first: the reads nest as loads do, within MaxNestedLoads and the stack, and the section is
        // malformed. The opening took 5.0 to 5.9 s of the thread's processor time alone, 7.3 to 8.7 s under the
        // coverage CI collects, and up to 9.6 s under coverage beside memory-bound load, too close to the 10 s every
        // other read is held to: it is held to twice that.
        const int Chain = 50_000;
        var placed = new Dictionary<int, string>();

        for (var number = 10; number < 10 + Chain; number++)
        {
            var length = number + 1 < 10 + Chain ? $"{number + 1} 0 R" : "1";
            placed[number] = $"<< /Length {length} >>\nstream\nx\nendstream";
        }

        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Index 5 0 R /Length {length}",
            "<< /Length 10 0 R >>\nstream\nx\nendstream",
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: placed);

        using var document = Measure(() => new PdfReader().Open(file), TimeSpan.FromSeconds(20));

        document.Reader.Structure.Sections[1].Fault.Should().Be(
            "its /Index is the reference 5 0 R, which no section read before it places where it can be read");
    }

    [Fact]
    public void A_document_whose_pages_form_a_cycle_opens_and_validates_in_time_its_loop_reported()
    {
        // The root of the page tree lists itself as its only kid. The reader walks no page tree, and opens the document as any
        // other; the validator's walk meets the node again on its own path, reports the loop, and goes no further down it. A
        // walk that kept neither its path nor the nodes it met would enter the node again for as long as memory lasted (#158).
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [2 0 R] /Count 1 >>")
            .BuildClassic(rootNumber: 1);

        using var document = Measure(() => new PdfReader().Open(bytes));
        var report = Measure(() => new PdfValidator().Validate(document));

        document.Catalog.GetDictionary(PdfName.Pages).Required();
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.PageTreeCycle).Should().ContainSingle().Which.Message.Should().Be(
            "The kid at index 0 of page tree node 2 names object 2, which is that node itself: the tree loops back on itself there, and what it should have listed is unknown.");
    }

    [Fact]
    public void Survives_a_file_made_only_of_object_headers()
    {
        var text = new StringBuilder("%PDF-1.7\n");
        for (var i = 1; i <= 2000; i++)
        {
            text.Append(i).Append(" 0 obj\n");
        }

        var bytes = Encoding.ASCII.GetBytes(text.ToString());

        // Objects exist but nothing is well formed: opening must fail cleanly or return an empty document.
        var document = Measure(() =>
        {
            try
            {
                return new PdfReader().Open(bytes);
            }
            catch (PdfFormatException)
            {
                return null;
            }
        });

        document?.Dispose();
    }

    [Fact]
    public void Survives_deeply_nested_containers_inside_an_object()
    {
        var deep = new string('[', 20000) + new string(']', 20000);
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [] /Count 0 /Deep {deep} >>")
            .BuildClassic(rootNumber: 1);

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.GetObject(new PdfObjectId(2)).Required();
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth).Should().BeTrue();
    }

    [Fact]
    public void Survives_deeply_nested_dictionaries_inside_an_object()
    {
        var deep = NestedDictionaries(20000, "0");
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [] /Count 0 /Deep {deep} >>")
            .BuildClassic(rootNumber: 1);

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.GetObject(new PdfObjectId(2)).Required();
        document.Diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth).Should().BeTrue();
    }

    [Fact]
    public void Survives_a_chain_of_lengths_longer_than_the_stack_is_deep()
    {
        // Each stream takes its /Length from the next, so reading the first loads the second while it is
        // being parsed, which loads the third: 50,000 levels took the process down with the stack.
        const int Chain = 50_000;
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new long[Chain + 3];

        offsets[1] = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        for (var number = 3; number < Chain + 3; number++)
        {
            offsets[number] = text.Length;
            var length = number + 1 < Chain + 3 ? $"{number + 1} 0 R" : "1";
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Length {length} >>\nstream\nx\nendstream\nendobj\n");
        }

        var xref = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {Chain + 3}\n0000000000 65535 f\r\n");
        for (var number = 1; number < Chain + 3; number++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{offsets[number]:D10} 00000 n\r\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {Chain + 3} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.ASCII.GetBytes(text.ToString()));
        var first = Measure(() => document.GetObject(new PdfObjectId(3)));

        first.AsStream().Required().GetRawBytes().Length.Should().Be(1);
        document.Diagnostics.Where(d => d.Code == PdfDiagnosticCode.LimitNestedLoads).Should().ContainSingle();
    }

    [Theory]
    [InlineData(32, 64)]
    [InlineData(127, 64)]
    public void A_file_nesting_objects_deeper_than_the_stack_allows_reads_them_as_null_without_crashing(int nesting, int streams)
    {
        // Each stream takes its /Length from the next and sits inside nested arrays, so every nested load parses
        // that deep again: within the parser's bound, yet more stack than a small thread has. The reader stops where the
        // stack runs short, or at the loads' bound, whichever the thread reaches first.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < 3 + streams; number++)
        {
            var length = number + 1 < 3 + streams ? $"{number + 1} 0 R" : "1";
            builder.WithObject(
                number,
                new string('[', nesting) + $"<< /Length {length} >>\nstream\nx\nendstream" + new string(']', nesting));
        }

        var (first, diagnostics) = ReadObject3OnASmallStack(builder.BuildClassic(rootNumber: 1));

        first.Should().BeOfType<PdfArray>();
        CutAtANesting(diagnostics).Should().BeTrue();
    }

    [Theory]
    [InlineData(32, 64)]
    [InlineData(127, 64)]
    public void A_file_nesting_dictionaries_deeper_than_the_stack_allows_reads_them_as_null_without_crashing(int nesting, int streams)
    {
        // The same chain of streams as above, each inside nested dictionaries instead of nested arrays.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < 3 + streams; number++)
        {
            var length = number + 1 < 3 + streams ? $"{number + 1} 0 R" : "1";
            builder.WithObject(number, NestedDictionaries(nesting, $"<< /Length {length} >>\nstream\nx\nendstream"));
        }

        var (first, diagnostics) = ReadObject3OnASmallStack(builder.BuildClassic(rootNumber: 1));

        first.Should().BeOfType<PdfDictionary>();
        CutAtANesting(diagnostics).Should().BeTrue();
    }

    /// <summary>
    /// Determines whether <paramref name="diagnostics"/> report a cut at either nesting — the parser's containers or the
    /// reader's loads, at its bound or where the stack ran short —, whichever the thread reached first.
    /// </summary>
    private static bool CutAtANesting(PdfDiagnostics diagnostics) =>
        diagnostics.Contains(PdfDiagnosticCode.LimitNestingDepth) || diagnostics.Contains(PdfDiagnosticCode.LimitNestedLoads);

    [Fact]
    public void An_object_referenced_under_many_generations_is_read_once()
    {
        // The index holds one entry per object number, and the object is parsed once and kept once, however many generations
        // a file references it under: a reference under a generation other than its header's names an object the file does
        // not define, and reads as null, each reported once (#185).
        const int Integers = 10_000;
        const int Generations = 1_000;
        var array = new StringBuilder("[");
        for (var i = 0; i < Integers; i++)
        {
            array.Append(100_000 + i).Append(' ');
        }

        var references = new StringBuilder("[");
        for (var generation = 0; generation < Generations; generation++)
        {
            references.Append("5 ").Append(generation).Append(" R ");
        }

        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, array.Append(']').ToString())
            .WithObject(6, references.Append(']').ToString())
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader().Open(file);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var first = document.GetObject(new PdfObjectId(5));
        var all = document.GetObject(new PdfObjectId(6)).AsArray().Required();
        var same = 0;
        for (var index = 0; index < all.Count; index++)
        {
            same += ReferenceEquals(all.Resolved(index), first) ? 1 : 0;
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        same.Should().Be(1);
        allocated.Should().BeLessThan(4L * 1024 * 1024, "the array is parsed once, not once per generation");
        first.AsArray().Required().Count.Should().Be(Integers);
        document.GetObject(new PdfObjectId(5, 7)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch).Should().Be(Generations - 1);
    }

    [Theory]
    [InlineData("a direct object, named under a higher generation", false)]
    [InlineData("a direct object, named under a higher generation", true)]
    [InlineData("a direct object written under generation 2, named under 0", false)]
    [InlineData("a direct object written under generation 2, named under 0", true)]
    [InlineData("a member of an object stream, named under 3", false)]
    [InlineData("a member of an object stream, named under 3", true)]
    [InlineData("an object 5 bytes past its row, named under 4", false)]
    [InlineData("an object 5 bytes past its row, named under 4", true)]
    public void A_reference_under_a_generation_its_object_does_not_carry_reads_as_null_in_either_order(string shape, bool otherFirst)
    {
        // An object is named by its number and its generation together, and a reference to an object the file does not define
        // is null (ISO 32000-1, 7.3.10): one naming a generation other than the object's header gives, or than 0 for an object
        // an object stream holds, read it all the same, unreported. Asked first or once the object is kept by its number, the
        // reference reads as null, reported once; the generation the object carries reads it (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        byte[] bytes;
        (PdfObjectId Other, PdfObjectId Own) asked;

        switch (shape)
        {
            case "a member of an object stream, named under 3":
                var ten = file.ObjectStream(10, [(8, "(eight)")]);
                file.CrossReferenceStream(11, 12, new() { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [8] = (2, 10, 0), [10] = (1, ten, 0) }, "/Root 1 0 R");
                bytes = file.Bytes;
                asked = (new PdfObjectId(8, 3), new PdfObjectId(8));
                break;
            case "an object 5 bytes past its row, named under 4":
                rows[8] = file.Position - 5;
                file.Object(8, "(eight)");
                file.Table(9, rows, "/Size 9 /Root 1 0 R");
                bytes = file.Bytes;
                asked = (new PdfObjectId(8, 4), new PdfObjectId(8));
                break;
            default:
                var written = shape.StartsWith("a direct object written under generation 2", StringComparison.Ordinal) ? 2 : 0;
                rows[8] = file.Object(8, "(eight)", written);
                file.Table(9, rows, "/Size 9 /Root 1 0 R");
                bytes = written == 0 ? file.Bytes : WithRowGeneration(file.Bytes, 8, written);
                asked = written == 0 ? (new PdfObjectId(8, 1), new PdfObjectId(8)) : (new PdfObjectId(8), new PdfObjectId(8, 2));
                break;
        }

        using var document = new PdfReader().Open(bytes);
        var first = otherFirst ? asked.Other : asked.Own;
        var second = otherFirst ? asked.Own : asked.Other;
        var reads = new[] { document.GetObject(first), document.GetObject(second), document.GetObject(asked.Other) };

        (otherFirst ? reads[1] : reads[0]).AsText().Should().Be("eight");
        (otherFirst ? reads[0] : reads[1]).Should().BeSameAs(PdfNull.Instance);
        reads[2].Should().BeSameAs(PdfNull.Instance);
        document.GetObject(8).AsText().Should().Be("eight");
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch).Should().ContainSingle()
            .Which.Message.Should().Be(string.Create(
                CultureInfo.InvariantCulture,
                $"A reference names object 8 under generation {asked.Other.Generation}, but the object numbered 8 carries generation {asked.Own.Generation}: the reference names an object the file does not define, and reads as null."));
    }

    [Fact]
    public void An_entry_whose_generation_disagrees_with_the_header_reads_the_object_the_references_and_the_header_name()
    {
        // As in iPRES t03-010: the row of object 8 gives generation 10000, its header and the references 0. The generation a
        // reference is told from is the header's, and the entry's plays no part (ADR 45, #185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Extra 8 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [8] = file.Object(8, "(eight)"),
        };
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var document = new PdfReader().Open(WithRowGeneration(file.Bytes, 8, 10000));

        document.Catalog!.GetRaw(PdfName.Get("Extra")).Should().BeOfType<PdfReference>().Which.Resolve().AsText().Should().Be("eight");
        document.GetObject(new PdfObjectId(8, 10000)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch).Should().Be(1);
    }

    [Fact]
    public void References_under_more_generations_than_the_record_holds_are_noted_no_further_than_it()
    {
        // An array names object 5 under 1,500 generations it does not carry, each read twice. Each was noted for the life of
        // the document, a set that grew with what a file names, past what the record of diagnostics keeps; it is noted only
        // while the record has room, and once full the record counts what it drops (#185).
        const int Generations = 1_500;
        var references = new StringBuilder("[");

        for (var generation = 1; generation <= Generations; generation++)
        {
            references.Append("5 ").Append(generation).Append(" R ");
        }

        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "(five)")
            .WithObject(6, references.Append(']').ToString())
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);
        var all = document.GetObject(6).AsArray().Required();

        for (var pass = 0; pass < 2; pass++)
        {
            for (var index = 0; index < all.Count; index++)
            {
                all.Resolved(index).Should().BeSameAs(PdfNull.Instance);
            }
        }

        document.Diagnostics.Count.Should().Be(document.Diagnostics.Capacity);
        document.Diagnostics.Should().OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
        document.Reader.OtherGenerationsReported.Should().Be(document.Diagnostics.Capacity);
        document.Diagnostics.SuppressedCount.Should().Be(2 * (Generations - document.Diagnostics.Capacity));
    }

    [Theory]
    [InlineData("at its header")]
    [InlineData("2 KB away")]
    [InlineData("at its header, cut by the guard")]
    public void A_length_under_a_generation_its_object_does_not_carry_names_an_object_the_file_lacks(string row)
    {
        // Stream 3's /Length names object 7 under generation 1, written 7 0 obj; its row places it at its header, or 2 KB away
        // in the padding, where loading the stream sets off a rebuild the load finishes after it, or at its header with
        // MaxObjectLength cutting it. The length names an object the file lacks, whatever a guard did to object 7, and the
        // reference is reported, once, whatever the rebuild withdrew of what was reported while it ran (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 7 1 R >>\nstream\nhello\nendstream"),
        };
        var padding = file.Padding(8, 4_000);
        rows[8] = padding;
        rows[7] = file.Object(7, row.EndsWith("guard", StringComparison.Ordinal) ? "5 " + new string(' ', 300) : "5");
        rows[7] = row == "2 KB away" ? padding + 2_000 : rows[7];
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var limits = row.EndsWith("guard", StringComparison.Ordinal) ? PdfReaderLimits.Default with { MaxObjectLength = 128 } : PdfReaderLimits.Default;
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(3).AsStream().Required();
        stream.Data.Length.Should().Be(5);
        stream.Data.CutByGuard.Should().BeFalse();

        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Should().Be(row.EndsWith("guard", StringComparison.Ordinal));
        document.WasRepaired.Should().Be(row == "2 KB away");
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch).Should().ContainSingle();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Contain("names object 7 1, which the file lacks");
    }

    [Theory]
    [InlineData(1, 10, "loops back to object 10 0")]
    [InlineData(2, 10, "loops back to object 10 0")]
    [InlineData(5, 12, "loops back to object 12 0")]
    [InlineData(32, 10, "loops back to object 10 0")]
    [InlineData(32, 0, "leads from reference to reference past the 32 a resolution follows")]
    [InlineData(31, 0, null)]
    public void A_chain_of_references_reaches_its_value_through_32_references_or_reads_as_null_reported_once(int links, int loopsBackTo, string? end)
    {
        // Object 6 names object 10 twice; objects 10 on each hold a reference to the next — `links` of them —, the last to
        // object 10 + links, which holds a string, or back to object `loopsBackTo`. A chain of 31 reads the string; a longer
        // one, or one that loops, reads as null, reported once whatever reads it, the message saying how the chain ends.
        // Once, either read as null with no report (#173).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(6, "<< /A 10 0 R /B 10 0 R >>");

        for (var link = 0; link < links; link++)
        {
            var next = link == links - 1 && loopsBackTo > 0 ? loopsBackTo : 11 + link;
            builder.WithObject(10 + link, string.Create(CultureInfo.InvariantCulture, $"{next} 0 R"));
        }

        using var document = new PdfReader().Open(builder.WithObject(10 + links, "(value)").BuildClassic(rootNumber: 1));
        var holder = document.GetObject(6).AsDictionary().Required();

        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var key in new[] { "A", "B" })
            {
                var value = holder.Get(PdfName.Get(key));

                if (end is null)
                {
                    value.AsText().Should().Be("value");
                }
                else
                {
                    value.Should().BeSameAs(PdfNull.Instance);
                }
            }
        }

        if (end is null)
        {
            document.Diagnostics.Should().BeEmpty();
            return;
        }

        document.Diagnostics.Should().ContainSingle().Which.Should().Be(new PdfDiagnostic(
            PdfDiagnosticSeverity.Warning,
            PdfDiagnosticCode.ObjectReferenceChainCut,
            $"A reference names object 10 0, whose chain of references {end}: the reference reads as null."));
    }

    [Fact]
    public void Chains_cut_from_more_objects_than_the_record_holds_are_noted_no_further_than_it()
    {
        // An array names 1,500 objects that each name themselves, each resolved twice: each chain is noted only while the
        // record of diagnostics has room, and once full the record counts what it drops (#173).
        const int Chains = 1_500;
        var references = new StringBuilder("[");
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 10; number < 10 + Chains; number++)
        {
            references.Append(number).Append(" 0 R ");
            builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"));
        }

        using var document = new PdfReader().Open(builder.WithObject(6, references.Append(']').ToString()).BuildClassic(rootNumber: 1));
        var all = document.GetObject(6).AsArray().Required();

        for (var pass = 0; pass < 2; pass++)
        {
            for (var index = 0; index < all.Count; index++)
            {
                all.Resolved(index).Should().BeSameAs(PdfNull.Instance);
            }
        }

        document.Diagnostics.Count.Should().Be(document.Diagnostics.Capacity);
        document.Diagnostics.Should().OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut);
        document.Reader.ChainsCutReported.Should().Be(document.Diagnostics.Capacity);
        document.Diagnostics.SuppressedCount.Should().Be(2 * (Chains - document.Diagnostics.Capacity));
    }

    [Theory]
    [InlineData("/Length", false, false)]
    [InlineData("/Length", true, false)]
    [InlineData("/Length", true, true)]
    [InlineData("/Filter", false, false)]
    [InlineData("/Filter", true, false)]
    [InlineData("/Filter", true, true)]
    public void A_value_whose_chain_is_one_object_too_long_reads_alike_whatever_a_guard_does_to_the_object_past_it(string key, bool guarded, bool throwing)
    {
        // Stream 4's /Length, or its /Filter, names object 100, which names the next, through object 131, the 32nd, which names
        // object 132: 3,000 spaces, then what the value would be. The chain reaches no value within the 32 references a
        // resolution follows, and object 132 is never read: MaxObjectLength cutting it reports nothing and throws nothing.
        // Once, the /Length's parse loaded object 132, its value dropped, and reported and threw for its cut (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, key == "/Length" ? "<< /Length 100 0 R >>\nstream\nq Q\nendstream" : "<< /Length 3 /Filter 100 0 R >>\nstream\nq Q\nendstream"),
        };

        for (var number = 100; number < 132; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        rows[132] = file.Object(132, new string(' ', 3_000) + (key == "/Length" ? "3" : "/FlateDecode"));
        file.Table(133, rows, "/Size 133 /Root 1 0 R");
        var options = new PdfReaderOptions
        {
            Limits = guarded ? PdfReaderLimits.Default with { MaxObjectLength = 1_024 } : PdfReaderLimits.Default,
            ThrowOnLimit = throwing,
        };
        using var document = new PdfReader(options).Open(file.Bytes);

        var stream = document.GetObject(4).AsStream().Required();
        stream.Decode().ToArray().Should().Equal("q Q"u8.ToArray());

        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Which.Message.Should().Be(
            "A reference names object 100 0, whose chain of references leads from reference to reference past the 32 a resolution follows: the reference reads as null.");

        if (key == "/Length")
        {
            document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid).Which.Message.Should().StartWith(
                "The stream's /Length names object 100 0, whose chain of references reaches no value within the 32 a resolution follows;");
        }
    }

    [Theory]
    [InlineData("at its header")]
    [InlineData("2 KB away")]
    public void A_length_whose_chain_loops_is_reported_once_whatever_a_rebuild_withdrew(string row)
    {
        // Stream 3's /Length names object 7, which names itself; its row places it at its header, or 2 KB away in the padding,
        // where loading the stream sets off a rebuild the load finishes after it. The chain is reported once, whatever the
        // rebuild withdrew of what was reported while it ran, and the length says the chain reaches no value (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 7 0 R >>\nstream\nhello\nendstream"),
        };
        var padding = file.Padding(8, 4_000);
        rows[8] = padding;
        rows[7] = file.Object(7, "7 0 R");
        rows[7] = row == "2 KB away" ? padding + 2_000 : rows[7];
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(3).AsStream().Required().Data.Length.Should().Be(5);

        document.WasRepaired.Should().Be(row == "2 KB away");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut)
            .Which.Message.Should().Contain("names object 7 0, whose chain of references loops back to object 7 0");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Contain("names object 7 0, whose chain of references reaches no value within the 32 a resolution follows");
    }

    [Theory]
    [InlineData("6 0 R", false)]
    [InlineData("6 0 R", true)]
    [InlineData("5 0 R", false)]
    public void An_encrypt_entry_reached_through_a_chain_of_references_is_read_as_the_dictionary_it_leads_to(string five, bool guarded)
    {
        // The trailer's /Encrypt names object 5, which names object 6, an encryption dictionary — past 300 spaces, which
        // MaxObjectLength, lowered to 128, cuts —, or names itself. The document is encrypted where the chain leads to the
        // dictionary, or to an object a guard cut, as a reference resolves through a chain to the value it leads to; the
        // reader read object 5 alone, and opened the document as unencrypted, its /Encrypt "read as null". A chain that loops
        // reads as null, and the document is unencrypted (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, five),
            [6] = file.Object(6, (guarded ? new string(' ', 300) : string.Empty) + "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R /Encrypt 5 0 R /ID [<01> <02>]");
        var limits = guarded ? PdfReaderLimits.Default with { MaxObjectLength = 128 } : PdfReaderLimits.Default;
        var encrypted = five == "6 0 R";

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false, Limits = limits }).Open(file.Bytes);
        document.IsEncrypted.Should().Be(encrypted);
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid).Should().Be(!encrypted);
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Should().Be(!encrypted);
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void A_catalog_search_takes_the_catalog_itself_not_an_object_whose_chain_of_references_leads_to_it(int links)
    {
        // The trailer's /Root names object 90, which the file lacks; object 3 names object 4, and so on through `links`
        // objects to object 3 + links, the catalog. The search takes the catalog: an object whose value is a reference is
        // none, whatever its chain leads to. It took object 3, which /Root then read through its chain — to no catalog past
        // 32 references (#173).
        var file = new HandWrittenFile();
        var catalog = 3 + links;
        var rows = new Dictionary<int, long>
        {
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < catalog; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        rows[catalog] = file.Object(catalog, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Table(catalog + 1, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {catalog + 1} /Root 90 0 R"));
        using var document = new PdfReader().Open(file.Bytes);

        document.Catalog.Should().NotBeNull();
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(catalog));
    }

    /// <summary>Gives <paramref name="bytes"/> with the classic table's row of object <paramref name="number"/> giving <paramref name="generation"/>.</summary>
    private static byte[] WithRowGeneration(byte[] bytes, int number, int generation)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var table = text.LastIndexOf("\nxref", StringComparison.Ordinal) + 1;
        var row = text.IndexOf('\n', text.IndexOf('\n', table) + 1) + 1 + (number * 20);
        return Encoding.Latin1.GetBytes(
            text[..(row + 11)] + generation.ToString("D5", CultureInfo.InvariantCulture) + text[(row + 16)..]);
    }

    [Fact]
    public void Object_streams_are_kept_decoded_within_a_budget_and_decoded_again_when_needed()
    {
        // Forty object streams that decode to 2 MB each would hold 80 MB kept together, from a file of a few hundred
        // kilobytes. The reader lets the oldest go past its budget, and reads an object of one it let go all the same.
        const int Streams = 40;
        var file = ObjectStreams(Streams, decodedLength: 2 * 1024 * 1024, objectsPerStream: 1, everyIndexWrong: false);

        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(file);

        for (var k = 0; k < Streams; k++)
        {
            document.GetObject(new PdfObjectId(PackedNumber(k, 0))).AsDictionary().Required().Count.Should().Be(1);
        }

        document.Reader.ObjectStreamBytes.Should().BeLessThanOrEqualTo(32L * 1024 * 1024);

        // Eighty objects later, the first is out of the object cache as well: reading it decodes its stream again.
        var first = document.GetObject(new PdfObjectId(PackedNumber(0, 0))).AsDictionary().Required();
        first.GetRaw(PdfName.Get("K")).Should().BeOfType<PdfString>();
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_search_for_a_catalog_through_two_large_object_streams_read_in_turn_decodes_them_again_within_its_bound()
    {
        // The file #181 describes, of about 45 KB: object streams 1 and 2, of one object each, decode to 20 MB each, past
        // half the budget the reader keeps them in; the cross-reference stream gives no /Root, and places each of its
        // 100,000 numbers in stream 1 when odd, in stream 2 when even. The search for a catalog decoded a whole stream for
        // each number. It decodes them again up to four times what it first decoded of them, and reads the rest as null,
        // which it reads again decoding each stream once more; the rebuild that follows finds no catalog either. What it
        // read as null is not kept: objects 3 and 4 read whole.
        var file = AlternatingObjectStreams(100_000, 20 * 1024 * 1024);
        using var source = new StrictCountingSource(file);

        using var document = Measure(() => new PdfReader().Open(source, ownsSource: false));

        source.BytesRead.Should().BeLessThan(16L * file.Length, "each stream is decoded again a few times, not once for each number");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObjectStreamDecodes, PdfDiagnosticCode.XRefRebuilt);
        document.Diagnostics[0].Position.Should().Be(PdfTemplate.OffsetOf(file, "1 0 obj"));
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>();
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_search_for_a_catalog_reads_again_what_its_guard_cut_decoding_each_stream_once_more(bool throwOnLimit)
    {
        // The trailer's /Root names a string, and the catalog, object 3, has no row. Object streams 10 and 12, of 17 MB each,
        // hold 400 objects in turn: those 10 holds take their /Type from the object before them, which 12 holds. Opened with a
        // cache of 64 objects, the search for a catalog decodes them again up to four times what it first decoded of them,
        // and reads the rest as null; finding no catalog, it reads those again, stream by stream, each stream decoded once
        // more at most: the /Type of an object of stream 10, which the cache let go, decodes stream 12, and the next object
        // would decode stream 10 again. Read again within the guard's own bound, the file was read a third more; read again
        // without a bound, two streams were decoded for each object. None is a catalog, and the rebuild that follows finds
        // object 3. Opened to throw, each object the guard leaves undecoded throws, the search goes on, and opening throws
        // the first once the rebuild is done, having read the same.
        var file = TypesInTurnInTwoStreams(200, 17 * 1024 * 1024);
        using var source = new StrictCountingSource(file);
        var options = PdfReaderOptions.Default with { ObjectCacheCapacity = 64, ThrowOnLimit = throwOnLimit };
        PdfDocument? document = null;

        try
        {
            var opening = () => document = Measure(() => new PdfReader(options).Open(source, ownsSource: false));

            if (throwOnLimit)
            {
                opening.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
            }
            else
            {
                opening();
                document!.Diagnostics.Select(entry => entry.Code).Should().Equal(
                    PdfDiagnosticCode.LimitObjectStreamDecodes, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.TrailerRootRecovered);
                document.Reader.CatalogFoundAs.Should().Be(3);
            }

            source.BytesRead.Should().BeLessThan(12L * file.Length, "the search reads again what its guard cut decoding each stream once more");
        }
        finally
        {
            document?.Dispose();
        }
    }

    [Theory]
    [InlineData("pages")]
    [InlineData("types")]
    public void Validating_objects_that_lie_in_turn_in_two_large_object_streams_decodes_them_again_within_its_bound_and_finds_no_fault(string shape)
    {
        // Object streams 10 and 11, of 17 MB each, hold sixty objects in turn: the pages of a valid page tree, or objects
        // whose /Type names an object of stream 12, of 17 MB too, that no tree lists. Read in the tree's order, or by stream
        // with each /Type resolved, each object decoded a whole stream. The validation decodes them again up to four times
        // what it first decoded of them, and leaves the rest unread as a guard's: no finding of a fault, and objects read
        // whole by the caller after it.
        var file = shape == "pages"
            ? AlternatingPages(60, 17 * 1024 * 1024, "<< /Type /Page /Parent 2 0 R >>")
            : TypesInAnotherStream(60, 17 * 1024 * 1024);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var report = Measure(() => new PdfValidator().Validate(document));

        (source.BytesRead - opened).Should().BeLessThan(16L * file.Length, "each stream is decoded again a few times, not once for each object");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObjectStreamDecodes);
        report.Findings.Should().BeEmpty();

        for (var number = 20; number < 80; number++)
        {
            document.GetObject(new PdfObjectId(number)).Should().BeOfType<PdfDictionary>();
        }
    }

    [Fact]
    public void Validating_a_file_whose_unlisted_pages_lie_in_turn_in_two_large_object_streams_decodes_each_stream_a_few_times_and_reports_them_in_number_order()
    {
        // Objects 20 to 219 are pages the tree does not list: those a multiple of 25 written directly, the others in object
        // streams 10 and 11, of 17 MB each, in turn. Read in number order, each decoded a whole stream. The rule reads the
        // objects of each stream together, and reports every page in number order all the same.
        var file = UnlistedPages(200, 17 * 1024 * 1024);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var report = Measure(() => new PdfValidator().Validate(document));

        (source.BytesRead - opened).Should().BeLessThan(8L * file.Length, "the rules decode each stream a few times, not once for each object");
        document.Diagnostics.Should().BeEmpty();
        report.Findings.Should().OnlyContain(finding => finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned);
        report.Findings.Select(finding => finding.Location.Object!.Value.Number).Should().Equal(Enumerable.Range(20, 200));
    }

    [Fact]
    public void Validating_a_file_whose_unlisted_objects_lie_in_turn_in_two_large_object_streams_reads_each_once_through_a_small_cache()
    {
        // Objects 20 to 219, which no page tree lists and none of which is a page, lie in object streams 10 and 11, of 17 MB
        // each, in turn, read through a cache of 64 objects. The rule that looks for unlisted pages reads the objects of each
        // stream together, once: it reads none of them again in number order, which would decode a whole stream for each, past
        // what the validation may decode again (#181).
        var file = UnlistedPages(200, 17 * 1024 * 1024, "<< /Type /Thing >>");
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var report = Measure(() => new PdfValidator().Validate(document));

        (source.BytesRead - opened).Should().BeLessThan(8L * file.Length, "the rules decode each stream a few times, not once for each object");
        document.Diagnostics.Should().BeEmpty();
        report.Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("type")]
    [InlineData("length")]
    [InlineData("bomb")]
    [InlineData("bomb whose parameters are its own member")]
    [InlineData("chain past the nesting")]
    public void A_search_for_a_catalog_opened_to_throw_reads_an_object_a_guard_cut_once_however_many_candidates_lead_to_it(string form)
    {
        // Under ThrowOnLimit, the search for a catalog goes on past each guard and throws the first once it ends. Four
        // hundred candidates lead to object 9 — through their /Type, or their stream's /Length —, which MaxObjectLength
        // cuts at 1 MB, or to objects 8 and 9 in turn, which an object stream holds that decodes past a
        // MaxDecodedStreamLength of 1 MB: each read it again up to its bound, a megabyte each. The load, or the decoding,
        // that threw throws again without reading — a decoding as its stream's contents are kept: also where its filter's
        // parameters are one of its own members, which every decoding reads as null (#51). Sixty-four candidates reaching an
        // object stream through a chain of 63 streams' /Length reach the loads' nesting, whose exception each load keeps for
        // reads as deep (#163, #397).
        var bombLimits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 * 1024 };
        var (file, limits, code) = form switch
        {
            "bomb" => (CandidatesThroughABomb(400), bombLimits, PdfDiagnosticCode.LimitDecodedStream),
            "bomb whose parameters are its own member" => (CandidatesThroughABomb(400, "/DecodeParms 8 0 R "), bombLimits, PdfDiagnosticCode.LimitDecodedStream),
            "chain past the nesting" => (CandidatesThroughABombPastTheNesting(64), PdfReaderLimits.Default, PdfDiagnosticCode.LimitNestedLoads),
            _ => (CandidatesThroughALongObject(400, form), PdfReaderLimits.Default with { MaxObjectLength = 1024 * 1024 }, PdfDiagnosticCode.LimitObject),
        };
        var options = new PdfReaderOptions { Limits = limits, ThrowOnLimit = true };
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        var opening = () => Measure(() => new PdfReader(options).Open(file));

        opening.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(code);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated.Should().BeLessThan(32L * 1024 * 1024, "what a guard cut is read once, not once for each candidate");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_reads_alike_after_a_read_the_loads_nesting_cut_and_in_a_fresh_document(bool cutFirst)
    {
        // Object 3, in the first of 64 object streams each taking its /Filter from the next, is read past the reader's nesting,
        // which cuts the last; object 5, in the one before the last, reads the same before or after (#163).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(64);
        using var document = new PdfReader().Open(file);

        if (cutFirst)
        {
            document.GetObject(new PdfObjectId(3)).Should().Be(PdfNull.Instance);
        }

        document.GetObject(new PdfObjectId(5)).ToString().Should().Be("\"five\"");
        document.GetObject(new PdfObjectId(3)).Should().Be(PdfNull.Instance);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads);
    }

    [Fact]
    public void A_read_the_loads_nesting_cut_is_served_again_from_the_same_depth_without_reading()
    {
        // Stream 100 heads a chain of 70 streams, each taking its /Length from the next: read from no load in flight, it is
        // read past the loads' nesting. What the read gave is kept for that depth, and serves the next read of 100 from it,
        // which reads nothing of the file (#163).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        AddLengthChain(builder, 100, 70, "1");
        using var source = new OffsetCountingSource(builder.BuildClassic(rootNumber: 1));
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(100)).Should().BeOfType<PdfStream>();
        var read = source.BytesRead;

        document.GetObject(new PdfObjectId(100)).Should().BeOfType<PdfStream>();
        source.BytesRead.Should().Be(read);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Object_streams_each_asking_for_the_next_from_two_depths_are_each_read_once_a_depth(bool throwOnLimit)
    {
        // Each of 80 object streams asks for the next from two depths in turn, past a bound of 16 loads, which cuts every
        // decoding past the eighth stream. What a cut read gave, and what it threw, is kept apart for each depth it was made
        // from, so that a read from one depth does not let go of what a read from the other kept: each stream is read at most
        // once a depth — 3^8 times, were each read from a depth to replace the other's (#163).
        var file = ObjectStreamsAskingTheNextFromTwoDepths(80);
        using var source = new OffsetCountingSource(file);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 16 }, ThrowOnLimit = throwOnLimit };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        var reading = () => document.GetObject(new PdfObjectId(3));

        if (throwOnLimit)
        {
            reading.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        }
        else
        {
            reading().Should().Be(PdfNull.Instance);
        }

        source.Reads.Values.Max().Should().BeLessThanOrEqualTo(17, "a stream is read once for each depth it is asked from, 17 at most");
    }

    [Theory]
    [InlineData("its own")]
    [InlineData("a stream's /Filter")]
    public void An_object_stream_whose_header_the_loads_nesting_cut_is_left_unread_for_the_guard_not_reported(string what)
    {
        // Seventy object streams, each taking its /Filter from an object the next holds, ISO-valid; and, for the second row,
        // object stream 19, holding 4, taking its /Filter from 200, which the first of them holds. Past the loads' nesting, a
        // /Filter reads as null for the read in progress, its stream's data taken raw: no header holds numbers there, which is
        // the cut's, not the file's. Nothing is reported unreadable, and, with the bound lifted, everything reads whole (#411).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(70, more: what == "its own" ? null : (file, rows) =>
        {
            var data = Compress("4 0 (four) "u8.ToArray());
            rows[19] = (1, file.Object(19, string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /ObjStm /N 1 /First 4 /Filter 200 0 R /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
            rows[4] = (2, 19, 0);
        });
        var asked = what == "its own" ? 3 : 4;
        using var document = new PdfReader().Open(file);
        using var lifted = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 1000 } }).Open(file);

        document.GetObject(new PdfObjectId(asked));

        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable);
        lifted.GetObject(new PdfObjectId(asked)).ToString().Should().Be(what == "its own" ? "\"three\"" : "\"four\"");
        lifted.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Under_ThrowOnLimit_an_object_stream_whose_decoding_the_nesting_cut_throws_again_for_another_of_its_objects_without_decoding()
    {
        // Object stream 100, the first of 70 each taking its /Filter from an object the next holds, holds objects 200 and 3.
        // Read first, 3 has 100 decoded a load deep, and the loads' nesting cuts the decoding, which throws; 200, read next
        // from as deep, has 100's decoding throw again, kept for that depth, with nothing read again (#163, #397).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(70);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true }).Open(source, ownsSource: false);

        var three = () => document.GetObject(new PdfObjectId(3));
        three.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        var read = source.BytesRead;
        var other = () => document.GetObject(new PdfObjectId(200));

        other.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        source.BytesRead.Should().Be(read, "the decoding's exception is thrown again without decoding");
    }

    [Fact]
    public void A_read_past_the_loads_nesting_loads_each_object_once_a_depth_however_little_the_cache_keeps()
    {
        // Each of 20 object streams decodes to 8 MB and asks for the next from two depths in turn, past a bound of 12 loads:
        // under a cache of 64 objects, and the 32 MB of object streams the reader keeps, what a cut read kept is let go
        // before the read asks for it again. Loaded again, each would load again what it read through, as many times as
        // the read meets it; it reads as null instead, so that each stream is read about once a depth (#163).
        var file = ObjectStreamsDecodingThroughTheNextFromTwoDepths(20, 8 * 1024 * 1024);
        using var source = new OffsetCountingSource(file);
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxNestedLoads = 12 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(3)).ToString().Should().Be("\"three\"");
        source.Reads.Values.Max().Should().BeLessThanOrEqualTo(24, "a stream is read about once for each depth it is asked from, not once for each path");
    }

    [Fact]
    public void What_a_read_past_the_loads_nesting_reads_as_null_for_having_loaded_it_before_is_that_read_s_alone()
    {
        // The file of the test before: the read loads streams 101 onward again from depths it loaded them from before, the
        // cache having let go of what it kept, and reads them as null there, as what the cache held decides. That is the
        // read's alone: it says nothing of the objects those streams hold, 3000 onward among them, none of which is taken for
        // one the reader cannot produce; and nothing the read gave through it is kept, so that 3 is read again (#163).
        var file = ObjectStreamsDecodingThroughTheNextFromTwoDepths(20, 8 * 1024 * 1024);
        using var source = new OffsetCountingSource(file);
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxNestedLoads = 12 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(3)).ToString().Should().Be("\"three\"");
        Enumerable.Range(3000, 19).Where(number => document.Reader.GetPresence(number) == ObjectPresence.Unproduced).Should().BeEmpty();
        var read = source.BytesRead;
        document.GetObject(new PdfObjectId(3)).ToString().Should().Be("\"three\"");
        source.BytesRead.Should().BeGreaterThan(read, "what the first read gave through a load it read as null was kept for that read alone");
    }

    [Fact]
    public void A_load_read_as_null_for_having_been_loaded_before_is_reported_where_only_the_thread_s_stack_cut_the_read()
    {
        // A tree of 255 object streams, each taking its /N and its /First from objects its two children hold, eight loads deep
        // at the leaves, each of which takes its /Filter from array 99, nested deeper than a thread of 1.5 MB parses. No load is
        // past the nesting: the thread's stack alone cuts the read, in 99's parse, reported under limit.nesting-depth. What
        // the read gives through it is kept for that read alone, more of it than a cache of 64 holds: a leaf that asks for 99
        // again once the cache let it go has it read as null, which is the only report of limit.nested-loads (#163).
        var file = ObjectStreamTreeOverADeepArray(levels: 8, nesting: 20_000);
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxNestingDepth = int.MaxValue } };

        var codes = Stacks.Run(Stacks.Large, () =>
        {
            using var document = new PdfReader(options).Open(file);
            document.GetObject(new PdfObjectId(1001));
            return document.Diagnostics.Select(entry => entry.Code).ToList();
        });

        codes.Should().ContainSingle(code => code == PdfDiagnosticCode.LimitNestingDepth);
        codes.Should().ContainSingle(code => code == PdfDiagnosticCode.LimitNestedLoads);
    }

    [Fact]
    public void An_object_stream_a_rebuild_decodes_after_a_deep_read_serves_its_objects_to_reads_as_shallow_as_its_own_decoding()
    {
        // Streams 50 to 58 each take their /Length from the next, and the last from 4, whose row points at the catalog: read
        // ten loads deep under a bound of 10, 4 rebuilds the index, which takes in object stream 20 once the loads are done,
        // holding 70 and a member of about 100 KB that does not compress. The decoding goes a load deep, and serves a read of
        // 70 from a load in flight without decoding again: kept as deep as the read that set the rebuild off, it would serve
        // only a read from no load in flight (#163).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[4] = rows[1];

        for (var number = 50; number < 59; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {(number < 58 ? number + 1 : 4)} 0 R >>\nstream\nx\nendstream"));
        }

        var random = new Random(7);
        var noise = string.Concat(Enumerable.Range(0, 50_000).Select(_ => random.Next(256).ToString("x2", CultureInfo.InvariantCulture)));
        file.PaddedObjectStream(20, [(70, "1"), (71, $"<{noise}>")], 0);
        file.Table(59, rows, "/Size 59 /Root 1 0 R");
        using var source = new OffsetCountingSource(file.Bytes);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 10 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(50));
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.XRefRebuilt);
        var read = source.BytesRead;

        document.GetObject(new PdfObjectId(70)).ToString().Should().Be("1");
        source.BytesRead.Should().Be(read, "the rebuild's decoding of 20 serves the read");
    }

    [Fact]
    public void A_rebuild_reads_an_object_a_member_redefines_from_the_member_where_the_loads_nesting_cut_its_first_definition()
    {
        // A file with no index to read: stream 5 takes its /Length from a chain past a bound of 3 loads, and object stream 20,
        // written after it, holds 5 again, 1. The rebuild tells each object it found, 5 among them, read cut from no load in
        // flight; it then takes in 20, whose 5 replaces the stream, and 10, written before 20, which takes its /N from 5. Read
        // from no load in flight again, 5 is the member, and 10 serves 11: what the cut read of the stream kept for that depth
        // is let go with the definition it read (#163).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(5, "<< /Length 6 0 R >>\nstream\nx\nendstream");

        for (var number = 6; number < 9; number++)
        {
            file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {number + 1} 0 R >>\nstream\nx\nendstream"));
        }

        file.Object(9, "1");
        var (data, first) = ConvergenceShapes.ObjectStreamData((11, "(eleven)"));
        file.Object(10, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 5 0 R /First {first} /Length {data.Length} >>\nstream\n{data}\nendstream"));
        file.ObjectStream(20, [(5, "1")]);
        file.Raw("trailer\n<< /Root 1 0 R >>\nstartxref\n9\n%%EOF\n");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 3 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(11)).ToString().Should().Be("\"eleven\"");
    }

    [Fact]
    public void Once_a_read_past_the_loads_nesting_ends_the_reader_keeps_of_each_object_it_cut_what_it_last_gave()
    {
        // Under a bound of 4 loads, stream 10 heads a chain of streams each taking its /Length from the next, and streams 20 to
        // 34 lead to it, or to 20, by their own: each read below is cut, and what it gave of each object is kept for the depth
        // it was read from, and, once it ends, for the last depth it read the object from alone (#163). Read through 23, then
        // 30, then 20, 10 is read from depths 2 and 3, and 20 from depths 1 and 0: read again from depth 2 through 32, 10 is
        // loaded again, and from depth 1 through 24, so is 20. Read through object stream 40, which takes its /Length and its
        // /Filter from 10, 10 is read from depth 2, then from depth 1: read again from depth 1 through 34, it is served from
        // what the last read kept.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        void Stream(int number, int length) =>
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {length} 0 R >>\nstream\nx\nendstream"));

        for (var number = 10; number < 16; number++)
        {
            Stream(number, number + 1);
        }

        rows[16] = file.Object(16, "1");
        (int Number, int Length)[] leads = [(20, 21), (21, 22), (22, 10), (23, 20), (24, 20), (30, 31), (31, 10), (32, 33), (33, 10), (34, 10)];

        foreach (var (number, length) in leads)
        {
            Stream(number, length);
        }

        rows[40] = file.Object(40, "<< /Type /ObjStm /N 1 /First 5 /Length 10 0 R /Filter 10 0 R >>\nstream\n41 0 (forty-one)\nendstream");
        file.CompressedCrossReferenceStream(50, 51, number => number == 41 ? (2, 40, 0) : rows.TryGetValue(number, out var at) ? (1, at, 0) : (0, 0, 0), "/Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 4 } };

        using (var source = new OffsetCountingSource(file.Bytes))
        using (var document = new PdfReader(options).Open(source, ownsSource: false))
        {
            foreach (var number in (int[])[23, 30, 20])
            {
                document.GetObject(new PdfObjectId(number));
            }

            Loads(source, rows[10], () => document.GetObject(new PdfObjectId(32))).Should().BePositive("10 was last read from depth 3");
            Loads(source, rows[20], () => document.GetObject(new PdfObjectId(24))).Should().BePositive("20 was last read from depth 0");
        }

        using (var source = new OffsetCountingSource(file.Bytes))
        using (var document = new PdfReader(options).Open(source, ownsSource: false))
        {
            document.GetObject(new PdfObjectId(41));

            Loads(source, rows[10], () => document.GetObject(new PdfObjectId(34))).Should().Be(0, "10 was last read from depth 1");
        }

        // Gives how many times the object at offset is loaded while read runs: a load reads from the byte before its row's.
        static int Loads(OffsetCountingSource source, long offset, Action read)
        {
            var before = source.Reads.GetValueOrDefault(offset - 1) + source.Reads.GetValueOrDefault(offset);
            read();
            return source.Reads.GetValueOrDefault(offset - 1) + source.Reads.GetValueOrDefault(offset) - before;
        }
    }

    [Fact]
    public void What_reads_past_the_loads_nesting_kept_is_let_go_of_once_newer_ones_fill_the_cache_however_many_reads_kept_values_for_themselves_alone()
    {
        // Under a bound of 3 loads and a cache of 64 objects, streams 200 onward each take their /Length from 100, which heads a
        // chain: each read of one is cut, and kept for the depth it was read from. Five are read; then sixty validations, each
        // of whose probes reads stream 40 through object 7, which a loop of object streams holds, as null, and keeps what it
        // read for that read alone (#313): the order in which the cache lets go of what it keeps is rid of those entries as
        // they pile up, and keeps the five. Read after 85 more, 200 is let go of, and loaded again (#163).
        var (members, first) = ConvergenceShapes.ObjectStreamData((10, "(ten)"), (11, "(eleven)"));
        var (loop, loopFirst) = ConvergenceShapes.ObjectStreamData((7, "15"), (20, "0"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [6] = ("/Type /ObjStm /N 1 /First 5 /Length 20 0 R", Encoding.Latin1.GetBytes(string.Create(CultureInfo.InvariantCulture, $"31 0 {loopFirst} "))),
            [21] = ("/Type /ObjStm /N 2 /First 31 0 R /Length @L", Encoding.Latin1.GetBytes(loop)),
            [19] = (string.Create(CultureInfo.InvariantCulture, $"/Type 40 0 R /N 2 /First {first} /Length @L"), Encoding.Latin1.GetBytes(members)),
            [40] = ("<< /Length 7 0 R >>\nstream\nxx endstream yy\nendstream", null),
            [106] = ("1", null),
        };

        for (var number = 100; number < 106; number++)
        {
            objects[number] = (string.Create(CultureInfo.InvariantCulture, $"<< /Length {number + 1} 0 R >>\nstream\nx\nendstream"), null);
        }

        for (var number = 200; number < 290; number++)
        {
            objects[number] = ("<< /Length 100 0 R >>\nstream\nx\nendstream", null);
        }

        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [31] = (6, 0), [7] = (21, 0), [20] = (21, 1), [10] = (19, 0), [11] = (19, 1) });
        var row = PdfTemplate.OffsetOf(file, "200 0 obj");
        using var source = new OffsetCountingSource(file);
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxNestedLoads = 3 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        for (var number = 200; number < 205; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        // The orphan rule, which reads every object the rebuilt index holds, would fill the cache in each validation.
        for (var round = 0; round < 60; round++)
        {
            WithoutOrphanRule.Validator.Validate(document);
        }

        Loads(() => document.GetObject(new PdfObjectId(200))).Should().Be(0, "200 is kept");

        for (var number = 205; number < 290; number++)
        {
            document.GetObject(new PdfObjectId(number));
        }

        Loads(() => document.GetObject(new PdfObjectId(200))).Should().BePositive("200 was let go of for newer ones");

        // Gives how many times 200 is loaded while read runs: a load reads from the byte before its row's.
        int Loads(Action read)
        {
            var before = source.Reads.GetValueOrDefault(row - 1) + source.Reads.GetValueOrDefault(row);
            read();
            return source.Reads.GetValueOrDefault(row - 1) + source.Reads.GetValueOrDefault(row) - before;
        }
    }

    [Fact]
    public void Two_objects_a_decoding_the_loads_nesting_cut_serves_from_one_depth_read_whole_from_a_shallower_one()
    {
        // Object stream 800 takes its /Filter from 200 and its /DecodeParms from 3, which the first of 63 object streams each
        // taking its /Filter from the next holds. Read through 801, which 800 holds, 200 and 3 have the first stream decoded
        // two loads deep, from where the loads' nesting cuts the last stream: the decoding one of them made, cut, serves the
        // other, and what either gave there is kept for that depth alone. Read from the top, neither is cut: both read whole
        // (#163).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(63, more: (file, rows) =>
        {
            var data = Compress("801 0 (q) "u8.ToArray());
            rows[800] = (1, file.Object(800, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 6 /Filter 200 0 R /DecodeParms 3 0 R /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
            rows[801] = (2, 800, 0);
        });
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(801));

        document.GetObject(new PdfObjectId(3)).ToString().Should().Be("\"three\"");
        document.GetObject(new PdfObjectId(200)).ToString().Should().Be("/FlateDecode");
    }

    [Fact]
    public void Under_ThrowOnLimit_an_object_a_kept_decoding_exception_is_thrown_through_reads_whole_from_a_shallower_depth()
    {
        // Streams 700 and 701 take their /Length from 200 and from 3, which the first of 63 object streams each taking its
        // /Filter from the next holds: read through either, the first stream is decoded two loads deep, from where the loads'
        // nesting cuts the last. Read through 700, the decoding throws, and is kept for that depth; read through 701, it throws
        // again, and 3, which it passes through, keeps the exception for its own depth alone: read from the top, where nothing
        // cuts it, 3 reads whole (#163, #397).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(63, more: (file, rows) =>
        {
            rows[700] = (1, file.Object(700, "<< /Length 200 0 R >>\nstream\nx\nendstream"), 0);
            rows[701] = (1, file.Object(701, "<< /Length 3 0 R >>\nstream\nx\nendstream"), 0);
        });
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true }).Open(file);

        var first = () => document.GetObject(new PdfObjectId(700));
        var second = () => document.GetObject(new PdfObjectId(701));

        first.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        second.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        document.GetObject(new PdfObjectId(3)).ToString().Should().Be("\"three\"");
    }

    [Fact]
    public void Under_ThrowOnLimit_an_object_stream_whose_decoding_the_nesting_cut_throws_again_after_the_loads_let_go_of_what_they_kept()
    {
        // As the test before, under a cache of 64 objects: read first, 3 has object stream 100 decoded a load deep, which the
        // loads' nesting cuts, and the decoding keeps its exception for that depth. Seventy objects past MaxObjectLength read
        // after it throw too, and seventy more read whole: the loads let go of what they kept of the chain, and the cache of
        // its streams. 200, read next from as deep, has 100's decoding throw again from what it kept for that depth, without
        // reading the chain again (#163, #397).
        var file = ObjectStreamsTakingTheirFilterFromTheNext(70, more: (file, rows) =>
        {
            for (var number = 700; number < 770; number++)
            {
                rows[number] = (1, file.Object(number, "(" + new string('x', 2000) + ")"), 0);
                rows[number + 100] = (1, file.Object(number + 100, "(whole)"), 0);
            }
        });
        using var source = new OffsetCountingSource(file);
        var options = new PdfReaderOptions { ThrowOnLimit = true, ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);

        var three = () => document.GetObject(new PdfObjectId(3));
        three.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);

        for (var number = 700; number < 770; number++)
        {
            var past = () => document.GetObject(new PdfObjectId(number));
            past.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObject);
            document.GetObject(new PdfObjectId(number + 100)).ToString().Should().Be("\"whole\"");
        }

        var read = source.BytesRead;
        var other = () => document.GetObject(new PdfObjectId(200));

        other.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitNestedLoads);
        source.BytesRead.Should().Be(read, "the decoding's exception is thrown again without decoding");
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 20 })]
    [InlineData(new[] { 50000 })]
    [InlineData(new[] { 20, 50000 })]
    public void A_member_an_object_stream_decoded_under_a_load_the_nesting_cut_reads_as_a_fresh_read_gives_it(int[] before)
    {
        // Read through the chain, object stream 20 loads 64 levels deep, where it reads its parameters as null; read from the
        // top, it reads them: what it gave there serves no read from a shallower place, whatever was read before (#396).
        using var document = new PdfReader().Open(MemberAChainReachesPastTheNesting());

        foreach (var number in before)
        {
            document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(90000)).Should().Be(PdfNull.Instance);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(80)]
    public void Under_ThrowOnLimit_a_heavy_object_whose_inner_load_reaches_a_guard_is_read_once_however_many_candidates_lead_to_it(int candidates)
    {
        // Each candidate for a catalog takes its /Type from stream 61, whose 4 MB dictionary is read before its /Length, which
        // an object stream decoding past 1 MB holds: every load the guard's exception passes through keeps it (#397).
        var file = CandidatesThroughAHeavyStreamOverABomb(candidates);
        using var source = new StrictCountingSource(file);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 * 1024 }, ThrowOnLimit = true };

        var opening = () => new PdfReader(options).Open(source, ownsSource: false);

        opening.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
        source.BytesRead.Should().BeLessThan(3L * file.Length, "stream 61 is read once, not once for each candidate");
    }

    [Fact]
    public void A_fault_of_an_object_stream_is_held_once_by_its_document_however_often_the_stream_is_decoded()
    {
        // Object stream 7's hexadecimal data lacks its end marker. The reader decodes it to serve object 6, and again to
        // serve object 10 once a stream of 33 MB has pushed it out of the budget; the validator decodes it once more, and
        // a caller twice, passing no diagnostics and then the document's: the document holds the report once (#144).
        // Diagnostics a caller passes of its own hold every decoding's. Object 9 is followed by 33 MB of padding, which an
        // object limit of 64 MB lets the reader see to its end.
        var file = PackedFile(
            [
                new PackedStream(7, "/Filter /ASCIIHexDecode", [(6, "<< /Title (six) >>"), (10, "<< /Title (ten) >>")], PackedData.Hex),
                new PackedStream(8, string.Empty, [(9, "<< /K (large) >>")], PackedData.Flate, Padding: 33 * 1024 * 1024),
            ]);
        file[file.AsSpan().IndexOf(">\nendstream"u8)] = (byte)' ';
        var header = file.AsSpan().IndexOf("7 0 obj"u8);
        var dataStart = header + file.AsSpan(header).IndexOf("stream\n"u8) + "stream\n".Length;
        var report = $"Repair filter.failed at {dataStart}: An ASCIIHex stream ends without its > end marker; it decoded to the end of its data.";

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 64 * 1024 * 1024 } }).Open(file);
        Title(document.GetObject(new PdfObjectId(6))).Should().Be("six");
        document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfDictionary>();
        Title(document.GetObject(new PdfObjectId(10))).Should().Be("ten");
        new PdfValidator().Validate(document);
        var stream = document.GetObject(new PdfObjectId(7)).AsStream().Required();
        stream.Decode();
        stream.Decode(document.Diagnostics);
        var own = new PdfDiagnostics();
        stream.Decode(own);
        stream.Decode(own);

        document.Diagnostics.Select(d => d.ToString()).Should().Equal(report);
        own.Select(d => d.ToString()).Should().Equal(report, report);
    }

    [Fact]
    public void A_document_holds_alike_reports_of_two_streams_and_of_two_filters_of_one_stream_each_once_a_decoding()
    {
        // Streams 3 and 4 lack their hexadecimal end markers alike, and each filter of stream 5 lacks it too: reports under
        // the same code, of the same message for stream 5's two filters, which are not repeats of an earlier decoding.
        // Decoded twice each into the document's diagnostics, they are held once a stream and once a filter (#144).
        var inner = Convert.ToHexString("Hello"u8);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter /ASCIIHexDecode", inner)
            .Stream(4, "/Filter /ASCIIHexDecode", inner)
            .Stream(5, "/Filter [/ASCIIHexDecode /ASCIIHexDecode]", Convert.ToHexString(Encoding.ASCII.GetBytes(inner)))
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader().Open(file);

        foreach (var number in (int[])[3, 4, 5, 3, 4, 5])
        {
            Encoding.ASCII.GetString(document.GetObject(new PdfObjectId(number)).AsStream().Required().Decode().Span).Should().Be("Hello");
        }

        document.Diagnostics.Select(d => d.Code).Should().Equal(Enumerable.Repeat(PdfDiagnosticCode.FilterFailed, 4));
        document.Diagnostics.Select(d => d.Position).Distinct().Should().HaveCount(3);
        document.Diagnostics.Select(d => d.Message).Should().OnlyContain(
            message => message == "An ASCIIHex stream ends without its > end marker; it decoded to the end of its data.");
    }

    [Fact]
    public void What_a_decoding_met_before_a_guard_threw_is_held_once_though_each_decoding_throws()
    {
        // Stream 3's hexadecimal data passes over a byte that encodes nothing, then decodes past the bound: opened to
        // throw, each decoding throws at the guard, and what it met before is moved into the document all the same, once.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter /ASCIIHexDecode", "4G" + Convert.ToHexString(new byte[64]) + ">")
            .BuildClassic(rootNumber: 1);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 16 }, ThrowOnLimit = true };

        using var document = new PdfReader(options).Open(file);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();

        FluentActions.Invoking(() => stream.Decode()).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => stream.Decode(document.Diagnostics)).Should().Throw<PdfLimitExceededException>();

        document.Diagnostics.Select(d => d.Message).Should().Equal(
            "An ASCIIHex stream holds a byte that encodes nothing before decoding stopped at the bound, at byte 2; it was passed over.");
    }

    [Fact]
    public void A_report_the_capacity_leaves_out_of_one_decoding_is_counted_by_its_document()
    {
        // One decoding reports two faults of stream 3 — a byte that encodes nothing, and no end marker — into a document
        // that keeps one report: the second is counted among those it left out, as any report it has no room for is.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter /ASCIIHexDecode", "4G8656C6C6F")
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 1 }).Open(file);
        document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode();

        document.Diagnostics.Select(d => d.Message).Should().Equal(
            "An ASCIIHex stream holds a byte that encodes nothing, at byte 2 of its 11; it was passed over.");
        document.Diagnostics.SuppressedCount.Should().Be(1);
    }

    [Fact]
    public void A_report_full_diagnostics_left_out_is_counted_again_each_time_its_stream_is_decoded()
    {
        // Stream 3 fills a document that keeps one report; stream 4's fault finds no room, and each decoding of stream 4
        // meets it again: it is counted each time, as a report the document has no room for is.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter /ASCIIHexDecode", "48656C6C6F")
            .Stream(4, "/Filter /ASCIIHexDecode", "4G8656C6C6F>")
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 1 }).Open(file);
        document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode();
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();
        var counts = new List<int>();

        for (var decoding = 0; decoding < 3; decoding++)
        {
            stream.Decode();
            counts.Add(document.Diagnostics.SuppressedCount);
        }

        counts.Should().Equal(1, 2, 3);
        document.Diagnostics.Should().ContainSingle();
    }

    [Fact]
    public void A_report_its_document_holds_takes_no_room_when_a_stream_is_decoded_again_into_full_diagnostics()
    {
        // The document keeps one report: decoding the stream again repeats it, which is dropped before it can take room or
        // be counted as one the capacity left out.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter /ASCIIHexDecode", "48656C6C6F")
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 1 }).Open(file);
        var stream = document.GetObject(new PdfObjectId(3)).AsStream().Required();
        stream.Decode();
        stream.Decode();

        document.Diagnostics.Should().ContainSingle();
        document.Diagnostics.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void A_guard_an_object_stream_reaches_is_held_once_by_its_document_and_counted_each_time()
    {
        // Object stream 7 decodes past the bound: the reader, the validator and a caller each decode it, and each cut is
        // the guard's, counted though its document holds its report once (#144): what the guard cut is never taken for
        // damage. Opened to throw, each decoding throws.
        var file = PackedFile([new PackedStream(7, string.Empty, [(6, "<< /Title (six) >>")], PackedData.Flate, Padding: 4096)]);
        var limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 };

        using (var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file))
        {
            Title(document.GetObject(new PdfObjectId(6))).Should().Be("six");
            new PdfValidator().Validate(document);
            var stream = document.GetObject(new PdfObjectId(7)).AsStream().Required();
            stream.Decode();
            var own = new PdfDiagnostics();
            stream.Decode(own);

            document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
            document.Diagnostics.LimitsReached.Should().Be(3);
            own.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        }

        using var strict = new PdfReader(new PdfReaderOptions { Limits = limits, ThrowOnLimit = true }).Open(file);
        var data = strict.GetObject(new PdfObjectId(7)).AsStream().Required();

        FluentActions.Invoking(() => data.Decode()).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => data.Decode()).Should().Throw<PdfLimitExceededException>();
        strict.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_object_stream_that_needs_an_object_it_holds_reads_the_same_after_the_budget_lets_it_go()
    {
        // Object stream 7 names its own object 5 as its filter: decoded, it reads 5 as null, so its data is taken as
        // written. Once 5 is read and kept, and a stream of 33 MB has pushed 7 out of the budget, decoding 7 again
        // must read 5 as null again, or 7 would be taken as hexadecimal and object 6 lost.
        var file = PackedFile(
            [
                new PackedStream(7, "/Filter 5 0 R", [(5, "/ASCIIHexDecode"), (6, "<< /Title (six) >>")], PackedData.Plain),
                new PackedStream(8, string.Empty, [(9, "<< /K (large) >>")], PackedData.Flate, Padding: 33 * 1024 * 1024),
            ]);

        using var fresh = new PdfReader().Open(file);
        var expected = fresh.GetObject(new PdfObjectId(6));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(5)).Should().Be(PdfName.Get("ASCIIHexDecode"));
        document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfDictionary>();
        var six = document.GetObject(new PdfObjectId(6));

        Title(six).Should().Be("six").And.Be(Title(expected));
        document.Reader.ObjectStreamBytes.Should().BeLessThanOrEqualTo(34L * 1024 * 1024);
    }

    [Fact]
    public void An_object_stream_decoded_again_while_it_is_decoded_counts_once_against_the_budget()
    {
        // Object stream 7 takes its /DecodeParms from object 5, which it holds and the index does not list — its row is
        // refused, placing it in object stream 0, which is no object number —, the object left for a rebuild to find.
        // Decoding 7 asks for 5, which rebuilds the index; the rebuilt index places 5 in 7, which is decoded again, 5 read
        // as null, and kept. The first decoding then keeps 7 in place of the second: its data counts once, as it does in
        // the sound file. A row of a reserved type, which once left 5 out of the index, now reads as the null object
        // (#221).
        var sound = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Predictor 1 >>")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true, objectStreamEntries: "/DecodeParms 5 0 R");
        var text = Encoding.Latin1.GetString(sound);
        var dictionary = text.IndexOf("/Type /XRef /Size 9 ", StringComparison.Ordinal);
        var rows = text.IndexOf("stream\n", dictionary, StringComparison.Ordinal) + "stream\n".Length;
        var chars = text.ToCharArray();
        chars.AsSpan(rows + (5 * 7) + 1, 4).Clear();
        var file = Encoding.Latin1.GetBytes(chars);

        using var expected = new PdfReader().Open(sound);
        Title(expected.GetObject(new PdfObjectId(6))).Should().Be("six");

        using var document = new PdfReader().Open(file);
        var six = document.GetObject(new PdfObjectId(6));

        Title(six).Should().Be("six");
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsDictionary().Required().GetInteger(PdfName.Get("Predictor")).Should().Be(1);
        document.Reader.ObjectStreamBytes.Should().Be(expected.Reader.ObjectStreamBytes).And.BePositive();
    }

    [Fact]
    public void An_object_stream_decoded_again_while_it_is_decoded_and_short_both_times_reads_as_nothing_without_failing()
    {
        // Object stream 7 takes its first filter from object 10, which object stream 9, written before it, holds, and the
        // parameters of its second, a Flate step, from object 5, which 7 holds and the index does not list — its row is
        // refused, placing it in object stream 0, which is no object number —, in an index a row short of its /Size. Decoding
        // 7 asks for 5, which rebuilds the index. The rebuild takes 7 in first, the stream written last, while 10 is not yet
        // in the index: it reads 7 as far as its first filter, which names none yet, and places 5 and 6 in it. 9 then takes
        // 10 in, which 7 read: 7 is decoded again in that round, and in the next, which takes the streams in again (#356),
        // and each time decoding 7 asks for 5, which decodes 7 again inside the first decoding, through /ASCIIHexDecode this
        // time, into fewer bytes than its /First: neither decoding gives anything to keep, and the second to end has nothing
        // to take the place of. 7 now places nothing, which 5 read, and the third time the rebuild takes the streams in reads
        // 7 once, 5 out of the index: what the second reported of 7 needing itself is withdrawn, and 6 reads as null. A row
        // of a reserved type, which once left 5 out of the index, now reads as the null object (#221).
        using var output = new MemoryStream();
        var offsets = new Dictionary<int, long>();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));

        void WriteObject(int number, string body)
        {
            offsets[number] = output.Position;
            Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        Write("%PDF-1.5\n");
        WriteObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        WriteObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        WriteObject(9, "<< /Type /ObjStm /N 1 /First 5 /Extends 99 0 R /Length 21 >>\nstream\n10 0 /ASCIIHexDecode\n\nendstream");
        WriteObject(7, "<< /Type /ObjStm /N 2 /First 9 /Filter [10 0 R /FlateDecode] /DecodeParms 5 0 R /Length 47 >>\nstream\n5 0 6 19 << /Predictor 1 >>\n<< /Title (six) >>\n\nendstream");

        var xref = output.Position;
        using var rows = new MemoryStream();
        (int Type, long Field, int Index)[] entries =
        [
            (0, 0, 65535), (1, offsets[1], 0), (1, offsets[2], 0), (0, 0, 0), (0, 0, 0), (2, 0, 0),
            (2, 7, 1), (1, offsets[7], 0), (0, 0, 0), (1, offsets[9], 0), (2, 9, 0), (1, xref, 0),
        ];

        foreach (var (type, field, index) in entries)
        {
            rows.Write([(byte)type, (byte)(field >> 24), (byte)(field >> 16), (byte)(field >> 8), (byte)field, (byte)(index >> 8), (byte)index]);
        }

        Write(string.Create(CultureInfo.InvariantCulture, $"11 0 obj\n<< /Type /XRef /Size 13 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n"));
        output.Write(rows.ToArray());
        Write(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n"));

        var bytes = output.ToArray();
        var dataStart = offsets[7] + bytes.AsSpan((int)offsets[7]).IndexOf("stream\n"u8) + "stream\n".Length;
        using var source = new OffsetCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var six = document.GetObject(new PdfObjectId(6));

        six.Should().BeOfType<PdfNull>();
        source.Reads.GetValueOrDefault(dataStart).Should().Be(7, "7 is decoded once before the rebuild, three times in its first round, the third inside the second, twice in the second round, the second inside the first, and once in the third");
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(10)).Should().Be(PdfName.Get("ASCIIHexDecode"));
        document.Reader.ObjectStreamBytes.Should().Be(21 + 16, "only object stream 9 is kept: its data, and its header's tables and lookup");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectStreamUnreadable, "the stream is reported once, however often it is decoded (#187)");
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference);
    }

    [Fact]
    public void Two_object_streams_that_need_each_other_read_the_same_after_the_budget_lets_them_go()
    {
        // Stream 10 takes its filter from 21, held by stream 11, which takes its own from 23, held by stream 10:
        // decoding 10 decodes 11, which reads 23 as null and is taken as written; 21 then says 10 is hexadecimal.
        // Once 23 is read and kept and both streams are pushed out of the budget, decoding 11 again on its own must
        // read 23 as null again, or it would be taken as hexadecimal and object 22 lost.
        var file = PackedFile(
            [
                new PackedStream(10, "/Filter 21 0 R", [(20, "<< /Title (twenty) >>"), (23, "/ASCIIHexDecode")], PackedData.Hex),
                new PackedStream(11, "/Filter 23 0 R", [(21, "/ASCIIHexDecode"), (22, "<< /Title (twenty-two) >>")], PackedData.Plain),
                new PackedStream(12, string.Empty, [(9, "<< /K (large) >>")], PackedData.Flate, Padding: 33 * 1024 * 1024),
            ]);

        using var fresh = new PdfReader().Open(file);
        fresh.GetObject(new PdfObjectId(20)).Should().BeOfType<PdfDictionary>();
        var expected = fresh.GetObject(new PdfObjectId(22));

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(20)).Should().BeOfType<PdfDictionary>();
        document.GetObject(new PdfObjectId(23)).Should().Be(PdfName.Get("ASCIIHexDecode"));
        document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfDictionary>();
        var twentyTwo = document.GetObject(new PdfObjectId(22));

        Title(twentyTwo).Should().Be("twenty-two").And.Be(Title(expected));
    }

    [Fact]
    public void An_object_stream_a_load_too_deep_could_not_reach_is_read_from_a_shallower_one()
    {
        // Sixty-three streams each take their /Length from the next; the last takes it from object 5, in object
        // stream 7. Asked from the top of the chain, object 5 is the sixty-fourth load and stream 7 the sixty-fifth,
        // one past the deepest the reader follows: stream 7 reads as null there. Asked afterwards on their own, the
        // objects it holds read as they are.
        var direct = new List<(int Number, string Body)>();
        for (var number = 100; number < 163; number++)
        {
            var length = number < 162 ? $"{number + 1} 0 R" : "5 0 R";
            direct.Add((number, $"<< /Length {length} >>\nstream\nx\nendstream"));
        }

        var file = PackedFile(
            [new PackedStream(7, string.Empty, [(5, "1"), (6, "<< /Title (six) >>")], PackedData.Plain)],
            direct);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(100));

        document.Diagnostics.Contains(PdfDiagnosticCode.LimitNestedLoads).Should().BeTrue();
        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfDictionary>();
        document.GetObject(new PdfObjectId(5)).Should().Be(PdfInteger.Create(1));
    }

    [Fact]
    public void A_rebuild_a_read_sets_off_reads_the_file_no_more_than_one_run_first()
    {
        // Object 6, which the catalog names, is held by object stream 7, and 2,000 objects are written directly in the file.
        // With 7's row outside the file, reading 6 rebuilds the index while 7 is being loaded; with an unreferenced row
        // outside the file instead, settling rebuilds it first. Expanded once for the loads in flight and again when the
        // rebuild was finished, the objects were read twice over; they are read once.
        var (underALoad, first) = (ObjectsAndAMember(brokenRow: 7), ObjectsAndAMember(brokenRow: 8));
        using var inFlightSource = new StrictCountingSource(underALoad);
        using var firstSource = new StrictCountingSource(first);
        using var inFlight = new PdfReader().Open(inFlightSource, ownsSource: false);
        using var settled = new PdfReader().Open(firstSource, ownsSource: false);
        var (inFlightOpened, firstOpened) = (inFlightSource.BytesRead, firstSource.BytesRead);

        inFlight.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>();
        settled.Reader.SettleIndex();
        settled.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfString>();

        inFlight.WasRepaired.Should().BeTrue();
        settled.WasRepaired.Should().BeTrue();
        (inFlightSource.BytesRead - inFlightOpened).Should().BeLessThan((firstSource.BytesRead - firstOpened) * 5 / 4);
    }

    [Fact]
    public void Enumerating_the_object_numbers_across_a_rebuild_a_read_sets_off_gives_the_numbers_it_began_with()
    {
        // Object 3's row lies 700 bytes before its header, inside object 4's string, so that reading 3 rebuilds the index
        // while the loop enumerates it. The enumeration threw at its next step; it gives the numbers the index held when it
        // began, and the next one those of the rebuilt index, which holds no free entry (#167).
        using var document = new PdfReader().Open(RebuiltOnReadingThree());
        var visited = new List<int>();

        foreach (var number in document.ObjectNumbers)
        {
            visited.Add(number);
            _ = document.GetObject(new PdfObjectId(number));
        }

        visited.Should().Equal(0, 1, 2, 3, 4);
        document.WasRepaired.Should().BeTrue();
        document.ObjectCount.Should().Be(4);
        document.ObjectNumbers.Should().Equal(1, 2, 4, 3);
    }

    [Fact]
    public void Enumerating_the_object_numbers_across_validations_gives_the_numbers_it_began_with()
    {
        // The same file, validated at each step: the first validation rebuilds the index before its first rule (ADR 50),
        // while the loop enumerates it, which threw after one validation (#167).
        using var document = new PdfReader().Open(RebuiltOnReadingThree());
        var visited = new List<int>();

        foreach (var number in document.ObjectNumbers)
        {
            visited.Add(number);
            _ = new PdfValidator().Validate(document);
        }

        visited.Should().Equal(0, 1, 2, 3, 4);
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().Equal(1, 2, 4, 3);
    }

    [Theory]
    [InlineData("entries")]
    [InlineData("keys")]
    [InlineData("validations")]
    public void A_trailer_taken_before_a_rebuild_is_left_as_it_was_and_the_next_one_is_the_rebuilt_one(string loop)
    {
        // #237's shape: the newest trailer names /Bar 4 0 R and a /Prev nothing is at, and an older one gives /Foo and /Info.
        // Resolving /Bar rebuilds the index, and so does validating, which merges the older trailer: into the very dictionary
        // the loop enumerated, which threw at its next step. It merges into a new one, which the next call gives (#167).
        using var document = new PdfReader().Open(PdfTemplate.Build(ConvergenceShapes.TrailerPrevLastTemplate));
        var taken = document.Trailer;

        switch (loop)
        {
            case "entries":
                foreach (var (_, value) in document.Trailer)
                {
                    _ = value.Resolve();
                }

                break;

            case "keys":
                foreach (var key in document.Trailer.Keys)
                {
                    _ = document.Trailer[key]!.Resolve();
                }

                break;

            default:
                foreach (var (_, _) in document.Trailer)
                {
                    _ = new PdfValidator().Validate(document);
                }

                break;
        }

        document.WasRepaired.Should().BeTrue();
        taken.Keys.Select(key => key.Value).Should().Equal("Size", "Root", "Bar", "Prev");
        document.Trailer.Should().NotBeSameAs(taken);
        document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo(["Size", "Root", "Bar", "Prev", "Foo", "Info"]);
        document.Catalog.Should().BeSameAs(document.GetObject(new PdfObjectId(1)) as PdfDictionary);
    }

    [Theory]
    [InlineData("a cross-reference stream alone")]
    [InlineData("a table and the stream its /XRefStm names")]
    public void An_encryption_a_cross_reference_stream_gives_refuses_a_document_rebuilt_as_it_opens(string sections)
    {
        // The file's startxref names nothing, and the rebuild that opening sets off merged only the dictionaries trailer
        // keywords introduce: a cross-reference stream's /Encrypt, the trailer ISO 32000-1 makes its dictionary (7.5.8.2),
        // was lost, and the document opened as unencrypted, handing out what it encrypts. The rebuild merges a stream's
        // trailer keys beside the classic trailers', the newest first (#154).
        const string Encrypt = "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>";
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [4] = (1, file.Object(4, Encrypt), 0),
        };
        var stream = file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R /Encrypt 4 0 R /ID [<01> <02>]");

        if (sections != "a cross-reference stream alone")
        {
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 8 /Root 1 0 R /XRefStm {stream} >>\n"));
        }

        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n9\n%%EOF\n");

        FluentActions.Invoking(() => new PdfReader().Open(bytes)).Should().Throw<PdfEncryptedException>();
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(bytes);
        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeTrue();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptLate);
        document.Trailer.ContainsKey(PdfName.ID).Should().BeTrue();
        document.Trailer.ContainsKey(PdfName.Get("W")).Should().BeFalse("a stream's own keys describe the stream, not the document");
    }

    [Theory]
    [InlineData("9 0 R", "", "The trailer's /Encrypt names object 9, which reads as null, not an encryption dictionary; the document is read as unencrypted.")]
    [InlineData("9 0 R", "null", "The trailer's /Encrypt names object 9, which reads as null, not an encryption dictionary; the document is read as unencrypted.")]
    [InlineData("9 0 R", "5", "The trailer's /Encrypt names object 9, which reads as an integer, not an encryption dictionary; the document is read as unencrypted.")]
    [InlineData("/Standard", "", "The trailer's /Encrypt is a name, not an encryption dictionary; the document is read as unencrypted.")]
    [InlineData("5", "", "The trailer's /Encrypt is an integer, not an encryption dictionary; the document is read as unencrypted.")]
    public void An_encrypt_entry_that_gives_no_encryption_dictionary_opens_the_document_unencrypted_and_is_reported(
        string value, string nine, string message)
    {
        // A reference to an object the file lacks, or to one that is null, is null (ISO 32000-1, 7.3.10), and a key given
        // null is absent (7.3.7): qpdf opens such a file as unencrypted. A name or an integer gives nothing to decrypt with,
        // and pdf.js and PDFBox read it so too. Each refused the file under ThrowOnEncrypted, with no diagnostic (#154).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (nine.Length > 0)
        {
            builder.WithObject(9, nine);
        }

        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(builder.BuildClassic(rootNumber: 1))
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Encrypt " + value + " >>", StringComparison.Ordinal));

        using var document = new PdfReader().Open(bytes);

        document.IsEncrypted.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid)
            .Which.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("an encryption dictionary")]
    [InlineData("a length")]
    public void A_member_named_under_another_generation_is_none_the_file_defines_whatever_a_guard_did_to_its_object_stream(string named)
    {
        // Object stream 3's decoded data passes MaxDecodedStreamLength, lowered to 1 KB, before its members start: 8 and 9 are
        // unread for the guard. The trailer's /Encrypt names 9, or stream 5's /Length names 8, under generation 1; a member of
        // an object stream carries generation 0 (ISO 32000-1, 7.5.7), which its entry says before it is read, so the reference
        // names an object the file does not define, whatever the guard did, as one read whole would (#185, #456).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [3] = (1, file.PaddedObjectStream(3, [(9, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"), (8, "3")], 4096), 0),
            [5] = (1, file.Object(5, "<< /Length 8 1 R >>\nstream\nabc\nendstream"), 0),
            [8] = (2, 3, 1),
            [9] = (2, 3, 0),
        };
        var encrypt = named == "an encryption dictionary" ? " /Encrypt 9 1 R /ID [<01> <02>]" : string.Empty;
        file.CrossReferenceStream(20, 21, rows, "/Root 1 0 R" + encrypt);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1024 } }).Open(
            file.Bytes);

        if (named == "an encryption dictionary")
        {
            document.IsEncrypted.Should().BeFalse();
            document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid);
        }
        else
        {
            document.GetObject(new PdfObjectId(5)).AsStream().Required().Data.Length.Should().Be(3);
            document.Diagnostics.Should().Contain(diagnostic => diagnostic.Message.Contains("8 1, which the file lacks", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void An_encrypt_entry_under_a_generation_its_object_does_not_carry_opens_unencrypted_whatever_a_guard_cut()
    {
        // The trailer's /Encrypt names object 9 under generation 1; it is written 9 0 obj, its dictionary past 300 spaces
        // MaxObjectLength, lowered to 128, cuts. A reference to an object the guard cut is the guard's, and left the document
        // encrypted; this one names an object the file does not define, whatever the guard did (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [9] = file.Object(9, new string(' ', 300) + "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"),
        };
        file.Table(10, rows, "/Size 10 /Root 1 0 R /Encrypt 9 1 R /ID [<01> <02>]");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } }).Open(file.Bytes);

        document.IsEncrypted.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid)
            .Which.Message.Should().Be("The trailer's /Encrypt names object 9, which reads as null, not an encryption dictionary; the document is read as unencrypted.");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_length_whose_chain_ends_at_a_reference_under_another_generation_names_that_reference(bool cut)
    {
        // Stream 3's /Length names object 7, which holds 8 1 R, and object 8 is written 8 0 obj — 300 spaces after its value,
        // which MaxObjectLength, lowered to 128, cuts: what the file lacks is the chain's last link, which the report names,
        // not the object the /Length names, whatever a guard did to object 8 (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 7 0 R >>\nstream\nhello\nendstream"),
            [7] = file.Object(7, "8 1 R"),
            [8] = file.Object(8, cut ? "4" + new string(' ', 300) : "4"),
        };
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        var limits = cut ? PdfReaderLimits.Default with { MaxObjectLength = 128 } : PdfReaderLimits.Default;
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(3).AsStream().Required();
        stream.Data.Length.Should().Be(5);
        stream.Data.CutByGuard.Should().BeFalse();

        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject).Should().Be(cut);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Contain("names object 8 1, which the file lacks");
    }

    [Fact]
    public void An_encryption_dictionary_a_guard_cuts_under_ThrowOnLimit_leaves_the_opening()
    {
        // Encryption is decided as the document opens, which loads the object /Encrypt names. Under ThrowOnLimit, a guard that
        // load reaches — the dictionary runs past MaxObjectLength, lowered to 1 KB — leaves the opening, and the document
        // it was opening with it (#154).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(9, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 /Pad (" + new string('x', 2048) + ") >>");
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(builder.BuildClassic(rootNumber: 1))
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Encrypt 9 0 R >>", StringComparison.Ordinal));
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };

        FluentActions.Invoking(() => new PdfReader(options).Open(bytes)).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void An_encryption_dictionary_whose_row_is_broken_is_read_through_the_index_rebuilt_as_the_document_opens()
    {
        // The row of object 9, the trailer's /Encrypt, lies in the middle of a long string, far from any header: loading it
        // as encryption is decided rebuilds the index, and the trailer the rebuild leaves is read again. The document opens
        // encrypted, its encryption dictionary found, and the rebuild, run as it opened, finds no /Encrypt late (#154).
        const string Encrypt = "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>";
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(9, Encrypt);
        var padding = file.Padding(3, 40_000);
        file.Table(10, new() { [1] = catalog, [2] = pages, [3] = padding, [9] = padding + 20_000 }, "/Size 10 /Root 1 0 R /Encrypt 9 0 R /ID [<01> <02>]");

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeTrue();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid);
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptLate);
    }

    [Fact]
    public void An_encryption_a_rebuild_merges_is_in_the_next_trailer_and_not_in_one_taken_before()
    {
        // #237's shape, the older trailer giving /Encrypt: the document opens as unencrypted, and the rebuild reading /Bar sets
        // off merges /Encrypt into the trailer the document gives next; the trailer taken before keeps none (#167). Whether
        // the document is encrypted was decided as it opened, and stays so, the rebuild saying what it merged (#154).
        var template = ConvergenceShapes.TrailerPrevLastTemplate.Replace(
            "/Info << /Title 5 >>", "/Encrypt << /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>", StringComparison.Ordinal);
        using var document = new PdfReader().Open(PdfTemplate.Build(template));
        var taken = document.Trailer;
        document.IsEncrypted.Should().BeFalse();

        _ = document.GetObject(new PdfObjectId(4));

        document.WasRepaired.Should().BeTrue();
        taken.ContainsKey(PdfName.Encrypt).Should().BeFalse();
        document.Trailer.ContainsKey(PdfName.Encrypt).Should().BeTrue();
        document.IsEncrypted.Should().BeFalse();
        document.Reader.EncryptFoundAfterOpening.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptLate);
    }

    [Theory]
    [InlineData("a read", "")]
    [InlineData("a validation", "")]
    [InlineData("a read", "cut")]
    [InlineData("a read", "cut, throwing")]
    [InlineData("a read", "absent")]
    [InlineData("a validation", "absent")]
    public void An_encrypt_entry_whose_object_the_opening_index_marks_free_is_reported_late_where_a_rebuild_after_opening_finds_it(
        string rebuiltBy, string guard)
    {
        // The cross-reference stream gives /Encrypt 9 0 R and marks object 9 free, which the file writes, an encryption
        // dictionary — or past 300 spaces, which MaxObjectLength, lowered to 128, cuts —, and places object 5 inside object
        // 2's header. The document opens unencrypted, its /Encrypt reading as null, and a read of object 5, or a
        // validation's start, rebuilds the index, which finds object 9. Nothing said the rebuild had found the encryption,
        // and the validator checked object streams that may be encrypted as plaintext: the rebuild, once finished, reports
        // it as it reports an /Encrypt it merges, whatever set it off, the document still read as it opened. A guard that
        // throws, reached reading object 9, leaves the read that set the rebuild off, the rebuild finished. Where the file
        // writes no object 9, the rebuild finds none either, and says nothing (#354).
        const string Encrypt = "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>";
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var cut = guard.StartsWith("cut", StringComparison.Ordinal);
        var found = guard != "absent";

        if (found)
        {
            file.Object(9, (cut ? new string(' ', 300) : string.Empty) + Encrypt);
        }

        rows[5] = (1, rows[2].Field2 + 2, 0);
        file.CrossReferenceStream(7, 10, rows, "/Root 1 0 R /Encrypt 9 0 R /ID [<01> <02>]");
        var limits = cut ? PdfReaderLimits.Default with { MaxObjectLength = 128 } : PdfReaderLimits.Default;
        var options = new PdfReaderOptions { Limits = limits, ThrowOnLimit = guard == "cut, throwing" };

        using var document = new PdfReader(options).Open(file.Bytes);
        document.IsEncrypted.Should().BeFalse();
        document.Reader.EncryptFoundAfterOpening.Should().BeFalse();

        var rebuilding = () =>
        {
            if (rebuiltBy == "a read")
            {
                _ = document.GetObject(new PdfObjectId(5));
            }
            else
            {
                _ = new PdfValidator().Validate(document);
            }
        };

        if (options.ThrowOnLimit)
        {
            rebuilding.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObject);
        }
        else
        {
            rebuilding();
        }

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeFalse();
        document.Reader.EncryptFoundAfterOpening.Should().Be(found);
        document.Reader.EncryptResolvedAfterOpening.Should().Be(found);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid);

        if (!found)
        {
            document.Diagnostics.Contains(PdfDiagnosticCode.TrailerEncryptLate).Should().BeFalse();
            return;
        }

        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptLate).Which.Message.Should().Be(
            "The trailer's /Encrypt names object 9, which gave no encryption dictionary as the document opened and leads through the rebuilt index to " +
            (cut ? "an object one of the reader's limits kept it from reading" : "a dictionary") +
            "; the document is still read as unencrypted, as it opened.");
    }

    [Fact]
    public void An_encrypt_entry_whose_object_a_rebuild_after_opening_finds_in_an_object_stream_throws_the_guard_its_resolution_reaches()
    {
        // The cross-reference stream gives /Encrypt 9 0 R, which it marks free, and places object 5 inside object 2's header;
        // object stream 8, which it does not place, holds object 9, an encryption dictionary nested deeper than
        // MaxNestingDepth, lowered to 4, lets the reader read. The document opens unencrypted, and a read of object 5 rebuilds
        // the index, which finds object 9 in object stream 8. Resolved once the rebuild is finished, object 9 reaches the
        // guard, which nothing reached before: a document opened to throw on one throws it from the read that set the
        // rebuild off, the rebuild finished and the late encryption reported (#354).
        const string Members = "9 0 << /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 /Nested [[[[[]]]]] >>";
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        file.Object(8, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 /Length {Members.Length} >>\nstream\n{Members}\nendstream"));
        rows[5] = (1, rows[2].Field2 + 2, 0);
        file.CrossReferenceStream(7, 10, rows, "/Root 1 0 R /Encrypt 9 0 R /ID [<01> <02>]");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 }, ThrowOnLimit = true };
        using var document = new PdfReader(options).Open(file.Bytes);
        document.IsEncrypted.Should().BeFalse();

        FluentActions.Invoking(() => document.GetObject(new PdfObjectId(5))).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitNestingDepth);

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeFalse();
        document.Reader.EncryptResolvedAfterOpening.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptLate)
            .Which.Message.Should().Contain("an object one of the reader's limits kept it from reading");
    }

    [Theory]
    [InlineData("a read")]
    [InlineData("a validation")]
    public void An_encryption_a_document_opened_with_is_found_late_by_no_rebuild_after_opening(string rebuiltBy)
    {
        // The cross-reference stream gives /Encrypt 9 0 R and places object 9, an encryption dictionary, and object 5 inside
        // object 2's header: the document opens encrypted, and a read of object 5, or a validation's start, rebuilds the
        // index, which finds object 9 again. An /Encrypt that encrypted the document as it opened is no late one (#354).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [9] = (1, file.Object(9, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"), 0),
        };
        rows[5] = (1, rows[2].Field2 + 2, 0);
        file.CrossReferenceStream(7, 10, rows, "/Root 1 0 R /Encrypt 9 0 R /ID [<01> <02>]");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes);
        document.IsEncrypted.Should().BeTrue();

        if (rebuiltBy == "a read")
        {
            _ = document.GetObject(new PdfObjectId(5));
        }
        else
        {
            _ = new PdfValidator().Validate(document);
        }

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeTrue();
        document.Reader.EncryptFoundAfterOpening.Should().BeFalse();
        document.Diagnostics.Contains(PdfDiagnosticCode.TrailerEncryptLate).Should().BeFalse();
    }

    [Theory]
    [InlineData("<<", ">>", true)]
    [InlineData("[", "]", false)]
    public void An_encrypt_entry_whose_object_a_guard_cuts_encrypts_the_document_unless_what_the_guard_left_is_another_kind_of_value(
        string opening, string closing, bool encrypted)
    {
        // The trailer's /Encrypt names object 9, a dictionary or an array, 300 spaces into which MaxObjectLength, lowered to
        // 128, cuts it. What the guard left of a dictionary is a dictionary, which encrypts the document; what it left of an
        // array is an array, which gives nothing to decrypt with whatever lies past the cut, and leaves the document
        // unencrypted, as an array the guard did not cut does (#154, #224).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [9] = file.Object(9, opening + new string(' ', 300) + "/Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 " + closing),
        };
        file.Table(10, rows, "/Size 10 /Root 1 0 R /Encrypt 9 0 R /ID [<01> <02>]");

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false, Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } }).Open(
            file.Bytes);

        document.IsEncrypted.Should().Be(encrypted);
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.TrailerEncryptInvalid).Should().Be(!encrypted);
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(32, false, true)]
    [InlineData(33, false, false)]
    [InlineData(32, true, true)]
    [InlineData(33, true, false)]
    public void An_encrypt_entry_whose_chain_of_references_ends_at_an_object_a_guard_cut_encrypts_the_document_within_the_32_objects_a_resolution_follows(
        int objects, bool rebuilt, bool encrypted)
    {
        // The trailer's /Encrypt names object 10, which names object 11, and so on through `objects` objects, the last an
        // encryption dictionary past 300 spaces, which MaxObjectLength, lowered to 128, cuts. Within the 32 objects a
        // resolution follows, the chain leads to the object the guard cut, which leaves the document encrypted, as the
        // guard's; one object more, the resolution stops short of it, the chain reads as null, and the document is read as
        // unencrypted — so too where startxref names no section and the index is rebuilt as the document opens, which reads
        // each object it finds, the one the guard cut past the 32 among them (#173, #224, #354).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var last = 10 + objects - 1;

        for (var number = 10; number < last; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        rows[last] = file.Object(last, new string(' ', 300) + "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>");
        file.Table(last + 1, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {last + 1} /Root 1 0 R /Encrypt 10 0 R /ID [<01> <02>]"));
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = rebuilt
            ? Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n")
            : file.Bytes;

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false, Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } }).Open(
            bytes);

        document.WasRepaired.Should().Be(rebuilt);
        document.IsEncrypted.Should().Be(encrypted);
        document.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectReferenceChainCut).Should().Be(!encrypted);
    }

    [Fact]
    public void The_trailers_of_two_encrypted_files_attached_whole_whose_end_of_file_markers_are_lost_are_each_left_up_to_its_data_s_first_endstream()
    {
        // Streams 3 and 4 each hold an encrypted PDF that lost what follows its cross-reference stream, startxref and its
        // end-of-file marker, under a direct length too short, and startxref names no section. No endstream an end-of-file
        // marker precedes ends either file's data, which ends at its first endstream, its cross-reference stream's own: the
        // search for the first file's end, which read to the file's end, answers for the second where its own data ends, and
        // neither file's trailer is merged (#354).
        string Attached()
        {
            var attached = new HandWrittenFile(version: "1.5");
            var objects = new Dictionary<int, (int Type, long Field2, int Field3)>
            {
                [1] = (1, attached.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
                [2] = (1, attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
                [4] = (1, attached.Object(4, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"), 0),
            };
            attached.CrossReferenceStream(7, 8, objects, "/Root 1 0 R /Encrypt 4 0 R /ID [<01> <02>]");
            var data = Encoding.Latin1.GetString(attached.Bytes);
            return data[..data.LastIndexOf("startxref", StringComparison.Ordinal)];
        }

        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 5 >>\nstream\n" + Attached() + "endstream"),
            [4] = file.Object(4, "<< /Length 5 >>\nstream\n" + Attached() + "endstream"),
        };
        file.Table(5, placed, "/Size 5 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n");

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeFalse();
        document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Size", "Root");
    }

    [Theory]
    [InlineData("a cross-reference stream", "/Type /EmbeddedFile /Length 9 0 R", false)]
    [InlineData("a cross-reference stream", "/Length 5", false)]
    [InlineData("a cross-reference stream after a content stream", "/Type /EmbeddedFile /Length 9 0 R", false)]
    [InlineData("a cross-reference stream after a stream past the scan's window", "/Length 9 0 R", false)]
    [InlineData("a table", "/Length 5", false)]
    [InlineData("a cross-reference stream, its end-of-file marker lost", "/Length 5", false)]
    [InlineData("a cross-reference stream after a content stream, its end-of-file marker lost", "/Length 5", true)]
    [InlineData("a cross-reference stream past a stream past the scan's window, a source giving nothing where the search for its end reads", "/Length 9 0 R", false)]
    public void The_trailers_of_an_encrypted_file_attached_whole_whose_length_a_rebuild_cannot_confirm_are_merged_only_past_where_its_bytes_end_its_data(
        string inner, string dictionary, bool encrypted)
    {
        // Stream 3 holds an encrypted PDF whose trailer is a cross-reference stream or a classic one, written as it is under a
        // length the rebuild's scan cannot confirm — an indirect one that names no object, or a direct one too short —, and
        // startxref names no section. The scan reads the data as the bytes give it, and took the attached file's trailer for
        // the document's, merged under the document's, which lacks /Encrypt: the document opened encrypted. The attached
        // file's trailers are its own up to the endstream its end-of-file marker precedes, past a stream of its own too,
        // and past the window the scan holds. Where that marker is lost, the data ends at its first endstream, and what lies
        // past it is taken as the document's. Where the source gives nothing where the search for that marker reads past the
        // window, a read shorter than asked holding the end of the data, as every read does (#52, #354), the walk that counts
        // the data's nesting from its start reads the marker where the source gives it.
        const string Encrypt = "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>";
        var attached = new HandWrittenFile(version: "1.5");
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = attached.Object(4, Encrypt),
        };

        if (inner.Contains("after a", StringComparison.Ordinal))
        {
            objects[5] = attached.Object(5, "<< /Length 5 >>\nstream\nhello\nendstream");
        }

        if (inner.Contains("past the scan's window", StringComparison.Ordinal))
        {
            objects[6] = attached.Object(6, "<< /Length 2097152 >>\nstream\n" + new string('x', 2 * 1024 * 1024) + "\nendstream");
        }

        if (inner == "a table")
        {
            attached.Table(7, objects, "/Size 7 /Root 1 0 R /Encrypt 4 0 R /ID [<01> <02>]");
        }
        else
        {
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)>();

            foreach (var (number, at) in objects)
            {
                rows[number] = (1, at, 0);
            }

            attached.CrossReferenceStream(7, 8, rows, "/Root 1 0 R /Encrypt 4 0 R /ID [<01> <02>]");
        }

        var data = Encoding.Latin1.GetString(attached.Bytes);

        if (inner.EndsWith("lost", StringComparison.Ordinal))
        {
            data = data[..data.LastIndexOf("startxref", StringComparison.Ordinal)];
        }

        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< " + dictionary + " >>\nstream\n" + data + "endstream"),
        };
        file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n");

        var given = inner.EndsWith("reads", StringComparison.Ordinal)
            ? Encoding.Latin1.GetString(bytes).IndexOf("endstream", (int)placed[3], StringComparison.Ordinal)
            : -1;
        using var source = new ShortCountSource(bytes, (offset, held) => offset == given && held == bytes.Length - given ? 0 : held);

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().Be(encrypted);
        document.Trailer.GetRaw(PdfName.Size).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(4);
        source.ShortReads.Should().Be(given >= 0 ? 1 : 0);

        if (!encrypted)
        {
            document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Size", "Root");
        }
    }

    [Theory]
    [InlineData("among its objects")]
    [InlineData("past its trailer")]
    [InlineData("past its startxref")]
    [InlineData("past its end-of-file marker")]
    [InlineData("inside the endstream after it")]
    [InlineData("inside the offset its startxref names")]
    [InlineData("past its end-of-file marker, a name in place of the offset its startxref names")]
    [InlineData("inside the endstream after it, which white space puts as far past the data as a load looks")]
    public void A_file_cut_inside_an_encrypted_file_it_attaches_whole_serves_its_own_catalog_unencrypted(string cut)
    {
        // Stream 3, an embedded file whose direct length an endstream would confirm, holds an encrypted PDF written as it is,
        // and the file is cut inside that data. The rebuild's scan took the attached file's catalog for the document's, and
        // merged its trailer: the document opened encrypted. What follows the attached file's header up to the end of the cut
        // file is that file's: none of its headers is taken, and none of its trailers merged (#512). The last startxref of
        // the cut file, the attached file's, gives no offset its reader can take where the end of the file cuts its digits,
        // or where a name stands in their place: the document's own was lost with the file's end.
        var attached = new HandWrittenFile();
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = attached.Object(4, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>"),
        };
        attached.Table(5, objects, "/Size 5 /Root 1 0 R /Encrypt 4 0 R /ID [<01> <02>]");
        var data = Encoding.Latin1.GetString(attached.Bytes);
        var offset = data.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;

        if (cut.Contains("a name in place", StringComparison.Ordinal))
        {
            data = data[..offset] + "/None" + data[data.IndexOf('\n', offset)..];
        }

        // The endstream after the data starts where a load stops looking for it, all but its last three bytes within.
        var blanks = cut.EndsWith("as a load looks", StringComparison.Ordinal) ? new string(' ', PdfObjectParser.EndObjLookahead - "\nendstr".Length) : "";
        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {data.Length} >>\nstream\n{data}\n{blanks}endstream")),
        };
        file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var dataStart = (int)placed[3] + Encoding.Latin1.GetString(file.Bytes)[(int)placed[3]..].IndexOf("%PDF-", StringComparison.Ordinal);
        var end = dataStart + cut switch
        {
            "among its objects" => (int)objects[4],
            "past its trailer" => data.LastIndexOf("startxref", StringComparison.Ordinal),
            "past its startxref" => data.LastIndexOf("%%EOF", StringComparison.Ordinal),
            "inside the offset its startxref names" => offset + 1,
            "inside the endstream after it" => data.Length + "\nendst".Length,
            "inside the endstream after it, which white space puts as far past the data as a load looks" => data.Length + PdfObjectParser.EndObjLookahead,
            _ => data.Length,
        };
        using var sound = new PdfReader().Open(file.Bytes);

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes.AsMemory(0, end));

        document.WasRepaired.Should().BeTrue();
        document.IsEncrypted.Should().BeFalse();
        document.Trailer.GetRaw(PdfName.Encrypt).Should().BeNull();
        document.GetObject(1).ToString().Should().Be(sound.GetObject(1).ToString());
        document.ObjectNumbers.Should().BeEquivalentTo([1, 2, 3]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_cut_inside_the_endstream_after_an_attached_file_s_data_is_taken_for_cut_there_only_where_its_source_gives_the_bytes_past_the_data(bool givenShort)
    {
        // Stream 3, an embedded file whose direct length an endstream would confirm, holds a PDF file, objects 1, 2 and 4 then
        // its table, and the file is cut inside the endstream after that data: the bytes past the data, all the file holds of
        // that endstream, tell the file cut inside the attached data, none of whose objects is the document's (#512). Where the
        // source gives them short, the file is not taken for cut there: the data is read as the bytes give it, as before, and
        // the attached file's catalog, written after the document's, is served.
        var attached = new HandWrittenFile();
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = attached.Object(4, "(inner four)"),
        };
        attached.Table(5, objects, "/Size 5 /Root 1 0 R");
        var data = Encoding.Latin1.GetString(attached.Bytes);
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /EmbeddedFile /Length {data.Length} >>\nstream\n"));
        var dataEnd = file.Position + data.Length;
        file.Raw(data + "\nendst");
        var bytes = file.Bytes;
        using var source = new ShortCountSource(bytes, (offset, held) => givenShort && offset == dataEnd ? 0 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        int[] expected = givenShort ? [1, 2, 3, 4] : [1, 2, 3];
        document.ObjectNumbers.Should().BeEquivalentTo(expected);
        document.GetObject(1).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Inner")).Should().Be(givenShort);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_cut_inside_an_attached_file_whose_data_runs_past_the_bytes_the_scan_holds_is_taken_for_cut_there_only_where_its_source_gives_that_data(bool givenShort)
    {
        // Stream 8, whose length object 9 the file lost, holds a PDF file, objects 31 and 32 then its table, and the file is cut
        // right past that file's end-of-file marker; the data starts a hundred bytes before the end of the first megabyte, the
        // piece the scan holds, so that the walk that tells where an attached file's data ends reads it from the source. The
        // file's last startxref, that file's, tells it cut inside the attached data, none of whose objects is the document's
        // (#512). Where the source gives that read short, the walk stops, and the data is read as the bytes give it.
        var attached = new HandWrittenFile(version: "1.4");
        var rows = new Dictionary<int, long>
        {
            [31] = attached.Object(31, "<< /Type /Catalog /Inner true >>"),
            [32] = attached.Object(32, "(thirty-two)"),
        };
        attached.Table(33, rows, "/Size 33 /Root 31 0 R");
        const string Dictionary = "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n";
        var file = new HandWrittenFile(version: "1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('p', (1024 * 1024) - 100 - (int)file.Position - "8 0 obj\n".Length - Dictionary.Length - 2) + "\n");
        var dataStart = file.Position + "8 0 obj\n".Length + Dictionary.Length;
        file.Raw("8 0 obj\n" + Dictionary + Encoding.Latin1.GetString(attached.Bytes));
        using var source = new ShortCountSource(file.Bytes, (offset, held) => givenShort && offset == dataStart ? held / 2 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        int[] own = [1, 2, 8];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(givenShort ? [.. own, 31, 32] : own);
        source.ShortReads.Should().Be(givenShort ? 1 : 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_attached_file_s_data_whose_endstream_past_the_bytes_the_scan_holds_the_source_gives_short_is_read_as_the_bytes_give_it(bool givenShort)
    {
        // Stream 3, an embedded file whose direct length an endstream confirms, holds a PDF file, objects 1, 2 and 4 then its
        // table, and its data ends thirty bytes before the end of the first megabyte, the piece the scan holds, so that the
        // endstream after it is read from the source. Where the source gives that read short, the stream is not confirmed,
        // and the data is read as the bytes give it, not ended where the attached file's bytes would end it (#512): the
        // attached file's catalog, written after the document's, is served.
        var attached = new HandWrittenFile();
        var objects = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = attached.Object(4, "(inner four)"),
        };
        attached.Table(5, objects, "/Size 5 /Root 1 0 R");
        var data = Encoding.Latin1.GetString(attached.Bytes);
        var dictionary = string.Create(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /EmbeddedFile /Length {data.Length} >>\nstream\n");
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('p', (1024 * 1024) - 30 - (int)file.Position - dictionary.Length - data.Length - 2) + "\n");
        file.Raw(dictionary);
        var dataEnd = file.Position + data.Length;
        file.Raw(data + "\nendstream\nendobj\n" + new string(' ', 100) + "\n");
        using var source = new ShortCountSource(file.Bytes, (offset, held) => givenShort && offset == dataEnd ? 0 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        dataEnd.Should().Be((1024 * 1024) - 30);
        int[] expected = givenShort ? [1, 2, 3, 4] : [1, 2, 3];
        document.ObjectNumbers.Should().BeEquivalentTo(expected);
        document.GetObject(1).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Inner")).Should().Be(givenShort);
    }

    [Theory]
    [InlineData("an attached PDF file that ends with its end-of-file marker", "past the data")]
    [InlineData("an attached PDF file that ends with a Ctrl-Z past its end-of-file marker", "past the data")]
    [InlineData("an attached PDF file that ends with junk past its end-of-file marker", "past the data")]
    [InlineData("an attached PDF file that ends with 600 NUL bytes past its end-of-file marker", "past the data")]
    [InlineData("a text that starts with a PDF file's header", "past the data")]
    [InlineData("a text that starts with a PDF file's header, then a stream keyword, a second header and a marker before each endstream", "past the data")]
    [InlineData("an attached PDF file that holds before its first object a stream keyword, a second header, a marker and an endstream", "past the data")]
    [InlineData("an attached PDF file that ends with a Ctrl-Z past its end-of-file marker", "inside the data")]
    [InlineData("an attached PDF file whose header a comment longer than a first read follows", "inside the data")]
    public void A_file_cut_past_or_inside_data_that_starts_with_a_file_header_serves_the_document_s_objects_alone(string shape, string cut)
    {
        // Stream 8, whose length object 9 lies ten values before it, holds data that starts with a file header; the document's
        // objects 14 to 18 follow it, and the file is cut before 18 or inside the data. Cut past data whose end the rebuild's
        // scan did not recognize, the file was taken for cut inside it, and 14 to 17 were served as none (#512).
        var data = shape switch
        {
            "an attached PDF file that ends with its end-of-file marker" => Attached("%PDF-1.4\n", ""),
            "an attached PDF file that ends with a Ctrl-Z past its end-of-file marker" => Attached("%PDF-1.4\n", "\u001a"),
            "an attached PDF file that ends with junk past its end-of-file marker" => Attached("%PDF-1.4\n", "some junk bytes\n"),
            "an attached PDF file that ends with 600 NUL bytes past its end-of-file marker" => Attached("%PDF-1.4\n", new string('\0', 600)),
            "a text that starts with a PDF file's header" => "%PDF-1.7 is the version this note talks about.",
            "a text that starts with a PDF file's header, then a stream keyword, a second header and a marker before each endstream" =>
                "%PDF-1.7 notes\nstream\n%PDF-1.4\n%%EOF\nendstream\n%%EOF\n",
            "an attached PDF file that holds before its first object a stream keyword, a second header, a marker and an endstream" =>
                Attached("%PDF-1.4\n", "", "stream\n%PDF-1.4\n%%EOF\nendstream\n"),
            _ => Attached("%PDF-1.4\n%" + new string('x', 100) + "\n", ""),
        };
        var dictionary = string.Create(
            CultureInfo.InvariantCulture, $"<< {(shape.StartsWith("a text", StringComparison.Ordinal) ? "/Subtype /Text" : "/Type /EmbeddedFile")} /Length 9 0 R >>\nstream\n");
        var file = new HandWrittenFile(version: "1.4");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [9] = file.Object(9, data.Length.ToString(CultureInfo.InvariantCulture)),
        };

        for (var number = 20; number < 30; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Filler {number} >>"));
        }

        var dataStart = file.Position + "8 0 obj\n".Length + dictionary.Length;
        rows[8] = file.Object(8, dictionary + data + "\nendstream");

        for (var number = 14; number < 18; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"(outer {number})"));
        }

        var end = cut == "past the data" ? file.Position : dataStart + data.IndexOf("xref", StringComparison.Ordinal);
        rows[18] = file.Object(18, "(outer 18)");
        file.Table(30, rows, "/Size 30 /Root 1 0 R");
        using var sound = new PdfReader().Open(file.Bytes);

        using var document = new PdfReader().Open(file.Bytes.AsMemory(0, (int)end));

        int[] filled = [1, 2, 8, 9, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29];
        int[] expected = cut == "past the data" ? [.. filled, 14, 15, 16, 17] : filled;
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(expected);

        foreach (var number in expected)
        {
            Described(document.GetObject(number)).Should().StartWith(Described(sound.GetObject(number)).Split(" +data")[0], $"object {number}");
        }

        // A PDF file whose catalog says it is attached: what comes before its objects, content stream 4, then object 13 and its
        // table, then end.
        static string Attached(string header, string end, string before = "")
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var text = Encoding.Latin1.GetString(pdf.Bytes);
            pdf.Raw(before);
            var rows = new Dictionary<int, long>
            {
                [1] = pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"),
                [2] = pdf.Object(2, "<< /Type /Pages /Kids [] /Count 0 /InnerPages true >>"),
                [4] = pdf.Object(4, "<< /Length 16 >>\nstream\nBT (inner) Tj ET\nendstream"),
                [13] = pdf.Object(13, "(inner thirteen)"),
            };
            pdf.Table(14, rows, "/Size 14 /Root 1 0 R");
            return header + Encoding.Latin1.GetString(pdf.Bytes)[text.Length..] + end;
        }

        static string Described(PdfObject? value) => value switch
        {
            PdfStream stream => Described(stream.Dictionary) + " +data" + stream.GetRawBytes().Length.ToString(CultureInfo.InvariantCulture),
            PdfDictionary dictionary => string.Join(' ', dictionary.Select(entry => entry.Key + " " + entry.Value)),
            null => "none",
            _ => value.ToString() ?? "",
        };
    }

    [Theory]
    [InlineData("its endstream, then the document's objects")]
    [InlineData("its endstream, then the end of the file")]
    [InlineData("the document's objects, none a stream")]
    [InlineData("the document's update")]
    public void A_file_whose_attached_file_was_cut_inside_one_of_its_streams_serves_the_document_s_catalog(string after)
    {
        // Stream 8, whose length names no object, holds a PDF file cut inside its stream 24, whose direct length runs past
        // what follows: the endstream of 8, or the document's objects, or an update appended to the cut file; the file ends
        // before its last startxref. Stream 23 before it takes its length from object 25. The rebuild's scan, finding no end that the attached file's bytes give, took the file
        // for cut inside that data, and served none of the document's objects past it, nor its update's catalog, or took the
        // attached file's objects for the document's (#512).
        const string Truncated = "%PDF-1.4\n21 0 obj\n<< /Type /Catalog /Pages 22 0 R /Inner true >>\nendobj\n" +
            "22 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n23 0 obj\n<< /Length 25 0 R >>\nstream\r\nq Q\r\nendstream\nendobj\n" +
            "25 0 obj\n3\nendobj\n24 0 obj\n<< /Length 400 /Length1 1000 >>\nstream\n";
        var data = Truncated + new string('x', 100) + "\n";
        var file = new HandWrittenFile(version: "1.4");
        var catalogFirst = after is "its endstream, then the end of the file" or "the document's update";

        if (catalogFirst)
        {
            file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
            file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        }

        if (after.StartsWith("its endstream", StringComparison.Ordinal))
        {
            file.Object(8, "<< /Type /EmbeddedFile /Length 99 0 R >>\nstream\n" + data + "endstream");
        }
        else
        {
            file.Raw("8 0 obj\n<< /Type /EmbeddedFile /Length 99 0 R >>\nstream\n" + data);
        }

        if (after != "its endstream, then the end of the file")
        {
            file.Object(1, after == "the document's update" ? "<< /Type /Catalog /Pages 2 0 R /Outer true /Updated true >>" : "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
            file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

            if (after != "the document's objects, none a stream")
            {
                file.Object(5, "<< /Length 3 >>\nstream\nq Q\nendstream");
            }

            file.Raw("trailer\n<< /Size 9 /Root 1 0 R >>\n");
        }

        using var document = new PdfReader().Open(file.Bytes);

        var catalog = document.GetObject(1).Should().BeOfType<PdfDictionary>().Subject;
        document.WasRepaired.Should().BeTrue();
        catalog.GetRaw(PdfName.Get("Outer")).Should().Be(PdfBoolean.True);
        catalog.ContainsKey(PdfName.Get("Updated")).Should().Be(after == "the document's update");
        document.GetObject(8).Should().BeOfType<PdfStream>();

        if (after.StartsWith("its endstream", StringComparison.Ordinal))
        {
            document.ObjectNumbers.Should().NotContain([21, 22, 23, 24, 25]);
        }
    }

    [Theory]
    [InlineData("among its objects, past the end of the file it attaches")]
    [InlineData("among the objects of the file it attaches, past the end of the file that one attaches")]
    [InlineData("past the startxref of the file it attaches")]
    [InlineData("past the startxref of the file that one attaches")]
    [InlineData("among the objects of the ninth of ten files each attached in the one before, past the end of the tenth")]
    [InlineData("past the startxref of the ninth of ten files each attached in the one before")]
    [InlineData("past its own startxref, whose offset, read from the start of the file, lands on an xref its data quotes")]
    [InlineData("past its own startxref, whose offset, read from the start of the file, is where its data starts")]
    [InlineData("among its objects, past its first-page startxref, it and the document linearized")]
    public void A_file_cut_inside_an_attached_file_past_a_startxref_of_its_own_or_of_a_file_it_attaches_serves_the_document_s_objects_alone(string cut)
    {
        // Stream 8, whose length object 9 follows it, holds PDF file A, which attaches B, which attaches C, and so on,
        // each whole with a direct length; the file is cut inside A, where the last startxref of its tail, the one a
        // reader opens a file from, is that of a file A attaches, in turn as deep as the ninth file, whose start is the
        // last of the eight the walk keeps, or A's own, whose offset names, read from the start of the file, no section
        // of the document's: it lands on a keyword xref in a string of A's, or on A's first byte, or it is the 0 of a
        // linearized file's first-page trailer, which a linearized document's header follows too. The rebuild's scan
        // took a startxref of a file A attaches for the document's, and served A's or B's objects (#512).
        var quoting = cut.EndsWith("its data quotes", StringComparison.Ordinal);
        var starting = cut.EndsWith("where its data starts", StringComparison.Ordinal);
        var linearized = cut.EndsWith("linearized", StringComparison.Ordinal);
        var chain = new string[cut.Contains("ten files", StringComparison.Ordinal) ? 10 : 3];
        var ends = new int[chain.Length];
        string? nested = null;

        for (var level = chain.Length - 1; level >= 0; level--)
        {
            chain[level] = nested = Attachable((char)('A' + level), nested);
        }

        for (int level = 1, at = 0; level < chain.Length; level++)
        {
            at += chain[level - 1].IndexOf(chain[level], StringComparison.Ordinal);
            ends[level] = at + chain[level].Length;
        }

        var (data, distance) = quoting ? Quoting() : starting ? Starting() : (linearized ? Linearized() : chain[0], 0);
        const string Dictionary = "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n";
        var file = new HandWrittenFile(version: "1.4");

        if (linearized)
        {
            file.Object(3, "<< /Linearized 1 >>");
        }

        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (quoting || starting)
        {
            // The data starts as far before the quoted xref as A's table lies past it, or as far into the file as A's table lies
            // into A.
            file.Raw("%" + new string('p', distance - (int)file.Position - "8 0 obj\n".Length - Dictionary.Length - 2) + "\n");
        }

        var dataStart = (int)file.Position + "8 0 obj\n".Length + Dictionary.Length;
        file.Object(8, Dictionary + data + "\nendstream");
        file.Object(9, data.Length.ToString(CultureInfo.InvariantCulture));
        var end = dataStart + cut switch
        {
            "among its objects, past the end of the file it attaches" => data.IndexOf("13 0 obj", ends[1], StringComparison.Ordinal),
            "among the objects of the file it attaches, past the end of the file that one attaches" => data.IndexOf("13 0 obj", ends[2], StringComparison.Ordinal),
            "past the startxref of the file it attaches" => ends[1],
            "past the startxref of the file that one attaches" => ends[2],
            "past the startxref of the ninth of ten files each attached in the one before" => ends[8],
            "among its objects, past its first-page startxref, it and the document linearized" => data.IndexOf("13 0 obj", StringComparison.Ordinal),
            _ when quoting || starting => data.Length,
            _ => data.IndexOf("13 0 obj", ends[9], StringComparison.Ordinal),
        };

        using var document = new PdfReader().Open(file.Bytes.AsMemory(0, end));

        document.WasRepaired.Should().BeTrue();
        int[] expected = linearized ? [1, 2, 3, 8] : [1, 2, 8];
        document.ObjectNumbers.Should().BeEquivalentTo(expected);
        document.GetObject(1).Should().BeOfType<PdfDictionary>().Which.GetRaw(PdfName.Get("Outer")).Should().Be(PdfBoolean.True);

        // A PDF file whose content stream quotes a startxref keyword, a padding object between it and the table: the file,
        // and how far its table lies past the keyword xref of that quote.
        static (string File, int Distance) Quoting()
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var rows = new Dictionary<int, long>
            {
                [1] = pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner (A) >>"),
                [4] = pdf.Object(4, "<< /Length 24 >>\nstream\nBT (the startxref) Tj ET\nendstream"),
                [6] = pdf.Padding(6, 600),
            };
            var table = pdf.Table(7, rows, "/Size 7 /Root 1 0 R");
            var text = Encoding.Latin1.GetString(pdf.Bytes);
            return (text, (int)table - text.IndexOf("xref)", StringComparison.Ordinal));
        }

        // A PDF file whose table follows a padding object: the file, and how far into it its table lies.
        static (string File, int Distance) Starting()
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var rows = new Dictionary<int, long>
            {
                [1] = pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner (A) >>"),
                [6] = pdf.Padding(6, 600),
            };
            var table = pdf.Table(7, rows, "/Size 7 /Root 1 0 R");
            return (Encoding.Latin1.GetString(pdf.Bytes), (int)table);
        }

        // A PDF file whose first object is a linearization dictionary, a first-page trailer whose startxref is 0 after it,
        // then its catalog, content stream 4, object 13 and its table.
        static string Linearized()
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var rows = new Dictionary<int, long> { [7] = pdf.Object(7, "<< /Linearized 1 >>") };
            pdf.Raw("trailer\n<< /Size 14 >>\nstartxref\n0\n%%EOF\n");
            rows[1] = pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner (A) >>");
            rows[4] = pdf.Object(4, "<< /Length 15 >>\nstream\nBT (A) Tj ET   \nendstream");
            rows[13] = pdf.Object(13, "(inner thirteen A)");
            pdf.Table(14, rows, "/Size 14 /Root 1 0 R");
            return Encoding.Latin1.GetString(pdf.Bytes);
        }

        // A PDF file whose catalog names tag: content stream 4, then attached file 5 where one is given, then object 13 and
        // its table.
        static string Attachable(char tag, string? attached)
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var rows = new Dictionary<int, long>
            {
                [1] = pdf.Object(1, $"<< /Type /Catalog /Pages 2 0 R /Inner ({tag}) >>"),
                [2] = pdf.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [4] = pdf.Object(4, string.Create(CultureInfo.InvariantCulture, $"<< /Length 15 >>\nstream\nBT ({tag}) Tj ET   \nendstream")),
            };

            if (attached is not null)
            {
                rows[5] = pdf.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {attached.Length} >>\nstream\n{attached}\nendstream"));
            }

            rows[13] = pdf.Object(13, $"(inner thirteen {tag})");
            pdf.Table(14, rows, "/Size 14 /Root 1 0 R");
            return Encoding.Latin1.GetString(pdf.Bytes);
        }
    }

    [Fact]
    public void A_file_cut_inside_an_attached_file_whose_last_startxref_lies_before_that_file_serves_the_document_s_objects_alone()
    {
        // The document's first revision, objects 1 and 2, ends with a startxref whose offset names no section; an update
        // appends stream 8, whose length names no object, holding a PDF file, and the file is cut inside that file's table.
        // The file's last startxref, the one a reader opens it from, lies before the attached data, which holds no
        // startxref of its own: the file is taken for cut inside that data, none of whose objects is the document's (#512).
        const string Dictionary = "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n";
        var attached = new HandWrittenFile(version: "1.4");
        var rows = new Dictionary<int, long>
        {
            [1] = attached.Object(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"),
            [2] = attached.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = attached.Object(4, "(inner four)"),
        };
        attached.Table(5, rows, "/Size 5 /Root 1 0 R");
        var data = Encoding.Latin1.GetString(attached.Bytes);
        var file = new HandWrittenFile(version: "1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("trailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n5\n%%EOF\n");
        var dataStart = (int)file.Position + "8 0 obj\n".Length + Dictionary.Length;
        file.Object(8, Dictionary + data + "endstream");

        using var document = new PdfReader().Open(file.Bytes.AsMemory(0, dataStart + data.IndexOf("xref", StringComparison.Ordinal)));

        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo([1, 2, 8]);
        document.GetObject(1).Should().BeOfType<PdfDictionary>().Which.GetRaw(PdfName.Get("Outer")).Should().Be(PdfBoolean.True);
    }

    [Theory]
    [InlineData("white space alone", false)]
    [InlineData("an obj keyword, the first byte past the marker", true)]
    [InlineData("an endobj keyword", false)]
    public void An_end_of_file_marker_in_a_stream_s_data_ends_a_revision_for_a_rebuild_only_where_an_obj_keyword_follows_it_before_the_endstream(string after, bool ends)
    {
        // Stream 8's indirect /Length names object 9, which follows it; its data holds object 21, then an end-of-file marker,
        // then what the case names, then its endstream; the startxref names no section. A marker an obj keyword follows
        // before the endstream, a whole token, the first byte past the marker counted as one, ends a revision: the endstream
        // and object 9 past it are a later revision's, the length is not confirmed, and the data is read as the bytes give
        // it, object 21 indexed. The obj of an endobj keyword is no such token, and the length is confirmed (#391).
        var data = "21 0 obj\n(inner)\nendobj\n%%EOF" + after switch
        {
            "an obj keyword, the first byte past the marker" => "obj",
            "an endobj keyword" => "\nendobj",
            _ => string.Empty,
        };
        var file = new HandWrittenFile(version: "1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Object(8, "<< /Length 9 0 R >>\nstream\n" + data + "\nendstream");
        file.Object(9, data.Length.ToString(CultureInfo.InvariantCulture));
        file.Raw("trailer\n<< /Size 10 /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        int[] own = [1, 2, 8, 9];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(ends ? [.. own, 21] : own);
    }

    [Theory]
    [InlineData("two attached PDF files that lost their ends, its startxref off by seven bytes")]
    [InlineData("an attached PDF file whose endstream lost a byte, its own section where the document's is")]
    [InlineData("two attached PDF files that lost their ends, its startxref off by seven bytes and as far from the end as a reader looks")]
    [InlineData("two attached PDF files that lost their ends, its startxref off by seven bytes and as far from the end as a reader looks, who is given those bytes short")]
    public void A_file_whose_last_startxref_is_its_own_serves_its_objects_past_the_data_of_an_attached_file_whose_end_its_bytes_do_not_give(string shape)
    {
        // The document's objects 14 to 18 follow attached PDF data whose end the rebuild's scan, or the scan of a load that
        // finds an object a byte off, cannot tell. The last startxref, the document's, names its own section at its offset,
        // and, read from where an attached file's data starts, either none or that file's own section, which lies at the same
        // offset: the scan took the file for cut inside that data, and served none of the document's objects past it (#512).
        // The startxref is read from the last TailSearchLength bytes of the file, the first of them too; where the source
        // gives those bytes short, which startxref is last is not told, and the file is not taken for cut.
        var file = shape.StartsWith("two", StringComparison.Ordinal) ? TwoUnended() : LostEndStream();

        if (shape.Contains("as a reader looks", StringComparison.Ordinal))
        {
            var text = Encoding.Latin1.GetString(file);
            file = Encoding.Latin1.GetBytes(text + new string(' ', PdfFileReader.TailSearchLength - (text.Length - text.LastIndexOf("startxref", StringComparison.Ordinal))));
        }

        var tail = file.Length - PdfFileReader.TailSearchLength;
        var givenShort = shape.EndsWith("short", StringComparison.Ordinal);
        using var source = new ShortCountSource(file, (offset, held) => givenShort && offset == tail && held == PdfFileReader.TailSearchLength ? 0 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        var catalog = document.GetObject(1).Should().BeOfType<PdfDictionary>().Subject;
        catalog.GetRaw(PdfName.Get("Outer")).Should().Be(PdfBoolean.True);

        for (var number = 14; number < 19; number++)
        {
            document.GetObject(number).AsString().Required().ToText().Should().Be(string.Create(CultureInfo.InvariantCulture, $"outer {number}"));
        }

        // Streams 8 and 10, whose lengths name no object, hold PDF files cut after their content stream; the document's catalog
        // follows them, and the startxref names its table seven bytes off.
        static byte[] TwoUnended()
        {
            var pdf = new HandWrittenFile(version: "1.4");
            var rows = new Dictionary<int, long>
            {
                [8] = pdf.Object(8, "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n" + Unended("A") + "\nendstream"),
                [10] = pdf.Object(10, "<< /Type /EmbeddedFile /Length 11 0 R >>\nstream\n" + Unended("B") + "\nendstream"),
                [1] = pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>"),
                [2] = pdf.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };

            for (var number = 14; number < 19; number++)
            {
                rows[number] = pdf.Object(number, string.Create(CultureInfo.InvariantCulture, $"(outer {number})"));
            }

            var table = pdf.Table(19, rows, "/Size 19 /Root 1 0 R");
            var text = Encoding.Latin1.GetString(pdf.Bytes);
            var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
            return Encoding.Latin1.GetBytes(text[..at] + (table + 7).ToString(CultureInfo.InvariantCulture) + text[text.IndexOf('\n', at)..]);
        }

        static string Unended(string tag) => $"%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Inner ({tag}) >>\nendobj\n" +
            "4 0 obj\n<< /Length 16 >>\nstream\nBT (inner) Tj ET\nendstream\nendobj\n";

        // Stream 8, whose length object 9 follows it, holds a PDF file whose table comes first, past its header, as the
        // document's does: the last startxref of either names the same offset. The endstream after it then loses a byte,
        // and the objects past it lie a byte before where the table says.
        static byte[] LostEndStream()
        {
            var attached = SectionFirst(
                [(1, "<< /Type /Catalog /Pages 2 0 R /Inner true >>"), (2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                 (4, "<< /Length 16 >>\nstream\nBT (inner) Tj ET\nendstream"), (13, "(inner thirteen)")]);
            var text = SectionFirst(
                [(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>"), (2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                 (8, "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n" + attached + "\nendstream"),
                 (9, attached.Length.ToString(CultureInfo.InvariantCulture)),
                 (14, "(outer 14)"), (15, "(outer 15)"), (16, "(outer 16)"), (17, "(outer 17)"), (18, "(outer 18)")]);
            var lost = text.IndexOf(attached, StringComparison.Ordinal) + attached.Length + "\nend".Length;
            return Encoding.Latin1.GetBytes(text.Remove(lost, 1));
        }

        // A file whose table follows its header, then its objects, then the startxref that names that table.
        static string SectionFirst((int Number, string Body)[] objects)
        {
            const string Header = "%PDF-1.4\n";
            var size = objects.Max(entry => entry.Number) + 1;
            var trailer = string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root 1 0 R >>\n");
            var tableLength = string.Create(CultureInfo.InvariantCulture, $"xref\n0 {size}\n").Length + (20 * size) + trailer.Length;
            var body = new StringBuilder();
            var offsets = new Dictionary<int, int>();

            foreach (var (number, text) in objects)
            {
                offsets[number] = Header.Length + tableLength + body.Length;
                body.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{text}\nendobj\n");
            }

            var table = new StringBuilder().Append(CultureInfo.InvariantCulture, $"xref\n0 {size}\n0000000000 65535 f \n");

            for (var number = 1; number < size; number++)
            {
                table.Append(offsets.TryGetValue(number, out var offset) ? string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n") : "0000000000 00000 f \n");
            }

            return Header + table + trailer + body + string.Create(CultureInfo.InvariantCulture, $"startxref\n{Header.Length}\n%%EOF\n");
        }
    }

    [Fact]
    public void A_rebuild_reads_the_tail_of_the_file_once_however_many_attached_files_whose_end_their_bytes_do_not_give_it_holds()
    {
        // Streams 20 and on, whose lengths name no object, each hold a PDF file cut after its first object, whose data the walk
        // that tells where an attached file's data ends reads to the end of the file; the document's catalog follows them,
        // and its startxref names no section. Whether the file is cut inside such data is told from its last startxref,
        // which the scan reads once, from the file's last TailSearchLength bytes, however many attached files ask for it.
        TailReads(3).Should().Be(TailReads(1));

        static int TailReads(int attached)
        {
            var file = new StringBuilder("%PDF-1.7\n");

            for (var index = 0; index < attached; index++)
            {
                file.Append(CultureInfo.InvariantCulture, $"{20 + index} 0 obj\n<< /Type /EmbeddedFile /Length {40 + index} 0 R >>\nstream\n%PDF-1.4\n50 0 obj\n(cut)\nendobj\n\nendstream\nendobj\n");
            }

            file.Append("1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\n%").Append('p', PdfFileReader.TailSearchLength).Append('\n')
                .Append("trailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n");
            var bytes = Encoding.Latin1.GetBytes(file.ToString());
            var tail = bytes.Length - PdfFileReader.TailSearchLength;
            var reads = 0;
            using var source = new ShortCountSource(bytes, (offset, held) =>
            {
                reads += offset == tail && held == PdfFileReader.TailSearchLength ? 1 : 0;
                return held;
            });

            using var document = new PdfReader().Open(source, ownsSource: false);

            document.WasRepaired.Should().BeTrue();
            document.ObjectNumbers.Should().Contain([.. Enumerable.Range(20, attached), 1000]);
            return reads;
        }
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(6, 1)]
    public void A_small_file_of_attached_files_holds_each_as_its_own_until_the_walks_that_end_their_data_have_read_it_four_times(int unended, int count)
    {
        // Streams 90 and on, whose lengths name no object, each hold a PDF file cut after its first object, 50, whose data
        // the walk that tells where an attached file's data ends reads to the end of the file; streams 100 and on each hold a
        // PDF file that attaches one of its own, its first endstream after an end-of-file marker that file's, whose startxref
        // names, read from the outer one's start, none of its sections. The document's catalog follows them, then padding,
        // and its startxref names no section. The walks charged their reads whole windows of the file, which held to its end
        // though each walk stopped within a few hundred bytes: past the first few, the reads' bound left the attached files'
        // data read as the bytes give it, and their catalogs served (#512). They count what they try: those that read to the
        // end of the file spend the bound, past which the data is read as before.
        var file = new StringBuilder("%PDF-1.7\n");

        for (var index = 0; index < unended; index++)
        {
            file.Append(CultureInfo.InvariantCulture, $"{90 + index} 0 obj\n<< /Type /EmbeddedFile >>\nstream\n%PDF-1.4\n50 0 obj\n(cut)\nendobj\n\nendstream\nendobj\n");
        }

        for (var index = 0; index < count; index++)
        {
            var inner = Filed([(1, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Inner {index} /Pad (abcdefghijklmnopq) >>"))]);
            var middle = Filed(
                [(1, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Catalog /Middle {index} >>")),
                 (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream"))]);
            file.Append(CultureInfo.InvariantCulture, $"{100 + index} 0 obj\n<< /Type /EmbeddedFile >>\nstream\n{middle}\nendstream\nendobj\n");
        }

        file.Append("1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\n%").Append('p', 2000).Append('\n')
            .Append("trailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file.ToString()));

        int[] held = [.. Enumerable.Range(100, count), 1000];
        int[] expected = unended == 0 ? held : [.. Enumerable.Range(90, unended), 50, 1, 2, .. held];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("from the bytes the scan holds, four times to the byte", 5, false)]
    [InlineData("from the bytes the scan holds, a byte short of four times", 5, true)]
    [InlineData("from the source, past the bytes the scan holds, more than four times", 6, false)]
    public void A_rebuild_holds_an_attached_file_as_its_own_only_while_the_walks_before_its_own_have_read_less_than_four_times_the_file(string read, int unended, bool held)
    {
        // Streams 90 and on, whose lengths name no object, each hold a PDF file cut after its first object, 50, whose data
        // the walk that tells where an attached file's data ends reads to the end of the file; stream 100 holds a PDF file
        // that attaches one of its own, which only such a walk holds as its own. The document's catalog follows them, then
        // padding, and its startxref names no section. The walks of a scan read four times the file at most, those over
        // bytes the scan holds counting the bytes they try, those the source serves the bytes it gives: the padding makes
        // the walks of streams 90 and on read the file four times to the byte, or a byte less, or, past the bytes the scan
        // holds, more. Once they have read that much, stream 100's data is read as the bytes give it (#512).
        var file = new StringBuilder("%PDF-1.7\n%").Append('h', 100).Append('\n');
        var dataStarts = 0;

        for (var index = 0; index < unended; index++)
        {
            file.Append(CultureInfo.InvariantCulture, $"{90 + index} 0 obj\n<< /Type /EmbeddedFile >>\nstream\n");
            dataStarts += file.Length;
            file.Append("%PDF-1.4\n50 0 obj\n(cut)\nendobj\n\nendstream\nendobj\n");
        }

        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream"))]);
        file.Append(CultureInfo.InvariantCulture, $"100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n{middle}\nendstream\nendobj\n")
            .Append("1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\n%");
        const string Trailer = "\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        // Each walk over bytes the scan holds reads from its data's start to the end of the file: the file's length is
        // where the five data start, added.
        var padding = read.StartsWith("from the source", StringComparison.Ordinal)
            ? 2 * 1024 * 1024
            : dataStarts - (read.Contains("short", StringComparison.Ordinal) ? 1 : 0) - file.Length - Trailer.Length;
        file.Append('p', padding).Append(Trailer);

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file.ToString()));

        int[] own = [.. Enumerable.Range(90, unended), 50, 100, 1000];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(held ? own : [.. own, 1, 2]);
    }

    [Theory]
    [InlineData("its own endstream, across the end of the first window the walk reads", 4)]
    [InlineData("its own endstream, its end-of-file marker across where the first window's search stops", 74)]
    [InlineData("the endstream of the file it attaches, in the bytes the second window reads again", 200)]
    [InlineData("the header of the file it attaches, across where the first window's search stops", 81)]
    [InlineData("the header of the file it attaches, where the first window's search stops", 80)]
    public void A_walk_that_ends_an_attached_file_s_data_meets_each_endstream_marker_and_header_once_wherever_the_windows_it_reads_end(string placed, int before)
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's; the document's catalog follows, and its startxref names
        // no section. Only the walk that tells where an attached file's data ends holds stream 100's data as the attached
        // file's. It reads the data in windows that each start a few hundred bytes before the last one ends, and searches
        // each from where the last one's search stopped, 80 bytes short of its end: a keyword, a marker or a header across a
        // window's end, or where its search stops, is met once. Padding in object 3 puts what the case names that many bytes
        // before the end of the walk's first window, the marker before its own endstream 7 bytes before that (#512).
        var own = placed.StartsWith("its own endstream", StringComparison.Ordinal);
        var header = placed.StartsWith("the header", StringComparison.Ordinal);
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var middle = Middle(own, inner, PdfFileReader.XRefWindow - 2000);
        middle = Middle(own, inner, (2 * PdfFileReader.XRefWindow) - 2000 - before - Placed(own, header, middle));
        Placed(own, header, middle).Should().Be(PdfFileReader.XRefWindow - before, "the padding puts it there");
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo([100, 1000]);

        // The attached file: its padding after the file it attaches where its own endstream is placed, before it otherwise.
        static string Middle(bool own, string inner, int padding)
        {
            var catalog = (1, "<< /Type /Catalog /Middle true >>");
            var stream = (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream"));
            var padded = (3, "(" + new string('x', padding) + ")");
            return Filed(own ? [catalog, stream, padded] : [padded, catalog, stream, (4, "(" + new string('y', 1000) + ")")]);
        }

        // Where what the case names starts in stream 100's data.
        static int Placed(bool own, bool header, string middle) =>
            own ? middle.Length + 1 : middle.IndexOf(header ? "%PDF-" : "endstream", 1, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a stream keyword", 65, false)]
    [InlineData("a stream keyword", 64, true)]
    [InlineData("its endstream", 65, false)]
    [InlineData("its endstream", 64, true)]
    public void A_walk_takes_an_attached_file_s_stream_for_cut_only_where_its_data_holds_a_keyword_more_than_64_bytes_short_of_the_end_its_length_gives(string keyword, int distance, bool held)
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's, then stream 3, whose direct length ends its data that many
        // bytes past the start of a stream keyword in that data, or of its endstream, and object 4. The document's catalog
        // follows, and its startxref names no section. The walk that tells where an attached file's data ends takes a stream
        // whose data holds a stream keyword, a whole token, more than EndObjLookahead bytes short of the end its length gives
        // for one a file was cut inside, the bytes past there another object's: the data is read as the bytes give it. An
        // endstream that far short of that end ends the data of the file cut inside that stream, and what follows is read as
        // the document's. One within those bytes is the stream's own (#512).
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var data = keyword == "a stream keyword" ? new string('a', 200) + " stream " + new string('b', distance - 7) : new string('a', 200);
        var length = keyword == "a stream keyword" ? data.Length : data.Length + 1 + distance;
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream")),
             (3, string.Create(CultureInfo.InvariantCulture, $"<< /Length {length} >>\nstream\n{data}\nendstream")),
             (4, "(four)")]);
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        int[] own = [100, 1000];
        int[] read = keyword == "a stream keyword" ? [.. own, 1, 2, 3, 4] : [.. own, 4];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(held ? own : read);
    }

    [Fact]
    public void A_walk_that_ends_an_attached_file_s_data_awaits_the_end_of_a_stream_no_further_than_the_endstream_that_cuts_it_short()
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches two of its own: in object 2 a whole one,
        // its first endstream after an end-of-file marker that inner file's, and in object 3 one cut inside its stream, whose
        // direct length runs 400 bytes past object 3's endstream; object 4 follows. The document's catalog follows, and its
        // startxref names no section. The walk that tells where an attached file's data ends takes the endstream that comes
        // that far short of a stream's end for the end of the data of the file cut inside that stream, and awaits nothing
        // past it: object 4's header, within the length's bytes, is the attached file's own, and the walk holds the data to
        // that file's end (#512).
        var whole = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var cut = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog /Cut true >>\nendobj\n3 0 obj\n<< /Length 500 >>\nstream\n" + new string('c', 100);
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {whole.Length} >>\nstream\n{whole}\nendstream")),
             (3, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {cut.Length} >>\nstream\n{cut}\nendstream")),
             (4, "(four)")]);
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo([100, 1000]);
    }

    [Theory]
    [InlineData("64 spaces, then a file header and object 5", true)]
    [InlineData("65 spaces, then a file header and object 5", false)]
    [InlineData("text that starts as a file header would, but for its second byte", true)]
    [InlineData("text, then a stream keyword and a file header, nothing between them", true)]
    [InlineData("text, then a word that ends with stream, white space and a file header", true)]
    public void A_walk_counts_a_file_attached_in_turn_only_where_its_header_follows_a_stream_keyword_and_white_space_alone_within_64_bytes(string data, bool held)
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's, then stream 3, whose direct length ends its data, which
        // holds what the case says and no end-of-file marker; object 4 follows. The document's catalog follows, and its
        // startxref names no section. The walk that tells where an attached file's data ends counts a file attached in turn
        // where a file header follows a stream keyword, a whole token, white space alone within the EndObjLookahead bytes
        // between, and tells that file's objects as its own. Past them, object 5's header lies short of the end stream 3's
        // length gives, as in the data of a stream a file was cut inside, and the attached file's data is read as the bytes
        // give it, stream 3 as its length ends it. A header placed otherwise attaches no file, and the walk holds the data to
        // the attached file's end (#512).
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var bytes = data switch
        {
            "64 spaces, then a file header and object 5" => new string(' ', 64) + "%PDF-1.4\n5 0 obj\n(five)\nendobj\n%" + new string('p', 100) + "\n",
            "65 spaces, then a file header and object 5" => new string(' ', 65) + "%PDF-1.4\n5 0 obj\n(five)\nendobj\n%" + new string('p', 100) + "\n",
            "text that starts as a file header would, but for its second byte" => "%QDF-1.4 " + new string('q', 100) + "\n",
            "text, then a stream keyword and a file header, nothing between them" => new string('a', 200) + " stream%PDF-1.4 x",
            _ => new string('a', 200) + " mainstream\n%PDF-1.4 x",
        };
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream")),
             (3, string.Create(CultureInfo.InvariantCulture, $"<< /Length {bytes.Length} >>\nstream\n{bytes}\nendstream")),
             (4, "(four)")]);
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        int[] own = [100, 1000];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(held ? own : [.. own, 1, 2, 3, 4]);
    }

    [Theory]
    [InlineData("its length key 128 bytes before its stream keyword", true)]
    [InlineData("its length key 129 bytes before its stream keyword", false)]
    [InlineData("a length key in the object before it alone", false)]
    [InlineData("its length key, then a /Length1 key", true)]
    [InlineData("an indirect length", false)]
    [InlineData("the largest length a number holds", true)]
    public void A_walk_awaits_the_end_a_stream_s_length_gives_where_its_own_dictionary_gives_a_direct_one_within_128_bytes_of_its_stream_keyword(string length, bool awaited)
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's, then object 3, stream 5, whose dictionary writes its
        // length as the case says, and object 4. The document's catalog follows, and its startxref names no section. The walk
        // that tells where an attached file's data ends reads a stream's direct length from the 128 bytes before its stream
        // keyword, past the last obj there; stream 5's endstream lies 65 bytes short of the end the lengths given here say,
        // where the file the walk tells was cut inside that stream, and the walk ends its data there: what follows is read as
        // the document's. Where it reads no length, the walk holds the data to the attached file's end (#512).
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var data = new string('d', 200);
        var dictionary = length switch
        {
            "its length key 128 bytes before its stream keyword" => "<< /Length 266 /Pad (" + new string('x', 105) + ") >>",
            "its length key 129 bytes before its stream keyword" => "<< /Length 266 /Pad (" + new string('x', 106) + ") >>",
            "a length key in the object before it alone" => "<< /Note (five) >>",
            "its length key, then a /Length1 key" => "<< /Length 266 /Length1 7 >>",
            "an indirect length" => "<< /Length 1000 0 R >>",
            _ => "<< /Length 9223372036854775807 >>",
        };
        var three = length == "a length key in the object before it alone" ? "<< /Length 266 >>" : "<< /Note (three) >>";
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream")),
             (3, three),
             (5, dictionary + "\nstream\n" + data + "\nendstream"),
             (4, "(four)")]);
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        int[] own = [100, 1000];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(awaited ? [.. own, 4] : own);
    }

    [Fact]
    public void A_walk_that_ends_an_attached_file_s_data_takes_for_its_end_no_marker_an_object_header_follows()
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's, and that an incremental update follows: content stream 5
        // and object 6, then a second table. The document's catalog follows, and its startxref names no section. The walk
        // that tells where an attached file's data ends takes an endstream that a marker precedes, no object header between
        // them, for the end of a file: the first revision's marker, which object 5's header follows, ends none, and the walk
        // holds the data to the update's end (#512).
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var middle = new HandWrittenFile(version: "1.4");
        middle.Raw("% padding padding padding padding\n");
        var rows = new Dictionary<int, long>
        {
            [1] = middle.Object(1, "<< /Type /Catalog /Middle true >>"),
            [2] = middle.Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream")),
        };
        var first = middle.Table(3, rows, "/Size 3 /Root 1 0 R");
        var update = new Dictionary<int, long>
        {
            [5] = middle.Object(5, "<< /Length 3 >>\nstream\nabc\nendstream"),
            [6] = middle.Object(6, "(six)"),
        };
        middle.Table(7, update, string.Create(CultureInfo.InvariantCulture, $"/Size 7 /Root 1 0 R /Prev {first}"));
        var file = "%PDF-1.7\n100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n" + Encoding.Latin1.GetString(middle.Bytes) + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n";

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(file));

        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo([100, 1000]);
    }

    [Fact]
    public void A_walk_over_attached_data_past_the_bytes_the_scan_holds_reads_it_in_windows_that_double_each_repeating_the_end_of_the_one_before()
    {
        // Stream 8, whose length names no object, holds a PDF file cut after its first object, 50, then an endstream, then
        // padding; its data starts a hundred bytes before the end of the first megabyte, the piece the scan holds, so that the
        // walk that tells where an attached file's data ends reads it from the source, in windows that grow from 64 KiB, each
        // twice the one before, each starting 336 bytes before the end of the one before: the 80 bytes past where its search
        // stopped, which it reads to tell what follows a keyword there, and the 256 before, which it searches again. The
        // endstream starts where the first window's search stops, which the second meets, starting where it would without it.
        const int Repeated = 256 + 80;
        const string Dictionary = "<< /Type /EmbeddedFile >>\nstream\n";
        const string Cut = "%PDF-1.4\n50 0 obj\n(cut)\nendobj\n%";
        var file = new HandWrittenFile(version: "1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('p', (1024 * 1024) - 100 - (int)file.Position - "8 0 obj\n".Length - Dictionary.Length - 2) + "\n");
        var dataStart = file.Position + "8 0 obj\n".Length + Dictionary.Length;
        file.Raw("8 0 obj\n" + Dictionary + Cut + new string('q', PdfFileReader.XRefWindow - 80 - Cut.Length - 1) + "\nendstream\nendobj\n");
        file.Raw("%" + new string('r', 400_000) + "\ntrailer\n<< /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        var bytes = file.Bytes;
        Encoding.Latin1.GetString(bytes).IndexOf("endstream", (int)dataStart, StringComparison.Ordinal).Should().Be((int)dataStart + PdfFileReader.XRefWindow - 80);
        var reads = new List<(long Offset, int Count)>();
        using var source = new ShortCountSource(bytes, (offset, held) =>
        {
            reads.Add((offset, held));
            return held;
        });

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        reads.Should().Contain((dataStart, PdfFileReader.XRefWindow)).And.Contain((dataStart + PdfFileReader.XRefWindow - Repeated, 2 * PdfFileReader.XRefWindow))
            .And.Contain((dataStart + (3 * PdfFileReader.XRefWindow) - (2 * Repeated), 4 * PdfFileReader.XRefWindow));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_attached_file_whose_end_of_file_marker_ends_the_bytes_the_scan_holds_is_held_as_its_own_from_those_bytes(bool givenShort)
    {
        // Stream 100, whose length names no object, holds a PDF file that attaches one of its own in object 2, its first
        // endstream after an end-of-file marker that inner file's; the outer file's own marker ends the first megabyte, the
        // piece the scan holds, its endstream past it. The walk that tells where an attached file's data ends reads the bytes
        // before that marker from that piece, the source asked for none of them, whatever it would give: the data is the
        // attached file's, none of whose objects is the document's (#512).
        const int Piece = 1024 * 1024;
        const string Header = "100 0 obj\n<< /Type /EmbeddedFile >>\nstream\n";
        var inner = Filed([(1, "<< /Type /Catalog /Inner true /Pad (abcdefghijklmnopq) >>")]);
        var middle = Filed(
            [(1, "<< /Type /Catalog /Middle true >>"),
             (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /EmbeddedFile /Length {inner.Length} >>\nstream\n{inner}\nendstream"))]);
        var head = "%PDF-1.7\n%" + new string('p', Piece - "%PDF-1.7\n%\n".Length - Header.Length - middle.LastIndexOf("%%EOF", StringComparison.Ordinal) - 5) + "\n";
        var bytes = Encoding.Latin1.GetBytes(head + Header + middle + "\nendstream\nendobj\n" +
            "1000 0 obj\n<< /Type /Catalog /Outer true >>\nendobj\ntrailer\n<< /Root 1000 0 R >>\nstartxref\n999999\n%%EOF\n");
        using var source = new ShortCountSource(bytes, (offset, held) => givenShort && offset == Piece - PdfObjectParser.EndObjLookahead ? held / 2 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        Encoding.Latin1.GetString(bytes, Piece - 5, 5).Should().Be("%%EOF");
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo([100, 1000]);
        source.ShortReads.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_attached_file_whose_end_the_scan_reads_past_the_bytes_it_holds_is_held_as_its_own_only_where_its_source_gives_the_bytes_before_that_end(bool givenShort)
    {
        // Stream 8, whose length names no object, holds a PDF file, objects 21 and 24, a content stream, then its table; white
        // space puts its endstream 40 bytes past its end-of-file marker, and its table starts ten bytes before the end of the
        // first megabyte, the piece the scan holds, so that the bytes before that marker, and before that endstream, are read
        // from the source. Read whole, they end the data where its startxref, which names its table, says it ends, and none of
        // its objects is the document's (#512). Where the source gives them short, neither tells that startxref, and the data
        // is read as the bytes give it, as before.
        const int Piece = 1024 * 1024;
        const string Dictionary = "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n";
        var attached = new HandWrittenFile(version: "1.4");
        var rows = new Dictionary<int, long>
        {
            [21] = attached.Object(21, "<< /Type /Catalog /Inner true >>"),
            [24] = attached.Object(24, "<< /Length 16 >>\nstream\nBT (inner) Tj ET\nendstream"),
        };
        var table = attached.Table(25, rows, "/Size 25 /Root 21 0 R");
        var data = Encoding.Latin1.GetString(attached.Bytes) + new string(' ', 39);
        var file = new HandWrittenFile(version: "1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('p', Piece - 10 - (int)table - (int)file.Position - "8 0 obj\n".Length - Dictionary.Length - 2) + "\n");
        var dataStart = file.Position + "8 0 obj\n".Length + Dictionary.Length;
        file.Object(8, Dictionary + data + "endstream");
        file.Raw("trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");
        var end = dataStart + data.Length;
        var markerEnd = end - 40;
        using var source = new ShortCountSource(file.Bytes, (offset, held) =>
            givenShort && (offset == end - PdfObjectParser.EndObjLookahead || offset == markerEnd - PdfObjectParser.EndObjLookahead) ? held / 2 : held);

        using var document = new PdfReader().Open(source, ownsSource: false);

        int[] own = [1, 2, 8];
        (dataStart + table).Should().Be(Piece - 10);
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(givenShort ? [.. own, 21, 24] : own);
        source.ShortReads.Should().Be(givenShort ? 2 : 0);
    }

    // A file whose objects follow its header and a comment, then its table and the startxref that names it.
    private static string Filed((int Number, string Body)[] objects)
    {
        var pdf = new HandWrittenFile(version: "1.4");
        pdf.Raw("% padding padding padding padding\n");
        var rows = new Dictionary<int, long>();

        foreach (var (number, body) in objects)
        {
            rows[number] = pdf.Object(number, body);
        }

        pdf.Table(objects.Length + 1, rows, "/Size " + (objects.Length + 1).ToString(CultureInfo.InvariantCulture) + " /Root 1 0 R");
        return Encoding.Latin1.GetString(pdf.Bytes);
    }

    [Theory]
    [InlineData("the offset of its table", true)]
    [InlineData("0, its first object a linearization dictionary", true)]
    [InlineData("0, its first object a string", false)]
    [InlineData("0, its first object a dictionary that names nothing", false)]
    [InlineData("a name, its first object a linearization dictionary", false)]
    [InlineData("its first object's offset, then a second number", false)]
    [InlineData("a negative offset, which read from the data's start names the table of the document's first revision", false)]
    [InlineData("the offset of its table, white space and no startxref keyword before it", false)]
    [InlineData("the offset of its table, its startxref keyword glued to a word before it", false)]
    public void An_attached_PDF_file_is_held_as_its_own_only_where_its_startxref_names_one_of_its_sections(string named, bool held)
    {
        // Stream 8, whose length names no object, holds a whole PDF file, objects 31 to 33 then its table, its end-of-file
        // marker right before the endstream; the document's startxref names no section. The rebuild's scan holds the data as
        // the attached file's, none of its objects indexed as the document's, where the startxref before that marker names,
        // read from the data's start, one of its sections: its table, or, at offset 0, the first-page section that follows a
        // linearization dictionary. Where it names none, the data is read as the bytes give it, as before (#512): an offset
        // before the data's start names none, whatever lies there; and an offset no startxref keyword, a whole token, precedes
        // is no startxref's.
        const string Dictionary = "<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n";
        var file = new HandWrittenFile(version: "1.4");
        var revised = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outer true >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var table = named.StartsWith("a negative", StringComparison.Ordinal) ? file.Table(3, revised, "/Size 3 /Root 1 0 R") : 0;
        var dataStart = file.Position + "8 0 obj\n".Length + Dictionary.Length;
        var first = named switch
        {
            "0, its first object a string" => "(first)",
            "0, its first object a dictionary that names nothing" => "<< >>",
            _ when named.Contains("linearization", StringComparison.Ordinal) => "<< /Linearized 1 >>",
            _ => "<< /First true >>",
        };
        var body = "%PDF-1.4\n31 0 obj\n" + first + "\nendobj\n32 0 obj\n<< /Type /Catalog /Inner true >>\nendobj\n" +
            "33 0 obj\n<< /Note (" + new string('x', 130) + ") /Length 3 >>\nstream\nabc\nendstream\nendobj\n";
        var offset = named switch
        {
            _ when named.StartsWith("the offset of its table", StringComparison.Ordinal) => body.Length.ToString(CultureInfo.InvariantCulture),
            "a name, its first object a linearization dictionary" => "/None",
            "its first object's offset, then a second number" => "9 0",
            _ when table > 0 => (table - dataStart).ToString(CultureInfo.InvariantCulture),
            _ => "0",
        };
        var keyword = named switch
        {
            "the offset of its table, white space and no startxref keyword before it" => new string(' ', PdfObjectParser.EndObjLookahead),
            "the offset of its table, its startxref keyword glued to a word before it" => "nostartxref\n",
            _ => "startxref\n",
        };
        var data = body + "xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 33 /Root 32 0 R >>\n" + keyword + offset + "\n%%EOF\n";
        file.Object(8, Dictionary + data + "endstream");
        file.Raw("trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n999999\n%%EOF\n");

        using var document = new PdfReader().Open(file.Bytes);

        int[] own = [1, 2, 8];
        document.WasRepaired.Should().BeTrue();
        document.ObjectNumbers.Should().BeEquivalentTo(held ? own : [.. own, 31, 32, 33]);
    }

    [Fact]
    public void A_trailer_in_the_data_of_a_stream_whose_length_a_rebuild_cannot_confirm_is_merged_where_that_data_starts_no_attached_file()
    {
        // Stream 3's /Length names no object, and its data, which starts with no PDF header, holds a trailer keyword and its
        // dictionary, which gives /ID; startxref names no section. The rebuild's scan reads the data as the bytes give it,
        // and merges that trailer as the document's: only the data of an attached file holds trailers of its own (#52, #354).
        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 9 0 R >>\nstream\nq Q\ntrailer\n<< /ID [<01> <02>] >>\nendstream"),
        };
        file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var bytes = Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n");

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Size", "Root", "ID");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Attached_files_a_rebuild_cannot_confirm_the_length_of_are_ended_in_time_however_many_endstream_keywords_follow_them(bool marked)
    {
        // Four thousand streams whose data starts with a PDF header and whose /Length names no object, each in the data of
        // the one before, which the rebuild's scan reads as the bytes give it, then 200,000 endstream keywords that no
        // end-of-file marker precedes, then, or not, an end-of-file marker and one more endstream, and a trailer. The data of
        // each attached file ends at the endstream that marker precedes, or at its first endstream where none does: the search
        // for that end reads the keywords once, not once for each file (#354).
        var builder = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        for (var number = 10; number < 4_010; number++)
        {
            builder.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Length 9999 0 R >>\nstream\n%PDF-1.4\n");
        }

        builder.Insert(builder.Length, "endstream\n", 200_000);
        builder.Append(marked ? "%%EOF\nendstream\n" : string.Empty);
        builder.Append("trailer\n<< /Size 4010 /Root 1 0 R >>\n%%EOF\n");
        var bytes = Encoding.Latin1.GetBytes(builder.ToString());

        using var document = Measure(() => new PdfReader().Open(bytes));

        document.WasRepaired.Should().BeTrue();
        document.Trailer.GetRaw(PdfName.Root).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_search_for_where_an_attached_file_s_data_ends_reads_past_the_scan_s_piece_in_windows_doubling_from_64_KB_to_1_MB_each_overlapping_the_last_by_8_bytes(
        bool parted)
    {
        // Stream 3 holds a PDF file under a /Length that names no object, which the rebuild's scan reads as the bytes give
        // it. The data's first endstream, a small stream's, lies in the scan's first piece of 1 MB, or 4 bytes before its end,
        // a comment of the attached file's before it; the endstream the attached file's end-of-file marker precedes lies past
        // a stream of 3 MB of its own, and 1 MB of the document's follows. The search for that endstream reads past the piece
        // from 8 bytes before its end, so that an endstream the piece's edge parts is found whole — from the data's first
        // endstream where the edge parts that one, the search starting there —, in windows of 64 KB, each twice the one before
        // up to 1 MB and starting 8 bytes before the last one ends: however far the endstream lies, no window it reads is
        // longer (#354).
        const int Megabyte = 1024 * 1024;

        byte[] Written(string comment)
        {
            var data = "%PDF-1.5\n" + comment + "5 0 obj\n<< /Length 5 >>\nstream\nhello\nendstream\nendobj\n6 0 obj\n<< /Length 3145728 >>\nstream\n"
                + new string('x', 3 * Megabyte) + "\nendstream\nendobj\n%%EOF\n";
            var file = new HandWrittenFile();
            var placed = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
                [3] = file.Object(3, "<< /Length 9 0 R >>\nstream\n" + data + "endstream"),
                [4] = file.Padding(4, Megabyte),
            };
            file.Table(5, placed, "/Size 5 /Root 1 0 R");
            var text = Encoding.Latin1.GetString(file.Bytes);
            return Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n");
        }

        var bytes = Written(string.Empty);
        var firstEnd = Megabyte - 4;

        if (parted)
        {
            bytes = Written("%" + new string('x', firstEnd - bytes.AsSpan().IndexOf("endstream"u8) - 2) + "\n");
        }

        using var source = new WindowLoggingSource(bytes);

        using var document = new PdfReader().Open(source, ownsSource: false);

        var windows = new List<(long Offset, int Length)>();
        var at = parted ? firstEnd : (long)Megabyte - ("endstream".Length - 1);

        for (var length = PdfFileReader.XRefWindow; windows.Count < 6; length = Math.Min(2 * length, Megabyte))
        {
            windows.Add((at, length));

            // The endstream a window starts with is the data's first, whose bytes before are read to tell what precedes it.
            if (at == firstEnd)
            {
                windows.Add((firstEnd - PdfObjectParser.EndObjLookahead, PdfObjectParser.EndObjLookahead));
            }

            at += length - ("endstream".Length - 1);
        }

        document.WasRepaired.Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Should().BeEquivalentTo("Size", "Root");
        source.Windows.Should().ContainInConsecutiveOrder(windows);
    }

    [Fact]
    public void An_attached_file_whose_data_s_first_endstream_ends_the_file_it_lies_in_takes_the_search_for_that_file_s_end_reading_nothing_again()
    {
        // Stream 3 holds a PDF file under a /Length that names no object, whose stream 5, under a /Length that names no object
        // either, holds a PDF file of 2 MB that ends with its end-of-file marker, then the endstream that ends both data, past
        // the scan's first piece of 1 MB; the first file's own end-of-file marker and endstream follow. The search for where
        // stream 3's data ends reads what follows that endstream, which it ends, in one window; stream 5's data, whose first
        // endstream it is too, takes that answer, and that window is not read again: each byte is searched once a scan (#354).
        const int Megabyte = 1024 * 1024;
        var data = "%PDF-1.5\n5 0 obj\n<< /Length 8 0 R >>\nstream\n%PDF-1.4\n" + new string('x', 2 * Megabyte) + "\n%%EOF\nendstream\nendobj\n%%EOF\n";
        var file = new HandWrittenFile();
        var placed = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /Length 9 0 R >>\nstream\n" + data + "endstream"),
        };
        file.Table(4, placed, "/Size 4 /Root 1 0 R");
        var text = Encoding.Latin1.GetString(file.Bytes);
        var shared = text.IndexOf("endstream", StringComparison.Ordinal);
        using var source = new WindowLoggingSource(
            Encoding.Latin1.GetBytes(text[..text.LastIndexOf("startxref", StringComparison.Ordinal)] + "startxref\n999999999\n%%EOF\n"));

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        source.Windows.Should().ContainSingle(window => window.Offset == shared && window.Length == source.Length - shared);
    }

    [Fact]
    public void Enumerating_the_diagnostics_across_a_read_that_rebuilds_the_index_gives_the_entries_it_began_with()
    {
        // #237's shape opens with one entry, for the section /Prev names, which is missing; reading object 4 rebuilds the
        // index, which records what it did while the loop enumerates the first entry. The enumeration threw at its next
        // step; it gives the entry it began with, and the record holds both (#167).
        using var document = new PdfReader().Open(PdfTemplate.Build(ConvergenceShapes.TrailerPrevLastTemplate));
        var enumerated = new List<PdfDiagnostic>();

        foreach (var diagnostic in document.Diagnostics)
        {
            enumerated.Add(diagnostic);
            _ = document.GetObject(new PdfObjectId(4));
        }

        enumerated.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.XRefSectionMissing);
        document.Diagnostics.Should().HaveCount(2).And.StartWith(enumerated);
        document.Diagnostics.Contains(PdfDiagnosticCode.XRefRebuilt).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_walk_of_the_object_streams_dependencies_reads_an_object_many_streams_need_once(bool generations)
    {
        // Four hundred Flate object streams take their /DecodeParms from object 3, written directly in the file and 100 KB
        // long — as 3 0 R, or each under a generation of its own, which leads the reader to the same object. The walk reads
        // what each stream needs where the chain's index places it, outside the reader's cache: it read object 3 again for
        // every stream, 93 MB in all. It reads it once a validation, and each stream's dictionary through one window (#128).
        // The streams are compressed, so that decoding reads their /DecodeParms, and the walk with it (#277).
        const int Streams = 400;
        var streams = new List<PackedStream>();
        for (var k = 0; k < Streams; k++)
        {
            var parameters = string.Create(CultureInfo.InvariantCulture, $"/DecodeParms 3 {(generations ? k : 0)} R");
            streams.Add(new PackedStream(10 + (2 * k), parameters, [(11 + (2 * k), "<< >>")], PackedData.Flate));
        }

        var file = PackedFile(streams, [(3, "<< /Pad [" + new StringBuilder().Insert(0, "0 ", 50_000) + "] >>")]);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        ObjectStreamDependencies.Run(document).Circular.Should().BeEmpty();

        (source.BytesRead - opened).Should().BeLessThan((Streams * (long)PdfFileReader.InitialObjectWindow) + (4L * file.Length));
    }

    [Theory]
    [InlineData("nest heads past the cache, met in turn, sharing their tails", 8)]
    [InlineData("nests ending at a stream another nest parsed", 2)]
    public void Nests_cost_each_object_stream_about_what_its_own_dictionary_does_whatever_they_end_at_and_however_many_heads_come_in_turn(string shape, int mostKilobytes)
    {
        // #181, under the smallest cache, 64 objects, so that the files stay small. Object streams that each meet 4 heads of
        // their own set, 20 sets, more heads than the cache, met in turn and sharing 4 tails of 20 streams; or object streams
        // sharing 8 parameters, each heading a nest of 20 whose last /Length names one stream, 9. The walk kept a nest of
        // streams by the stream heading it, as many as the reader caches objects, and only from a parse that met no stream
        // parsed before: each object stream parsed its heads' 84 streams again, or the 140 streams of every nest but the
        // first, which met 9 parsed before, about 64 and 141 KB a stream. It keeps the chain of each stream's /Length as
        // that stream's link, which ends where the file alone says whatever stream it leads to was parsed, for 62 times as
        // many streams as the reader caches objects, and takes the links at once: each object stream costs about what its
        // own dictionary does, whatever their number. The first shape's heads also flatten their links again; and, giving a
        // predictor, past the parameters the walk keeps, for as many streams as the reader caches objects, they are read
        // again, with what the reader parses for their /Length: 5.3 KB a stream.
        const int Few = 40;
        const int Many = 160;
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64 };

        var none = Allocations.Least(() => new PdfReader(options).Open(UncachedNests(shape, Few / 2)), document => ObjectStreamDependencies.Run(document), out var noneDocument, out _);
        var fewAllocated = Allocations.Least(() => new PdfReader(options).Open(UncachedNests(shape, Few)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader(options).Open(UncachedNests(shape, Many)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (noneDocument)
        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            var first = (fewAllocated - none) / (Few / 2);
            var then = (manyAllocated - fewAllocated) / (Many - Few);
            then.Should().BeLessThan(mostKilobytes * 1024L, "each object stream takes its nests' links at once ({0} B a stream)", then);
            then.Should().BeLessThan(first * 5 / 4, "each object stream costs what its own dictionary does, whatever their number ({0} B, then {1} B a stream)", first, then);
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(64)]
    public void A_holder_hidden_from_a_waiting_object_stream_costs_its_walk_made_again_what_the_value_it_hid_costs_whatever_the_stream_s_other_values(int steps)
    {
        // Object stream 3 takes its parameters from 6, which 5 holds; 5's /Length heads a nest of streams by /Length, five
        // or ten levels, each level's /Length a chain of ten objects held by object streams of their own, which need
        // nothing, the last naming the next level's stream: 5's standing waits on each holder in turn, its walk made again
        // once each is known. 5 also takes 16, or 64, Flate steps whose parameters are streams heading nests of 62 streams,
        // as their /Colors, /BitsPerComponent and /Columns are, each nest's last /Length naming an object another object
        // stream holds. Each walk made again repeated 5's whole walk, every nest followed again, and read again the 16,128
        // streams of 64 steps' nests, past what the walk keeps of objects. It takes at once what the last walk followed
        // without reading an object of a holder not known yet as null (#315), and the nests' links it kept (#181), and
        // follows again only the /Length each holder hid: one more hidden holder costs about three object reads, 26 KB at
        // 16 steps and 27 at 64, where dropping both read 262 MB a holder at 64 steps. Either one keeps this shape flat;
        // ObjectRuleTests holds what #315 keeps. The cost is counted in the bytes the walk reads, which the same file always
        // gives, not in what it allocates: some 54 MB at 64 steps, which the collections falling in the window inflated by
        // up to 1.2 MB when other work shared the heap, past the 800 KB the 50 holders were allowed (#952). The budget sits
        // under the 64 reads that reading each step's parameters again would cost; a holder read not at all, the steps past
        // what the reader decodes, would cost nothing.
        const int Few = 6;
        const int Many = 11;
        const int Links = 10;

        var few = BytesTheWalkReads(Few);
        var many = BytesTheWalkReads(Many);
        var perHolder = (many - few) / ((Many - Few) * Links);

        perHolder.Should().BeLessThan(16L * PdfFileReader.InitialObjectWindow, "what one more hidden holder costs is the value it hid read again, not the stream's whole walk");
        perHolder.Should().BeGreaterThanOrEqualTo(PdfFileReader.InitialObjectWindow, "each holder is reached, and the value it hid read");

        long BytesTheWalkReads(int levels)
        {
            using var source = new StrictCountingSource(HoldersHiddenBehindTheLength(levels, Links, steps));
            using var document = new PdfReader().Open(source, ownsSource: false);
            var opened = source.BytesRead;

            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

            return source.BytesRead - opened;
        }
    }

    [Fact]
    public void A_waiting_object_stream_whose_walk_followed_nothing_its_next_walk_could_take_allocates_nothing_to_keep_it()
    {
        // Object streams 10,000, 10,002 and on, 512 of them, each holding one object, take their parameters from the object
        // the next holds, the last from its own: each walk of a standing reads the next's object as null, its standing not
        // known yet, and is made again once it is known — none decodes alike, the last holding what it needs. In their twins,
        // each takes its parameters from the object the one before holds, the first from its own: each standing is known
        // once its object is met, and none waits. Each set is written with every /Length written directly, or taken from
        // object 9, which all share. A walk that waits keeps for its next what it followed without reading an object of a
        // stream not known yet as null (#315): with a /Length written directly, nothing; with 9, how deep the /Length
        // loaded, which takes an object and a list of the stream's own, 64 bytes at the least. But for those, taking the
        // /Length from 9 costs a stream that waits what it costs one that does not: had a walk that kept nothing kept an
        // empty object and list, the two differences would be equal.
        const int Streams = 512;
        var keeping = Allocated(waits: true, shared: true) - Allocated(waits: true, shared: false);
        var known = Allocated(waits: false, shared: true) - Allocated(waits: false, shared: false);

        ((keeping - known) / Streams).Should().BeGreaterThanOrEqualTo(64, "a walk that kept nothing keeps no object for it, and one that kept its /Length's reach does ({0} B a stream)", (keeping - known) / Streams);

        long Allocated(bool waits, bool shared)
        {
            var packed = new List<PackedStream>();

            for (var k = 0; k < Streams; k++)
            {
                var own = 10_001 + (2 * k);
                var named = (waits ? k + 1 == Streams : k == 0) ? own : waits ? own + 2 : own - 2;
                packed.Add(new PackedStream(own - 1, string.Create(CultureInfo.InvariantCulture, $"/Filter /FlateDecode /DecodeParms {named} 0 R"), [(own, "<< >>")], PackedData.Plain, Length: shared ? "9 0 R" : null));
            }

            var file = PackedFile(packed, [(9, "10001 0 << >>\n".Length.ToString(CultureInfo.InvariantCulture))]);
            var allocated = Allocations.Least(() => new PdfReader().Open(file), document => ObjectStreamDependencies.Run(document), out var document, out var result);

            using (document)
            {
                result.CircularStreams.Should().ContainSingle();
            }

            return allocated;
        }
    }

    [Theory]
    [InlineData("a parameters dictionary of 100 KB")]
    [InlineData("a chain of 20,000 references")]
    [InlineData("64 filters and parameters, each a chain")]
    [InlineData("64 parameters and their values, each a stream heading a nest of 62")]
    public void The_walk_of_the_object_streams_dependencies_allocates_for_each_stream_no_more_than_its_dictionary_costs(string shared)
    {
        // Object streams share what their /Filter and /DecodeParms lead to: a parameters dictionary of 100 KB; a chain of
        // 20,000 references, longer than the reader's cache; 64 filters and 64 parameters, each a chain of 31 references,
        // the parameters' values chains as well; or 64 parameters and the values their predictor asks for, each a stream
        // heading a nest of 62 streams by /Length, which the parse of each takes to the reader's deepest load: 16,128
        // streams, more than the walk keeps. The walk read what each led to again for every stream, the long chain parsed
        // again for each, 5.6 MB a stream, and each nest of streams, 14 MB (#201). It reads what
        // decoding reads of each object once a validation, takes a chain it has followed at once, and a nest of streams a
        // parse went through: what one more stream costs is its own dictionary.
        const int Few = 250;
        const int Many = 1000;
        var few = SharedByObjectStreams(shared, Few);
        var many = SharedByObjectStreams(shared, Many);

        var fewAllocated = Allocations.Least(() => new PdfReader().Open(few), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(many), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.Circular.Should().BeEmpty();
            manyResult.Circular.Should().BeEmpty();
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(1280, "what one more stream costs is its own dictionary");
        }
    }

    [Theory]
    [InlineData(true, 64)]
    [InlineData(false, 0)]
    public void Object_streams_whose_parameters_run_through_chains_of_other_streams_objects_are_walked_at_a_cost_for_each_that_does_not_grow_with_their_number(bool holdersShare, int circular)
    {
        // Object streams share 64 parameters, each the head of a chain of 32 objects, every one held by an object stream of
        // its own. The walk followed every chain through the reader, each stream keeping a need of every holder, 2,048 a
        // stream: 67 KB a stream, a gigabyte for 32,768 streams in a 4.6 MB file, held until the components were worked out
        // (#277). When the holders share the parameters, none decodes alike in every read order: the walk follows no chain,
        // and a stream keeps a need of each of the 64 heads' holders, which need themselves; when the holders need nothing,
        // each decodes alike, and the chains are followed, once a validation, without a need (#312). Either way what one more
        // stream costs is its own walk, and a need at most for each value its decoding reads.
        const int Few = 2500;
        const int Many = 4000;
        var few = MemberChains(Few, holdersShare);
        var many = MemberChains(Many, holdersShare);

        var fewAllocated = Allocations.Least(() => new PdfReader().Open(few), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(many), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().HaveCount(circular);
            manyResult.CircularStreams.Should().HaveCount(circular);
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(4096, "what one more stream costs is its own walk, and a need for each value its decoding reads at most");
        }
    }

    [Theory]
    [InlineData("chain")]
    [InlineData("ring")]
    [InlineData("rho")]
    [InlineData("star")]
    public void Object_streams_that_need_one_another_are_judged_circular_at_a_cost_for_each_that_does_not_grow_with_their_number(string shape)
    {
        // Object streams need one another's objects through their /DecodeParms: in a chain, the last needing none; in a
        // ring; in a rho, the last needing the one halfway; in a star, the first needing every other, which each need it,
        // under a bound on filters that lets it read them all. The walk looked for a way back to each stream with a search
        // from each of its needs, each as long as the streams it reached: 8.6 GB for a chain of 20,000 streams, 21 GB for a
        // ring (#168). It works out the streams that lead to one another once, taking each stream and each need once: what
        // one more stream costs is its own walk, and the reader's decoding of the stream it needs, 4.1 to 5.7 KB.
        const int Few = 500;
        const int Many = 2000;
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = Many } };
        var few = ChainedObjectStreams(shape, Few);
        var many = ChainedObjectStreams(shape, Many);

        var fewAllocated = Allocations.Least(() => new PdfReader(options).Open(few), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader(options).Open(many), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().HaveCount(CircularAmongChainedObjectStreams(shape, Few));
            manyResult.CircularStreams.Should().HaveCount(CircularAmongChainedObjectStreams(shape, Many));
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(8192, "what one more stream costs is its own walk");
        }
    }

    [Fact]
    public void An_object_stream_whose_standing_waits_on_others_reads_its_dictionary_once_however_often_it_is_walked_again()
    {
        // Object stream 3 takes its parameters from 6, which 5 holds; 5's /Filter names 16, or 64, elements, each a chain of
        // 30 objects held by object streams of their own, needing nothing, and its dictionary carries 64 KB besides. 5's
        // standing is worked out once each holder's is: a walk of 5 reads an object of a holder not known yet as null, which
        // ends its chain of filters, and is made again once that holder is known, 1,921 times for 64 elements. It read 5's
        // dictionary from the file again each time, 147 KB a holder; the walk keeps what it reads of it, a few hundred bytes,
        // once 5 waits, and what one more holder costs is its own walk (#312).
        const int Few = 16;
        const int Many = 64;
        const int Links = 30;

        var fewAllocated = Allocations.Least(() => new PdfReader().Open(HiddenHolders(Few, Links, 64 * 1024)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(HiddenHolders(Many, Links, 64 * 1024)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            ((manyAllocated - fewAllocated) / ((Many - Few) * Links)).Should().BeLessThan(10 * 1024, "what one more holder costs is its own walk, not a reading of the dictionary that waits on it");
        }
    }

    [Fact]
    public void An_object_stream_whose_standing_waits_on_others_keeps_what_it_reads_of_its_dictionary_once_however_often_it_is_walked_again()
    {
        // Object stream 3 takes its parameters from 6, which 5 holds; 5's /Filter names 64 elements, each a chain of 30
        // objects held by object streams of their own, and its /DecodeParms, a dictionary, gives each of the five entries a
        // step's parameters are read from. 5 is walked 1,921 times, once more for each holder its walks met before it was
        // known. Once 5 waits, the walk keeps what it read of its dictionary, its parameters' five entries among them, and
        // walks it again from what it kept: what 5's parameters cost is reading and keeping them once, 1.9 KB more than a 5
        // that writes no /DecodeParms. Kept again at each walk, they cost 1,921 dictionaries, 938 KB more (#312).
        const string Parameters = "<< /Predictor 1 /Colors 1 /BitsPerComponent 8 /Columns 1 /EarlyChange 1 >>";

        var without = Allocations.Least(() => new PdfReader().Open(HiddenHolders(64, 30, 0)), document => ObjectStreamDependencies.Run(document), out var withoutDocument, out var withoutResult);
        var with = Allocations.Least(() => new PdfReader().Open(HiddenHolders(64, 30, 0, Parameters)), document => ObjectStreamDependencies.Run(document), out var withDocument, out var withResult);

        using (withoutDocument)
        using (withDocument)
        {
            withoutResult.CircularStreams.Should().BeEmpty();
            withResult.CircularStreams.Should().BeEmpty();
            (with - without).Should().BeLessThan(64 * 1024, "what a walk reads of a dictionary that waits is kept once, not once a walk");
        }
    }

    [Fact]
    public void The_walk_keeps_the_dictionaries_of_as_many_waiting_object_streams_as_the_reader_caches_and_reads_again_those_it_let_go()
    {
        // Seventy Flate object streams X1 to X70, numbered 1,000, 1,002 and on, each taking its parameters from the object
        // the next holds, the last from its own: X1's walk meets X2 not known yet, and X2 to X69 each wait on the next, in
        // that order. X70 does not decode alike, nor, walked again in turn, do X69, X68 and on. Under a cache of 64 objects,
        // the walk keeps the dictionaries of the last 64 that waited, X6 to X69, and reads again those of X2 to X5 when it
        // walks them again: each is read three times — by its first walk, its second and the walk that judges it —, X1's
        // once, the others' twice (#312). A read where a row places an object starts at the byte before it.
        const int Count = 70;
        var file = PackedFile([.. Enumerable.Range(0, Count).Select(x => new PackedStream(
            1000 + (2 * x),
            string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {(x + 1 < Count ? 1003 + (2 * x) : 1001 + (2 * x))} 0 R"),
            [(1001 + (2 * x), "<< /Predictor 1 >>")],
            PackedData.Flate))]);
        var text = Encoding.Latin1.GetString(file);
        using var source = new WindowLoggingSource(file);
        using var document = new PdfReader(PdfReaderOptions.Default with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Windows.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().Equal(1138);

        Enumerable.Range(0, Count).Select(x => 1000 + (2 * x))
            .Where(stream => source.Windows.Count(window => window.Offset ==
                text.IndexOf(string.Create(CultureInfo.InvariantCulture, $"\n{stream} 0 obj"), StringComparison.Ordinal) + 1 - PdfFileReader.ByteBeforeRow) == 3)
            .Should().Equal([1002, 1004, 1006, 1008], "the dictionaries of the 64 streams that waited last are kept, and no more");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Object_streams_whose_standings_wait_on_one_another_wait_on_a_stack_within_twice_their_number_and_one_walk_s_unknown_streams_whatever_the_walks_that_met_them(bool larger)
    {
        // Object stream X1, which 3 takes its parameters from, takes its /Length from an object X2 holds, and so on, 2,000 or
        // 8,000 of them; each takes its /Filter and /DecodeParms from two objects written in the file, 64 Flate steps whose
        // predictor reads three values, each an object of a holder of its own, 192 holders shared by every X. Each X's first
        // walk meets the next X and the 192 holders, none known yet, and pushes them all on the stack of the streams waiting:
        // 193 entries an X, 1,544,000 for 8,000. Each X waits on the next before any is known: the stack holds every X at
        // once, and the 192 holders, 2,192 or 8,192 streams waiting. A stream pushed again by a later walk leaves its entry
        // below stale; the stack is rid of such entries whenever it holds more than 1,024 and twice as many as it kept the
        // last time, so that it holds no more than twice the most streams waiting at once, or 1,024 entries, whichever is
        // more, besides one walk's 193 (#312): 4,488 entries for 2,000, 16,423 for 8,000.
        var count = larger ? 8000 : 2000;
        using var document = new PdfReader().Open(PendingFanout(count));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().BeInRange(count, (2 * (count + 192)) + 193, "the stack holds no more than twice the most streams waiting at once, every X and the 192 holders, besides one walk's 193, whatever walks met them");
    }

    [Fact]
    public void A_walk_that_meets_an_object_stream_whose_standing_waits_on_none_holds_that_stream_alone_on_the_stack()
    {
        // Object stream 3 takes its parameters from the object X1 holds; X1 takes an empty chain of filters, and its walk
        // meets no object stream: its standing is worked out at its first walk, the stack holding X1 alone (#312).
        using var document = new PdfReader().Open(PendingFanout(1, steps: 0));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(1, "the stack holds the stream whose standing is worked out, and nothing it waits on");
    }

    [Fact]
    public void A_walk_of_a_standing_that_meets_several_objects_of_one_object_stream_not_known_yet_waits_on_it_once()
    {
        // Object stream 3 takes its parameters from the object X, 10, holds; X's predictor of 12 reads its /Colors,
        // /BitsPerComponent and /Columns from three objects holder 20 holds, whose standing is not known when X's is first
        // worked out. X's walk meets 20 three times, and waits on it once: the stack holds X and 20. Pushed once for each of
        // its objects met, 20 would stand on the stack three times (#312).
        var file = PackedFile(
        [
            new PackedStream(20, string.Empty, [(21, "1"), (22, "8"), (23, "1")], PackedData.Flate),
            new PackedStream(10, "/Filter /FlateDecode /DecodeParms << /Predictor 12 /Colors 21 0 R /BitsPerComponent 22 0 R /Columns 23 0 R >>", [(11, "5")], PackedData.Plain),
            new PackedStream(3, "/DecodeParms 11 0 R", [(4, "<< >>")], PackedData.Flate),
        ]);
        using var document = new PdfReader().Open(file);

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(2, "X waits on its holder once, however many of the holder's objects its decoding reads");
    }

    [Fact]
    public void A_walk_of_a_standing_meets_every_object_stream_not_known_yet_that_its_decoding_reads_before_it_waits()
    {
        // Object stream 3 takes its parameters from the object X1 holds; X1's 64 Flate steps each take a predictor of 12
        // whose /Colors, /BitsPerComponent and /Columns are each the object of a holder of its own, 192 holders, none known
        // when X1's standing is first worked out. Its walk reads each as null and goes on, as decoding goes on past a value
        // read as null, and waits on every holder it met at once: the stack holds X1 and the 192 holders, each holder is
        // walked, and X1 once more. A walk ended at the first holder not known would wait on one holder at a time, walking X1
        // again for each, 193 walks where two do: the stack would never hold more than X1 and one holder (#312).
        using var document = new PdfReader().Open(PendingFanout(1));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(1 + (3 * 64), "one walk of X1 meets every holder its decoding reads");
    }

    [Fact(Timeout = 60_000)]
    public async Task A_walk_of_a_standing_that_meets_more_object_streams_not_known_yet_than_the_stack_keeps_before_it_is_compacted_leaves_them_all_waiting()
    {
        // As above, with 400 Flate steps, which a raised MaxFilterChainLength lets the reader take: X1's first walk meets
        // 1,200 holders, none known yet, and pushes them all, 1,201 entries, past the 1,024 the stack holds before it is rid
        // of its stale entries. None is stale: each holder waits to be walked, and the stack keeps them all. Dropped as if
        // known, the holders would be met again by X1's next walk, pushed again past 1,024 and dropped again, and the walks
        // would never end (#312).
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 400 } };
        using var document = new PdfReader(options).Open(PendingFanout(1, steps: 400));

        var result = await Task.Run(() => ObjectStreamDependencies.Run(document), TestContext.Current.CancellationToken);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(1 + (3 * 400), "one walk of X1 meets every holder, and the stack keeps each, which waits to be walked");
    }

    [Theory]
    [InlineData(34, 1054)]
    [InlineData(35, 1055)]
    public void Object_streams_whose_standings_wait_on_one_another_keep_every_entry_of_their_stack_until_it_holds_more_than_1024(int count, int most)
    {
        // Object stream 3 takes its parameters from the object X1 holds, and X1, X2 and on, 34 or 35 of them, each take their
        // /Length from the object the next holds and 10 Flate steps, each step's predictor reading three values, each the
        // object of a holder of its own, 30 holders shared by every X. Each X's first walk pushes the next X and the 30
        // holders, none known yet: 31 entries an X, the last pushing the holders alone. After X33's walk the stack holds
        // 1 + 33 x 31 = 1,024 entries, and keeps them all, stale ones included; X34's walk takes it to 1,054 or 1,055, past
        // 1,024, where it is rid of the stale ones, keeping one entry of each stream: X35's walk then pushes 30 more onto the
        // 65 left (#312).
        using var document = new PdfReader().Open(PendingFanout(count, steps: 10));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(most, "the stack is rid of its stale entries once it holds more than 1,024, not before");
    }

    [Fact]
    public void Object_streams_whose_standings_wait_on_one_another_are_rid_of_their_stack_s_stale_entries_as_soon_as_it_holds_1025()
    {
        // As above, with 65 X's and 5 Flate steps, 15 holders: each X's first walk pushes the next X and the 15 holders, 16
        // entries, the last X the holders alone. After X64's walk the stack holds 1 + 64 x 16 = 1,025 entries, one past
        // 1,024, and is rid of its stale ones there, keeping one entry of each stream, 80: X65's walk then pushes its 15 onto
        // them. Kept until it held more than 1,025, the stack would have taken those 15 as well, 1,040 entries (#312).
        using var document = new PdfReader().Open(PendingFanout(65, steps: 5));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(1025, "the stack is rid of its stale entries as soon as it holds more than 1,024");
    }

    [Fact]
    public void Object_streams_whose_standings_wait_on_one_another_let_their_stack_grow_to_twice_what_it_kept_before_it_is_rid_of_its_stale_entries_again()
    {
        // As above, with 800 X's and 2 Flate steps, 6 holders: each X's first walk pushes the next X and the 6 holders, 7
        // entries. Past 1,024 entries the stack is rid of its stale ones, keeping one entry of each X met and of each
        // holder, all waiting; once it kept more than 512, it is rid of them again only once it holds more than twice as
        // many: it holds 1,281 entries at most. Rid of them whenever it held more than 1,024, it would never have held more
        // than 1,031, and been swept the more often the more it kept, for each X's walk once it kept more than 1,017 (#312).
        using var document = new PdfReader().Open(PendingFanout(800, steps: 2));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().Be(1281, "the stack is rid of its stale entries once it holds more than 1,024 and twice what it kept the last time");
    }

    [Fact]
    public void The_object_stream_whose_standing_the_stack_of_waiting_standings_was_started_for_stays_on_it_when_its_stale_entries_go()
    {
        // Object stream 3 takes its parameters from the object X1 holds, which names object 4, held by 3; X1 and 19 more X's
        // take their /Length from the next X's object and 17 Flate steps whose predictors read the objects of 51 holders.
        // X1, met first, waits at the bottom of the stack while the others are worked out; the stack passes 1,024 entries,
        // 1 + 19 x 52 + 51 = 1,040, and is rid of its stale ones. X1, not known yet, keeps its entry: once the others are
        // known it is walked again, decodes alike, and 3's decoding reads its object, which leads back to 3. Left out, X1
        // would stay a stream being worked out, its object read as null by 3, which would need nothing it holds (#312).
        using var document = new PdfReader().Open(PendingFanout(20, steps: 17, first: "4 0 R"));

        var result = ObjectStreamDependencies.Run(document);

        result.MostWaiting.Should().Be(1040);
        result.CircularStreams.Should().Equal([3], "3 reads the object of X1, which decodes alike, and is led back to its own object 4");
    }

    [Theory]
    [InlineData(20)]
    [InlineData(80)]
    public void Object_streams_whose_standings_wait_level_after_level_are_rid_of_every_entry_of_a_known_stream_once_their_stack_holds_more_than_1024(int levels)
    {
        // Object stream 3 takes its parameters from the object X1 holds; X1, X2 and on, 20 or 80 levels, each take their
        // /Length from an object of a stream of their own, naming the next X's object, and 64 Flate steps, each step's
        // predictor the object of a holder of the level before, its /BitsPerComponent that of a holder of its own level.
        // Xi's first walk meets the holders of the level before, which Xi-1's second walk pushed below Xi, and pushes them
        // again above it, where they are worked out; its second walk pushes Xi+1 and the 64 holders of its level. Each level
        // leaves 64 entries of streams known below the X's that wait, the only entry each of those streams has left. At most
        // 144 streams wait at once, the X's and one level's holders, so that the stack holds no more than 1,024 entries,
        // besides one walk's 65: it is rid of every entry of a known stream, rather than keeping entries that grow with every
        // stream it ever held, 1,236 for 20 levels, of 1,383 streams it held, and 5,008 for 80, of 5,343 (#312).
        const int Steps = 64;
        using var document = new PdfReader().Open(LayeredWaits(levels, Steps));

        var result = ObjectStreamDependencies.Run(document);

        result.CircularStreams.Should().BeEmpty();
        result.MostWaiting.Should().BeInRange(1025, 1024 + Steps + 1, "the stack, once past 1,024 entries, keeps an entry of each stream waiting alone, whatever the levels before");
    }

    [Fact]
    public void Object_streams_whose_standings_wait_on_one_another_drop_the_entries_later_walks_left_stale_rather_than_walking_them_again()
    {
        // Object stream 3 takes its parameters from the object X1 holds, and X1, X2 and on, one or five of them, each take
        // their /Length from the object the next holds and 64 Flate steps whose predictor reads three values, each the object
        // of a holder of its own, 192 holders shared by every X. Each X's first walk pushes the 192 holders again, none known
        // yet; below 1,024 entries the stack keeps every entry, so that the holders' entries an earlier X pushed are stale
        // when they are reached, the holders known by then: 768 for five X's. A stale entry is dropped, and what one more X
        // costs is its own walks, 17.7 KB; walked again, each stale entry's holder read its dictionary from the file once
        // more, 176 KB an X (#312).
        const int Few = 1;
        const int Many = 5;

        var fewAllocated = Allocations.Least(() => new PdfReader().Open(PendingFanout(Few)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(PendingFanout(Many)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(32 * 1024, "what one more stream that waits costs is its own walks, not walks of the holders it waits on again");
        }
    }

    [Fact]
    public void Object_streams_whose_standings_wait_on_one_another_drop_the_stale_entries_of_streams_that_do_not_decode_alike_rather_than_walking_them_again()
    {
        // As above, each of the 192 holders taking its /Length from the object it holds: its walk meets that object while
        // the reader holds the holder in its loads, and its standing is unlike. The holders' entries an earlier X pushed are
        // stale when they are reached, the holders known by then, 768 for five X's, and are dropped as those of streams that
        // decode alike are: what one more X costs stays its own walks and the needs they find, 41.5 KB. Taken for streams
        // still being worked out, each would be walked again, its dictionary read from the file once more, 202 KB an X
        // (#312).
        const int Few = 1;
        const int Many = 5;

        var fewAllocated = Allocations.Least(() => new PdfReader().Open(PendingFanout(Few, selfLengthHolders: true)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(PendingFanout(Many, selfLengthHolders: true)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().HaveCount(192, "each holder needs the object it holds");
            manyResult.CircularStreams.Should().HaveCount(192, "each holder needs the object it holds");
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(96 * 1024, "what one more stream that waits costs is its own walks, not walks of the holders it waits on again");
        }
    }

    [Fact]
    public void A_walk_of_a_standing_takes_at_once_a_nest_whose_parse_took_runs_and_nests_the_reader_s_index_places_as_the_chain_s()
    {
        // Object stream 3, walked first, takes its parameters from stream 200, whose /Length names stream 201: the walk keeps
        // the links of both (#181). Stream 100 heads 40 streams by /Length, each naming the next through a link written
        // between them, a run the walk takes at once, the last naming 200, whose links the walk takes at once as well: the
        // walk keeps the link of each of the 40 the first time it meets 100, which 11 takes its parameters from. 100's
        // parameters name 51, which 9 holds, so that 9's standing is worked out there; 9 takes its parameters from 100 as
        // well, or from a dictionary written in place, and does not decode alike. Under a cache of 64 objects, fewer than the
        // nest's 81, 9's walk of a standing takes 100's links at once, the reader's index placing every object they went
        // through as the chain's does, and reads none of the nest's streams again: 5 KB. Taken for links the index does not
        // agree with, the nest was parsed again, its streams, 1 KB each, read from the file once more: 100 KB (#312).
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64 };

        var inPlaceAllocated = Allocations.Least(() => new PdfReader(options).Open(NestReadAgain(false)), document => ObjectStreamDependencies.Run(document), out var inPlaceDocument, out var inPlaceResult);
        var nestAllocated = Allocations.Least(() => new PdfReader(options).Open(NestReadAgain(true)), document => ObjectStreamDependencies.Run(document), out var nestDocument, out var nestResult);

        using (inPlaceDocument)
        using (nestDocument)
        {
            inPlaceResult.CircularStreams.Should().Equal([9]);
            nestResult.CircularStreams.Should().Equal([9]);
            (nestAllocated - inPlaceAllocated).Should().BeLessThan(16 * 1024, "a walk of a standing takes at once a nest whose links and nests the reader's index places as the chain's");
        }

        // Stream 100, padded, and the 39 after it by /Length, each through a link, the last naming 200; 9 reads 100 when
        // `nest` says so.
        static byte[] NestReadAgain(bool nest)
        {
            var parameters = "/Predictor 12 /Colors 51 0 R";
            var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
            {
                [3] = ConvergenceShapes.FlateObjectStream("/DecodeParms 200 0 R", (4, "<< >>")),
                [9] = ConvergenceShapes.FlateObjectStream(nest ? "/DecodeParms 100 0 R" : $"/DecodeParms << {parameters} >>", (51, "1")),
                [11] = ConvergenceShapes.FlateObjectStream("/DecodeParms 100 0 R", (12, "<< >>")),
                [200] = ("/Length 201 0 R", "ab"u8.ToArray()),
                [201] = ("/Length 2", "ab"u8.ToArray()),
            };

            for (var stream = 0; stream < 40; stream++)
            {
                var number = 100 + (2 * stream);
                var length = stream + 1 < 40 ? number + 1 : 200;
                objects[number] = (string.Create(CultureInfo.InvariantCulture, $"{(stream == 0 ? parameters : string.Empty)} /Pad ({new string('a', 1024)}) /Length {length} 0 R"), "ab"u8.ToArray());

                if (stream + 1 < 40)
                {
                    objects[number + 1] = (string.Create(CultureInfo.InvariantCulture, $"{number + 2} 0 R"), null);
                }
            }

            return ConvergenceShapes.StreamsAndMembers(objects, new() { [4] = (3, 0), [12] = (11, 0), [51] = (9, 0) });
        }
    }

    [Fact]
    public void A_value_decoding_reads_again_is_followed_once_however_many_objects_the_walk_let_go_of_meanwhile()
    {
        // An object stream takes 64 Flate steps, each its parameters from an object written in the file, 16 KB each, whose
        // predictor is another object written in the file, under a cache of 64 objects: the last step names again the first
        // step's parameters, after 124 other objects the walk let go of them for, or those of the step just before it. The
        // reader keeps what it loaded, and a value read again loads nothing more: the walk follows each value once, and the
        // two cost the same. Followed again, the first step's parameters were read from the file once more (#277).
        const int Padding = 16 * 1024;
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64 };

        var nearAllocated = Allocations.Least(() => new PdfReader(options).Open(NamingAgain(162)), document => ObjectStreamDependencies.Run(document), out var nearDocument, out var nearResult);
        var farAllocated = Allocations.Least(() => new PdfReader(options).Open(NamingAgain(100)), document => ObjectStreamDependencies.Run(document), out var farDocument, out var farResult);

        using (nearDocument)
        using (farDocument)
        {
            nearResult.CircularStreams.Should().BeEmpty();
            farResult.CircularStreams.Should().BeEmpty();
            (farAllocated - nearAllocated).Should().BeLessThan(Padding / 2, "a value read again is followed once, however long ago it was read");
        }

        // Objects 100 to 162 hold the first 63 steps' parameters, 200 to 262 their predictors, and the last step names
        // `again`'s once more.
        static byte[] NamingAgain(int again)
        {
            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .WithObject(5, "<< /Title (five) >>")
                .WithObject(6, "<< /Title (six) >>");
            var parameters = new StringBuilder("[");

            for (var number = 100; number <= 162; number++)
            {
                builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"<< /Predictor {number + 100} 0 R /Pad ({new string('a', Padding)}) >>"));
                builder.WithObject(number + 100, "1");
                parameters.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            }

            parameters.Append(CultureInfo.InvariantCulture, $"{again} 0 R]");
            var filters = "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", 64)) + "]";
            return builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], objectStreamEntries: $"/Filter {filters} /DecodeParms {parameters}");
        }
    }

    [Fact]
    public void A_walk_of_a_standing_ends_at_the_first_thing_that_tells_its_object_stream_does_not_decode_alike()
    {
        // Object streams each take their parameters from the object a holder of their own holds, whose /Length is that
        // object: decoding the holder reads its own object while the reader holds it in its loads, and its standing is unlike
        // at its first load. Each holder takes 64 Flate steps, whose parameters are objects written in the file, 1 KB each,
        // under a cache of 64 objects, fewer than the holders' parameters. A walk of a standing asks only whether the stream
        // decodes alike, and ends there, reading none of the parameters, which the walk that judges the holder reads once:
        // 237 KB a holder. One that went on read each holder's 64 parameters as well, let go before the walk that judges
        // read them again: 347 KB a holder (#312).
        const int Few = 10;
        const int Many = 40;
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64 };

        var fewAllocated = Allocations.Least(() => new PdfReader(options).Open(HoldersUnlikeAtTheirLength(Few, 1024)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader(options).Open(HoldersUnlikeAtTheirLength(Many, 1024)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewResult.CircularStreams.Should().HaveCount(Few);
            manyResult.CircularStreams.Should().HaveCount(Many);
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(288 * 1024, "a walk of a standing reads nothing past what tells it the stream does not decode alike");
        }
    }

    [Fact]
    public void Values_that_are_no_streams_take_no_place_among_the_nests_the_walk_keeps()
    {
        // Object stream 3, walked first, takes its parameters from stream 100, which heads 40 streams by /Length, 1 KB each,
        // each naming the next through a link: the walk keeps the link of each of the 40 (#181). The 64 object streams from
        // 300 take 64 Flate steps each, each step's parameters a dictionary written in the file; 500 takes its parameters
        // from 100 as well, or from a dictionary written in place. Under a cache of 64 objects, the walk keeps the links of
        // 3,968 streams: the 4,096 dictionaries the 64 streams' decodings read, none a stream, give none, and 500's walk
        // takes 100's links at once, reading none of the nest's streams again: 1.5 KB. Noted among the links, as the walk
        // notes a stream's, they would have let go of 100's, and 500's walk parsed its nest again, its streams read from the
        // file once more: 91 KB (#201).
        const int Holders = 64;
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64 };

        var inPlaceAllocated = Allocations.Least(() => new PdfReader(options).Open(AfterValues(false)), document => ObjectStreamDependencies.Run(document), out var inPlaceDocument, out var inPlaceResult);
        var nestAllocated = Allocations.Least(() => new PdfReader(options).Open(AfterValues(true)), document => ObjectStreamDependencies.Run(document), out var nestDocument, out var nestResult);

        using (inPlaceDocument)
        using (nestDocument)
        {
            inPlaceResult.CircularStreams.Should().BeEmpty();
            nestResult.CircularStreams.Should().BeEmpty();
            (nestAllocated - inPlaceAllocated).Should().BeLessThan(16 * 1024, "values that are no streams leave the links of 100's nest kept");
        }

        // Stream 100, padded, and the 39 after it by /Length, each through a link; the 64 streams from 300, each reading 64
        // dictionaries from 1000 on; and 500, reading 100 when `nest` says so.
        static byte[] AfterValues(bool nest)
        {
            var filters = "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", 64)) + "]";
            var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
            {
                [3] = ConvergenceShapes.FlateObjectStream("/DecodeParms 100 0 R", (4, "<< >>")),
                [500] = ConvergenceShapes.FlateObjectStream(nest ? "/DecodeParms 100 0 R" : "/DecodeParms << /Predictor 1 >>", (501, "<< >>")),
            };
            var members = new Dictionary<int, (int Stream, int Index)> { [4] = (3, 0), [501] = (500, 0) };

            for (var stream = 0; stream < 40; stream++)
            {
                var number = 100 + (2 * stream);
                var length = stream + 1 < 40 ? string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R") : "2";
                objects[number] = ($"/Pad ({new string('a', 1024)}) /Length {length}", "ab"u8.ToArray());

                if (stream + 1 < 40)
                {
                    objects[number + 1] = (string.Create(CultureInfo.InvariantCulture, $"{number + 2} 0 R"), null);
                }
            }

            for (var holder = 0; holder < Holders; holder++)
            {
                var (number, first) = (300 + (2 * holder), 1000 + (64 * holder));
                var (data, start) = ConvergenceShapes.ObjectStreamData((number + 1, "<< >>"));
                var parameters = "[" + string.Join(' ', Enumerable.Range(first, 64).Select(value => string.Create(CultureInfo.InvariantCulture, $"{value} 0 R"))) + "]";
                objects[number] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {start} /Length @L /Filter {filters} /DecodeParms {parameters}"), Encoding.Latin1.GetBytes(data));
                members[number + 1] = (number, 0);

                for (var value = first; value < first + 64; value++)
                {
                    objects[value] = ("<< /Predictor 1 >>", null);
                }
            }

            return ConvergenceShapes.StreamsAndMembers(objects, members);
        }
    }

    [Fact]
    public void An_object_stream_keeps_one_need_of_each_stream_however_many_of_that_stream_s_objects_its_decoding_reads()
    {
        // Sixteen object streams take 64 Flate steps, each step's parameters an object holder 20 holds, 64 distinct ones or
        // the same one each time; 20 takes its /Length from the first of them, and does not decode alike. Each stream needs
        // 20 once, and keeps the first of its needs of 20: the distinct objects cost the walk 7.6 KB more, what it notes of
        // the values it read. Kept whole, each stream's 64 needs of 20 cost 2 KB more a stream (#277).
        var distinctAllocated = Allocations.Least(() => new PdfReader().Open(Holding(distinct: true)), document => ObjectStreamDependencies.Run(document), out var distinctDocument, out var distinctResult);
        var sameAllocated = Allocations.Least(() => new PdfReader().Open(Holding(distinct: false)), document => ObjectStreamDependencies.Run(document), out var sameDocument, out var sameResult);

        using (distinctDocument)
        using (sameDocument)
        {
            distinctResult.CircularStreams.Should().Equal([20]);
            sameResult.CircularStreams.Should().Equal([20]);
            (distinctAllocated - sameAllocated).Should().BeLessThan(16 * 1024, "each stream keeps one need of 20, however many of its objects it reads");
        }

        // Holder 20, holding 21 to 84, and the sixteen streams taking their parameters from them, or from 21 alone.
        static byte[] Holding(bool distinct)
        {
            var filters = "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", 64)) + "]";
            var parameters = "[" + string.Join(' ', Enumerable.Range(21, 64).Select(number => string.Create(CultureInfo.InvariantCulture, $"{(distinct ? number : 21)} 0 R"))) + "]";
            var packed = new List<PackedStream>
            {
                new(20, string.Empty, [.. Enumerable.Range(21, 64).Select(number => (number, "<< /Predictor 1 >>"))], PackedData.Flate, Length: "21 0 R"),
            };

            for (var stream = 0; stream < 16; stream++)
            {
                packed.Add(new PackedStream(100 + (2 * stream), $"/Filter {filters} /DecodeParms {parameters}", [(101 + (2 * stream), "<< >>")], PackedData.Plain));
            }

            return PackedFile(packed);
        }
    }

    [Fact]
    public void Object_streams_whose_parameters_head_a_nest_a_rebuild_places_otherwise_take_it_at_once_after_the_first_walk()
    {
        // Object streams 10, 12 and on, 4 or 16 of them, each take their parameters from stream 300, which heads 60 streams
        // by /Length, each naming the next through a link, every one of them written twice; a row leading nowhere makes the
        // validation rebuild the index, which places each at its second copy, where the chain's row places its first. The
        // walk that judges the first object stream parses the nest through the chain's index, and keeps the link of each of
        // its streams, and the nest flattened once a walk takes it whole (#181); each walk that judges after it takes the
        // links at once, however the rebuilt index places what they went through. Under a cache of 64 objects, fewer than the
        // nest's 119, one more object stream costs its own walk, 2.3 KB; parsing the nest again, each read its streams, 1 KB
        // each, from the file once more, 206 KB (#312).
        const int Few = 4;
        const int Many = 16;

        var fewAllocated = Allocations.Least(() => Settled(Rewritten(Few)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => Settled(Rewritten(Many)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewDocument.WasRepaired.Should().BeTrue();
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(32 * 1024, "the walk that judges takes a nest it kept at once, however a rebuilt index places it");
        }

        static PdfDocument Settled(byte[] file)
        {
            var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file);
            document.Reader.SettleIndex();
            return document;
        }

        // The nest of 300, written twice, and `count` object streams taking their parameters from it.
        static byte[] Rewritten(int count)
        {
            var packed = new List<PackedStream>();
            var direct = new List<(int Number, string Body)>();

            for (var stream = 0; stream < 60; stream++)
            {
                var number = 300 + (2 * stream);
                var length = stream + 1 < 60 ? number + 1 : 2;
                direct.Add((number, string.Create(CultureInfo.InvariantCulture, $"<< /Pad ({new string('a', 1024)}) /Length {length}{(stream + 1 < 60 ? " 0 R" : string.Empty)} >>\nstream\nab\nendstream")));

                if (stream + 1 < 60)
                {
                    direct.Add((number + 1, string.Create(CultureInfo.InvariantCulture, $"{number + 2} 0 R")));
                }
            }

            for (var stream = 0; stream < count; stream++)
            {
                packed.Add(new PackedStream(10 + (2 * stream), "/DecodeParms 300 0 R", [(11 + (2 * stream), "<< >>")], PackedData.Flate));
            }

            return PackedFile(packed, direct, brokenRow: 7, twice: true);
        }
    }

    [Fact]
    public void Object_streams_whose_holders_a_rebuild_left_in_place_are_walked_through_the_runs_and_nests_their_walks_kept()
    {
        // Object stream 3 takes its parameters from 6, which 5 holds; 5's /DecodeParms names 16 streams, each heading a nest
        // of 30 streams whose /Length is a chain of 8, or 32, objects held by object streams of their own, the last naming
        // the next stream of the nest; a row leading nowhere makes the validation rebuild the index, which places them all as
        // the chain's does. 5's standing waits on each holder in turn, 1,889 walks at 32 links. A walk of a standing after a
        // rebuild took no run, asking the reader's index of each object it loads: each walk loaded every link the ones before
        // it had found again, 30 KB a hidden holder at 32 links. It takes a run, or a stream's link, where the reader's index
        // places every object it went through as the chain's does — these links met objects of object streams, and are
        // followed again, through the runs —, and what one more hidden holder costs stays its own walk, 3.3 KB (#312, #181).
        const int Few = 8;
        const int Many = 32;
        const int Holders = 16 * 29;

        var fewAllocated = Allocations.Least(() => Settled(HiddenNests(16, 30, Few)), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => Settled(HiddenNests(16, 30, Many)), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (fewDocument)
        using (manyDocument)
        {
            fewDocument.WasRepaired.Should().BeTrue();
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            ((manyAllocated - fewAllocated) / ((Many - Few) * Holders)).Should().BeLessThan(8 * 1024, "a walk after a rebuild takes the runs and nests the reader's index agrees with");
        }

        static PdfDocument Settled(byte[] file)
        {
            var document = new PdfReader().Open(file);
            document.Reader.SettleIndex();
            return document;
        }
    }

    [Theory]
    [InlineData("free")]
    [InlineData("unlisted")]
    [InlineData("compressed")]
    public void Reports_a_chain_that_runs_too_deep_into_an_object_with_no_offset_without_a_position(string end)
    {
        // Sixty-four streams, each taking its /Length from the next; the last takes it from an object loaded one
        // level past the deepest the reader follows, which has no offset of its own to report: one the index
        // lists as free, one it does not list, one stored in an object stream.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        if (end == "compressed")
        {
            builder.WithObject(3, "1");
        }

        AddLengthChain(builder, first: 4, streams: 64, end: end == "unlisted" ? "1000 0 R" : "3 0 R");
        var file = end == "compressed"
            ? builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [3])
            : builder.BuildClassic(rootNumber: 1);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(4)).AsStream().Required();

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads)
            .Which.Position.Should().Be(-1);
    }

    [Fact]
    public void Reports_a_chain_that_runs_too_deep_where_the_object_it_stops_at_starts()
    {
        // Sixty-five streams: the sixty-fifth is loaded one level past the deepest the reader follows, and is
        // reported where it starts in the file, bytes before the header included.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        AddLengthChain(builder, first: 3, streams: 65, end: "1");
        byte[] file = [.. "junk before the header\n"u8, .. builder.BuildClassic(rootNumber: 1)];

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(3)).AsStream().Required();

        var stoppedAt = Encoding.Latin1.GetString(file).IndexOf("\n67 0 obj", StringComparison.Ordinal) + 1;
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads)
            .Which.Position.Should().Be(stoppedAt);
    }

    [Fact]
    public void Reports_chains_that_run_too_deep_once()
    {
        // Two chains, each deeper than the reader follows: the second reaches the same limit, and the report
        // already made says all there is to say.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        AddLengthChain(builder, first: 3, streams: 70, end: "1");
        AddLengthChain(builder, first: 100, streams: 70, end: "1");

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        document.GetObject(new PdfObjectId(3)).AsStream().Required();
        document.GetObject(new PdfObjectId(100)).AsStream().Required();

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitNestedLoads).Should().ContainSingle();
    }

    [Fact]
    public void Does_not_take_a_keyword_the_probe_saw_cut_for_a_cross_reference_table()
    {
        // The section is probed through a few bytes, which spaces and "xref" fill, but the token is "xrefs". The probe reads
        // on past a token its edge reaches, finds no keyword there, nor an object, and the index is rebuilt (#174). A
        // MaxTrailerLength that ends right after "xref" would not cut the token there either: the probe reads XRefProbeLength
        // bytes past a trailer's window, far enough to read "xrefs" whole (#289).
        var written = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1);
        var text = Encoding.Latin1.GetString(written);
        var bytes = Encoding.Latin1.GetBytes(text.Replace("\nxref\n0 3", "\n" + new string(' ', PdfFileReader.XRefProbeLength - "xref".Length) + "xrefs\n0 3", StringComparison.Ordinal));

        using var document = new PdfReader().Open(bytes);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Structure.Sections[0].State.Should().Be(XRefSectionState.NotFound);
        document.Reader.Structure.Sections[0].Fault.Should().Be("holds neither the xref keyword nor an object");
        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Fact]
    public void Settling_the_index_reads_of_each_entry_no_more_than_a_load_reads_before_its_body()
    {
        // Two thousand objects, each three bytes past where its row places it. Settling the index, as the validator does
        // before its first rule, reads at each row the first bytes of a header, with the byte before it, and the 512 bytes
        // either side, with the end-of-file marker's length before them, as a load does before it relocates the object, then
        // the header found; and the file once, the scan that tells which headers lie inside other objects: no more, and
        // nothing is rebuilt (#237, #171).
        const int Count = 2000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Count + 3; number++)
        {
            rows[number] = file.Object(number, "null") + 3;
        }

        file.Table(Count + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Count + 3} /Root 1 0 R"));
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - opened).Should().BeLessThanOrEqualTo(
            ((Count + 2) * (64L + PdfFileReader.ByteBeforeRow + "%%EOF".Length + 1024 + 64)) + file.Bytes.Length);

        // Settled once, the index is not looked at again.
        var settled = source.BytesRead;
        document.Reader.SettleIndex();
        source.BytesRead.Should().Be(settled);
    }

    [Theory]
    [InlineData("4 0 obj", true)]
    [InlineData("6 0 obj", false)]
    public void A_row_with_no_header_of_its_object_near_it_costs_no_scan_of_the_file(string near, bool found)
    {
        // Object 4's row points 5 bytes past a header in the middle of 200 KB of comments: object 4's own, or object 6's.
        // The search near the row asks the rebuild's scan which headers lie inside other objects only where the bytes it
        // searches hold a header of the object at all, read back from its obj: that scan reads the file once; a row with
        // none near it reads no more than the bytes searched and the headers read at the row.
        var padding = "%" + new string('c', 100_000) + "\n";
        var body = padding + near + "\n(" + near[..1] + ")\nendobj\n" + padding;
        var (file, _) = NearbyFiles.FourNear(body, near, 5);
        using var source = new StrictCountingSource(file);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(4, out var entry).Should().BeTrue();
        var before = source.BytesRead;

        var placement = document.Reader.PlaceHeader(4, entry, new HeaderReading(document.Reader.HeaderReadingAllowance));

        placement.Place.Should().Be(found ? HeaderPlace.Nearby : HeaderPlace.NotFound);
        var read = source.BytesRead - before;

        if (found)
        {
            read.Should().BeGreaterThanOrEqualTo(file.Length, "the scan reads the file");
        }
        else
        {
            read.Should().BeLessThan(4 * PdfFileReader.NearbySearchRadius, "nothing but the bytes searched and the row's header is read");
        }
    }

    [Fact]
    public void The_search_near_a_row_reads_the_radius_either_side_of_it_with_an_end_of_file_marker_s_length_before_and_a_byte_after()
    {
        // Object 4's row lies 300 bytes past its header, inside a comment, far from the file's start and from its end: the
        // search near the row reads, in one window, the 512 bytes either side of it; the five before them, as many as an
        // end-of-file marker holds, which tell a header glued to one the window's start cuts (#171); and the byte after them,
        // which tells an obj that ends them from a longer word (#189).
        const long At = 805;
        const int Radius = PdfFileReader.NearbySearchRadius;
        var row = At + 300;
        using var source = new WindowLoggingSource(NearbyFiles.HeaderNear(4, At, row));
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(4)).AsText().Should().Be("near");
        source.Windows.Should().Contain((row - Radius - "%%EOF".Length, (2 * Radius) + "%%EOF".Length + 1));
    }

    [Fact]
    public void The_search_near_an_entry_512_bytes_or_more_past_the_file_s_end_reads_no_byte_of_the_file()
    {
        // The page's entry gives an offset 512 bytes past the file's end, or 1,000: no byte of the file lies within 512 bytes
        // of it, and the search near it reads none, not even the bytes it reads before a window, before the index is rebuilt,
        // which finds the page (#197). The file is read alike either way.
        var length = NearbyFiles.PageNamedAt(0, 200).Length;

        Windows(length + PdfFileReader.NearbySearchRadius).Should().Equal(Windows(length + 1000));

        List<(long Offset, int Length)> Windows(long row)
        {
            var file = NearbyFiles.PageNamedAt(row, 200);
            file.Should().HaveCount(length);
            using var source = new WindowLoggingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
            document.WasRepaired.Should().BeTrue();
            return source.Windows;
        }
    }

    [Theory]
    [InlineData("a comment line")]
    [InlineData("blanks")]
    public void Settling_the_index_reads_a_header_after_a_long_lead_in_no_larger_window_than_a_load_reads(string lead)
    {
        // Two hundred objects, each after a comment line or a run of blanks of 5,000 bytes, which its row names. Settling
        // reads the first 64 bytes at each row, then windows eight times larger up to the one a load starts with, which holds
        // the header: no larger window, and no more than a load reads to reach the header, the small windows aside. Blanks
        // were crossed in windows that passed the 8 KB a load starts with, 36 KB a row (M3-01). What each row consumes, its
        // lead, is the file's length in all, within settling's allowance.
        const int Count = 200;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Count + 3; number++)
        {
            rows[number] = file.Position;
            file.Raw(lead == "blanks" ? new string(' ', 5000) : "%" + new string('c', 4999) + "\n");
            file.Object(number, "null");
        }

        file.Table(Count + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Count + 3} /Root 1 0 R"));
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - opened).Should().BeLessThanOrEqualTo((Count + 2) * (64L + 512 + 4096 + PdfFileReader.InitialObjectWindow));
    }

    [Fact]
    public void Settling_rows_whose_header_ends_where_a_run_crossed_before_starts_reads_no_larger_window_than_a_load_reads()
    {
        // N3-02: a hundred rows, written highest number first, each 13,000 blanks or more before its header, which ends where
        // the lead of the row settled before it starts. Each crossing stopped at that remembered run, with the header at the
        // window's edge, and the next window grew from the crossing's, 512 KB, where a load reads 8 KB, then 64 KB: settling
        // read seven times what loads of the rows read. The window after a crossing now grows from what it lexes.
        const int Count = 100;
        const int Lead = 13_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = Count + 2; number >= 3; number--)
        {
            rows[number] = file.Position;
            file.Raw(new string(' ', Lead + number - 3) + string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj"));
        }

        file.Raw("\nnull\nendobj\n");
        file.Table(Count + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Count + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        long loads = 0;

        for (var number = 3; number < Count + 3; number++)
        {
            using var alone = new StrictCountingSource(bytes);
            using var opened = new PdfReader().Open(alone, ownsSource: false);
            var before = alone.BytesRead;
            opened.GetObject(new PdfObjectId(number));
            loads += alone.BytesRead - before;
            opened.WasRepaired.Should().BeFalse();
        }

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var read = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - read).Should().BeLessThanOrEqualTo(loads + ((Count + 2) * (64L + 512 + 4096)));
    }

    [Theory]
    [InlineData(5_000, 70_000)]
    [InlineData(12_865, 70_000)]
    [InlineData(12_764, 50_000)]
    [InlineData(406_180, 65_430)]
    [InlineData(438_780, 50_000)]
    [InlineData(450_000, 70_000)]
    [InlineData(45_633, 70_000)]
    [InlineData(50_000, 70_000)]
    [InlineData(11_000, 20_000)]
    [InlineData(111_281, 70_000)]
    public void Settling_rows_whose_long_header_follows_a_lead_reads_no_more_than_their_loads(int lead, int zeros)
    {
        // P3-01, Q2-01, Q2-02: rows, each a lead of blanks then a header of zeros and "n 0 obj". The crossing's last window
        // lexed all but a byte of a step, and the next, grown from the step under it, was read again to gain that byte; grown
        // once more, it was as large as a load's window and ended past it, by the lead; and after a long lead, a window as
        // large as a load's read past the load's. Each window after a crossing grows to twice what it lexed at least, and
        // ends no further than the window a load reads the header in, from the row; a window between, which a load does not
        // read, read 24 KB more than a load did (R1-02). Each row reads no more than its load and the first small windows; the
        // catalog and its pages, 64 bytes each.
        const int Count = 4;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Count + 3; number++)
        {
            rows[number] = file.Position;
            file.Raw(new string('\0', lead) + new string('0', zeros) + string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj null endobj\n"));
        }

        file.Table(Count + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Count + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        long loads = 0;

        for (var number = 3; number < Count + 3; number++)
        {
            using var alone = new StrictCountingSource(bytes);
            using var opened = new PdfReader().Open(alone, ownsSource: false);
            var before = alone.BytesRead;
            opened.GetObject(new PdfObjectId(number)).Should().Be(PdfNull.Instance);
            loads += alone.BytesRead - before;
            opened.WasRepaired.Should().BeFalse();
        }

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var read = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - read).Should().BeLessThanOrEqualTo(loads + (Count * (64L + 512 + 4096)) + (2 * 64));
    }

    [Theory]
    [InlineData(60_000, 8_734)]
    [InlineData(64_000, 8_200)]
    [InlineData(60_000, 12_900)]
    [InlineData(20_000, 8_734)]
    public void Settling_a_row_whose_crossing_a_remembered_run_stops_past_a_comment_reads_no_more_than_its_load(int run, int comment)
    {
        // S1-01: object 4's row leads into blanks, a comment past a load's first window, and blanks again up to a run object
        // 3's row crossed first, 100 bytes before object 4's header. The crossing stopped at the run, past the comment it
        // then lexed from, and the next window read it all again from the comment, 43 KB more than a load of the row read.
        // The lexing reads on from where its window stopped, past the run.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(new string('\0', comment) + "%" + new string('c', 998) + "\n" + new string('\0', run + 100 - comment - 1000));
        file.Object(4, "(four)");
        file.Object(3, "(three)");
        rows[3] = lead + run;
        rows[4] = lead;
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var bytes = file.Bytes;
        long loads = 0;

        foreach (var number in new[] { 3, 4 })
        {
            using var alone = new StrictCountingSource(bytes);
            using var opened = new PdfReader().Open(alone, ownsSource: false);
            var before = alone.BytesRead;
            opened.GetObject(new PdfObjectId(number)).Should().BeOfType<PdfString>();
            loads += alone.BytesRead - before;
        }

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var read = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - read).Should().BeLessThanOrEqualTo(loads + (2 * 64));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(100)]
    [InlineData(1_000)]
    public void Placing_a_row_whose_comment_ends_in_a_run_crossed_inside_it_reads_the_comment_to_its_line_end(int inside)
    {
        // Object 4's row leads into a comment of blanks whose line ends 2,000 bytes on, then into 70,000 blanks before its
        // header. Object 5's row, inside the comment, crosses its blanks, the line end and the blanks past it, which it
        // remembers as a run: inside the comment, the run is the comment's up to its line end, and object 4's row reads it,
        // as a load does, rather than reading on past it still inside the comment, which would swallow the header. A row
        // close to the comment's start has object 4's second window end inside the run, still in the comment (T2-4).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw("%c" + new string('\0', 2_000) + "\n" + new string('\0', 70_000));
        file.Object(4, "(four)");
        rows[4] = lead;
        rows[5] = lead + inside;
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(5, out var insideEntry).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(4, out var commented).Should().BeTrue();

        document.Reader.PlaceHeader(5, insideEntry, reading).Place.Should().Be(HeaderPlace.NotFound);
        var placement = document.Reader.PlaceHeader(4, commented, reading);

        placement.Place.Should().Be(HeaderPlace.AtOffset);
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pass_that_spent_its_allowance_decides_a_row_skipped_into_a_run_in_its_first_window(bool crossedFirst)
    {
        // W2-3: object 3's row crosses 110 blanks, which the pass remembers; object 7's header lies past them, 5 bytes past
        // its row. With nothing left of the allowance, the row skipped to the run's end and read a window running past its
        // first 64 bytes, and was left undecided, though they decide it; read without the crossing before, it was decided.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(new string(' ', 110));
        file.Object(7, "null");
        rows[3] = lead;
        rows[7] = lead + 105;
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var reading = new HeaderReading(1_000);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(7, out var seven).Should().BeTrue();

        if (crossedFirst)
        {
            document.Reader.PlaceHeader(3, three, reading).Place.Should().Be(HeaderPlace.NotFound);
        }

        reading.Consume(long.MaxValue);
        var placement = document.Reader.PlaceHeader(7, seven, reading);

        placement.Place.Should().Be(HeaderPlace.AtOffset);
        placement.Position.Should().Be(lead + 110);
    }

    [Fact]
    public void A_pass_with_less_left_than_a_window_of_blanks_holds_leaves_its_row_undecided()
    {
        // Object 3's row lies 2,000 blanks before its header. Past the first window, read free of the pass's allowance, the
        // next is blanks whole, 512 bytes, and the pass has 100 left: crossing it spends the pass, which reads no further,
        // and the entry is left undecided, where a pass with room enough finds the header past the blanks. What it did not
        // pay for, it does not remember crossing: no later reading skips those blanks free.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(new string(' ', 2_000));
        file.Object(3, "null");
        rows[3] = lead;
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.ChainIndex!.TryGet(3, out var entry).Should().BeTrue();
        var reading = new HeaderReading(100);

        var placement = document.Reader.PlaceHeader(3, entry, reading);
        var whole = document.Reader.PlaceHeader(3, entry, new HeaderReading(long.MaxValue));

        placement.Place.Should().Be(HeaderPlace.Undecided);
        reading.Remaining.Should().Be(0);
        reading.PastBlanks(lead).Should().Be(lead + 64);
        whole.Place.Should().Be(HeaderPlace.AtOffset);
        whole.Position.Should().Be(lead + 2_000);
    }

    [Theory]
    [InlineData(0, 64)]
    [InlineData(65_471, 74_304)]
    [InlineData(65_472, 74_304)]
    public void A_pass_that_spends_its_allowance_on_a_cut_window_reads_it_no_second_time(long allowance, long most)
    {
        // X2-1: object 3's row starts "3 0 (" and a string of 600,000 bytes, which each window cuts. A window charged exactly
        // what the pass had left, or a first window cut with nothing left, was read again from the string's start up to the
        // same edge, past the row's first 64 bytes, to leave the entry undecided all the same: up to a load's window twice.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        rows[3] = file.Position;
        file.Raw("3 0 (" + new string('a', 600_000) + ")\n");
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(3, out var entry).Should().BeTrue();
        var before = source.BytesRead;

        var placement = document.Reader.PlaceHeader(3, entry, new HeaderReading(allowance));

        placement.Place.Should().Be(HeaderPlace.Undecided);
        (source.BytesRead - before).Should().BeLessThanOrEqualTo(most + PdfFileReader.ByteBeforeRow);
    }

    [Theory]
    [InlineData("(abc)")]
    [InlineData("<616263>")]
    public void A_spent_pass_decides_a_row_whose_string_closes_where_a_run_crossed_starts(string closed)
    {
        // Y2-1: object 7's row starts a string closed on the byte before 100 blanks, which object 3's row, past the string,
        // crosses and remembers as a run; object 7's header lies past them. A string closed there is whole: the run that
        // follows it is no part of it. With nothing left of the allowance, the row was left undecided, the string taken
        // for one the run's start cut; it is decided as a load decides, its header found near it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(closed + new string(' ', 100));
        file.Object(7, "null");
        rows[3] = lead + closed.Length;
        rows[7] = lead;
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(7, out var seven).Should().BeTrue();
        var load = document.Reader.PlaceHeader(7, seven, new HeaderReading(long.MaxValue));
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.PlaceHeader(3, three, reading).Place.Should().Be(HeaderPlace.NotFound);
        reading.Consume(long.MaxValue);

        var placement = document.Reader.PlaceHeader(7, seven, reading);

        load.Place.Should().Be(HeaderPlace.Nearby);
        placement.Should().Be(load);
    }

    [Fact]
    public void A_crossing_stopped_where_a_run_starts_reads_no_string_closed_there_again()
    {
        // Y2-2: object 6's row leads into 9,000 blanks, then a string of 56 KB closed on the byte before a run of 100
        // blanks, which object 5's row, placed first, crosses and remembers. Object 6's crossing stops where the run
        // starts: the string closed there is whole, and was read again from its start, up to the rest of a load's window.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string(' ', 9_000) + "(" + new string('a', 55_998) + ")" + new string(' ', 100) + "endobj\n");
        file.Object(4, "(four)");
        rows[5] = at + 65_000;
        rows[6] = at;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(5, out var five).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(6, out var six).Should().BeTrue();
        var start = source.BytesRead;
        var alone = document.Reader.PlaceHeader(6, six, new HeaderReading(long.MaxValue));
        var aloneRead = source.BytesRead - start;
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.PlaceHeader(5, five, reading);
        start = source.BytesRead;

        var shared = document.Reader.PlaceHeader(6, six, reading);

        shared.Place.Should().Be(alone.Place);
        (source.BytesRead - start).Should().BeLessThanOrEqualTo(aloneRead);
    }

    [Fact]
    public void A_crossing_stopped_where_a_run_starts_inside_a_string_reads_the_string_again_once_at_most()
    {
        // X2-2: object 6's row leads into 8,200 blanks, then a string holding 200 null bytes, inside which object 5's row
        // lies; placed first, it crosses them and remembers them as a run. Object 6's crossing stops where the run starts,
        // finds the string there and reads it on from its start, as a string runs through white space: one crossing window
        // more than the row alone reads, 64 KB at most, and the same decision.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string(' ', 8_200) + "(" + new string('a', 51_800) + new string('\0', 200) + new string('a', 400_000) + ") ");
        file.Object(4, "(four)");
        rows[5] = at + 8_200 + 1 + 51_800 + 50;
        rows[6] = at;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(5, out var five).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(6, out var six).Should().BeTrue();
        var start = source.BytesRead;
        var alone = document.Reader.PlaceHeader(6, six, new HeaderReading(long.MaxValue));
        var aloneRead = source.BytesRead - start;
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.PlaceHeader(5, five, reading);
        start = source.BytesRead;

        var shared = document.Reader.PlaceHeader(6, six, reading);

        shared.Place.Should().Be(alone.Place);
        (source.BytesRead - start).Should().BeLessThanOrEqualTo(aloneRead + (64 * 1024));
    }

    [Theory]
    [InlineData(8_192)]
    [InlineData(65_536)]
    public void A_pass_with_a_few_bytes_left_decides_a_row_skipped_to_a_run_s_end_a_byte_short_of_a_load_s_window(int window)
    {
        // Object 3's row crosses blanks the pass remembers. Object 4's row lies inside them, their end on the last byte of a
        // window a load reads from the row, where object 4's header starts, running on a hundred bytes. Past the run, the
        // row's window ends where the load's does: it reads the header's first byte alone, charged one byte, then reads the
        // header again from its start, and decides it. A window running past the load's read 64 bytes at once, charged
        // them, more than the ten left, and left the row undecided (mutant R-cross-cap-past).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        var blanks = window + 2_000;
        file.Raw(new string(' ', blanks) + "4" + new string(' ', 100) + "0 obj\n(four)\nendobj\n");
        rows[3] = lead;
        rows[4] = lead + blanks - (window - 1);
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(4, out var four).Should().BeTrue();
        document.Reader.PlaceHeader(3, three, reading).Place.Should().Be(HeaderPlace.NotFound);

        reading.Consume(reading.Remaining - 10).Should().BeTrue();
        var placement = document.Reader.PlaceHeader(4, four, reading);

        placement.Place.Should().Be(HeaderPlace.AtOffset);
        placement.Position.Should().Be(lead + blanks);
    }

    [Theory]
    [InlineData(16_400)]
    [InlineData(60_000)]
    public void A_pass_with_a_few_bytes_left_at_the_edge_of_a_load_s_first_window_decides_a_header_the_rest_of_the_next_holds(int blanks)
    {
        // Object 4's header is "4", blanks past the 8 KB a load reads first, then "0 obj", which a load reads in its next
        // window, 64 KB from the row. The row's windows reach the load's first edge with 100 bytes of the pass left, the first
        // 64 bytes free: past the window a load starts with, the next is the rest of the load's, read at once, and decides the
        // row, charged however little is left. A window of 8 KB between, which a load does not read, ended in the blanks, and
        // the row was left undecided for want of 8 KB (mutant R-snap-gt).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("4" + new string(' ', blanks) + "0 obj\n(four)\nendobj\n");
        rows[4] = at;
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var reading = new HeaderReading(PdfFileReader.InitialObjectWindow - 64 + 100);
        document.Reader.ChainIndex!.TryGet(4, out var four).Should().BeTrue();

        var placement = document.Reader.PlaceHeader(4, four, reading);

        placement.Place.Should().Be(HeaderPlace.AtOffset);
        placement.Position.Should().Be(at);
        reading.Remaining.Should().Be(0, "what the row crossed up to its decision is charged, however little was left");
        document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>();
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pass_that_spent_its_allowance_decides_a_header_its_first_window_ends_on_where_a_run_crossed_starts(bool crossedFirst)
    {
        // Object 7's row leads into 57 blanks, then "7 0 obj", whose obj ends where the row's first 64 bytes do; object 3's
        // row, right past it, crosses 110 blanks, which the pass remembers. A token the window's edge reaches may go on past
        // it, but not where white space a reading crossed lies: with nothing left of the allowance, the first window decides
        // the row. Read without the crossing before, obj may be the start of "objx", and the row is left undecided, the
        // token not read again (mutant R-edge-blank-off).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(new string(' ', 57) + "7 0 obj" + new string(' ', 110) + "null\nendobj\n");
        rows[3] = lead + 64;
        rows[7] = lead;
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var reading = new HeaderReading(1_000);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(7, out var seven).Should().BeTrue();

        if (crossedFirst)
        {
            document.Reader.PlaceHeader(3, three, reading).Place.Should().Be(HeaderPlace.NotFound);
        }

        reading.Consume(long.MaxValue);

        document.Reader.PlaceHeader(7, seven, reading).Place.Should().Be(crossedFirst ? HeaderPlace.AtOffset : HeaderPlace.Undecided);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Placing_a_row_whose_token_ends_on_a_load_s_largest_window_reaches_the_guard_whatever_lies_past(bool crossedFirst)
    {
        // Object 3's row starts a keyword as long as the object guard, which ends where a load's largest window from the row
        // does; past it lie 200 blanks, which object 4's row, at their start, crosses and remembers as a run. At a load's
        // largest window, a load reaches the guard on a token its edge reaches, whatever follows: the row is past the guard,
        // crossed first or not. Ending the keyword at the run, as a smaller window's edge does, took it whole, and said the
        // row holds no header (mutant R-edge-blank-atreach).
        const int Guard = 4_096;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw(new string('x', Guard) + new string(' ', 200));
        file.Object(4, "(four)");
        rows[3] = lead;
        rows[4] = lead + Guard;
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = Guard } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(4, out var four).Should().BeTrue();

        if (crossedFirst)
        {
            document.Reader.PlaceHeader(4, four, reading).Place.Should().Be(HeaderPlace.AtOffset);
        }

        var placement = document.Reader.PlaceHeader(3, three, reading);

        placement.Place.Should().Be(HeaderPlace.PastGuard);
        placement.GuardAtOffset.Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData(50_000)]
    public void Placing_a_row_whose_first_token_is_a_string_through_a_run_crossed_reads_the_string_whole(int? maxObjectLength)
    {
        // Object 4's row starts a string of 70,000 blanks, which object 5's row, inside it, crosses and remembers as a run. A
        // string runs on through white space: object 4's row reads it again from its start, past the run, to its end, as a
        // load does, rather than taking the string for one the run ends. No string begins a header; but one that runs past
        // the object guard is one a load reaches the guard on, and so does the row (T2-5).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lead = file.Position;
        file.Raw("(" + new string('\0', 70_000) + ") ");
        file.Object(4, "(four)");
        rows[4] = lead;
        rows[5] = lead + 10;
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        var limits = maxObjectLength is { } bound ? PdfReaderLimits.Default with { MaxObjectLength = bound } : PdfReaderLimits.Default;
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(5, out var inside).Should().BeTrue();
        document.Reader.ChainIndex.TryGet(4, out var stringed).Should().BeTrue();
        var place = maxObjectLength is null ? HeaderPlace.NotFound : HeaderPlace.PastGuard;

        document.Reader.PlaceHeader(5, inside, reading).Place.Should().Be(place);

        document.Reader.PlaceHeader(4, stringed, reading).Place.Should().Be(place);
    }

    [Fact]
    public void Probing_rows_that_skip_a_run_into_a_comment_reads_a_few_times_what_they_consume()
    {
        // T2-1: two thousand rows place their objects at 70,000 blanks before a comment of 4,700 bytes, then "x" and 450 KB
        // of filler. Past the run the first row crossed, each row read the rest of a load's window from the row, 450 KB,
        // to the "x" that decides it, and was charged up to it: the probe read 180 times the file, and a file of 16 MB
        // twice its length past a run of 4 MB was read 4,500 times. Past a run it skips, a row consumes every window it
        // reads whole.
        const int Rows = 2_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string('\0', 70_000) + "%" + new string('c', 4_699) + "\nx " + new string('z', 450_000) + "\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = at;
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        _ = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThan(10L * bytes.Length);
    }

    [Theory]
    [InlineData(100, 600_000)]
    [InlineData(100, 65_536)]
    [InlineData(12_000, 450_000)]
    public void Placing_a_row_past_a_run_it_skips_reads_a_long_token_as_a_load_reads_it(int run, int token)
    {
        // U2-1, U2-3: object 4's row leads into a run of blanks object 3's row crossed first, then a name of hundreds of KB.
        // Past the run, its windows were sized on a second grid, from the run's end, or kept within eight times what was
        // read since: each stopped short of a load's window, and the name was read again to its end, up to 600 KB more than
        // the row reads alone. They keep a load's windows from the row, as the row alone does.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string('\0', run) + "/" + new string('a', token - 1) + " x " + new string('z', 600_000) + "\n");
        rows[3] = at;
        rows[4] = at;
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var bytes = file.Bytes;

        using var aloneSource = new StrictCountingSource(bytes);
        using var aloneDocument = new PdfReader().Open(aloneSource, ownsSource: false);
        aloneDocument.Reader.ChainIndex!.TryGet(4, out var four).Should().BeTrue();
        var before = aloneSource.BytesRead;
        aloneDocument.Reader.PlaceHeader(4, four, new HeaderReading(long.MaxValue)).Place.Should().Be(HeaderPlace.NotFound);
        var alone = aloneSource.BytesRead - before;

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(3, out var three).Should().BeTrue();
        document.Reader.PlaceHeader(3, three, reading);
        before = source.BytesRead;

        document.Reader.PlaceHeader(4, four, reading).Place.Should().Be(HeaderPlace.NotFound);

        (source.BytesRead - before).Should().BeLessThanOrEqualTo(alone + 64 + 512 + 4_096);
    }

    [Fact]
    public void Probing_rows_past_a_run_into_a_token_cut_where_a_load_window_ends_reads_a_few_times_the_file()
    {
        // U2-2: a thousand rows place their objects at 4,095 blanks before a name of 4,097 bytes, " x " and 70 KB of filler.
        // Past the run, each row read the name again, then the rest of a load's window, 70 KB, and consumed only the name:
        // the probe read 34 times the file. Past a run it skips, a row consumes what it reads.
        const int Rows = 1_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string('\0', 4_095) + "/" + new string('a', 4_096) + " x " + new string('z', 70_000) + "\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = at;
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        _ = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThan(10L * bytes.Length);
    }

    [Fact]
    public void Placing_a_row_whose_string_holds_a_run_crossed_reads_no_more_than_the_row_alone()
    {
        // T2-2: object 6's row leads into 70,000 blanks, then a string of 400 KB holding a run of blanks object 5's row
        // crossed first. The window that lexed the string stopped where the run starts, and the next read the string again
        // from its start: 400 KB more than the row read alone. A window that lexes reads on through a run.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("1" + new string(' ', 69_999) + "(" + new string('a', 430_000) + new string('\0', 200) + new string('a', 300_000) + ") ");
        rows[6] = at;
        rows[5] = at + 70_000 + 1 + 430_000;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var bytes = file.Bytes;

        using var aloneSource = new StrictCountingSource(bytes);
        using var aloneDocument = new PdfReader().Open(aloneSource, ownsSource: false);
        aloneDocument.Reader.ChainIndex!.TryGet(6, out var six).Should().BeTrue();
        var before = aloneSource.BytesRead;
        aloneDocument.Reader.PlaceHeader(6, six, new HeaderReading(long.MaxValue)).Place.Should().Be(HeaderPlace.NotFound);
        var alone = aloneSource.BytesRead - before;

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var reading = new HeaderReading(long.MaxValue);
        document.Reader.ChainIndex!.TryGet(5, out var five).Should().BeTrue();
        document.Reader.PlaceHeader(5, five, reading);
        before = source.BytesRead;

        document.Reader.PlaceHeader(6, six, reading).Place.Should().Be(HeaderPlace.NotFound);

        (source.BytesRead - before).Should().BeLessThanOrEqualTo(alone);
    }

    [Theory]
    [InlineData(8_192, "")]
    [InlineData(65_536, "")]
    [InlineData(65_536, "x")]
    public void Placing_a_row_whose_header_of_another_object_ends_a_load_s_window_reads_no_further(int edge, string after)
    {
        // T2-3: object 8's row holds "6 0 obj", its obj ending where a load's window does. A load takes the header as it is,
        // and, of another object, reads no further there; the row read it again in the rest of the next window, 458 KB past
        // what the load read. It decides as the load, object 6's header at the row, even an "objx" past the window.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("6 0" + new string(' ', edge - 6) + "obj" + after + "\n(eight)\nendobj\n%" + new string('c', 600_000) + "\n");
        rows[8] = at;
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(8, out var entry).Should().BeTrue();
        var before = source.BytesRead;

        var placement = document.Reader.PlaceHeader(8, entry, new HeaderReading(long.MaxValue));

        placement.Place.Should().Be(HeaderPlace.NotFound);
        placement.NumberAtOffset.Should().Be(6);
        (source.BytesRead - before).Should().BeLessThanOrEqualTo(edge + (2 * PdfFileReader.NearbySearchRadius));
    }

    [Theory]
    [InlineData(8_192, "", true)]
    [InlineData(8_192, "x", false)]
    [InlineData(65_536, "x", false)]
    public void Placing_a_row_whose_own_header_ends_a_load_s_window_reads_on_past_it_as_a_load_does(int edge, string after, bool placed)
    {
        // R-loadedge-any-number: object 6's row holds "6 0 obj", its obj ending where a load's window does. Only a header of
        // another object is taken as it is there: a load of object 6 finds its own number, reads on in a larger window, and
        // takes no "objx" for a header. The row decides as the load: object 6 at the row where the keyword ends, no header
        // where it runs on.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("6 0" + new string(' ', edge - 6) + "obj" + after + "\n(six)\nendobj\n");
        rows[6] = at;
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.Reader.ChainIndex!.TryGet(6, out var entry).Should().BeTrue();

        var placement = document.Reader.PlaceHeader(6, entry, new HeaderReading(long.MaxValue));

        placement.Place.Should().Be(placed ? HeaderPlace.AtOffset : HeaderPlace.NotFound);
        (document.Reader.ReadWhereChainPlaces(6, entry) is not null).Should().Be(placed);
    }

    [Theory]
    [InlineData(8_192, "")]
    [InlineData(8_192, "x")]
    [InlineData(65_536, "x")]
    public void Placing_a_row_whose_blanks_lead_to_a_header_of_another_object_ending_a_load_s_window_reads_no_further(int edge, string after)
    {
        // R-cross-cap-off: object 8's row holds blanks, then "6 0 obj", its obj ending where a load's window does. A load
        // crosses the blanks in that window, takes the header as it is and reads no further there; the windows that cross the
        // blanks grow eightfold, and one that ran past the load's edge read more than the load, and an "objx" there as no
        // header. Each ends where the load's does: the row decides as the load, object 6's header, from what the load reads.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(new string(' ', edge - 7) + "6 0 obj" + after + "\n(eight)\nendobj\n%" + new string('c', 100_000) + "\n");
        rows[8] = at;
        file.Table(9, rows, "/Size 9 /Root 1 0 R");
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(8, out var entry).Should().BeTrue();
        var before = source.BytesRead;

        var placement = document.Reader.PlaceHeader(8, entry, new HeaderReading(long.MaxValue));

        placement.Place.Should().Be(HeaderPlace.NotFound);
        placement.NumberAtOffset.Should().Be(6);
        (source.BytesRead - before).Should().BeLessThanOrEqualTo(edge + (2 * PdfFileReader.NearbySearchRadius));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(300)]
    [InlineData(400)]
    [InlineData(500)]
    public void Placing_a_row_whose_header_runs_past_its_lead_s_window_reads_again_at_most_half_of_each_window_short_of_a_load_s(int lead)
    {
        // R-reread-2x-off: object 3's row holds a lead of blanks, crossed in its first 64 bytes and the next 512, then a
        // number written with a thousand leading zeros, which the edge of those 512 bytes cuts. Each window after reads it
        // again from its start, and grows from the last to twice what it reads again at least, while it is one of the small
        // ones and ends short of the window a load reads first; past them, it is the rest of that window. A window grown
        // only from the 64-byte step under what the crossing lexed read up to 476 bytes again, in 512, to gain 36.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var row = file.Position;
        rows[3] = row;
        file.Raw(new string(' ', lead) + new string('0', 1000) + "3 0 obj null endobj\n%" + new string('c', 10_000) + "\n");
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        using var source = new WindowLoggingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(3, out var entry).Should().BeTrue();
        source.Windows.Clear();

        document.Reader.PlaceHeader(3, entry, new HeaderReading(long.MaxValue)).Place.Should().Be(HeaderPlace.AtOffset);

        var loadEnd = row + PdfFileReader.InitialObjectWindow;
        source.Windows.Should().Contain(window => window.Offset == row + lead, "the number is read again from its start");

        for (var index = 1; index < source.Windows.Count; index++)
        {
            var (offset, length) = source.Windows[index];
            var again = source.Windows[index - 1].Offset + source.Windows[index - 1].Length - offset;

            if (again > 0 && offset + length != loadEnd)
            {
                ((long)length).Should().BeGreaterThanOrEqualTo(2 * again, "the window at {0} reads {1} bytes again", offset - row, again);
            }
        }
    }

    [Fact]
    public void Placing_a_row_whose_header_s_tokens_lie_apart_reads_no_more_than_its_load()
    {
        // Object 4's row holds "4", a thousand blanks, a generation of 5,000 zeros, then "obj". The row's windows of 64 and
        // 512 bytes stop in the blanks; the next, which would stop 3,520 bytes short of the 8 KB a load reads, less than its
        // own 4,096, is the rest of that window, as a load reads none between, and decides the header: the row reads what
        // its load reads. A window of 4,096 bytes cut the zeros, and the next read them again from their start, 3,671 bytes
        // more than the load (mutant R-cap-min).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("4" + new string(' ', 1_000) + new string('0', 5_000) + " obj\n(four)\nendobj\n%" + new string('c', 20_000) + "\n");
        rows[4] = at;
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        var bytes = file.Bytes;

        using var aloneSource = new StrictCountingSource(bytes);
        using var aloneDocument = new PdfReader().Open(aloneSource, ownsSource: false);
        var before = aloneSource.BytesRead;
        aloneDocument.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfString>();
        var load = aloneSource.BytesRead - before;
        aloneDocument.WasRepaired.Should().BeFalse();

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.ChainIndex!.TryGet(4, out var four).Should().BeTrue();
        before = source.BytesRead;

        var placement = document.Reader.PlaceHeader(4, four, new HeaderReading(long.MaxValue));

        placement.Place.Should().Be(HeaderPlace.AtOffset);
        placement.Position.Should().Be(at);
        (source.BytesRead - before).Should().BeLessThanOrEqualTo(load);
    }

    [Fact]
    public void Validating_a_file_cut_short_under_a_row_reads_no_header_there()
    {
        // N3-01: another process cuts the file at object 3's row after the document opened. Settling's window there gave
        // nothing, and slicing it from its first token, which an empty window lacks, threw out of the validator; a load of
        // object 3 reads the end of the data there.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var cut = file.Position;
        rows[3] = file.Object(3, "(three)");
        file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var source = new CutShortSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: true);
        source.CutAt((int)cut);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding =>
            finding.RuleId == PdfValidationRuleId.XRefEntryBroken && finding.Location.Object == new PdfObjectId(3));
        document.GetObject(new PdfObjectId(3)).Should().Be(PdfNull.Instance);
    }

    [Fact]
    public void Probing_the_entries_consumes_no_more_than_twice_the_file_past_the_first_bytes_of_each_header()
    {
        // Two hundred rows place their objects in two comments of 100 KB, past which no header lies, each row in the other
        // comment than the row before: each row reads its comment to its end, taking what it consumes past the first 64
        // bytes from twice the file's length, and reading a few times that at most; once that is spent, the probe says the
        // entries it had not decided were not checked (#175).
        const int Rows = 200;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var first = file.Position;
        file.Raw("%" + new string('c', 100 * 1024) + "\nx\n");
        var second = file.Position;
        file.Raw("%" + new string('c', 100 * 1024) + "\nx\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = (number % 2 == 0 ? first : second) + number;
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThanOrEqualTo(
            (Rows * (64L + (2 * PdfFileReader.NearbySearchRadius))) + (10L * 2 * bytes.Length));
        probe.Broken.Should().NotBeEmpty("the rows decided before the reading was spent lead nowhere");
        probe.NotChecked.Should().ContainSingle().Which.Message.Should().Be(string.Create(
            CultureInfo.InvariantCulture,
            $"The validator stopped reading object headers where entries place them once it had read twice the file's length of them, past the first bytes of each: the entries of {Rows - probe.Broken.Total} objects it had not decided by then, the first object {3 + probe.Broken.Total}'s, were not checked."));
    }

    [Fact]
    public void Probing_rows_that_lead_into_one_run_of_blanks_crosses_it_once()
    {
        // As in a document whose block of 3 MB a fault zeroed, eighty rows place their objects in one run of 2 MB of null
        // bytes, which are white space, past which no header lies. A load from any of them reads the run to its end; the probe
        // crosses it once, and each row after the first reads on from its end: every entry is decided, and leads nowhere.
        const int Rows = 80;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var run = file.Position;
        file.Raw(new string('\0', 2 * 1024 * 1024) + "x\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = run + (number * 1000);
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThan(bytes.Length + (Rows * (64L + (2 * PdfFileReader.NearbySearchRadius))));
        probe.Broken.Should().HaveCount(Rows);
        probe.NotChecked.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Probing_rows_that_lead_into_one_run_of_blanks_crosses_it_once_whatever_their_order(bool descending)
    {
        // Forty rows place their objects 20,000 bytes apart in one run of 1 MB of null bytes, past which no header lies. Taken
        // in the order of their numbers, the rows' offsets went up or down: going down, each row crossed again the part of
        // the run the row before had crossed, and paid for it, and the probe said 34 entries were not checked. A crossing
        // that meets the run remembered joins it, and reads on from its end (#175).
        const int Rows = 40;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var run = file.Position;
        file.Raw(new string('\0', 1024 * 1024) + "x\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = run + ((descending ? Rows + 2 - number : number - 3) * 20_000L);
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThan(bytes.Length + (Rows * (64L + (2 * PdfFileReader.NearbySearchRadius))));
        probe.Broken.Should().HaveCount(Rows);
        probe.NotChecked.Should().BeEmpty();
    }

    [Fact]
    public void Validating_reads_no_more_than_a_few_times_the_file_however_many_rows_lead_into_one_run_of_blanks()
    {
        // Forty rows place their objects a byte apart at the start of a run of blanks longer than the object guard, of a
        // document opened to throw on a limit. A load of any of them would throw there, and rebuild nothing; settling read
        // each to the guard and went on, 1.6 MB a row, then at most twice the file's length before it rebuilt the index
        // (batch 13). Settling and the probe each cross the run once, and the rows inside it read on from its end (#175):
        // settling rebuilds nothing, as a load would not, and the probe says each entry was not checked.
        const int Rows = 40;
        const int Guard = 1024 * 1024;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = file.Position + number;
        }

        file.Raw(new string(' ', Guard + 4096) + "\n");
        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = Guard } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var report = new PdfValidator().Validate(document);

        (source.BytesRead - opened).Should().BeLessThan(3L * bytes.Length);
        document.WasRepaired.Should().BeFalse();
        report.Findings.Should().HaveCount(Rows).And.OnlyContain(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart);
    }

    [Fact]
    public void Probing_rows_that_lead_into_several_blocks_of_blanks_crosses_each_once()
    {
        // Review of #175's fixes (M4-01): forty rows lead into a block of 512 KB of null bytes, forty more into a second one
        // of 256 KB. Only the longest run crossed was remembered: each row into the shorter block crossed it again, and the
        // probe said 36 entries were not checked. Several runs are remembered, each crossed once.
        const int Rows = 40;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var number = 3;

        foreach (var (length, after) in new[] { (512 * 1024, "x\n"), (256 * 1024, "y\n") })
        {
            var block = file.Position;
            file.Raw(new string('\0', length) + after);

            for (var row = 0; row < Rows; row++, number++)
            {
                rows[number] = block + (row * (length / Rows));
            }
        }

        file.Table(number, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {number} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        // Each block crossed once, a window past its end at most; each row, a first window at its offset and one past the
        // block, and the search near it.
        (source.BytesRead - settled).Should().BeLessThan(bytes.Length + (2 * 64 * 1024) + (2 * Rows * (128L + (2 * PdfFileReader.NearbySearchRadius))));
        probe.Broken.Should().HaveCount(2 * Rows);
        probe.NotChecked.Should().BeEmpty();
    }

    [Fact]
    public void Probing_rows_inside_a_run_of_blanks_longer_than_the_object_guard_joins_what_each_crossed()
    {
        // M5-02: four hundred rows, a kilobyte apart, inside one run of 1 MB of null bytes, under an object guard of 200 KB.
        // Each row's crossing stops at its guard, short of the run's end; the next row's meets it, and joins it. Remembered
        // apart, each crossing was read again, the allowance was spent, and 338 entries were said not checked.
        const int Rows = 400;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var run = file.Position;
        file.Raw(new string('\0', 1024 * 1024) + "x\n");

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = run + ((number - 3) * 1000L);
        }

        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 200_000 } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        probe.NotChecked.Should().HaveCount(Rows).And.OnlyContain(finding => finding.Message.Contains("MaxObjectLength", StringComparison.Ordinal));
        (source.BytesRead - settled).Should().BeLessThan(bytes.Length + (Rows * (64L + (2 * PdfFileReader.NearbySearchRadius))));
    }

    [Fact]
    public void Settling_rows_shifted_into_several_blocks_of_blanks_rebuilds_nothing()
    {
        // M4-01: twenty objects before each of two blocks of null bytes, each row a few bytes into the block after its object,
        // which a load finds near the row. Settling crossed the shorter block again for each row into it, spent what it may
        // read, and rebuilt an index no load rebuilds. Besides the blocks crossed, it reads the file once more, the scan that
        // tells which headers lie inside other objects (#171).
        const int Objects = 20;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var number = 3;

        foreach (var length in new[] { 512 * 1024, 256 * 1024 })
        {
            var first = number;

            for (var count = 0; count < Objects; count++, number++)
            {
                file.Object(number, "null");
            }

            var block = file.Position;
            file.Raw(new string('\0', length));
            file.Object(1000 + number, "null");

            for (var shifted = first; shifted < number; shifted++)
            {
                rows[shifted] = block + 1 + (shifted - first);
            }
        }

        file.Table(number, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {number} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeFalse();
        (source.BytesRead - opened).Should().BeLessThan((2L * bytes.Length) + (2 * 64 * 1024) + (2 * Objects * (128L + (2 * PdfFileReader.NearbySearchRadius) + 64)));
        new PdfValidator().Validate(document).Findings.Should().HaveCount(2 * Objects)
            .And.OnlyContain(finding => finding.RuleId == PdfValidationRuleId.XRefEntryShifted);
    }

    [Fact]
    public void Probing_a_sound_index_allocates_nothing_an_entry_but_its_numbers()
    {
        // M4-02: the probe wrote every entry's offset as a string, a finding or not, 34 bytes an entry; it keeps only the
        // sorted numbers of the entries, four bytes each.
        static long Probing(int padding)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };

            for (var number = 3; number < padding + 3; number++)
            {
                rows[number] = file.Padding(number, 10);
            }

            file.Table(padding + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {padding + 3} /Root 1 0 R"));
            using var document = new PdfReader().Open(file.Bytes);
            document.Reader.SettleIndex();
            return Allocations.Least(() => CrossReferenceProbe.Run(document).Broken.Total, out _);
        }

        var thousand = Probing(1_000);
        var fourThousand = Probing(4_000);

        (fourThousand - thousand).Should().BeLessThanOrEqualTo(3_000 * 4 + 64);
    }

    [Theory]
    [InlineData("outside the file")]
    [InlineData("at object 1's header")]
    public void Probing_millions_of_broken_entries_writes_the_findings_the_report_has_room_for_and_counts_the_rest(string shape)
    {
        // #168: a cross-reference stream of 20 KB whose two million rows place their objects outside the file, or a table
        // whose rows all place theirs where object 1's header is. The probe wrote each entry's finding, and kept it, for a
        // report that keeps 1,000: 223 to 339 bytes held an entry, 445 MB for the stream. It writes the first findings of
        // each kind the report has room for, and counts the rest: what one more entry costs is its number, copied to probe
        // the entries in order.
        const int Room = 1000;
        var (fewAllocated, few) = Probing(1_000_000);
        var (manyAllocated, many) = Probing(2_000_000);

        few.Broken.Total.Should().Be(1_000_000);
        many.Broken.Total.Should().Be(2_000_000);
        many.Broken.Kept.Should().Be(Room);
        many.Broken.Should().HaveCount(Room).And.OnlyContain(finding => finding.Message.StartsWith("The entry of object ", StringComparison.Ordinal));
        ((manyAllocated - fewAllocated) / 1_000_000.0).Should().BeLessThan(5, "one more entry costs its number, four bytes");

        (long Allocated, CrossReferenceProbe Probe) Probing(int entries)
        {
            using var document = new PdfReader().Open(shape == "outside the file" ? EntriesOutsideTheFile(entries) : EntriesAtObjectOne(entries));
            document.Reader.SettleIndex();
            var allocated = Allocations.Least(() => CrossReferenceProbe.Run(document, Room), out var probe);
            return (allocated, probe);
        }
    }

    [Fact]
    public void Probing_millions_of_members_an_object_stream_does_not_list_writes_the_findings_the_report_has_room_for()
    {
        // #168: an object stream that lists one object, where the index places two million: each other member's finding was
        // written and kept, 290 bytes a member, 579 MB in all. The probe writes those the report has room for and counts
        // the rest: what one more member costs is its number, copied, and its place in its stream, gathered to check the
        // stream's members together.
        const int Room = 1000;
        var (fewAllocated, few) = Probing(1_000_000);
        var (manyAllocated, many) = Probing(2_000_000);

        few.Broken.Total.Should().Be(1_000_000 - 2);
        many.Broken.Total.Should().Be(2_000_000 - 2, "every member but object 3, which the stream lists, and the stream itself");
        many.Broken.Kept.Should().Be(Room);
        ((manyAllocated - fewAllocated) / 1_000_000.0).Should().BeLessThan(24, "one more member costs its number and its place");

        static (long Allocated, CrossReferenceProbe Probe) Probing(int entries)
        {
            using var document = new PdfReader().Open(MembersTheHeaderDoesNotList(entries));
            document.Reader.SettleIndex();
            var allocated = Allocations.Least(() => CrossReferenceProbe.Run(document, Room), out var probe);
            return (allocated, probe);
        }
    }

    [Fact]
    public void Walking_a_node_of_millions_of_invalid_kids_writes_the_findings_the_report_has_room_for_and_counts_the_rest()
    {
        // #168: a node whose /Kids is two million numbers, each a kid that is neither a page nor a node. The walk wrote each
        // kid's finding, 800 bytes, and kept it, 340 bytes, for a report that keeps 1,000: seven million kids held 2.4 GB.
        // It writes the first findings the report has room for, and counts the rest: once the node is read, walking its
        // kids costs what walking any tree does, whatever their number.
        const int Room = 1000;
        var (fewAllocated, few) = Walking(1_000_000);
        var (manyAllocated, many) = Walking(2_000_000);

        few.InvalidKids.Total.Should().Be(1_000_000);
        many.InvalidKids.Total.Should().Be(2_000_000);
        many.InvalidKids.Kept.Should().Be(Room);
        many.PageCount.Should().Be(2_000_000, "each invalid kid takes a page's place, counted whether its finding is written or not");
        manyAllocated.Should().BeLessThan(2 * 1024 * 1024, "the findings the report has room for, and the walk's own frame");
        (manyAllocated - fewAllocated).Should().BeLessThan(128 * 1024, "a million kids more cost nothing written");

        static (long Allocated, PageTreeWalk Walk) Walking(int kids)
        {
            using var document = new PdfReader().Open(Kids(kids));
            document.GetObject(new PdfObjectId(2));
            var allocated = Allocations.Least(() => PageTreeWalk.Run(document, Room), out var walk);
            return (allocated, walk);
        }
    }

    [Fact]
    public void Walking_pages_written_in_their_node_s_array_writes_no_path_nor_finding_past_the_report_s_room()
    {
        // #168: a node listing two hundred thousand pages written in its array, each with neither a media box nor resources:
        // three findings a page, each written, its path, /Kids[12], written whether or not a finding named it, 3.2 KB a
        // page. The walk writes a kid's path for a finding only, and the findings the report has room for.
        const int Room = 1000;
        var (fewAllocated, few) = Walking(100_000);
        var (manyAllocated, many) = Walking(200_000);

        few.MediaBoxFaults.Total.Should().Be(100_000);
        many.InvalidKids.Total.Should().Be(200_000);
        many.MediaBoxFaults.Total.Should().Be(200_000);
        many.ResourcesMissing.Total.Should().Be(200_000);
        many.MediaBoxFaults.Kept.Should().Be(Room);
        many.MediaBoxFaults.First().Message.Should().Be(
            "The page object under /Kids[0] of page tree node 2 has no /MediaBox, and no page tree node above it gives one: the page's size is unknown.");
        ((manyAllocated - fewAllocated) / 100_000.0).Should().BeLessThan(4, "one more page costs no string");

        static (long Allocated, PageTreeWalk Walk) Walking(int kids)
        {
            using var document = new PdfReader().Open(KidsWrittenInTheArray(kids));
            document.GetObject(new PdfObjectId(2));
            var allocated = Allocations.Least(() => PageTreeWalk.Run(document, Room), out var walk);
            return (allocated, walk);
        }
    }

    [Fact]
    public void Walking_objects_that_refer_to_nothing_describes_those_the_report_has_room_for_and_reads_no_other_again()
    {
        // #168: fifty thousand objects, each referring to an object the file lacks and holding a name with a null character.
        // The graph read each object again to describe where its first fault lies, and wrote its finding, 1.5 KB an object
        // past what walking it costs. It describes those the report has room for, and counts the others: one more object
        // costs its own walk, which parses it, the reader's cache holding fewer.
        const int Room = 1000;
        var (fewAllocated, few) = Walking(25_000);
        var (manyAllocated, many) = Walking(50_000);

        few.MissingReferences.Total.Should().Be(25_000);
        many.MissingReferences.Total.Should().Be(50_000);
        many.NullCharacterNames.Total.Should().Be(50_000);
        many.MissingReferences.Kept.Should().Be(Room);
        many.NullCharacterNames.Kept.Should().Be(Room);
        ((manyAllocated - fewAllocated) / 25_000.0).Should().BeLessThan(800, "one more object costs its walk, not its description");

        static (long Allocated, ObjectGraph Graph) Walking(int objects)
        {
            using var document = new PdfReader().Open(ObjectsHolding(objects));
            var pages = PageTreeWalk.Run(document);
            var allocated = Allocations.Least(() => ObjectGraph.Run(document, pages, Room), out var graph);
            return (allocated, graph);
        }
    }

    [Fact]
    public void Validating_a_file_of_845_bytes_indexing_millions_of_broken_entries_holds_no_finding_past_the_report_s_room()
    {
        // #164's cross-reference stream of one-byte rows, under the default limits: 845 bytes that decode to 256 MB of rows,
        // of which the index holds the 8,388,605 its guard allows, every one past object 3 placing its object nowhere. The
        // probe wrote and kept each entry's finding: 5.5 GB allocated, 3.3 GB held, for a report of 1,000. Once the index is
        // settled — what opening and settling hold, 640 MB, is the index's, which the guard bounds —, validating costs the
        // probe's copy of the entries' numbers and little else. Its time is not held here: the probe places the header of
        // each of the 8,388,605 entries, some 2.5 to 3 s alone and 5 to 6 s under coverage, the thread's own work, which
        // grows several times over when the suite's heavier classes run beside it. What the test holds — the findings the
        // report keeps and counts, and what the thread allocates — does not change with what runs beside it.
        var file = OneByteRows(256 * 1024 * 1024, out _);
        file.Length.Should().BeLessThan(1024);
        using var document = new PdfReader().Open(file);
        document.Reader.SettleIndex();

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var report = new PdfValidator().Validate(document);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        report.Findings.Should().HaveCount(PdfValidatorOptions.Default.FindingCapacity);
        report.ErrorCount.Should().Be(8_388_603);
        report.SuppressedCount.Should().Be(report.ErrorCount + report.WarningCount + report.InformationCount - 1000);
        allocated.Should().BeLessThan((4L * report.ErrorCount) + (4 * 1024 * 1024), "the numbers of the entries, copied once, and the findings kept");
    }

    [Fact]
    public void Judging_the_size_of_sections_past_the_report_s_room_formats_no_message()
    {
        // #168: a chain of sections, each giving /Size 99 where 3 is right. The rule formatted each section's message, some
        // 470 bytes, then reported it to a report that had no room for it. It asks for room first, and counts a finding the
        // report cannot keep without writing it: what one more section costs is the highest number it and the older ones use.
        var (fewAllocated, few) = Judging(250);
        var (manyAllocated, many) = Judging(1000);

        few.WarningCount.Should().Be(250);
        many.WarningCount.Should().Be(1000);
        many.Findings.Should().BeEmpty();
        many.SuppressedCount.Should().Be(1000);
        manyAllocated.Should().BeLessThan(16 * 1024, "the highest number of each section, and no message");
        ((manyAllocated - fewAllocated) / 750.0).Should().BeLessThan(8, "one more section costs an int, not a message");

        static (long Allocated, PdfValidationReport Report) Judging(int sections)
        {
            using var document = new PdfReader().Open(SectionsGivingAWrongSize(sections).File);
            var rule = new SizeWrongRule();

            // A context of no room each measure, the probe the rule reads made outside it.
            var allocated = Allocations.Least(
                () =>
                {
                    var context = new ValidationContext(document, capacity: 0);
                    _ = context.Probe;
                    return context;
                },
                context =>
                {
                    rule.Check(context);
                    return 0;
                },
                out var context,
                out _);
            return (allocated, context.ToReport(ValidationProfile.Structural));
        }
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("0.", 2)]
    public void Judging_the_values_of_a_trailer_names_one_only_for_a_finding_the_report_has_room_for(string element, int findings)
    {
        // #168: a cross-reference stream whose /Index gives thousands of subsections of no rows, each element sound, or a real
        // with no fractional part, a finding each, which a report of no room counts. The rule named each element, "element 9
        // of its /Index", some 80 bytes, before judging it: it names one for a finding the report has room for alone.
        var (fewAllocated, few) = Judging(1000);
        var (manyAllocated, many) = Judging(4000);

        few.WarningCount.Should().Be(findings * 1000);
        many.WarningCount.Should().Be(findings * 4000);
        many.Findings.Should().BeEmpty();
        ((manyAllocated - fewAllocated) / 6000.0).Should().BeLessThan(1, "one more element costs no name");

        (long Allocated, PdfValidationReport Report) Judging(int pairs)
        {
            using var document = new PdfReader().Open(EmptySubsections(pairs, element));
            var rule = new TrailerValueWrongRule();
            var allocated = Allocations.Least(
                () => new ValidationContext(document, capacity: 0),
                context =>
                {
                    rule.Check(context);
                    return 0;
                },
                out var context,
                out _);
            return (allocated, context.ToReport(ValidationProfile.Structural));
        }
    }

    [Fact]
    public void Probing_rows_whose_header_runs_through_a_run_of_blanks_already_crossed_reads_on_from_its_end()
    {
        // Object 4's header holds 1 MB of blanks between its generation and obj. Row 3 places its object inside them, and
        // crosses them; a thousand rows place theirs at the header, whose reading reads on from the end of the run once it
        // has lexed the generation: no row reads the blanks again, and every row is checked. Each read them again, lexing
        // them, and the rows past twice the file's length were said not checked (#175).
        const int Rows = 1000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var header = file.Position;
        file.Raw("4 0" + new string(' ', 1024 * 1024) + "obj\n(four)\nendobj\n");
        rows[3] = header + 10;

        for (var number = 5; number < Rows + 5; number++)
        {
            rows[number] = header;
        }

        file.Table(Rows + 5, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 5} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        var settled = source.BytesRead;

        var probe = CrossReferenceProbe.Run(document);

        (source.BytesRead - settled).Should().BeLessThan((Rows * (64L + (2 * PdfFileReader.NearbySearchRadius))) + (20L * bytes.Length));
        probe.NotChecked.Should().BeEmpty();
    }

    [Fact]
    public void Tables_a_rebuild_takes_among_one_table_s_rows_read_its_rows_a_bounded_number_of_times()
    {
        // A stream with no length holds a table of 100,000 rows, a thousand of them followed by a comment "% xref 0 n", and the
        // file's one trailer: the scan takes each comment's keyword for a table, in data whose length it cannot confirm, and
        // each table shared the rows past it and the trailer, lexing them again — 11 seconds for 2 MB. A table the scan found
        // is read up to the newer one read before it at most (#815): the file is read about four times, by the scan and the
        // newest table, whose window grows until it holds the trailer.
        const int Keywords = 1000;
        const int Rows = 100_000;
        var text = new StringBuilder(RevisionFile.Objects.Insert(0, "%PDF-1.4\n"));
        text.Append("4 0 obj\n<< >>\nstream\nxref\n0 ").Append(Rows).Append('\n');

        for (var row = 0; row < Rows; row++)
        {
            text.Append("0000000000 65535 f \n");

            if (row < Keywords)
            {
                text.Append(CultureInfo.InvariantCulture, $"% xref 0 {Rows - row - 1}\n");
            }
        }

        text.Append("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n999999999\n%%EOF\n");
        var file = Encoding.Latin1.GetBytes(text.ToString());
        using var source = new StrictCountingSource(file);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.WasRepaired.Should().BeTrue();
        document.Reader.ScannedTables.Should().HaveCount(Keywords + 1);
        document.Reader.FreeingIncomplete.Should().BeTrue("the tables cut short by the newer ones do not read whole");
        source.BytesRead.Should().BeLessThan(5L * file.Length);
    }

    [Fact]
    public void Settling_rows_that_lead_into_one_long_comment_reads_no_more_than_twice_the_file_of_them_before_it_rebuilds()
    {
        // Forty rows place their objects a byte apart at the start of one comment longer than the object guard, of a
        // document opened to throw on a limit: a load of any of them would throw there, and rebuild nothing, and settling
        // reads each to the guard. What it consumes past the first bytes of each is twice the file's length at most, past
        // which it rebuilds the index in one pass, whose sweep ahead to the table's xref keyword reads the comment once more
        // (#815): without that bound it read the file 62 times (#175).
        const int Rows = 40;
        const int Guard = 1024 * 1024;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        for (var number = 3; number < Rows + 3; number++)
        {
            rows[number] = file.Position + number;
        }

        file.Raw("%" + new string('c', Guard + 4096) + "\n");
        file.Table(Rows + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Rows + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxObjectLength = Guard } };
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        document.Reader.SettleIndex();

        document.WasRepaired.Should().BeTrue();
        (source.BytesRead - opened).Should().BeLessThan(7L * bytes.Length);
    }

    [Fact]
    public void Validating_rows_that_all_lead_into_one_long_comment_reads_the_first_bytes_of_each_once_its_fill_is_read()
    {
        // Twenty thousand rows place their objects at one comment of 8,000 bytes: the first window and the one a load starts
        // with were read free of the probe's allowance, 9 KB a row, and the file was read hundreds of times. What a header's
        // reading consumes is taken from twice the file's length, past the first 64 bytes; once that is spent, each row
        // reads those 64 bytes, and its entry is said not checked (#175).
        const int Count = 20_000;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw("%" + new string('c', 8000) + "\n9 0 obj null endobj\n");

        for (var number = 3; number < Count + 3; number++)
        {
            rows[number] = at;
        }

        file.Table(Count + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {Count + 3} /Root 1 0 R"));
        var bytes = file.Bytes;
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var opened = source.BytesRead;

        var report = new PdfValidator().Validate(document);

        // The first bytes of each row; before the allowance is spent, a few times what the rows read consumed, twice the
        // file's length in all; and the rebuild settling sets off, once over the file.
        (source.BytesRead - opened).Should().BeLessThan((Count * 64L) + (20L * bytes.Length));
        report.Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart)
            .Which.Message.Should().EndWith(" were not checked.");
        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.XRefEntryBroken);
    }

    [Theory]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, " << /A [1 2 3] >>", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.ScanOfRunawayString, " << /A [1 2 3] >>", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.Table, " << /A [1 2 3] >>", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.Table, " 5", "5")]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, " 5", "5")]
    [InlineData(CommentHeadersPlacedBy.Table, " 12 0", "12")]
    [InlineData(CommentHeadersPlacedBy.Table, " 12 0 R", "12 0 R")]
    [InlineData(CommentHeadersPlacedBy.Table, " /Name", "/Name")]
    [InlineData(CommentHeadersPlacedBy.Table, " true", "true")]
    [InlineData(CommentHeadersPlacedBy.TableWithDecoys, " << /A [1 2 3] >>", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.Table, " << /A [1 2 3] >>", "<<dictionary of 1>>", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, " << /A [1 2 3] >>", "<<dictionary of 1>>", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.ScanOfRunawayString, " << /A [1 2 3] >>", "<<dictionary of 1>>", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.Table, "", "null")]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, "", "null")]
    [InlineData(CommentHeadersPlacedBy.Table, " << /A [1 2 3]", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.ScanOfRunawayString, " << /A [1 2 3]", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.Table, " [1 2 3", "[array of 3]")]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, " [1 2 3", "[array of 3]")]
    [InlineData(CommentHeadersPlacedBy.Table, " (abc", "\"abc\\n% \"")]
    [InlineData(CommentHeadersPlacedBy.ScanOfRunawayString, " (abc", "\"abc\\n% \"")]
    [InlineData(CommentHeadersPlacedBy.Table, "", "null", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.ScanOfStreamData, " (abc", "\"abc\\n% \"", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.Table, " << /A [1 2 3]", "<<dictionary of 1>>", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.Table, " [1 2 3", "[array of 3]", Spaces70)]
    [InlineData(CommentHeadersPlacedBy.Table, " (abc", "\"abc\\n% \"", CommentLine)]
    [InlineData(CommentHeadersPlacedBy.Table, " << /A [1 2 3]", "<<dictionary of 1>>", CommentLine)]
    [InlineData(CommentHeadersPlacedBy.TableByteEarly, " << /A [1 2 3] >>", "<<dictionary of 1>>")]
    [InlineData(CommentHeadersPlacedBy.TableByteEarly, " 5", "5")]
    [InlineData(CommentHeadersPlacedBy.TableByteEarly, " (abc", "\"abc\\n%\"")]
    public void Objects_whose_headers_a_run_of_comment_lines_holds_are_read_without_reading_the_lines_after_each(
        CommentHeadersPlacedBy shape, string body, string read, string gap = " ")
    {
        // Lines "% N 0 obj ..." whose headers the index places: each object's load read every line after it for what follows
        // its value, its window grown eight times over, and opening, which loads every object a rebuild places, or
        // validating, which loads every object, took time in the square of the lines. A whole value is kept as read where
        // the window holds the next line's header, however much white space parts its tokens, and a row past the value that
        // starts no header does not keep it from counting (#362); or where more rows than the bound lie past it, a byte
        // early on the next lines' headers. A value left open — missing, a dictionary, an array or a string that runs on —
        // whose window holds more rows than the bound, however much white space or comment parts their headers' tokens,
        // ends at the first of them (#387).
        const int Lines = 1_000;

        var small = ReadHeaderLines(shape, body, read, gap, Lines);
        var large = ReadHeaderLines(shape, body, read, gap, 4 * Lines);

        large.Should().BeLessThan(
            8 * small, "four times the lines must cost about four times the bytes read ({0:N0} for {1:N0})", small, Lines);

        static long ReadHeaderLines(CommentHeadersPlacedBy shape, string body, string read, string gap, int lines)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };

            file.Raw(shape switch
            {
                CommentHeadersPlacedBy.ScanOfStreamData => "5 0 obj << /Length 5 >> stream\nabcde\nendobj\n",
                CommentHeadersPlacedBy.ScanOfRunawayString => "4 0 obj (abc endobj\n",
                _ => string.Empty,
            });

            for (var k = 0; k < lines; k++)
            {
                file.Raw("% ");
                rows[100 + k] = file.Position - (shape == CommentHeadersPlacedBy.TableByteEarly ? 1 : 0);
                var line = string.Create(CultureInfo.InvariantCulture, $"{100 + k}{gap}0{gap}obj{body}");

                if (shape == CommentHeadersPlacedBy.TableWithDecoys)
                {
                    // An integer no other follows, in a comment past the value: the first row past its end starts no header.
                    rows[100 + lines + k] = file.Position + line.Length + " % ".Length;
                    line += " % 7 x";
                }

                file.Raw(line + "\n");
            }

            file.Raw(shape == CommentHeadersPlacedBy.ScanOfRunawayString
                ? ") endobj\n"
                : "6 0 obj << /Length 3 >> stream\nabc\nendstream\nendobj\n");
            rows[7] = file.Object(7, "(seven)");
            var scanned = shape is CommentHeadersPlacedBy.ScanOfStreamData or CommentHeadersPlacedBy.ScanOfRunawayString;

            if (scanned)
            {
                file.Raw("trailer\n<< /Root 1 0 R >>\n%%EOF\n");
            }
            else
            {
                var size = 100 + (2 * lines);
                file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R"));
            }

            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);

            if (shape is CommentHeadersPlacedBy.Table or CommentHeadersPlacedBy.TableByteEarly)
            {
                _ = new PdfValidator().Validate(document);
            }
            else if (shape == CommentHeadersPlacedBy.TableWithDecoys)
            {
                for (var k = 0; k < lines; k++)
                {
                    _ = document.GetObject(new PdfObjectId(100 + k));
                }
            }

            document.WasRepaired.Should().Be(scanned);

            // Objects the window a load starts with does not hold to the end of the lines, which it cuts.
            foreach (var number in new[] { 100, 100 + (lines / 4) })
            {
                document.GetObject(new PdfObjectId(number)).ToString().Should().Be(read);
            }

            document.GetObject(new PdfObjectId(7)).AsText().Should().Be("seven");
            return source.BytesRead;
        }
    }

    [Fact]
    public void Rows_of_the_chain_a_rebuild_did_not_take_still_bound_a_reading_that_starts_at_one_of_them()
    {
        // Lines "% S 0 obj (" whose headers a cross-reference stream places, each S the object stream that holds an object of
        // its own, and a stale row for the catalog, so that opening rebuilds: the rebuilt index takes none of the headers the
        // comments hold. Validating reads each object stream where the chain places it: a value left open there that counted
        // only the rebuilt index's rows toward the bound would read every line after it, in time in the square of the lines
        // (#449, #387).
        const int Lines = 1_000;

        var small = Validate(Lines);
        var large = Validate(4 * Lines);

        large.Should().BeLessThan(8 * small, "four times the lines must cost about four times the bytes read ({0:N0} for {1:N0})", small, Lines);

        static long Validate(int lines)
        {
            var file = new HandWrittenFile();
            _ = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)> { [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0) };

            for (var k = 0; k < lines; k++)
            {
                file.Raw("% ");
                rows[10 + k] = (1, file.Position, 0);
                file.Raw(string.Create(CultureInfo.InvariantCulture, $"{10 + k} 0 obj (\n"));
                rows[10 + lines + k] = (2, 10 + k, 0);
            }

            rows[1] = (1, rows[10 + (lines / 2)].Field2, 0);
            file.CrossReferenceStream(10 + (2 * lines), 10 + (2 * lines) + 1, rows, "/Root 1 0 R");
            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);
            _ = new PdfValidator().Validate(document);

            document.WasRepaired.Should().BeTrue();
            return source.BytesRead;
        }
    }

    [Theory]
    [InlineData("one comment line")]
    [InlineData("a comment line each, then obj")]
    [InlineData("a comment line each, then 0 obj")]
    public void Headers_whose_tokens_a_run_of_placed_rows_parts_are_read_without_reading_the_run_for_each(string shape)
    {
        // Rows that each place a header whose tokens a comment parts from the next ones, "10 0 %11 0 %12 0 % ... obj" on one
        // line, or on a line each: each row's load read the run of comments after it for the obj that would end its header,
        // its window grown eight times over, and reading every object took time in the square of the rows. A header whose
        // tokens more rows than the bound part is none there (#387).
        const int Headers = 1_000;

        var small = Read(Headers);
        var large = Read(4 * Headers);

        large.Should().BeLessThan(8 * small, "four times the rows must cost about four times the bytes read ({0:N0} for {1:N0})", small, Headers);

        long Read(int headers)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };

            for (var k = 0; k < headers; k++)
            {
                rows[10 + k] = file.Position;
                file.Raw(shape switch
                {
                    "one comment line" => string.Create(CultureInfo.InvariantCulture, $"{10 + k} 0 %"),
                    "a comment line each, then obj" => string.Create(CultureInfo.InvariantCulture, $"{10 + k} 0 %\n"),
                    _ => string.Create(CultureInfo.InvariantCulture, $"{10 + k} %\n"),
                });
            }

            file.Raw((shape == "one comment line" ? "\n" : string.Empty) + (shape.EndsWith("then 0 obj", StringComparison.Ordinal) ? "0 obj" : "obj") + " << >>\nendobj\n");
            file.Table(10 + headers, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {10 + headers} /Root 1 0 R"));
            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);

            for (var k = 0; k < headers; k++)
            {
                _ = document.GetObject(new PdfObjectId(10 + k));
            }

            return source.BytesRead;
        }
    }

    [Theory]
    [InlineData("3 0, comment lines, obj", false)]
    [InlineData("3 0, comment lines, obj", true)]
    [InlineData("comment lines, 3 0 obj", false)]
    [InlineData("comment lines, 3 0 obj", true)]
    [InlineData("white space, 3 0 obj", false)]
    [InlineData("leading zeros, 3 0 obj", false)]
    [InlineData("leading signs, 3 0 obj", false)]
    [InlineData("comment lines past the guard, 3 0 obj", false)]
    [InlineData("comment lines holding rows, 3 0 obj", false)]
    [InlineData("comment lines, a name", false)]
    [InlineData("comment lines, 0 0 obj", false)]
    public void Rows_that_place_many_objects_at_one_long_header_of_another_are_read_without_reading_it_for_each(string shape, bool validate)
    {
        // Rows that place a thousand objects at one header whose tokens, or what comes before its number, run on for lines,
        // which a trailer padded past MaxTrailerLength keeps through the rebuild: each object's load read the header in
        // windows grown until they held its obj, to find it names object 3, and loading or validating every object took time
        // in the square of the file. A header whose number the window holds whole and names another object is not the one
        // asked for, and what loads learn of a header a window cut at a place — its number, the guard's cut, or that no header
        // is there — serves the loads after them (#387).
        var small = Read(250, 200);
        var large = Read(1_000, 800);

        large.Should().BeLessThan(8 * small, "four times the rows and the header's lines must cost about four times the bytes read ({0:N0})", small);

        long Read(int objects, int lines)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            };
            var at = file.Position;
            var run = new StringBuilder();

            for (var k = 0; k < lines; k++)
            {
                if (shape == "comment lines holding rows, 3 0 obj" && k % 3 == 0)
                {
                    // A row past the place on every third line, for an object of its own: more of them part the header than the
                    // bound allows.
                    rows[3 + objects + (k / 3)] = at + run.Length + 2;
                }

                run.Append(shape switch
                {
                    "white space, 3 0 obj" => new string(' ', 251),
                    "leading zeros, 3 0 obj" => new string('0', 251),
                    "leading signs, 3 0 obj" => new string('+', 251),
                    _ => "\n%" + new string('y', 250),
                });
            }

            file.Raw(shape switch
            {
                "3 0, comment lines, obj" => "3 0" + run + "\nobj (three)\nendobj\n",
                "comment lines, a name" => run + "\n/Name null\nendobj\n",
                "comment lines, 0 0 obj" => run + "\n0 0 obj null\nendobj\n",
                "leading zeros, 3 0 obj" or "leading signs, 3 0 obj" => run + "3 0 obj (three)\nendobj\n",
                _ => run + "\n3 0 obj (three)\nendobj\n",
            });

            for (var k = 0; k < objects; k++)
            {
                rows[3 + k] = at;
            }

            var size = 3 + objects + lines;
            file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R /Pad ({new string('p', 70_000)})"));
            var options = shape.Contains("past the guard", StringComparison.Ordinal)
                ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } }
                : null;
            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader(options).Open(source, ownsSource: false);

            if (validate)
            {
                _ = new PdfValidator().Validate(document);
            }
            else
            {
                for (var k = 0; k < objects; k++)
                {
                    _ = document.GetObject(new PdfObjectId(3 + k));
                }
            }

            // The header's own object reads where its row places it: the rows of the other objects at its place part nothing.
            if (shape is not ("comment lines past the guard, 3 0 obj" or "comment lines holding rows, 3 0 obj" or "comment lines, a name" or "comment lines, 0 0 obj"))
            {
                document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");
            }

            return source.BytesRead;
        }
    }

    [Theory]
    [InlineData("9 0, comment lines past the guard, obj")]
    [InlineData("comment lines past the guard, 9 0 obj")]
    [InlineData("9 0, comment lines, obj")]
    [InlineData("comment lines within the guard, 9 0 obj")]
    public void Objects_placed_at_one_header_a_window_cuts_read_alike_whatever_order_they_are_read_in(string shape)
    {
        // Rows place objects 4 to 9 at one header a window's edge cuts, under MaxObjectLength 32 KB, which it runs past or
        // not. What a load learns of that header serves the loads after it, and must answer each as reading the header again
        // would: the objects, and the codes and places reported, are the same whether object 9, whose header it is, is read
        // first or last (#387).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var lines = string.Concat(Enumerable.Repeat("\n%" + new string('y', 250), shape.Contains("past the guard", StringComparison.Ordinal) ? 200 : shape.Contains("within", StringComparison.Ordinal) ? 80 : 40));
        file.Raw(shape.StartsWith("9 0", StringComparison.Ordinal) ? "9 0" + lines + "\nobj (nine)\nendobj\n" : lines + "\n9 0 obj (nine)\nendobj\n");

        for (var number = 4; number <= 9; number++)
        {
            rows[number] = at;
        }

        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } };

        Read([9, 4, 5, 6, 7, 8]).Should().Equal(Read([4, 5, 6, 7, 8, 9]));

        List<string> Read(int[] order)
        {
            using var document = new PdfReader(options).Open(file.Bytes);
            var seen = new List<string>();

            foreach (var number in order)
            {
                seen.Add(string.Create(CultureInfo.InvariantCulture, $"{number}: {document.GetObject(new PdfObjectId(number))}"));
            }

            // A guard reached at one place is reported once, naming the object whose load reached it first.
            seen.AddRange(document.Diagnostics.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Code} at {entry.Position}")));
            return [.. seen.Order(StringComparer.Ordinal)];
        }
    }

    [Theory]
    [InlineData("rows inside it")]
    [InlineData("past the guard")]
    [InlineData("a header past the first window")]
    [InlineData("a name at the guard's window")]
    public void Loads_at_a_place_whose_cut_header_a_load_read_before_read_their_first_window_and_little_more(string shape)
    {
        // Rows place two hundred objects at one header that a run of comment lines precedes, rows inside that run, or the run
        // past MaxObjectLength 32 KB, or 20 KB of it, then the header or a name that rules one out. The first load, of an object
        // the header does not name, reads it as far as its refusal, its guard, the number it gives or what rules a header out;
        // what it learned answers every load after it once its first window is read, which, with the search near the place,
        // is all each reads (#387).
        const int Objects = 200;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        var run = new StringBuilder();

        for (var k = 0; k < (shape.StartsWith("rows", StringComparison.Ordinal) || shape.StartsWith("past", StringComparison.Ordinal) ? 400 : 80); k++)
        {
            if (shape == "rows inside it" && k % 3 == 0)
            {
                rows[3 + Objects + (k / 3)] = at + run.Length + 2;
            }

            run.Append("\n%").Append('y', 250);
        }

        file.Raw(run + (shape == "a name at the guard's window" ? "\n/Name null\nendobj\n" : "\n3 0 obj null\nendobj\n"));

        for (var k = 0; k < Objects; k++)
        {
            rows[3 + k] = at;
        }

        var size = 3 + Objects + 400;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R /Pad ({new string('p', 70_000)})"));
        var options = shape is "past the guard" or "a name at the guard's window"
            ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } }
            : null;
        using var source = new StrictCountingSource(file.Bytes);
        using var document = new PdfReader(options).Open(source, ownsSource: false);
        var opened = source.BytesRead;

        for (var k = 1; k < Objects; k++)
        {
            _ = document.GetObject(new PdfObjectId(3 + k));
        }

        (source.BytesRead - opened).Should().BeLessThan(
            2L * Objects * PdfFileReader.InitialObjectWindow, "each load after the first reads its first window and the search near the place");
    }

    /// <summary>What parts the tokens of a header written with more white space between them than a few bytes.</summary>
    private const string Spaces70 = "                                                                      ";

    /// <summary>What parts the tokens of a header written with a comment line between them.</summary>
    private const string CommentLine = "\n% x\n";

    /// <summary>What places the headers a run of lines holds.</summary>
    public enum CommentHeadersPlacedBy
    {
        /// <summary>A rebuild's scan, in the data of a stream before them that has no <c>endstream</c>.</summary>
        ScanOfStreamData,

        /// <summary>A rebuild's scan, in the span of a string before them that runs on past its <c>endobj</c>.</summary>
        ScanOfRunawayString,

        /// <summary>A table whose rows place each header where the line holds it.</summary>
        Table,

        /// <summary>A table as <see cref="Table"/>, with a row past each value that starts no header.</summary>
        TableWithDecoys,

        /// <summary>A table whose rows each place a header a byte early, on the white space before its number.</summary>
        TableByteEarly,
    }

    [Fact]
    public void A_number_an_object_stream_lists_many_times_is_asked_once_whether_its_later_direct_definition_holds_a_value()
    {
        // Object stream 5 lists object 3 a hundred thousand times; a direct definition of 3 follows it. A rebuild asks whether
        // that definition holds no value at the first listing only, each later one keeping that first place: asked at each,
        // it read the definition again, 64 bytes a listing, six times the file (#438).
        const int Listings = 100_000;
        var header = new StringBuilder();

        for (var i = 0; i < Listings; i++)
        {
            header.Append(CultureInfo.InvariantCulture, $"3 {i} ");
        }

        var data = header.ToString() + new string(' ', Listings) + "(member) ";
        var bytes = Encoding.Latin1.GetBytes(new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n")
            .Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n")
            .Append(CultureInfo.InvariantCulture, $"5 0 obj\n<< /Type /ObjStm /N {Listings} /First {header.Length} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n")
            .Append("3 0 obj (direct) endobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n").ToString());
        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("direct");
        document.WasRepaired.Should().BeTrue();
        source.BytesRead.Should().BeLessThan(4L * bytes.Length);
    }

    [Theory]
    [InlineData(1000, 0)]
    [InlineData(100, 70_000)]
    public void A_chain_of_tables_faulted_among_their_rows_opens_in_time_each_trailer_searched_from_its_table_s_window(int tables, int gap)
    {
        // Classic tables, each holding a row that is no row, each read on past its fault to its trailer and handing its /Prev
        // on to the next, before 4 MB of comment and the newest revision (#324). A thousand trailers lie a few bytes past
        // their table's fault, within the window the table was read through: a search that opened a megabyte of the file for
        // each read a gigabyte, and one that opened a table's window again, 64 MB. A hundred lie 70 KB on, past that window:
        // the search reads on in pieces from 64 KB, where pieces of a megabyte read a hundred megabytes. On a file, the chain
        // opens well within two seconds of the thread's processor time; through a source that counts what it reads, it reads
        // what the same chain of sound tables reads, and less than 16 KB more for each table.
        var (sound, _, _, _) = FaultedTableFiles.Revisions("sound", middles: tables, tail: 4 * 1024 * 1024, gap: gap);
        var (file, _, _, _) = FaultedTableFiles.Revisions("row", middles: tables, tail: 4 * 1024 * 1024, gap: gap);
        var path = Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, file);
            var started = ThreadCpuTime.Used;

            using (var document = new PdfReader().Open(path))
            {
                document.Reader.Structure.Sections.Should().HaveCount(tables + 2);
                (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(2));
            }
        }
        finally
        {
            File.Delete(path);
        }

        using var whole = new StrictCountingSource(sound);
        using (new PdfReader().Open(whole, ownsSource: false))
        {
        }

        using var source = new StrictCountingSource(file);
        using var counted = new PdfReader().Open(source, ownsSource: false);

        counted.Reader.Structure.Sections.Should().HaveCount(tables + 2);
        source.BytesRead.Should().BeLessThan(whole.BytesRead + (tables * 16L * 1024));
    }

    [Fact]
    public void The_search_for_a_faulted_table_s_trailer_past_its_window_reads_pieces_that_grow_from_64_KB()
    {
        // The faulted table's trailer lies past 150 KB of comment, beyond the window the table was read through, and the
        // file runs on 2 MB past it. The search reads on from that window in pieces of 64 KB, then 512 KB, which reach the
        // trailer: no piece of a megabyte is opened for a trailer that near (#324).
        var (file, _, middle, _) = FaultedTableFiles.Revisions("row", gap: 150_000, tail: 2 * 1024 * 1024);
        using var source = new WindowLoggingSource(file);

        using var document = new PdfReader().Open(source, ownsSource: false);

        document.Reader.Structure.Sections.Should().HaveCount(3);
        source.Windows.Where(window => window.Offset > middle).Select(window => window.Length).Should().Contain([64 * 1024, 512 * 1024])
            .And.NotContain(length => length > 512 * 1024);
    }

    [Fact]
    public void Opening_a_chain_of_trailers_that_never_close_reads_a_bounded_amount()
    {
        // Each section's trailer opens an array that never closes, so it runs past the window's edge and on
        // to the end of the file, through every section after it and a megabyte of comment. A cut trailer
        // is read again through a window of its own, which stops at 64 KB: growing the table's window to the
        // end of the file for each of the hundred sections read about 300 MB. MaxTrailerLength cuts the newest
        // trailer, which ends the chain: what lay past the cut, its /Prev among them, is unknown.
        const int Sections = 100;
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var previous = -1;

        for (var section = 0; section < Sections; section++)
        {
            var xref = text.Length;
            text.Append("xref\n0 3\n0000000000 65535 f\r\n")
                .Append(CultureInfo.InvariantCulture, $"{catalog:D10} 00000 n\r\n{pages:D10} 00000 n\r\n")
                .Append("trailer\n<< /Size 3 /Root 1 0 R ")
                .Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Prev {previous} "))
                .Append("/Open [\n");
            previous = xref;
        }

        text.Append('%').Append('x', 1024 * 1024).Append('\n');
        text.Append(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n");
        var bytes = Encoding.ASCII.GetBytes(text.ToString());

        using var source = new StrictCountingSource(bytes);
        using var document = Measure(() => new PdfReader().Open(source, ownsSource: false));

        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Reader.Structure.Sections.Should().ContainSingle().Which.TrailerCutByLimit.Should().BeTrue();
        source.BytesRead.Should().BeLessThan(256L * 1024);
    }

    [Fact]
    public void Opening_a_chain_of_hybrid_sections_whose_streams_never_close_reads_a_bounded_amount()
    {
        // Every section of the chain names, in /XRefStm, a cross-reference stream of its own whose
        // dictionary opens an array that never closes and runs on to the end of the file. The newest is parsed
        // through windows that stop at 64 KB, a bounded read, not one the size of the file; MaxTrailerLength
        // cuts it, which ends the chain, an older section's rows standing for none of what it defines.
        const int Sections = 100;
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        var streams = new long[Sections];
        for (var section = 0; section < Sections; section++)
        {
            streams[section] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{section + 3} 0 obj\n<< /Type /XRef /W [1 4 2] /Open [\n");
        }

        text.Append('%').Append('x', 1024 * 1024).Append('\n');
        var previous = -1;

        for (var section = 0; section < Sections; section++)
        {
            var xref = text.Length;
            text.Append("xref\n0 3\n0000000000 65535 f\r\n")
                .Append(CultureInfo.InvariantCulture, $"{catalog:D10} 00000 n\r\n{pages:D10} 00000 n\r\n")
                .Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 3 /Root 1 0 R /XRefStm {streams[section]} ")
                .Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/Prev {previous} "))
                .Append(">>\n");
            previous = xref;
        }

        text.Append(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n");
        var bytes = Encoding.ASCII.GetBytes(text.ToString());

        using var source = new StrictCountingSource(bytes);
        using var document = Measure(() => new PdfReader().Open(source, ownsSource: false));

        document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Reader.Structure.Sections.Should().HaveCount(2).And.Subject.Last().CutByLimit.Should().BeTrue();
        source.BytesRead.Should().BeLessThan(256L * 1024);
    }

    [Fact]
    public void A_thousand_tables_naming_one_stream_read_it_once()
    {
        // A thousand tables name through /XRefStm, all at one offset, one cross-reference stream of 100,000 rows, 700 KB. It is
        // read once, where the newest names it, and each older table's naming is recorded as naming it again, nothing read for
        // it (#156): the chain reads not a byte more than when the newest alone names it, the older tables giving its offset
        // under a key that names nothing, and allocates beside it the records of the namings, 264 bytes each as measured, where the stream's data ends among them (M04). Read
        // again for each table, the stream would cost 700 MB of reads.
        const int Tables = 1000;
        var every = HybridFiles.TablesNamingOneStream(Tables, rows: 100_000, every: true);
        var newest = HybridFiles.TablesNamingOneStream(Tables, rows: 100_000, every: false);

        var (everyRead, sections) = Read(every);
        var (newestRead, _) = Read(newest);
        var everyAllocated = Allocations.Least(() => Open(every), out _);
        var newestAllocated = Allocations.Least(() => Open(newest), out _);

        sections.Should().HaveCount(2 * Tables);
        sections.Where(section => section.IsHybridStream).Should().ContainSingle().Which.State.Should().Be(XRefSectionState.Read);
        sections.Where(section => section.State == XRefSectionState.NamedAgain).Should().HaveCount(Tables - 1)
            .And.OnlyContain(section => ReferenceEquals(section.ReadAs, sections[1]) && section.NamesNoStream == null);
        everyRead.Should().Be(newestRead, "a naming again reads nothing");
        (everyAllocated - newestAllocated).Should().BeLessThan(
            (Tables - 1) * 280L,
            "a naming again allocates its record, nothing it reads ({0:N0} bytes against {1:N0})",
            everyAllocated,
            newestAllocated);

        static (long Read, IReadOnlyList<XRefSectionRecord> Sections) Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = Measure(() => new PdfReader().Open(source, ownsSource: false));
            document.Diagnostics.Should().BeEmpty();
            return (source.BytesRead, document.Reader.Structure.Sections);
        }

        static int Open(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return document.Reader.Structure.Sections.Count;
        }
    }

    [Fact]
    public void A_thousand_tables_naming_one_stream_through_the_white_space_before_it_read_it_once()
    {
        // The thousand tables name the stream of 100,000 rows each at its own offset, k bytes short of its header for the
        // table k revisions older than the newest, in the 999 spaces before it. The chain knew the stream by the offset that
        // named it, and read it again for each older table: 999 times 700 KB. It knows it by where its header starts, and
        // records each older naming as naming it again (#156): it reads beside the file whose tables all name the header
        // only what each naming's white space takes to cross — windows of 32, 256 and 2,048 bytes at most —, and allocates
        // nothing more.
        const int Tables = 1000;
        var shifted = HybridFiles.TablesNamingOneStream(Tables, rows: 100_000, every: true, spaces: Tables - 1, shifted: true);
        var same = HybridFiles.TablesNamingOneStream(Tables, rows: 100_000, every: true, spaces: Tables - 1);
        shifted.Should().HaveCount(same.Length, "the offsets are written in ten digits in both");

        var (shiftedRead, sections) = Read(shifted);
        var (sameRead, _) = Read(same);
        var shiftedAllocated = Allocations.Least(() => Open(shifted), out _);
        var sameAllocated = Allocations.Least(() => Open(same), out _);

        sections.Where(section => section.IsHybridStream).Should().ContainSingle().Which.State.Should().Be(XRefSectionState.Read);
        sections.Where(section => section.State == XRefSectionState.NamedAgain).Should().HaveCount(Tables - 1)
            .And.OnlyContain(section => ReferenceEquals(section.ReadAs, sections[1]) && section.NamesNoStream == null);
        (shiftedRead - sameRead).Should().BeInRange(
            0,
            (Tables - 1) * (32L + 256 + 2048),
            "each older naming reads its white space, not the stream ({0:N0} bytes against {1:N0})",
            shiftedRead,
            sameRead);
        (shiftedAllocated - sameAllocated).Should().BeLessThan(
            64 * 1024,
            "crossing the white space allocates nothing ({0:N0} bytes against {1:N0})",
            shiftedAllocated,
            sameAllocated);

        static (long Read, IReadOnlyList<XRefSectionRecord> Sections) Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = Measure(() => new PdfReader().Open(source, ownsSource: false));
            document.Diagnostics.Should().BeEmpty();
            return (source.BytesRead, document.Reader.Structure.Sections);
        }

        static int Open(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return document.Reader.Structure.Sections.Count;
        }
    }

    [Theory]
    [InlineData(false, 0, 0)]
    [InlineData(true, 0, 0)]
    [InlineData(true, 3, 0)]
    [InlineData(true, 3, 1)]
    public void A_chain_whose_offsets_name_long_runs_of_white_space_crosses_each_run_once(bool hybrid, int streamShortBy, int objectsBefore)
    {
        // A hundred tables, each named, by startxref or by the /Prev of the table after it, at the start of the 60,000 spaces
        // before its xref keyword — and, in a hybrid file, each naming through /XRefStm a stream of its own, at its header or
        // 3 bytes short of it, inside the token before it, where the search near that offset finds it; or, with an object
        // written before the stream, 3 bytes into that object, whose header the search tries before it finds the stream.
        // Where the chain reaches what an offset names, it crossed the run as far as a trailer's window reaches, then again
        // where it read the section there, and a hybrid table's /Prev a third time: two or three crossings of 84 KB for each
        // run — and, where the search tried two places, the places it tried pushed the /Prev's probe out, and the /Prev's run
        // was crossed again. Each run is crossed once, by its probe alone, which answers each time it is asked of, the
        // /Prev's outlasting its /XRefStm's search, however many places that search tries (#188), and a table's windows open
        // at its keyword, past the run (#295): beside the same file whose offsets name the keywords, a crossing a section at
        // most, and a few bytes more. The newest table's last probe reads the run and the few bytes past it to the end of the
        // file, short of a whole crossing by what a probe past the others reads beyond the run.
        const int Tables = 100;
        const int Run = 60_000;
        const long Crossing = PdfFileReader.XRefProbeLength + 256 + 2048 + 16384 + 65536;
        var padded = Chain(namesTheRun: true);
        var exact = Chain(namesTheRun: false);
        padded.Should().HaveCount(exact.Length, "the offsets are written in ten digits in both");

        var paddedRead = Read(padded);
        var exactRead = Read(exact);

        (paddedRead - exactRead).Should().BeInRange(
            (Tables * Crossing) - (65536 - Run),
            Tables * (Crossing + 4096),
            "each run is crossed once ({0:N0} bytes against {1:N0})",
            paddedRead,
            exactRead);

        byte[] Chain(bool namesTheRun)
        {
            var text = new StringBuilder("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
            var previous = -1L;

            for (var table = 0; table < Tables; table++)
            {
                var stream = -1L;
                var xrefStm = -1L;

                if (hybrid)
                {
                    var before = text.Length;

                    for (var objects = 0; objects < objectsBefore; objects++)
                    {
                        text.Append(CultureInfo.InvariantCulture, $"{200 + (table * objectsBefore) + objects} 0 obj\nnull\nendobj\n");
                    }

                    // One free row for object 0, in seven bytes.
                    stream = text.Length;
                    xrefStm = objectsBefore > 0 ? before + streamShortBy : stream - streamShortBy;
                    text.Append(CultureInfo.InvariantCulture, $"{table + 3} 0 obj\n<< /Type /XRef /Size 3 /Index [0 1] /W [1 4 2] /Length 7 >>\nstream\n")
                        .Append("\0\0\0\0\0\u00ff\u00ff\nendstream\nendobj\n");
                }

                var named = text.Length;
                text.Append(' ', Run);
                var xref = text.Length;
                text.Append("xref\n0 1\n0000000000 65535 f\r\ntrailer\n<< /Size 3 /Root 1 0 R")
                    .Append(previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous:D10}"))
                    .Append(stream < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /XRefStm {xrefStm:D10}"))
                    .Append(" >>\n");
                previous = namesTheRun ? named : xref;
            }

            text.Append(CultureInfo.InvariantCulture, $"startxref\n{previous:D10}\n%%EOF\n");
            return Encoding.Latin1.GetBytes(text.ToString());
        }

        long Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            // Each table is read where it is named; a stream named short of it is found by as many searches as a document
            // allows, the others missing, which the file reads the same whichever way its tables are named.
            var sections = document.Reader.Structure.Sections;
            sections.Should().HaveCount(hybrid ? 2 * Tables : Tables);
            sections.Where(section => section.NamedBy != "/XRefStm").Should().OnlyContain(section => section.State == XRefSectionState.Read);
            sections.Where(section => section.NamedBy == "/XRefStm").Should().OnlyContain(section =>
                section.State == (streamShortBy > 0 ? XRefSectionState.Relocated : XRefSectionState.Read) || section.State == XRefSectionState.NotFound);
            return source.BytesRead;
        }
    }

    [Theory]
    [InlineData(65_530, 0)]
    [InlineData(65_530, 1024 * 1024)]
    [InlineData(60_000, 1024 * 1024)]
    public void A_classic_table_named_past_a_long_run_of_white_space_reads_the_run_once_however_far_its_windows_grow(int run, int past)
    {
        // Startxref names the first of 60,000 or 65,530 spaces before a classic table of four rows and its trailer, the file
        // ending past it or going on through a comment of 1 MB. The probe crosses the run once, as far as a trailer's window
        // and 32 bytes past it. The table's windows open at the keyword, as a stream's at its header, so that a window grown
        // for the rows never reads the run again, however far it grows: the reads that start at the offset are the probe's, and
        // the table is read from its keyword in one window (#295).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>"),
        };
        var named = file.Position;
        file.Raw(new string(' ', run));
        var table = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var comment = past > 0 ? "%" + new string('-', past - 2) + "\n" : string.Empty;
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(file.Bytes).Replace(
            string.Create(CultureInfo.InvariantCulture, $"startxref\n{table}\n"),
            string.Create(CultureInfo.InvariantCulture, $"{comment}startxref\n{named}\n"),
            StringComparison.Ordinal));
        var atNamed = 0L;
        var atKeyword = 0L;
        var source = new ShortCountSource(bytes, (offset, held) =>
        {
            atNamed += offset == named ? held : 0;
            atKeyword += offset == table ? held : 0;
            return held;
        });
        using var document = new PdfReader().Open(source, ownsSource: true);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().ContainSingle().Which.Padding.Should().Be(run);
        atNamed.Should().Be(PdfFileReader.XRefProbeLength + 256 + 2048 + 16384 + 65536 + PdfFileReader.XRefProbeLength, "the probe alone reads at the offset");
        atKeyword.Should().Be(Math.Min(65536, bytes.Length - table), "one window reads the table from its keyword");
    }

    [Theory]
    [InlineData("99999999", false)]
    [InlineData("99999999", true)]
    [InlineData("50000", false)]
    public void A_table_reads_nothing_of_what_its_prev_names_for_an_xrefstm_whose_search_never_comes_there(string xrefStm, bool guard)
    {
        // The newest table, of 40 rows, names through /Prev an older section that 100 KB of comment follow, and through
        // /XRefStm an offset outside the file, or one inside the comment, some 50 KB past the older section: no search runs
        // near the first, and the one near the second comes nowhere near what the /Prev names. Where the older section is no
        // classic table, whether the /Prev keeps its place there was told all the same, reading a window of 64 KB at it —
        // past the guard, where MaxXRefSectionLength cut the newest table's rows, which reads nothing past it (#264). It is
        // told only where the search comes there: beside the same files without the /XRefStm, the table reads no more where
        // its /Prev names a cross-reference stream than where it names a classic table, which needs no look, but for a few
        // bytes the two files' lengths part (#156).
        var limits = guard ? PdfReaderLimits.Default with { MaxXRefSectionLength = 300 } : PdfReaderLimits.Default;
        var namingAStream = Read(Build(" /XRefStm " + xrefStm, table: false)) - Read(Build(string.Empty, table: false));
        var namingATable = Read(Build(" /XRefStm " + xrefStm, table: true)) - Read(Build(string.Empty, table: true));

        namingAStream.Should().BeInRange(
            namingATable - 1024,
            namingATable + 1024,
            "the /XRefStm reads {0:N0} bytes more where the /Prev names a classic table",
            namingATable);

        static byte[] Build(string xrefStm, bool table)
        {
            var file = new HandWrittenFile();
            var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
            var older = table
                ? file.Table(3, new() { [1] = catalog, [2] = pages }, "/Size 3 /Root 1 0 R")
                : file.CrossReferenceStream(9, 10, new() { [1] = (1, catalog, 0), [2] = (1, pages, 0) }, "/Root 1 0 R");
            file.Raw("%" + new string('-', 100 * 1024) + "\n");
            file.Table(40, new() { [1] = catalog, [2] = pages }, string.Create(CultureInfo.InvariantCulture, $"/Size 40 /Root 1 0 R /Prev {older}{xrefStm}"));
            return file.Bytes;
        }

        long Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(source, ownsSource: false);
            return source.BytesRead;
        }
    }

    [Theory]
    [InlineData("a stream 100 KB long that reads")]
    [InlineData("a dictionary the end of the file cuts")]
    public void The_look_at_what_a_prev_names_grows_no_window_for_stream_data_or_the_file_s_end_under_a_raised_trailer_limit(string four)
    {
        // The newest table names object 4 through /Prev, and through /XRefStm a place beside it, whose search comes to object
        // 4 and asks whether the /Prev keeps its place there, reading object 4 as the chain would: a stream that gives a /W
        // and no /Type, which reads, its data of 100 KB filling the first window read at it, or a dictionary a string the
        // file never closes runs to the end of the file. Neither is cut by a window's edge, and both are read in one window:
        // with MaxTrailerLength raised to 1 MB, as many bytes are read as with the default, no larger window read for what
        // a window full of data holds, nor again for the file's end (#156).
        var file = four == "a dictionary the end of the file cuts"
            ? HybridFiles.NamingAnObjectBesideTheStream("<< /Pad (").File
            : HybridFiles.PrevNamingAStreamBesideTheOldestTable(string.Empty, padding: 100_000).File;

        Read(PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 }).Should().Be(Read(PdfReaderLimits.Default));

        long Read(PdfReaderLimits limits)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(source, ownsSource: false);
            return source.BytesRead;
        }
    }

    [Fact]
    public void The_search_near_a_hybrid_table_s_prev_tries_an_object_past_the_stream_its_xrefstm_read_once()
    {
        // The newest table's /XRefStm reads stream 6, which gives no /Prev, and its /Prev falls 7 bytes short of stream 6. The
        // search near that offset tries objects 5 and 10, past stream 6, which declare no cross-reference stream, then passes
        // over stream 11, which may be the table's own, and takes it once every other place was. Only a stream that may be the
        // table's own is put back, and tried again: object 5 is tried once, the probe of its header read once, and dropped
        // (#156).
        var (file, _, stream, own, _) = HybridFiles.PrevFallingShortOfTheStreamBeforeTheTablesOwn("nothing", shortOfOwn: false, streamPrev: "nothing");
        var five = Encoding.Latin1.GetString(file).IndexOf("5 0 obj", (int)stream, StringComparison.Ordinal);
        using var source = new WindowLoggingSource(file);

        using (var document = new PdfReader().Open(source, ownsSource: false))
        {
            document.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(
                section => section.NamedBy == "/Prev" && section.State == XRefSectionState.Relocated && section.Offset == own);
        }

        source.Windows.Count(window => window.Offset == five && window.Length == PdfFileReader.XRefProbeLength).Should().Be(1);
    }

    [Fact]
    public void The_search_near_a_hybrid_table_s_prev_reads_nothing_at_the_header_of_the_stream_its_xrefstm_read_from_inside_its_number()
    {
        // The newest table's /XRefStm names a place 1 byte into stream 13's object number, from which the stream reads as
        // object 3, and its /Prev falls 7 bytes short of the stream's header, which starts 1 byte before where that reading
        // started. The stream gives no /Prev. The header's number runs on into where that reading started: it is the stream
        // the /XRefStm read, told by the dictionary that reading kept, and passed over as that stream is where it gives no
        // /Prev, its header not even probed, rather than taken as a stream before it. No other section lies within reach:
        // the section the /Prev names is missing, as where the /XRefStm names the stream's header itself (#156).
        var (file, stream, newest) = HybridFiles.NamingAStreamOneByteIntoItsNumber();
        using var source = new WindowLoggingSource(file);

        using (var document = new PdfReader().Open(source, ownsSource: false))
        {
            document.Reader.Structure.Sections.Select(section => (section.NamedBy, section.State, section.Kind, section.Offset)).Should().Equal(
                ("startxref", XRefSectionState.Read, XRefSectionKind.Table, newest),
                ("/XRefStm", XRefSectionState.Read, XRefSectionKind.Stream, stream + 1),
                ("/Prev", XRefSectionState.NotFound, XRefSectionKind.Unknown, stream - 7));
            document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.XRefSectionMissing);
        }

        source.Windows.Count(window => window.Offset == stream && window.Length == PdfFileReader.XRefProbeLength).Should().Be(0);
    }

    [Theory]
    [InlineData("/Type /XRef ", null, 1)]
    [InlineData("", null, 2)]
    [InlineData("/Type /XRef ", "/Size", 1)]
    [InlineData("/Type /XRef ", "/W", 1)]
    [InlineData("/Type /XRef ", "/Index", 1)]
    [InlineData("", "/Size", 2)]
    public void The_look_at_what_a_prev_names_reads_a_stream_s_data_only_where_the_data_decides_whether_the_prev_keeps_its_place(
        string type, string? cut, int reads)
    {
        // The newest table names object 4 through /Prev, and through /XRefStm a place beside it, whose search comes to object
        // 4 and asks whether the /Prev keeps its place there: a stream that reads, its data of 100 KB, which gives /Type /XRef
        // or no /Type. A stream of /Type /XRef keeps the /Prev's place whatever its data holds: the look decodes none of it,
        // and the /Prev's own reading, next, reads it once. Where the stream gives only a /W, whether its filters decode
        // anything of its data tells whether it reads as a section there: the look decodes it, and the /Prev's own reading
        // reads it again. Every decoding reads the data whole, from its first byte. So it goes where the stream's /Size, /W
        // or /Index is the reference 9 0 R, which MaxObjectLength cuts, the /Prev's own reading then ending the chain at the
        // guard's section. The look decoded a stream of /Type /XRef beside the cut value, to tell whether its data holds any
        // row, which tells nothing of the place it keeps: the data was read twice (#156, #221, #263).
        var (file, _, four, _) = HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100_000, cut: cut);
        var data = Encoding.Latin1.GetString(file).IndexOf("stream\n", (int)four, StringComparison.Ordinal) + "stream\n".Length;
        var options = cut is null ? null : new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        (string, XRefSectionState)[] sections = cut is null
            ? [("startxref", XRefSectionState.Read), ("/XRefStm", XRefSectionState.NamedAgain), ("/Prev", XRefSectionState.Read), ("/Prev", XRefSectionState.Read)]
            : [("startxref", XRefSectionState.Read), ("/XRefStm", XRefSectionState.NamedAgain), ("/Prev", XRefSectionState.Malformed)];
        using var source = new WindowLoggingSource(file);

        using (var document = new PdfReader(options).Open(source, ownsSource: false))
        {
            document.Reader.Structure.Sections.Select(section => (section.NamedBy, section.State)).Should().Equal(sections);
            document.Reader.Structure.Sections[^1].CutByLimit.Should().Be(cut is not null);
        }

        source.Windows.Count(window => window.Offset == data).Should().Be(reads);
    }

    [Fact]
    public void The_look_at_what_a_prev_names_reads_the_object_there_through_the_windows_the_prev_s_own_reading_opens()
    {
        // The newest table names object 4 through /Prev, and through /XRefStm a place beside it, whose search comes to object
        // 4 and asks whether the /Prev keeps its place there: a stream of no type, whose dictionary holds 70,000 bytes and
        // whose data, 600,000 bytes, runs on past it. MaxTrailerLength raised to 1 MB, the dictionary is read through the
        // windows a trailer's is: 64 KB, which cuts it, then eight times as much, which holds it, the data served from the
        // file. The look opens those windows, past the probe of the white space before object 4, and so do the place's
        // reading by the search, which drops it, and the /Prev's own reading, which looks for its section nearby: each
        // reads object 4 as the others do (#156).
        var (file, oldest, four, stream, _) = HybridFiles.NamingAnObjectBesideTheStream(
            "<< /Pad (" + new string('-', 70_000) + ") /Length 600000 >>\nstream\n" + new string('-', 600_000) + "\nendstream");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 1024 * 1024 } };
        using var source = new WindowLoggingSource(file);

        using (var document = new PdfReader(options).Open(source, ownsSource: false))
        {
            document.Reader.Structure.Sections.Select(section => (section.NamedBy, section.State, section.Offset)).Skip(1).Should().Equal(
                ("/XRefStm", XRefSectionState.Relocated, stream),
                ("/Prev", XRefSectionState.Relocated, oldest));
        }

        const int Grown = 8 * PdfFileReader.XRefWindow;
        source.Windows.Where(window => window.Offset == four).Select(window => window.Length).Should().Equal(
            PdfFileReader.XRefProbeLength, PdfFileReader.XRefWindow, Grown, PdfFileReader.XRefWindow, Grown, PdfFileReader.XRefWindow, Grown);
    }

    [Fact]
    public void A_prev_looping_back_through_the_spaces_before_a_table_it_named_there_is_known_without_a_look()
    {
        // The newest table names the middle one 3 bytes short of it, where the chain reads it; a table between the middle and
        // the oldest is read next, then the oldest, whose /Prev names the middle again at that offset, or at its keyword. The
        // chain has read two other places since it crossed the spaces before the middle, which its last probes now answer:
        // a look at them would cross them again. Either loop is placed where the table starts, known from what the chain
        // read there, without a look at the spaces again: the chain reads not a byte more for the one than for the other
        // (#188).
        var (repeated, _, _, _) = NearbyFiles.ChainNamingTheSpacesBeforeTheMiddle(3, oldestPrev: 3, tablesBetween: 1);
        var (atKeyword, _, _, _) = NearbyFiles.ChainNamingTheSpacesBeforeTheMiddle(3, oldestPrev: 0, tablesBetween: 1);
        repeated.Should().HaveCount(atKeyword.Length);

        Read(repeated).Should().Be(Read(atKeyword), "the place the chain read a section at is known without a look");

        static long Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefChainCycle);
            return source.BytesRead;
        }
    }

    [Fact]
    public void A_section_named_again_where_it_was_found_moved_is_known_without_reading_there_again()
    {
        // The middle table, which the newest names 3 bytes short of it, is found moved; the oldest's /Prev names it again,
        // where it lies or where the newest named it. Either ends the chain in a loop at once, known by the position the
        // chain read the table at, or by the offset it named: the chain reads not a byte more for the one than for the other
        // (#188). The oldest's offset is written in thirteen digits, as long as the /XRefStm it stands for.
        var built = HybridFiles.OldestNaming("0000000000");
        var middle = PdfTemplate.OffsetOf(built, "\nxref\n", 2) + 1;
        var text = Encoding.Latin1.GetString(built)
            .Replace(string.Create(CultureInfo.InvariantCulture, $"/Prev {middle} >>"), string.Create(CultureInfo.InvariantCulture, $"/Prev {middle - 3} >>"), StringComparison.Ordinal);
        var whereItLies = Encoding.Latin1.GetBytes(text.Replace("/XRefStm 0000000000 >>", string.Create(CultureInfo.InvariantCulture, $"/Prev {middle:D13} >>"), StringComparison.Ordinal));
        var whereNamed = Encoding.Latin1.GetBytes(text.Replace("/XRefStm 0000000000 >>", string.Create(CultureInfo.InvariantCulture, $"/Prev {middle - 3:D13} >>"), StringComparison.Ordinal));
        whereItLies.Should().HaveCount(whereNamed.Length);

        Read(whereItLies).Should().Be(Read(whereNamed), "the place the chain read a section at is known without a look");

        static long Read(byte[] file)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader().Open(source, ownsSource: false);
            document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.XRefChainCycle);
            return source.BytesRead;
        }
    }

    [Fact]
    public void A_section_named_in_the_white_space_that_ends_the_file_is_looked_at_in_one_window_each_time()
    {
        // The table's /Prev names the ten spaces that end the file, past its %%EOF. The probe that finds where a section
        // there would start holds them and all the file has there: it is not grown, as a probe the file does not end is, up
        // to a trailer's window, which would read the same ten bytes four times more at each look (#188). The chain looks
        // there to know whether it reached the place and to read the section it finds nothing of, and parses what is there.
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Padding(3);
        var table = file.Position;
        var text = string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 3\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R /Prev PPPPPPPPPP >>\nstartxref\n{table}\n%%EOF\n");
        var spaces = table + text.Length;
        file.Raw(text.Replace("PPPPPPPPPP", spaces.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal) + new string(' ', 10));
        var bytes = file.Bytes;
        var position = bytes.Length - 10;
        using var source = new WindowLoggingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);

        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(PdfDiagnosticCode.XRefSectionMissing);
        source.Windows.Count(window => window.Offset == position).Should().BeLessThanOrEqualTo(3, "each look reads the ten bytes once");
    }

    [Fact]
    public void Four_times_as_many_lost_streams_declaring_numbers_of_their_own_allocate_about_four_times_as_much()
    {
        // A chain of cross-reference streams whose rows cannot be read, each handing its /Prev on and refusing to the older
        // rows four numbers of its own, the ranges kept growing to 4,096 over 1,024 streams (#208). The ranges are merged into
        // arrays the shared pool lends and takes back: what the chain allocates follows what it reads, the streams'
        // dictionaries and the older table's 64 rows a stream, 4.02 times as much for four times the streams, on every run.
        // A list of every range kept, made again for each stream, allocated 14 times as much, 106 MB against 7.6 MB.
        const int Small = 256;
        const int Large = 4 * Small;
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = Large + 2 } };
        var small = LostStreamFiles.OwnNumbers(Small, each: 4, rows: 64 * Small);
        var large = LostStreamFiles.OwnNumbers(Large, each: 4, rows: 64 * Large);

        var smallAllocated = Allocations.Least(() => Open(small), out var smallSections);
        var largeAllocated = Allocations.Least(() => Open(large), out var largeSections);

        smallSections.Should().Be(Small + 2);
        largeSections.Should().Be(Large + 2);
        largeAllocated.Should().BeLessThan(
            smallAllocated * 9 / 2,
            "four times the streams must allocate about four times as much ({0:N0} bytes for {1:N0}, {2:N0} for {3:N0})",
            smallAllocated,
            Small,
            largeAllocated,
            Large);

        int Open(byte[] file)
        {
            using var document = new PdfReader(options).Open(file);
            document.Reader.ChainIndex!.TryGet(3, out _).Should().BeTrue("no stream declares object 3");
            return document.Reader.Structure.Sections.Count;
        }
    }

    [Fact]
    public void A_refusal_gives_back_the_arrays_it_merges_ranges_in()
    {
        // A lost stream declares 4,096 one-row subsections apart, and its /Prev names a table of 16 rows; the same file with
        // the stream's /Prev renamed names no older section, and refuses nothing (#208). Opened again and again, the first
        // allocates beyond the second the numbering it reads, 16 bytes a subsection, and the older table it reaches: 66.8 KB.
        // The arrays the ranges are merged in come from the shared pool and go back to it, each document's once its chain is
        // read: one kept back would cost 64 KB more each opening.
        var refusing = LostStreamFiles.RangesOverOlderRows(apart: true, rows: 16);
        var text = Encoding.Latin1.GetString(refusing);
        var prev = text.IndexOf("/Prev", StringComparison.Ordinal);
        var namingNone = Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, prev), "/Xrev", text.AsSpan(prev + 5)));

        var refusingAllocated = Allocations.Least(() => Open(refusing), out var refusingSections);
        var namingNoneAllocated = Allocations.Least(() => Open(namingNone), out var namingNoneSections);

        refusingSections.Should().Be(3);
        namingNoneSections.Should().Be(2);
        (refusingAllocated - namingNoneAllocated).Should().BeLessThan(
            96 * 1024,
            "a refusal allocates the numbering it reads, and gives back what it rents ({0:N0} bytes against {1:N0})",
            refusingAllocated,
            namingNoneAllocated);

        static int Open(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return document.Reader.Structure.Sections.Count;
        }
    }

    [Fact]
    public void A_refusal_merged_with_ranges_refused_before_gives_back_the_array_they_were_kept_in()
    {
        // A lost stream declares 40 subsections, every other number from 10, every other one of them of one row and the
        // rest of none; its /Prev names an older lost stream that declares 16 one-row subsections apart from 100, and
        // the older stream's /Prev names the table of 16 rows (#208). The shared pool lends arrays by sizes, 16, 32, 64
        // and up, and lends a thread first the array of a size that thread gave back last. The newer stream's 20 ranges
        // are kept in an array of 32, its numbering read into one of 64; the older stream's 16 are merged with them
        // into an array of 64 as well, and the array of 32 goes back to the pool once they are merged. So the array of
        // 32 this thread gives back before the file is opened keeps the newer stream's ranges, and is lent again once
        // the file is read: kept back at the merge, it would be lost to the pool, which would lend another. The bytes
        // allocated do not tell this apart: where the pool already keeps other arrays of 32, from what the process did
        // before, it lends one of those without allocating. A collection of the oldest generation under memory pressure
        // may empty what the pool keeps for each thread: an opening one falls in is done again.
        var file = LostStreamFiles.Chain(2, rows: 16, objects: [], s => s == 0 ? Newer() : Older());
        var pool = ArrayPool<(long First, long End)>.Shared;
        var lent = pool.Rent(20);
        pool.Return(lent);
        pool.Rent(20).Should().BeSameAs(lent, "the pool lends a thread first the array of a size it gave back last");
        pool.Return(lent);

        var again = lent;
        var sections = 0;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var collections = GC.CollectionCount(2);
            lent = pool.Rent(20);
            pool.Return(lent);
            sections = Open(file);
            again = pool.Rent(20);
            pool.Return(again);

            if (GC.CollectionCount(2) == collections)
            {
                break;
            }
        }

        sections.Should().Be(4);
        again.Should().BeSameAs(
            lent,
            "the array the newer stream's ranges were kept in goes back to the pool once the older stream's are merged with them");

        static IEnumerable<(long First, long Count)> Newer() =>
            Enumerable.Range(0, 40).Select(i => (10L + (2L * i), i % 2 == 0 ? 1L : 0L));

        static IEnumerable<(long First, long Count)> Older() => Enumerable.Range(0, 16).Select(i => (100L + (2L * i), 1L));

        static int Open(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return document.Reader.Structure.Sections.Count;
        }
    }

    [Fact]
    public async Task Survives_a_string_longer_than_the_largest_window()
    {
        // A string that never closes runs to the end of every window, so each attempt asks for a larger
        // one; only the 16 MB bound ends that. The load runs on its own task so that a missing bound fails
        // the test instead of hanging the run.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "(" + new string('x', 17 * 1024 * 1024))
            .BuildClassic(rootNumber: 1);

        using var source = new StrictCountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        var cancellation = TestContext.Current.CancellationToken;
        var load = Task.Run(() => document.GetObject(new PdfObjectId(5)), cancellation);

        var first = await Task.WhenAny(load, Task.Delay(Budget, cancellation));
        first.Should().BeSameAs(load, "the window stops growing at 16 MB");

        // The string the guard's edge leaves open is none the file wrote, and is dropped (#420).
        (await load).Should().BeSameAs(PdfNull.Instance);
        document.Reader.IsCutAtLimit(5).Should().BeTrue();
        source.BytesRead.Should().BeLessThan(24L * 1024 * 1024);
    }

    [Fact]
    public void Decodes_a_run_length_stream_no_further_than_the_bound()
    {
        // 2.3 million pairs that each decode to 128 bytes: 294 MB out of 4.6 MB in, past the 256 MB any
        // stream may decode to. RunLength had no bound at all.
        const int Pairs = 2_300_000;
        var data = new byte[(Pairs * 2) + 1];
        for (var pair = 0; pair < Pairs; pair++)
        {
            data[2 * pair] = 0x81;
            data[(2 * pair) + 1] = (byte)'A';
        }

        data[^1] = 0x80;
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.RunLengthDecode);
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(data));
        var diagnostics = new PdfDiagnostics();

        var decoded = Measure(() => stream.Decode(diagnostics));

        decoded.Length.Should().Be(256 * 1024 * 1024);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Code.Should().Be(PdfDiagnosticCode.LimitDecodedStream);
        report.Message.Should().Be(
            "The /RunLengthDecode data decodes to more than 256 MB; decoding stopped there. " +
            "Raise PdfReaderLimits.MaxDecodedStreamLength to read past it.");
    }

    [Theory]
    [InlineData("/Predictor 2 /BitsPerComponent 16 /Colors 1 /Columns 2", "01000005", "01000105")]
    [InlineData("/Predictor 2 /BitsPerComponent 1 /Colors 1 /Columns 8", "C0FF", "80AA")]
    [InlineData("/Predictor 12 /Colors 40 /Columns 1", "{forty}", "{forty undone}")]
    public void A_predictor_whose_parameters_pdf_allows_decodes_to_its_bytes_through_its_document(string parameters, string predicted, string expected)
    {
        // #162's file: data that inflates to 01 00 00 05 under a 16-bit TIFF predictor came back unchanged, as did any other
        // width than a byte's, and forty components were read as thirty-two, all with no report. Each decodes to its bytes.
        var forty = Enumerable.Range(1, 40).Select(value => (byte)value).ToArray();
        var data = predicted == "{forty}" ? [0, .. forty, 2, .. Enumerable.Repeat((byte)1, 40)] : Convert.FromHexString(predicted);
        var output = expected == "{forty undone}" ? Convert.ToHexString([.. forty, .. forty.Select(value => (byte)(value + 1))]) : expected;
        var hex = Convert.ToHexString(Compress(data)) + ">";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, $"/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << {parameters} >>]", hex)
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader().Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        Convert.ToHexString(decoded.Span).Should().Be(output);
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Decodes_data_no_flate_reading_can_decode_once_however_many_flate_filters_name_it()
    {
        // A hundred thousand /FlateDecode over two bytes no Flate reading can decode. Each filter handed the next the
        // bytes it could not decode, and each read them again: 424 MB allocated, two seconds, and as many reports as
        // the diagnostics hold. The chain ends at the first, which reports once.
        var chain = new PdfObject[100_000];
        Array.Fill(chain, PdfName.FlateDecode);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray(chain));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(new byte[] { 0xFF, 0xFF }));
        var diagnostics = new PdfDiagnostics();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var decoded = Measure(() => stream.Decode(diagnostics));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(16L * 1024 * 1024);
        decoded.ToArray().Should().Equal(0xFF, 0xFF);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FilterFailed);
    }

    [Fact]
    public void Opens_a_cross_reference_stream_whose_run_length_filters_multiply_its_data_at_a_cost_its_number_of_filters_leaves_alone()
    {
        // #166's file: a cross-reference stream naming /RunLengthDecode again and again over two bytes, each filter
        // multiplying what the one before gave by 64. Each filter was bounded alone: from the fifth on, each filled an
        // array of the bound, 3.3 GB as the 513-byte file opened at the default bound. The filters before the last share
        // one bound, so that once they have decoded it together the rest decode nothing: opening the file allocates a
        // few bounds' worth, the same whether it names sixteen filters or sixty-four.
        const int Bound = 4 * 1024 * 1024;
        var sixteen = Opening(16, out var reports);
        var sixtyFour = Opening(64, out _);

        sixteen.Should().BeLessThan(6L * Bound);
        (sixtyFour - sixteen).Should().BeLessThan(64 * 1024);
        reports.Should().ContainSingle(code => code == PdfDiagnosticCodes.LimitDecodedStream);

        static long Opening(int filters, out string[] reports)
        {
            var file = Encoding.Latin1.GetBytes(
                "%PDF-1.5\n1 0 obj\n<< /Type /XRef /Size 2 /W [1 1 1] /Root 2 0 R /Length 2 /Filter [" +
                string.Concat(Enumerable.Repeat("/RunLengthDecode ", filters)) +
                "] >>\nstream\n\u0081\u0081\nendstream\nendobj\nstartxref\n9\n%%EOF\n");
            var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = Bound } };
            new PdfReader(options).Open(file).Dispose();
            var before = GC.GetAllocatedBytesForCurrentThread();

            using var document = Measure(() => new PdfReader(options).Open(file));

            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            reports = [.. document.Diagnostics.Select(d => d.Code.Value)];
            return allocated;
        }
    }

    [Fact]
    public void Decodes_a_long_chain_of_sound_flate_layers_within_twice_the_bound()
    {
        // Two thousand layers of zlib, each storing the one inside it, around two bytes: a sound stream whose layers
        // grow by a few bytes each, about 22 MB together. Each filter was bounded alone, so that a few hundred kilobytes
        // of file decoded every layer, gigabytes for twenty thousand. The filters before the last share the bound: they
        // stop once they have passed along a megabyte together, and the chain allocates a few bounds' worth, under a
        // guard raised to let every filter run.
        const int Bound = 1024 * 1024;
        var data = "ok"u8.ToArray();

        for (var layer = 0; layer < 2_000; layer++)
        {
            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.NoCompression, leaveOpen: true))
            {
                zlib.Write(data);
            }

            data = compressed.ToArray();
        }

        var chain = new PdfObject[2_000];
        Array.Fill(chain, PdfName.FlateDecode);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray(chain));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(data));
        var guard = new PdfLimitGuard(
            PdfReaderLimits.Default with { MaxDecodedStreamLength = Bound, MaxFilterChainLength = 2_000 }, throwOnLimit: false);
        var diagnostics = new PdfDiagnostics();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var decoded = Measure(() => IO.Filters.PdfFilterPipeline.Decode(stream, diagnostics, guard));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(8L * Bound);
        decoded.Length.Should().Be(0);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
    }

    [Fact]
    public void Decodes_a_stream_naming_a_million_filters_at_the_cost_of_as_many_as_the_guard_lets_run()
    {
        // A million /RunLengthDecode over FF FF, which each decodes to itself: every filter has data to decode, whatever
        // the bound, and each cost about a hundred bytes and a tenth of a microsecond, seconds for an array an object
        // stream holds, and a filter whose data never empties can cost tens of kilobytes. The guard ends the chain after
        // the 64th, and the elements past it are not even read; each of the 64 reports the end-of-data byte its data
        // lacks (#141), a cost the guard bounds too.
        var chain = new PdfObject[1_000_000];
        Array.Fill(chain, PdfName.RunLengthDecode);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray(chain));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(new byte[] { 0xFF, 0xFF }));
        var diagnostics = new PdfDiagnostics();

        // Decoded once, and its time asserted, before the window: what a first assertion sets up is no part of decoding.
        Measure(() => stream.Decode(new PdfDiagnostics()));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var decoded = Measure(() => stream.Decode(diagnostics));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(64 * 1024);
        decoded.ToArray().Should().Equal(0xFF, 0xFF);
        diagnostics.Select(d => d.Code).Should().Equal([.. Enumerable.Repeat(PdfDiagnosticCode.FilterFailed, 64), PdfDiagnosticCode.LimitFilterChain]);
        diagnostics.Take(64).Should().OnlyContain(d => d.Severity == PdfDiagnosticSeverity.Repair);
    }

    [Fact]
    public void Decodes_a_stream_naming_a_million_filters_without_keeping_anything_for_the_names_its_array_holds()
    {
        // A million /Crypt named directly, read under every guard raised as far as it goes: an object stream's member can
        // hold forty million in 256 MB of data. Keeping an entry for each filter cost about 80 bytes a name on every
        // decode, and ran out of memory past two gigabytes; the array holds the names, and a chain keeps nothing more.
        var chain = new PdfObject[1_000_000];
        Array.Fill(chain, PdfName.Crypt);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray(chain));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory("hello"u8.ToArray()));
        var guard = new PdfLimitGuard(PdfReaderLimits.Unbounded, throwOnLimit: false);
        var diagnostics = new PdfDiagnostics();

        // Decoded and told once, and the time asserted, before the window: what a first assertion sets up is no part of
        // decoding. Decoding walks the million names, long enough for a collection another test triggers to fall in the
        // window and have the thread's count take an allocation quantum it never used: each budget holds the least of three
        // measures no collection paused (#253).
        Measure(() => IO.Filters.PdfFilterPipeline.Decode(stream, diagnostics, guard));
        stream.HasImageFilter();

        var decoding = Allocations.Least(
            () => Measure(() => IO.Filters.PdfFilterPipeline.Decode(stream, diagnostics, guard)), out var decoded);
        var telling = Allocations.Least(stream.HasImageFilter, out var image);

        decoding.Should().BeLessThan(4 * 1024);
        telling.Should().BeLessThan(1024);
        image.Should().BeFalse();
        Encoding.ASCII.GetString(decoded.Span).Should().Be("hello");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Decodes_nothing_further_once_a_filter_has_decoded_a_stream_to_nothing()
    {
        // A hundred thousand /LZWDecode over data the first decodes to nothing — a clear code, then the end-of-data code —,
        // read under every guard raised as far as it goes: each filter after it decoded nothing to nothing, and set up a
        // code table of 42 KB to do it, 4 GB in all. Decoding stops at data that is empty.
        var chain = new PdfObject[100_000];
        Array.Fill(chain, PdfName.LZWDecode);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray(chain));
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(new byte[] { 0x80, 0x40, 0x40 }));
        var guard = new PdfLimitGuard(PdfReaderLimits.Unbounded, throwOnLimit: false);
        var diagnostics = new PdfDiagnostics();

        // Decoded once, and its time asserted, before the window: what a first assertion sets up is no part of decoding.
        Measure(() => IO.Filters.PdfFilterPipeline.Decode(stream, diagnostics, guard));
        var before = GC.GetAllocatedBytesForCurrentThread();

        var decoded = Measure(() => IO.Filters.PdfFilterPipeline.Decode(stream, diagnostics, guard));

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(256 * 1024);
        decoded.Length.Should().Be(0);
        diagnostics.Should().BeEmpty();
    }

    /// <summary>
    /// Adds <paramref name="streams"/> streams from object <paramref name="first"/> on, each taking its /Length
    /// from the next, the last from <paramref name="end"/>.
    /// </summary>
    private static void AddLengthChain(TestPdfBuilder builder, int first, int streams, string end)
    {
        for (var number = first; number < first + streams; number++)
        {
            var length = number + 1 < first + streams ? $"{number + 1} 0 R" : end;
            builder.WithObject(number, $"<< /Length {length} >>\nstream\nx\nendstream");
        }
    }

    /// <summary>The text of a dictionary's /Title, or null when the value is no dictionary with a string there.</summary>
    private static string? Title(PdfObject value) =>
        value is PdfDictionary dictionary && dictionary.GetRaw(PdfName.Get("Title")) is PdfString title ? title.ToText() : null;

    /// <summary>
    /// The sound document spread out, object 3's row 700 bytes before its header, inside object 4's string: the document
    /// opens with five entries, and reading 3 rebuilds its index.
    /// </summary>
    private static byte[] RebuiltOnReadingThree() =>
        PdfTemplate.Build(PdfTemplate.Spread.Replace("{row:3}", "{row:3:0:-700}", StringComparison.Ordinal));

    /// <summary>
    /// Writes a file indexed by a cross-reference stream whose catalog names object 6, which object stream 7 holds, with
    /// 2,000 objects written directly in the file, and the row of <paramref name="brokenRow"/> outside the file.
    /// </summary>
    private static byte[] ObjectsAndAMember(int brokenRow)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Test 6 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [6] = (2, 7, 0),
            [7] = (1, file.ObjectStream(7, [(6, "(six)")]), 0),
            [8] = (1, file.Object(8, "<< /Eight 8 >>"), 0),
        };

        for (var number = 10; number < 2010; number++)
        {
            rows[number] = (1, file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Number {number} >>")), 0);
        }

        rows[brokenRow] = (1, 99_999_999, 0);
        file.CrossReferenceStream(2010, 2011, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, each holding one dictionary, that share what their
    /// <c>/Filter</c> and <c>/DecodeParms</c> lead to, as <paramref name="shared"/> describes it: a parameters dictionary of
    /// 100 KB, a chain of 20,000 references to one, <see cref="SharedChains"/>'s 64 filters and parameters, or
    /// <see cref="LengthNests"/>'.
    /// </summary>
    internal static byte[] SharedByObjectStreams(string shared, int streams)
    {
        var packed = new List<PackedStream>();

        // Numbered past the chain's objects.
        for (var k = 0; k < streams; k++)
        {
            packed.Add(new PackedStream(30_000 + (2 * k), "/DecodeParms 3 0 R", [(30_001 + (2 * k), "<< >>")], PackedData.Flate));
        }

        switch (shared)
        {
            case "a parameters dictionary of 100 KB":
                return PackedFile(packed, [(3, "<< /Predictor 1 /Pad [" + new StringBuilder().Insert(0, "0 ", 50_000) + "] >>")]);

            case "a chain of 20,000 references":
                var chain = new List<(int Number, string Body)>();

                for (var link = 3; link < 20_003; link++)
                {
                    chain.Add((link, link + 1 < 20_003 ? string.Create(CultureInfo.InvariantCulture, $"{link + 1} 0 R") : "<< /Predictor 1 >>"));
                }

                return PackedFile(packed, chain);

            case "64 filters and parameters, each a chain":
                return SharedChains(streams, links: 31);

            default:
                return LengthNests(streams);
        }
    }

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, each holding one dictionary, that share <c>/Filter 3 0 R</c> and
    /// <c>/DecodeParms 4 0 R</c>: 64 references each — as many filters as the reader decodes through —, to a chain of
    /// <paramref name="links"/> references ending at <c>/FlateDecode</c>, and to one ending at parameters whose predictor,
    /// colors, bits and columns are chains as long. Decoding reads every one of them for each stream. When
    /// <paramref name="oneStep"/> says so, the streams take <c>/Filter 10 0 R</c> and <c>/DecodeParms 100 0 R</c>, the
    /// chains' first objects, themselves: one step, which reads each of the six chains once. The streams' data is written
    /// as it is: the walk of their dependencies reads none of it.
    /// </summary>
    internal static byte[] SharedChains(int streams, int links, bool oneStep = false)
    {
        var direct = new List<(int Number, string Body)>
        {
            (3, "[" + string.Join(' ', Enumerable.Repeat("10 0 R", 64)) + "]"),
            (4, "[" + string.Join(' ', Enumerable.Repeat("100 0 R", 64)) + "]"),
        };
        var dictionary = oneStep ? "/Filter 10 0 R /DecodeParms 100 0 R" : "/Filter 3 0 R /DecodeParms 4 0 R";

        Chain(10, "/FlateDecode");
        Chain(100, "<< /Predictor 200 0 R /Colors 300 0 R /BitsPerComponent 400 0 R /Columns 500 0 R >>");
        Chain(200, "12");
        Chain(300, "1");
        Chain(400, "8");
        Chain(500, "1");

        var packed = new List<PackedStream>();

        for (var k = 0; k < streams; k++)
        {
            packed.Add(new PackedStream(1000 + (2 * k), dictionary, [(1001 + (2 * k), "<< >>")], PackedData.Plain));
        }

        return PackedFile(packed, direct);

        void Chain(int first, string last)
        {
            for (var link = first; link < first + links; link++)
            {
                direct.Add((link, link + 1 < first + links ? string.Create(CultureInfo.InvariantCulture, $"{link + 1} 0 R") : last));
            }
        }
    }

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, numbered 10, 12 and so on, each holding one dictionary, numbered
    /// after it, and needing one another's through its <c>/DecodeParms</c>, as <paramref name="shape"/> says: a chain, each
    /// needing the next's and the last none; a ring, the last needing the first's; a rho, the last needing the halfway one's;
    /// a star, the first needing every other's — through as many Flate steps, each reading the element at its place, its
    /// data written as it is, which the first step fails on and the reader takes as it is —, and every other needing the
    /// first's. The other streams are Flate-compressed, so that decoding reads their parameters.
    /// </summary>
    internal static byte[] ChainedObjectStreams(string shape, int streams)
    {
        var packed = new List<PackedStream>();

        for (var k = 0; k < streams; k++)
        {
            var needed = shape switch
            {
                "chain" => k + 1 < streams ? k + 1 : -1,
                "ring" => (k + 1) % streams,
                "rho" => k + 1 < streams ? k + 1 : streams / 2,
                "star" => k == 0 ? -1 : 0,
                _ => throw new ArgumentOutOfRangeException(nameof(shape), shape, "No such shape."),
            };

            var dictionary = needed < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {11 + (2 * needed)} 0 R");
            var data = PackedData.Flate;

            if (shape == "star" && k == 0)
            {
                var filters = new StringBuilder("/Filter [");
                var parameters = new StringBuilder("] /DecodeParms [");

                for (var other = 1; other < streams; other++)
                {
                    filters.Append("/FlateDecode ");
                    parameters.Append(CultureInfo.InvariantCulture, $"{11 + (2 * other)} 0 R ");
                }

                dictionary = filters.Append(parameters).Append(']').ToString();
                data = PackedData.Plain;
            }

            packed.Add(new PackedStream(10 + (2 * k), dictionary, [(11 + (2 * k), "<< >>")], data));
        }

        return PackedFile(packed);
    }

    /// <summary>
    /// Gives how many of the <paramref name="streams"/> object streams <see cref="ChainedObjectStreams"/> writes in
    /// <paramref name="shape"/> are circular: none of a chain; of a rho, those from the halfway one to the last; all of a ring
    /// or a star.
    /// </summary>
    internal static int CircularAmongChainedObjectStreams(string shape, int streams) => shape switch
    {
        "chain" => 0,
        "rho" => streams - (streams / 2),
        _ => streams,
    };

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, numbered 20,000, 20,002 and so on, each holding one dictionary,
    /// whose nests a store of nests kept by the stream heading them, as many as the reader caches objects, could not keep
    /// (#181): of <paramref name="shape"/>, nest heads past the cache, met in turn, sharing their tails — each stream takes four Flate steps' parameters from the four heads of one of 20 sets, its own set its number
    /// in turn, each head taking its <c>/Length</c> from the first of four tails of 20 streams —; or nests ending at a
    /// stream another nest parsed — every stream takes eight Flate steps' parameters from eight streams, each heading a nest
    /// of 20, the last of each taking its <c>/Length</c> from stream 9.
    /// </summary>
    internal static byte[] UncachedNests(string shape, int streams)
    {
        var direct = new List<(int Number, string Body)>();
        var packed = new List<PackedStream>();
        var shared = shape.StartsWith("nests ending", StringComparison.Ordinal);

        if (shared)
        {
            var heads = new StringBuilder("[");
            direct.Add((9, "<< /Length 0 >>\nstream\n\nendstream"));

            for (var head = 0; head < 8; head++)
            {
                Nest(1000 + (100 * head), 20, "9 0 R", "/Predictor 1 ");
                heads.Append(CultureInfo.InvariantCulture, $"{1000 + (100 * head)} 0 R ");
            }

            direct.Add((5, "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", 8)) + "]"));
            direct.Add((6, heads.Append(']').ToString()));
        }
        else
        {
            for (var tail = 0; tail < 4; tail++)
            {
                Nest(1000 + (100 * tail), 20, "0", string.Empty);
            }

            for (var head = 0; head < 80; head++)
            {
                direct.Add((5000 + head, string.Create(CultureInfo.InvariantCulture, $"<< /Predictor 1 /Length {1000 + (100 * (head % 4))} 0 R >>\nstream\n\nendstream")));
            }
        }

        for (var k = 0; k < streams; k++)
        {
            var set = 5000 + (4 * (k % 20));
            var entries = shared
                ? "/Filter 5 0 R /DecodeParms 6 0 R"
                : string.Create(CultureInfo.InvariantCulture, $"/Filter [/FlateDecode /FlateDecode /FlateDecode /FlateDecode] /DecodeParms [{set} 0 R {set + 1} 0 R {set + 2} 0 R {set + 3} 0 R]");
            packed.Add(new PackedStream(20_000 + (2 * k), entries, [(20_001 + (2 * k), "<< >>")], PackedData.Plain));
        }

        return PackedFile(packed, direct);

        void Nest(int head, int count, string last, string entries)
        {
            for (var level = 0; level < count; level++)
            {
                var length = level + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{head + level + 1} 0 R") : last;
                direct.Add((head + level, $"<< {(level == 0 ? entries : string.Empty)}/Length {length} >>\nstream\n\nendstream"));
            }
        }
    }

    /// <summary>
    /// A file of object streams numbered 100,000, 100,002 and so on, each holding one object, numbered after it, that share
    /// <c>/Filter 5 0 R</c>, 64 Flate steps, and <c>/DecodeParms 6 0 R</c>, 64 references to the heads of chains of
    /// <paramref name="links"/> members: the first 64 times <paramref name="links"/> streams hold the members, one each,
    /// every member naming the next and the last of each chain an empty dictionary (#277). When
    /// <paramref name="holdersShare"/> says so, the holders are the first of the <paramref name="streams"/> and take the
    /// filters and parameters themselves; otherwise they need nothing, and the <paramref name="streams"/> after them, each
    /// holding an empty dictionary, take them. When <paramref name="inFile"/> says so, the chains' objects are written
    /// directly in the file instead, and no stream holds them; when <paramref name="twice"/> says so as well, each is written
    /// again right after itself, which a rebuild places it at, and the row of 7 leads nowhere. The streams' data is written
    /// as it is: the walk of their dependencies reads none of it.
    /// </summary>
    internal static byte[] MemberChains(int streams, bool holdersShare, int links = 32, bool inFile = false, bool twice = false)
    {
        const int Heads = 64;
        var holders = Heads * links;
        var heads = new StringBuilder("[");

        for (var head = 0; head < Heads; head++)
        {
            heads.Append(CultureInfo.InvariantCulture, $"{ChainMember(head * links)} 0 R ");
        }

        var direct = new List<(int Number, string Body)>
        {
            (5, "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", Heads)) + "]"),
            (6, heads.Append(']').ToString()),
        };
        var packed = new List<PackedStream>();
        var total = holdersShare ? Math.Max(streams, holders) : holders + streams;

        for (var k = 0; k < total; k++)
        {
            var member = k >= holders ? "<< >>"
                : (k % links) + 1 < links ? string.Create(CultureInfo.InvariantCulture, $"{ChainMember(k + 1)} 0 R")
                : "<< >>";

            if (inFile && k < holders)
            {
                direct.Add((ChainMember(k), member));
                continue;
            }

            var shares = holdersShare || k >= holders;
            packed.Add(new PackedStream(ChainMember(k) - 1, shares ? "/Filter 5 0 R /DecodeParms 6 0 R" : string.Empty, [(ChainMember(k), member)], PackedData.Plain));
        }

        return PackedFile(packed, direct, twice ? 7 : 0, twice);

        static int ChainMember(int k) => 100_001 + (2 * k);
    }

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, numbered 20,000, 20,002 and so on, or from past the nests'
    /// numbers, each holding one dictionary, that share <c>/Filter 5 0 R</c>, 64 Flate, or LZW, steps, and
    /// <c>/DecodeParms 6 0 R</c>, 64 references to streams of parameters whose predictor asks for their <c>/Colors</c>,
    /// <c>/BitsPerComponent</c> and <c>/Columns</c>, and for LZW their <c>/EarlyChange</c>, each a stream as well (#201). Each of the 256, or 320, heads a nest of
    /// <paramref name="depth"/> streams by <c>/Length</c>, each taking it from the next, through <paramref name="between"/>
    /// objects written in the file, each naming the next: a stream met on a chain has its <c>/Length</c> followed a level
    /// deeper, which the parse of 62 such streams below one met at the second level takes to the reader's deepest load,
    /// 16,128 streams a walk — ending where the chains do, or, of a deeper nest, cut there. The last of each takes its
    /// <c>/Length</c> as <paramref name="last"/> says: a direct 0; <c>member</c>, 8, which object stream 7 holds; or
    /// <c>stream</c>, 9, a stream written in the file whose own is a direct 0, which the first nest parses (#181). The
    /// streams' data is written as it is: the walk of their dependencies reads none of it.
    /// </summary>
    internal static byte[] LengthNests(int streams, int depth = 62, string last = "0", int between = 0, bool lzw = false)
    {
        const int Steps = 64;
        var direct = new List<(int Number, string Body)>
        {
            (5, "[" + string.Join(' ', Enumerable.Repeat(lzw ? "/LZWDecode" : "/FlateDecode", Steps)) + "]"),
        };
        var packed = new List<PackedStream>();
        var end = last switch
        {
            "member" => "8 0 R",
            "stream" => "9 0 R",
            _ => last,
        };

        if (last == "member")
        {
            packed.Add(new PackedStream(7, string.Empty, [(8, "0")], PackedData.Plain));
        }
        else if (last == "stream")
        {
            direct.Add((9, "<< /Length 0 >>\nstream\n\nendstream"));
        }

        var parameters = new StringBuilder("[");
        var next = 10;

        for (var step = 0; step < Steps; step++)
        {
            var (colors, bits, columns) = (Nest(string.Empty), Nest(string.Empty), Nest(string.Empty));
            var early = lzw ? string.Create(CultureInfo.InvariantCulture, $"/EarlyChange {Nest(string.Empty)} 0 R ") : string.Empty;
            var head = Nest(string.Create(CultureInfo.InvariantCulture, $"/Predictor 10 /Colors {colors} 0 R /BitsPerComponent {bits} 0 R /Columns {columns} 0 R {early}"));
            parameters.Append(CultureInfo.InvariantCulture, $"{head} 0 R ");
        }

        direct.Add((6, parameters.Append(']').ToString()));
        var first = Math.Max(20_000, next + (next & 1));

        for (var k = 0; k < streams; k++)
        {
            packed.Add(new PackedStream(first + (2 * k), "/Filter 5 0 R /DecodeParms 6 0 R", [(first + 1 + (2 * k), "<< >>")], PackedData.Plain));
        }

        return PackedFile(packed, direct);

        // Writes a stream whose dictionary adds `entries`, heading a nest of `depth` streams, each taking its /Length from
        // the next through `between` objects; gives its number.
        int Nest(string entries)
        {
            var head = next;
            next += (depth + 1) * (between + 1);

            for (var level = 0; level <= depth; level++)
            {
                var number = head + (level * (between + 1));
                var length = end;

                if (level < depth)
                {
                    var target = head + ((level + 1) * (between + 1));

                    for (var link = 0; link < between; link++)
                    {
                        direct.Add((number + 1 + link, string.Create(CultureInfo.InvariantCulture, $"{(link + 1 < between ? number + 2 + link : target)} 0 R")));
                    }

                    length = string.Create(CultureInfo.InvariantCulture, $"{(between > 0 ? number + 1 : target)} 0 R");
                }

                direct.Add((number, $"<< {(level == 0 ? entries : string.Empty)}/Length {length} >>\nstream\n\nendstream"));
            }

            return head;
        }
    }

    /// <summary>
    /// A file of <paramref name="streams"/> object streams, numbered from 20,000, or from past the nests' numbers, each
    /// holding one dictionary, whose 64
    /// Flate steps take their parameters from one of <paramref name="sets"/> sets, object stream k from set k modulo
    /// <paramref name="sets"/>, so that the sets are met in turn (#181). Each set holds 64 streams of parameters whose
    /// predictor asks for their <c>/Colors</c>, <c>/BitsPerComponent</c> and <c>/Columns</c>, each a stream as well: 256
    /// heads a set, each taking its <c>/Length</c> from the first of 256 tails of 61 streams by <c>/Length</c>, which every
    /// set shares, the last of each taking a direct 0. The streams' data is written as it is.
    /// </summary>
    internal static byte[] NestHeadsInTurn(int sets, int streams)
    {
        const int Steps = 64;
        const int TailLength = 61;
        var direct = new List<(int Number, string Body)>
        {
            (5, "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", Steps)) + "]"),
        };
        var next = 10;
        var tails = new int[4 * Steps];

        for (var tail = 0; tail < tails.Length; tail++)
        {
            tails[tail] = next;

            for (var level = 0; level < TailLength; level++)
            {
                var length = level + 1 < TailLength ? string.Create(CultureInfo.InvariantCulture, $"{next + 1} 0 R") : "0";
                direct.Add((next++, $"<< /Length {length} >>\nstream\n\nendstream"));
            }
        }

        var parameterSets = new string[sets];

        for (var set = 0; set < sets; set++)
        {
            var parameters = new StringBuilder("[");

            for (var step = 0; step < Steps; step++)
            {
                var (colors, bits, columns, head) = (next, next + 1, next + 2, next + 3);
                next += 4;
                direct.Add((colors, string.Create(CultureInfo.InvariantCulture, $"<< /Length {tails[(4 * step) + 1]} 0 R >>\nstream\n\nendstream")));
                direct.Add((bits, string.Create(CultureInfo.InvariantCulture, $"<< /Length {tails[(4 * step) + 2]} 0 R >>\nstream\n\nendstream")));
                direct.Add((columns, string.Create(CultureInfo.InvariantCulture, $"<< /Length {tails[(4 * step) + 3]} 0 R >>\nstream\n\nendstream")));
                direct.Add((head, string.Create(CultureInfo.InvariantCulture, $"<< /Predictor 10 /Colors {colors} 0 R /BitsPerComponent {bits} 0 R /Columns {columns} 0 R /Length {tails[4 * step]} 0 R >>\nstream\n\nendstream")));
                parameters.Append(CultureInfo.InvariantCulture, $"{head} 0 R ");
            }

            parameterSets[set] = parameters.Append(']').ToString();
        }

        var packed = new List<PackedStream>();
        var first = Math.Max(20_000, next + (next & 1));

        for (var k = 0; k < streams; k++)
        {
            packed.Add(new PackedStream(first + (2 * k), $"/Filter 5 0 R /DecodeParms {parameterSets[k % sets]}", [(first + 1 + (2 * k), "<< >>")], PackedData.Plain));
        }

        return PackedFile(packed, direct);
    }

    /// <summary>
    /// A file where object stream 3 takes its parameters from 6, which object stream 5 holds; 5's <c>/Filter</c> names
    /// <paramref name="elements"/> elements, each the first of a chain of <paramref name="links"/> objects, each held by an
    /// object stream of its own, which needs nothing, and naming the next, the last <c>/FlateDecode</c>; 5's dictionary
    /// carries <paramref name="padding"/> bytes besides, in a string no reader reads, and <paramref name="parameters"/>, when
    /// given, as its <c>/DecodeParms</c>. A walk of 5 is made again for each link, which ends its chain of filters as long as
    /// its holder is not known.
    /// </summary>
    internal static byte[] HiddenHolders(int elements, int links, int padding, string? parameters = null)
    {
        var packed = new List<PackedStream>();
        var filters = new StringBuilder("[");
        var next = 10;

        for (var element = 0; element < elements; element++)
        {
            filters.Append(CultureInfo.InvariantCulture, $"{next + 1} 0 R ");

            for (var link = 0; link < links; link++)
            {
                var body = link + 1 < links ? string.Create(CultureInfo.InvariantCulture, $"{next + 3} 0 R") : "/FlateDecode";
                packed.Add(new PackedStream(next, string.Empty, [(next + 1, body)], PackedData.Flate));
                next += 2;
            }
        }

        var decodeParms = parameters is null ? string.Empty : " /DecodeParms " + parameters;
        packed.Add(new PackedStream(5, $"/Filter {filters.Append(']')} /Pad <{new string('a', padding)}>{decodeParms}", [(6, "<< /Predictor 1 >>")], PackedData.Plain));
        packed.Add(new PackedStream(3, "/DecodeParms 6 0 R", [(4, "<< >>")], PackedData.Flate));
        return PackedFile(packed);
    }

    /// <summary>
    /// A file where object stream 3 takes its parameters from 6, which object stream 5 holds (#315). 5's <c>/Length</c> heads
    /// a nest of <paramref name="levels"/> streams by <c>/Length</c>, 5 the first: each level's <c>/Length</c> is a chain of
    /// <paramref name="links"/> objects, each held by an object stream of its own, which needs nothing, the last naming the
    /// next level's stream, written in the file, and the last level's <c>/Length</c> a direct 0. 5 also takes
    /// <paramref name="steps"/> Flate steps, from 900, whose parameters, from 901, are streams with a predictor of 10, heading
    /// a nest of 62 streams, as their <c>/Colors</c>, <c>/BitsPerComponent</c> and <c>/Columns</c> are; each nest's last
    /// <c>/Length</c> names 7,001, which object stream 7,000 holds. 5's standing waits on each holder in turn.
    /// </summary>
    internal static byte[] HoldersHiddenBehindTheLength(int levels, int links, int steps)
    {
        const int Depth = 62;
        var packed = new List<PackedStream> { new(7000, string.Empty, [(7001, "0")], PackedData.Plain) };
        var direct = new List<(int Number, string Body)>();
        var next = 10_000;
        var parameters = new StringBuilder("[");

        for (var step = 0; step < steps; step++)
        {
            var (colors, bits, columns) = (Nest(string.Empty), Nest(string.Empty), Nest(string.Empty));
            var head = Nest(string.Create(CultureInfo.InvariantCulture, $"/Predictor 10 /Colors {colors} 0 R /BitsPerComponent {bits} 0 R /Columns {columns} 0 R "));
            parameters.Append(CultureInfo.InvariantCulture, $"{head} 0 R ");
        }

        direct.Add((900, "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", steps)) + "]"));
        direct.Add((901, parameters.Append(']').ToString()));

        // The levels' streams after 5, and the chain of holders each level's /Length runs through, from 30,000.
        var levelStreams = new int[levels];
        var chainHeads = new int[levels];
        var holder = 30_000;

        for (var level = 1; level < levels; level++)
        {
            levelStreams[level] = 28_000 + level;
        }

        for (var level = 0; level + 1 < levels; level++)
        {
            chainHeads[level] = holder + 1;

            for (var link = 0; link < links; link++)
            {
                var named = link + 1 < links ? holder + 3 : levelStreams[level + 1];
                packed.Add(new PackedStream(holder, string.Empty, [(holder + 1, string.Create(CultureInfo.InvariantCulture, $"{named} 0 R"))], PackedData.Plain));
                holder += 2;
            }
        }

        for (var level = 1; level < levels; level++)
        {
            var length = level + 1 < levels ? string.Create(CultureInfo.InvariantCulture, $"{chainHeads[level]} 0 R") : "0";
            direct.Add((levelStreams[level], $"<< /Length {length} >>\nstream\n\nendstream"));
        }

        var fiveLength = levels > 1 ? string.Create(CultureInfo.InvariantCulture, $"{chainHeads[0]} 0 R") : null;
        packed.Add(new PackedStream(5, "/Filter 900 0 R /DecodeParms 901 0 R", [(6, "<< /Predictor 1 >>")], PackedData.Plain, Length: fiveLength));
        packed.Add(new PackedStream(3, "/DecodeParms 6 0 R", [(4, "<< >>")], PackedData.Flate));
        return PackedFile(packed, direct);

        // Writes a stream whose dictionary adds `entries`, heading a nest of Depth streams, each taking its /Length from the
        // next, the last from 7,001; gives its number.
        int Nest(string entries)
        {
            var head = next;
            next += Depth + 1;

            for (var level = 0; level <= Depth; level++)
            {
                var length = level < Depth ? string.Create(CultureInfo.InvariantCulture, $"{head + level + 1} 0 R") : "7001 0 R";
                direct.Add((head + level, $"<< {(level == 0 ? entries : string.Empty)}/Length {length} >>\nstream\n\nendstream"));
            }

            return head;
        }
    }

    /// <summary>
    /// A file where object stream 3 takes its parameters from the object X1 holds, and <paramref name="count"/> object
    /// streams X1, X2 and on each take their <c>/Length</c> from the object the next holds, and their <c>/Filter</c> and
    /// <c>/DecodeParms</c> from objects 900 and 901, written in the file: <paramref name="steps"/> Flate steps, each
    /// step's parameters a predictor of 12 whose <c>/Colors</c>, <c>/BitsPerComponent</c> and <c>/Columns</c> are each the
    /// object of a holder of its own, three holders a step, 192 for 64 steps, which need nothing.
    /// </summary>
    /// <param name="count">How many object streams X there are.</param>
    /// <param name="steps">How many Flate steps each X takes.</param>
    /// <param name="first">What X1 holds, which 3 takes its parameters from: 5, or a value that leads elsewhere.</param>
    /// <param name="selfLengthHolders">
    /// Whether each holder takes its <c>/Length</c> from the object it holds, which its decoding then reads while the reader
    /// holds it in its loads: its standing is unlike at its first load.
    /// </param>
    internal static byte[] PendingFanout(int count, int steps = 64, string first = "5", bool selfLengthHolders = false)
    {
        var packed = new List<PackedStream>();
        var parameters = new StringBuilder("[");
        var next = 1000;

        for (var step = 0; step < steps; step++)
        {
            parameters.Append(CultureInfo.InvariantCulture, $"<< /Predictor 12 /Colors {next + 1} 0 R /BitsPerComponent {next + 3} 0 R /Columns {next + 5} 0 R >> ");

            for (var value = 0; value < 3; value++)
            {
                var length = selfLengthHolders ? string.Create(CultureInfo.InvariantCulture, $"{next + 1} 0 R") : null;
                packed.Add(new PackedStream(next, string.Empty, [(next + 1, "1")], PackedData.Flate, Length: length));
                next += 2;
            }
        }

        var firstX = next;

        for (var x = 0; x < count; x++)
        {
            var number = firstX + (2 * x);
            var length = x + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{number + 3} 0 R") : null;
            packed.Add(new PackedStream(number, "/Filter 900 0 R /DecodeParms 901 0 R", [(number + 1, x == 0 ? first : "5")], PackedData.Plain, Length: length));
        }

        packed.Add(new PackedStream(3, string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {firstX + 1} 0 R"), [(4, "<< >>")], PackedData.Flate));
        return PackedFile(packed, [(900, "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", steps)) + "]"), (901, parameters.Append(']').ToString())]);
    }

    /// <summary>
    /// A file where object stream 3 takes its parameters from the object X1 holds, and <paramref name="levels"/> object
    /// streams X1, X2 and on each take their <c>/Length</c> from the object an object stream of their own holds, naming the
    /// object the next X holds, the last X its own length; and <paramref name="steps"/> Flate steps, the step j of Xi taking
    /// its predictor from the object B(i - 1, j) holds, 2, and its <c>/BitsPerComponent</c> from the one B(i, j) holds: one
    /// holder for each step of each level, and of one level before the first, each needing nothing.
    /// </summary>
    internal static byte[] LayeredWaits(int levels, int steps)
    {
        var packed = new List<PackedStream>();
        var filters = "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", steps)) + "]";
        var lengths = 1000 + (2 * (levels + 1) * steps);
        var first = lengths + (2 * levels);

        for (var holder = 0; holder < (levels + 1) * steps; holder++)
        {
            packed.Add(new PackedStream(1000 + (2 * holder), string.Empty, [(1001 + (2 * holder), "2")], PackedData.Flate));
        }

        for (var level = 1; level <= levels; level++)
        {
            var number = first + (2 * level);
            var parameters = new StringBuilder("[");

            for (var step = 0; step < steps; step++)
            {
                parameters.Append(CultureInfo.InvariantCulture, $"<< /Predictor {Holder(level - 1, step)} 0 R /BitsPerComponent {Holder(level, step)} 0 R >> ");
            }

            string? length = null;

            if (level < levels)
            {
                packed.Add(new PackedStream(lengths + (2 * level), string.Empty, [(lengths + (2 * level) + 1, string.Create(CultureInfo.InvariantCulture, $"{number + 3} 0 R"))], PackedData.Flate));
                length = string.Create(CultureInfo.InvariantCulture, $"{lengths + (2 * level) + 1} 0 R");
            }

            packed.Add(new PackedStream(number, $"/Filter {filters} /DecodeParms {parameters.Append(']')}", [(number + 1, "7")], PackedData.Plain, Length: length));
        }

        packed.Add(new PackedStream(3, string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {first + 3} 0 R"), [(4, "<< >>")], PackedData.Flate));
        return PackedFile(packed);

        int Holder(int level, int step) => 1001 + (2 * ((level * steps) + step));
    }

    /// <summary>
    /// A file where <paramref name="count"/> object streams, numbered 10, 12 and so on, each take their parameters from the
    /// object a holder of their own holds, numbered after them, whose <c>/Length</c> is that object: the holder's standing
    /// is unlike at its first load. Each holder takes 64 Flate steps, whose parameters are 64 objects written in the file,
    /// numbered after the holders, each carrying <paramref name="padding"/> bytes in a string no reader reads.
    /// </summary>
    internal static byte[] HoldersUnlikeAtTheirLength(int count, int padding)
    {
        const int Steps = 64;
        var packed = new List<PackedStream>();
        var direct = new List<(int Number, string Body)>();
        var filters = "[" + string.Join(' ', Enumerable.Repeat("/FlateDecode", Steps)) + "]";
        var pad = new string('a', padding);

        for (var k = 0; k < count; k++)
        {
            var holder = 10 + (2 * (count + k));
            var parameters = new StringBuilder("[");

            for (var step = 0; step < Steps; step++)
            {
                var number = 10 + (4 * count) + (Steps * k) + step;
                direct.Add((number, $"<< /Predictor 1 /Pad <{pad}> >>"));
                parameters.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            }

            var length = string.Create(CultureInfo.InvariantCulture, $"{holder + 1} 0 R");
            packed.Add(new PackedStream(holder, $"/Filter {filters} /DecodeParms {parameters.Append(']')}", [(holder + 1, "<< /Predictor 1 >>")], PackedData.Plain, Length: length));
            packed.Add(new PackedStream(10 + (2 * k), string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {holder + 1} 0 R"), [(11 + (2 * k), "<< >>")], PackedData.Flate));
        }

        return PackedFile(packed, direct);
    }

    /// <summary>
    /// A file of <paramref name="count"/> object streams X1, X2 and on, numbered 1,000, 1,002 and so on, each holding one
    /// object and taking its <c>/Length</c> from the object the next holds, the last from its own, and its
    /// <c>/DecodeParms</c> from an array of <paramref name="elements"/> zeros written in its dictionary, or from parameters
    /// holding that array under the key <paramref name="key"/>, in an array of their own when <paramref name="placed"/> says
    /// so, as a chain of filters places each step's.
    /// </summary>
    internal static byte[] WaitingArrays(int count, int elements, string? key = null, bool placed = false)
    {
        var zeros = "[" + new StringBuilder().Insert(0, "0 ", elements) + "]";
        zeros = key is null ? zeros : "<< /Predictor 1 " + key + " " + zeros + " >>";
        zeros = placed ? "[" + zeros + "]" : zeros;
        var packed = new List<PackedStream>();

        for (var x = 0; x < count; x++)
        {
            var number = 1000 + (2 * x);
            var length = string.Create(CultureInfo.InvariantCulture, $"{(x + 1 < count ? number + 3 : number + 1)} 0 R");
            packed.Add(new PackedStream(number, "/DecodeParms " + zeros, [(number + 1, "5")], PackedData.Plain, Length: length));
        }

        return PackedFile(packed);
    }

    /// <summary>
    /// A file where object stream 3 takes its parameters from 6, which object stream 5 holds; 5's <c>/DecodeParms</c> names
    /// <paramref name="nests"/> streams, each heading a nest of <paramref name="levels"/> streams, each taking its
    /// <c>/Length</c> from a chain of <paramref name="links"/> objects, each held by an object stream of its own, which needs
    /// nothing, the last naming the next stream of the nest; the last stream's is 0. The row of object 7 leads nowhere, so
    /// that settling the index rebuilds it.
    /// </summary>
    internal static byte[] HiddenNests(int nests, int levels, int links)
    {
        var packed = new List<PackedStream>();
        var direct = new List<(int Number, string Body)>();
        var heads = new StringBuilder("[");
        var (next, holder) = (100_000, 10);

        for (var nest = 0; nest < nests; nest++)
        {
            var head = next;
            next += levels;
            heads.Append(CultureInfo.InvariantCulture, $"{head} 0 R ");

            for (var level = 0; level < levels; level++)
            {
                var length = "0";

                if (level + 1 < levels)
                {
                    length = string.Create(CultureInfo.InvariantCulture, $"{holder + 1} 0 R");

                    for (var link = 0; link < links; link++)
                    {
                        var body = string.Create(CultureInfo.InvariantCulture, $"{(link + 1 < links ? holder + 3 : head + level + 1)} 0 R");
                        packed.Add(new PackedStream(holder, string.Empty, [(holder + 1, body)], PackedData.Plain));
                        holder += 2;
                    }
                }

                direct.Add((head + level, $"<< {(level == 0 ? "/Predictor 1 " : string.Empty)}/Length {length} >>\nstream\n\nendstream"));
            }
        }

        packed.Add(new PackedStream(5, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", nests))}] /DecodeParms {heads.Append(']')}", [(6, "<< /Predictor 1 >>")], PackedData.Plain));
        packed.Add(new PackedStream(3, "/DecodeParms 6 0 R", [(4, "<< >>")], PackedData.Flate));
        return PackedFile(packed, direct, brokenRow: 7);
    }

    /// <summary>
    /// Writes a file whose index is a cross-reference stream, with the object streams <paramref name="streams"/>
    /// describes and the objects <paramref name="direct"/> gives written directly; objects 1 and 2 are a catalog and
    /// an empty page tree. The row of <paramref name="brokenRow"/>, when there is one, places it at offset 1, where no
    /// object is, so that loading it rebuilds the index. When <paramref name="twice"/> says so, each object
    /// <paramref name="direct"/> gives is written again right after itself, its row placing the first.
    /// </summary>
    private static byte[] PackedFile(IReadOnlyList<PackedStream> streams, IReadOnlyList<(int Number, string Body)>? direct = null, int brokenRow = 0, bool twice = false)
    {
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));

        Write("%PDF-1.5\n");
        var offsets = new Dictionary<int, long>();
        var packed = new Dictionary<int, (int Stream, int Index)>();
        var objects = new List<(int Number, string Body)> { (1, "<< /Type /Catalog /Pages 2 0 R >>"), (2, "<< /Type /Pages /Kids [] /Count 0 >>") };
        objects.AddRange(direct ?? []);

        for (var i = 0; i < objects.Count; i++)
        {
            var (number, body) = objects[i];
            offsets[number] = output.Position;
            Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));

            if (twice && i >= 2)
            {
                Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
            }
        }

        foreach (var stream in streams)
        {
            var header = new StringBuilder();
            var body = new StringBuilder();

            for (var i = 0; i < stream.Members.Count; i++)
            {
                packed[stream.Members[i].Number] = (stream.Number, i);
                header.Append(CultureInfo.InvariantCulture, $"{stream.Members[i].Number} {body.Length} ");
                body.Append(stream.Members[i].Body).Append('\n');
            }

            var text = Encoding.ASCII.GetBytes(header.ToString() + body);
            byte[] data;
            var filter = string.Empty;

            switch (stream.Data)
            {
                case PackedData.Hex:
                    data = Encoding.ASCII.GetBytes(Convert.ToHexString(text) + ">");
                    break;

                case PackedData.Flate:
                    using (var compressed = new MemoryStream())
                    {
                        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
                        {
                            zlib.Write(text);
                            zlib.Write(new byte[stream.Padding].AsSpan());
                        }

                        data = compressed.ToArray();
                    }

                    filter = " /Filter /FlateDecode";
                    break;

                default:
                    data = text;
                    break;
            }

            offsets[stream.Number] = output.Position;
            Write(string.Create(
                CultureInfo.InvariantCulture,
                $"{stream.Number} 0 obj\n<< /Type /ObjStm /N {stream.Members.Count} /First {header.Length} {stream.Dictionary}{filter} /Length {stream.Length ?? data.Length.ToString(CultureInfo.InvariantCulture)} >>\nstream\n"));
            output.Write(data);
            Write("\nendstream\nendobj\n");
        }

        var xrefNumber = Math.Max(Math.Max(offsets.Keys.Max(), packed.Keys.Max()), brokenRow) + 1;
        var xrefOffset = output.Position;
        offsets[xrefNumber] = xrefOffset;
        using var rows = new MemoryStream();

        for (var number = 0; number <= xrefNumber; number++)
        {
            if (number == brokenRow && brokenRow > 0)
            {
                rows.Write([1, 0, 0, 0, 1, 0, 0]);
            }
            else if (offsets.TryGetValue(number, out var offset))
            {
                rows.Write([1, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
            }
            else if (packed.TryGetValue(number, out var entry))
            {
                rows.Write([2, (byte)(entry.Stream >> 24), (byte)(entry.Stream >> 16), (byte)(entry.Stream >> 8), (byte)entry.Stream, (byte)(entry.Index >> 8), (byte)entry.Index]);
            }
            else
            {
                rows.Write([0, 0, 0, 0, 0, 0, 0]);
            }
        }

        Write(string.Create(
            CultureInfo.InvariantCulture,
            $"{xrefNumber} 0 obj\n<< /Type /XRef /Size {xrefNumber + 1} /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n"));
        output.Write(rows.ToArray());
        Write(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return output.ToArray();
    }

    /// <summary>The number of object stream <paramref name="stream"/>.</summary>
    internal static int StreamNumber(int stream) => 3 + stream;

    /// <summary>The number of the object at <paramref name="index"/> of object stream <paramref name="stream"/>.</summary>
    internal static int PackedNumber(int stream, int index, int objectsPerStream = 1) => 1000 + (stream * objectsPerStream) + index;

    /// <summary>Writes an object stream whose header lists object 6 and whose /N claims <paramref name="count"/> objects.</summary>
    private static byte[] Claiming(int count)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {count} /First 4 /Length 8 >>\nstream\n6 0 <<>>\nendstream")), 0),
            [6] = (2, 5, 0),
        };
        file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> streams, objects 3 and on, each one's header inside the data of the one
    /// before, every <c>/Length</c> ending at the one <c>endstream</c> after <paramref name="filler"/> bytes: each length
    /// confirmed, each stream's data the whole stretch from its start to that <c>endstream</c> (#170). With
    /// <paramref name="objectStreams"/>, objects 10 and on, each an object stream of one member, objects 3000 and on, that a
    /// cross-reference stream places. With <paramref name="staleRow"/>, a row places object 999 in the middle of the
    /// filler, where no header starts; <paramref name="headerGap"/> spaces part the generation of each header from its
    /// <c>obj</c>, and <paramref name="lead"/> comes before each header, where the data of the one before starts. Each
    /// stream's row places it <paramref name="rowShift"/> bytes from its header's first byte, and rows place
    /// <paramref name="decoys"/> numbers no object has at the bytes of each lead from its <paramref name="decoyAt"/>th,
    /// objects 10000 and on. The cross-reference stream's dictionary holds <paramref name="entries"/>.
    /// </summary>
    internal static byte[] Overlapping(
        int streams,
        int filler,
        bool objectStreams = false,
        bool staleRow = false,
        int headerGap = 1,
        string lead = "",
        int rowShift = 0,
        int decoys = 0,
        int decoyAt = 0,
        string entries = "/Root 1 0 R")
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var start = file.Position;
        var body = new StringBuilder();
        var lengthAt = new int[streams];
        var dataStart = new int[streams];
        var decoy = 10_000;

        for (var k = 0; k < streams; k++)
        {
            var number = (objectStreams ? 10 : 3) + k;
            var member = string.Create(CultureInfo.InvariantCulture, $"{3000 + k} 0 ");

            for (var d = 0; d < decoys; d++)
            {
                rows[decoy++] = (1, start + body.Length + decoyAt + d, 0);
            }

            body.Append(lead);
            rows[number] = (1, start + body.Length + rowShift, 0);
            body.Append(CultureInfo.InvariantCulture, $"{number} 0{new string(' ', headerGap)}obj\n<< ");

            if (objectStreams)
            {
                body.Append(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {member.Length} ");
            }

            body.Append("/Length ");
            lengthAt[k] = body.Length;
            body.Append("0000000000 >>\nstream\n");
            dataStart[k] = body.Length;

            if (objectStreams)
            {
                body.Append(member);
                rows[3000 + k] = (2, number, 0);
            }
        }

        if (staleRow)
        {
            rows[999] = (1, start + body.Length + (filler / 2), 0);
        }

        body.Append('x', filler);
        var end = body.Length;
        body.Append("\nendstream\nendobj\n");

        for (var k = 0; k < streams; k++)
        {
            var digits = (end - dataStart[k]).ToString("D10", CultureInfo.InvariantCulture);

            for (var d = 0; d < digits.Length; d++)
            {
                body[lengthAt[k] + d] = digits[d];
            }
        }

        file.Raw(body.ToString());
        var index = decoys > 0 ? decoy : objectStreams ? 6000 : 1000;
        file.CrossReferenceStream(index, index + 1, rows, entries);
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> streams, objects 3 and on, each one's header a space past where the data
    /// of the one before starts, each <c>/Length</c> object 999, which holds <paramref name="length"/> followed by a string of
    /// 20,000 spaces, which no reference's generation is: each stream's own <c>endstream</c> follows the first
    /// <paramref name="length"/> bytes of its data.
    /// </summary>
    internal static byte[] OverlappingWithCutLength(int streams, int length)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var start = file.Position;
        var body = new StringBuilder();
        var dataStart = new int[streams];

        for (var k = 0; k < streams; k++)
        {
            body.Append(' ');
            rows[3 + k] = (1, start + body.Length, 0);
            body.Append(CultureInfo.InvariantCulture, $"{3 + k} 0 obj\n<< /Length 999 0 R >>\nstream\n");
            dataStart[k] = body.Length;
        }

        foreach (var at in dataStart)
        {
            body.Append('x', at + length - body.Length).Append("\nendstream");
        }

        body.Append("\nendobj\n");
        file.Raw(body.ToString());
        rows[999] = (1, file.Object(999, length.ToString(CultureInfo.InvariantCulture) + " (" + new string(' ', 20_000) + ")"), 0);
        file.CrossReferenceStream(1000, 1001, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> streams, objects 10 and on, each one's header in a string of the dictionary
    /// of the one before, so that every header lies before the first data start and the index places no object inside any
    /// stream's data; each <c>/Length</c> gives the bytes from its data's start to the one <c>endstream</c> after
    /// <paramref name="filler"/> bytes, less <paramref name="shortBy"/>, or names object 999, which holds
    /// <paramref name="lengthObject"/>. With <paramref name="placedFromEnd"/>, object 9, which the index places, starts that
    /// many bytes before that <c>endstream</c>, inside every stream's data. The trailer holds <paramref name="entries"/> besides.
    /// A direct length is written with <paramref name="lengthDigits"/> digits.
    /// </summary>
    internal static byte[] NestedInStrings(
        int streams, int filler, int shortBy = 0, string? lengthObject = null, int placedFromEnd = 0, string entries = "", int lengthDigits = 10)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var origin = file.Position;
        var text = new StringBuilder();
        var lengthAt = new int[streams];
        var starts = new int[streams];

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 obj<</Length ");
            lengthAt[k] = text.Length;
            text.Append(lengthObject is null ? new string('0', lengthDigits) : "999 0 R").Append(k < streams - 1 ? "/S(" : ">>stream\n");
        }

        starts[^1] = text.Length;

        for (var k = streams - 2; k >= 0; k--)
        {
            text.Append(")>>stream\n");
            starts[k] = text.Length;
        }

        const string Placed = "\n9 0 obj\n[1]\nendobj\n";
        text.Append('z', filler - placedFromEnd);

        if (placedFromEnd > 0)
        {
            rows[9] = origin + text.Length + 1;
            text.Append(Placed).Append('z', placedFromEnd - Placed.Length);
        }

        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 0; lengthObject is null && k < streams; k++)
        {
            var digits = (end - starts[k] - shortBy).ToString("D" + lengthDigits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

            for (var d = 0; d < digits.Length; d++)
            {
                text[lengthAt[k] + d] = digits[d];
            }
        }

        file.Raw(text.ToString());

        if (lengthObject is not null)
        {
            rows[999] = file.Object(999, lengthObject);
        }

        var size = lengthObject is null ? 10 + streams : 1000;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R {entries}"));
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> streams, objects 10 and on, each one's header inside the data of the one
    /// before, every <c>/Length</c> an object written after the one <c>endstream</c> after <paramref name="filler"/> bytes,
    /// up to which it runs, and before each header a shorter definition of the next one's length: each row places its
    /// stream past the end of the file — 9,000,000,000 bytes and on, or <paramref name="rowsAt"/> for every row where one is
    /// given —, so that the first load rebuilds the index, which places each stream at its header, and each length at its
    /// last definition.
    /// </summary>
    internal static byte[] OverlappingRebuilt(int streams, int filler, long? rowsAt = null)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var lengths = 10 + streams;
        var text = new StringBuilder();
        var starts = new int[streams];

        for (var k = 0; k < streams; k++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{lengths + k} 0 obj 9 endobj\n{10 + k} 0 obj\n<</Length {lengths + k} 0 R>>\nstream\n");
            starts[k] = text.Length;
            rows[10 + k] = rowsAt ?? (9_000_000_000L + k);
        }

        text.Append('z', filler);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var k = 0; k < streams; k++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{lengths + k} 0 obj\n{end - starts[k]}\nendobj\n");
        }

        file.Raw(text.ToString());
        file.Table(lengths + streams, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {lengths + streams} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of six streams, objects 3 to 8, each one's data running over all that follows to the one
    /// <c>endstream</c> after <paramref name="filler"/> bytes, then <paramref name="streams"/> streams, from
    /// <paramref name="first"/> on, each one's <c>/Length</c> an object the index places before its header, which gives the
    /// length of an object the index places at the start of its data, its own <c>endstream</c> following it: a later
    /// definition of each length, after that far <c>endstream</c>, which no row places, runs the data up to it. The row of
    /// <paramref name="junk"/> places object 1: loading it rebuilds the index, which keeps the later definitions.
    /// </summary>
    internal static byte[] OverlappingLengthened(int streams, int filler, out int first, out int junk)
    {
        const int Spanning = 6;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        const int SpanningLengths = 3 + Spanning;
        first = SpanningLengths + Spanning;
        var lengths = first + streams;
        var inner = lengths + streams;
        junk = inner + streams;
        var origin = file.Position;
        var text = new StringBuilder();
        var spanningStarts = new int[Spanning];
        var starts = new int[streams];

        for (var t = 0; t < Spanning; t++)
        {
            rows[3 + t] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{3 + t} 0 obj <</Length {SpanningLengths + t} 0 R>> stream\n");
            spanningStarts[t] = text.Length;
        }

        for (var k = 0; k < streams; k++)
        {
            var held = string.Create(CultureInfo.InvariantCulture, $"{inner + k} 0 obj [{k}] endobj");
            rows[lengths + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{lengths + k} 0 obj {held.Length} endobj\n");
            rows[first + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{first + k} 0 obj <</Length {lengths + k} 0 R>> stream\n");
            starts[k] = text.Length;
            rows[inner + k] = origin + text.Length;
            text.Append(held).Append("\nendstream\nendobj\n");
        }

        text.Append('z', filler);
        var end = text.Length;
        text.Append("\nendstream\nendobj\n");

        for (var t = 0; t < Spanning; t++)
        {
            rows[SpanningLengths + t] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{SpanningLengths + t} 0 obj {end - spanningStarts[t]} endobj\n");
        }

        for (var k = 0; k < streams; k++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{lengths + k} 0 obj {end - starts[k]} endobj\n");
        }

        file.Raw(text.ToString());
        rows[junk] = rows[1];
        file.Table(junk + 1, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {junk + 1} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose objects 10 and on, <paramref name="streams"/> of them, the rows place on one comment line, each a
    /// number and a generation before the comment that runs to the line's end: each load reads its header there, the
    /// comment skipped to the one <c>obj</c> on the next line, whose stream's data is <paramref name="filler"/> bytes followed
    /// by <paramref name="tail"/>, its dictionary holding <paramref name="length"/> — by default the length the one
    /// <c>endstream</c> after the data confirms. Object 999, written after it, holds <paramref name="lengthObject"/> where it
    /// is given; with <paramref name="placedAfter"/>, object 9 follows it.
    /// </summary>
    internal static byte[] HeadersOnOneCommentLine(
        int streams, int filler, string? length = null, string tail = "\nendstream\nendobj\n", string? lengthObject = null, bool placedAfter = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var origin = file.Position;
        var text = new StringBuilder();

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = origin + text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + k} 0 %");
        }

        var entry = length ?? string.Create(CultureInfo.InvariantCulture, $"/Length {filler}");
        text.Append("\nobj<<").Append(entry).Append(">>stream\n").Append('z', filler).Append(tail);
        file.Raw(text.ToString());

        if (lengthObject is not null)
        {
            rows[999] = file.Object(999, lengthObject);
        }

        if (placedAfter)
        {
            rows[9] = file.Object(9, "[1]");
        }

        var size = lengthObject is null ? 10 + streams : 1000;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// Writes the file #181 describes: object streams 1 and 2 hold objects 3 and 4 and decode to <paramref name="decoded"/>
    /// bytes each; the cross-reference stream, object 5, indexes <paramref name="size"/> numbers, gives no <c>/Root</c>, and
    /// places each number but theirs at index 0 of stream 1 when odd, of stream 2 when even.
    /// </summary>
    internal static byte[] AlternatingObjectStreams(int size, int decoded)
    {
        var file = new HandWrittenFile(version: "1.5");
        var first = file.PaddedObjectStream(1, [(3, "<< >>")], decoded);
        var second = file.PaddedObjectStream(2, [(4, "<< >>")], decoded);
        file.CompressedCrossReferenceStream(
            5, size, number => number switch { 1 => (1, first, 0), 2 => (1, second, 0), _ => (2, 2 - (number % 2), 0) }, string.Empty);
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose page tree, object 2, lists <paramref name="pages"/> pages, objects 20 and on, each
    /// <paramref name="page"/>, that object streams 10 and 11 hold in turn, the odd ones in 10: each decodes to
    /// <paramref name="decoded"/> bytes. The tree gives its pages a media box and resources.
    /// </summary>
    internal static byte[] AlternatingPages(int pages, int decoded, string page)
    {
        var file = new HandWrittenFile(version: "1.5");
        var kids = string.Join(' ', Enumerable.Range(20, pages).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var tree = file.Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {pages} /MediaBox [0 0 612 792] /Resources << >> >>"));
        var odd = file.PaddedObjectStream(10, Enumerable.Range(20, pages).Where(number => number % 2 == 1).Select(number => (number, page)).ToArray(), decoded);
        var even = file.PaddedObjectStream(11, Enumerable.Range(20, pages).Where(number => number % 2 == 0).Select(number => (number, page)).ToArray(), decoded);
        file.CompressedCrossReferenceStream(
            20 + pages,
            21 + pages,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                10 => (1, odd, 0),
                11 => (1, even, 0),
                >= 20 => (2, 11 - (number % 2), (number - 20) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of an empty page tree whose object stream 10 holds <paramref name="count"/> objects, 20 and on, each of a
    /// <c>/Type</c> that names an object of stream 12, 1000 and on, which holds a name: each stream decodes to
    /// <paramref name="decoded"/> bytes.
    /// </summary>
    internal static byte[] TypesInAnotherStream(int count, int decoded)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var typed = file.PaddedObjectStream(
            10, Enumerable.Range(0, count).Select(k => (20 + k, string.Create(CultureInfo.InvariantCulture, $"<< /Type {1000 + k} 0 R /Parent 2 0 R >>"))).ToArray(), decoded);
        var types = file.PaddedObjectStream(12, Enumerable.Range(0, count).Select(k => (1000 + k, "/Thing")).ToArray(), decoded);
        file.CompressedCrossReferenceStream(
            1000 + count,
            1001 + count,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                10 => (1, typed, 0),
                12 => (1, types, 0),
                >= 1000 => (2, 12, number - 1000),
                >= 20 when number < 20 + count => (2, 10, number - 20),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose <c>/Root</c> names a string, whose catalog, object 3, has no row, and whose object streams 12 and
    /// 10 hold <paramref name="pairs"/> pairs of objects in turn, 20 and on, each decoding to <paramref name="decoded"/>
    /// bytes: the even ones, in 12, are names; the odd ones, in 10, take their <c>/Type</c> from the object before them.
    /// </summary>
    private static byte[] TypesInTurnInTwoStreams(int pairs, int decoded)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "(not a catalog)"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        file.Object(3, "<< /Type /Catalog /Pages 2 0 R >>");
        rows[10] = (1, file.PaddedObjectStream(10, Enumerable.Range(0, pairs).Select(k => (21 + (2 * k), string.Create(CultureInfo.InvariantCulture, $"<< /Type {20 + (2 * k)} 0 R >>"))).ToArray(), decoded), 0);
        rows[12] = (1, file.PaddedObjectStream(12, Enumerable.Range(0, pairs).Select(k => (20 + (2 * k), "/Thing")).ToArray(), decoded), 0);

        for (var k = 0; k < pairs; k++)
        {
            rows[20 + (2 * k)] = (2, 12, k);
            rows[21 + (2 * k)] = (2, 10, k);
        }

        file.CompressedCrossReferenceStream(20 + (2 * pairs), 21 + (2 * pairs), number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of an empty page tree and <paramref name="count"/> pages it does not list, objects 20 and on: those a
    /// multiple of 25 written directly, the others held in turn by object streams 10 and 11, the odd ones in 10, each of
    /// which decodes to <paramref name="decoded"/> bytes. Each object is <paramref name="page"/>, a page unless it says
    /// otherwise.
    /// </summary>
    internal static byte[] UnlistedPages(int count, int decoded, string page = "<< /Type /Page /Parent 2 0 R >>")
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var packed = Enumerable.Range(20, count).Where(number => number % 25 != 0).ToArray();

        foreach (var number in Enumerable.Range(20, count).Where(number => number % 25 == 0))
        {
            rows[number] = (1, file.Object(number, page), 0);
        }

        foreach (var stream in (int[])[10, 11])
        {
            var members = packed.Where(number => 11 - (number % 2) == stream).ToArray();
            rows[stream] = (1, file.PaddedObjectStream(stream, members.Select(number => (number, page)).ToArray(), decoded), 0);

            for (var index = 0; index < members.Length; index++)
            {
                rows[members[index]] = (2, stream, index);
            }
        }

        file.CompressedCrossReferenceStream(20 + count, 21 + count, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose <c>/Root</c> names a string, and whose <paramref name="count"/> candidates for a catalog, objects
    /// 10 and on, lead to object 9, a string of 1.2 MB, through their <c>/Type</c>, or, for <paramref name="form"/>
    /// <c>length</c>, through their stream's <c>/Length</c>; the catalog comes last.
    /// </summary>
    internal static byte[] CandidatesThroughALongObject(int count, string form)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "(not a catalog)"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [9] = file.Object(9, "(" + new string('x', 1_200_000) + ")"),
        };

        for (var number = 10; number < 10 + count; number++)
        {
            rows[number] = file.Object(number, form == "length" ? "<< /Length 9 0 R >>\nstream\nabc\nendstream" : "<< /Type 9 0 R >>");
        }

        rows[10 + count] = file.Object(10 + count, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Table(11 + count, rows, string.Create(CultureInfo.InvariantCulture, $"/Root 1 0 R /Size {11 + count}"));
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose <c>/Root</c> names a string, and whose <paramref name="count"/> candidates for a catalog, objects
    /// 10 and on, lead through their <c>/Type</c> to objects 8 and 9 in turn, which object stream 7 holds, whose data
    /// decodes to 2 MB and whose dictionary holds <paramref name="entries"/> besides its own; the catalog comes last.
    /// </summary>
    internal static byte[] CandidatesThroughABomb(int count, string entries = "")
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "(not a catalog)"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, file.PaddedObjectStream(7, [(8, "/Thing"), (9, "/Thing")], 2 * 1024 * 1024, entries), 0),
            [8] = (2, 7, 0),
            [9] = (2, 7, 1),
        };

        for (var number = 10; number < 10 + count; number++)
        {
            rows[number] = (1, file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Type {8 + (number % 2)} 0 R >>")), 0);
        }

        rows[10 + count] = (1, file.Object(10 + count, "<< /Type /Catalog /Pages 2 0 R >>"), 0);
        file.CompressedCrossReferenceStream(11 + count, 12 + count, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose <c>/Root</c> names a string, and whose <paramref name="count"/> candidates for a catalog, objects
    /// 1000 and on, lead through their <c>/Type</c> to stream 50000, the first of 63 streams each of whose <c>/Length</c>
    /// names the next, the last naming object 90000, which object stream 20 holds; the catalog comes after the candidates.
    /// Loaded there, object 90000 is 64 loads deep, and stream 20, which holds it, one deeper, past where the reader nests
    /// loads. Read from a shallower place, object 7000, the parameters stream 20's first Flate filter reads, garbles the
    /// second filter's data with its predictor, and 90000 is not found.
    /// </summary>
    internal static byte[] CandidatesThroughABombPastTheNesting(int count)
    {
        var file = new HandWrittenFile(version: "1.5");
        var data = Compress(Compress(Encoding.ASCII.GetBytes("90000 0 << >> ".PadRight(2 * 1024 * 1024))));
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "(not a catalog)"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [20] = (1, file.Object(20, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 8 /Filter [/FlateDecode /FlateDecode] /DecodeParms [7000 0 R null] /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0),
            [90000] = (2, 20, 0),
            [7000] = (1, file.Object(7000, "<< /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 4 >>"), 0),
        };

        for (var number = 1000; number < 1000 + count; number++)
        {
            rows[number] = (1, file.Object(number, "<< /Type 50000 0 R >>"), 0);
        }

        rows[1000 + count] = (1, file.Object(1000 + count, "<< /Type /Catalog /Pages 2 0 R >>"), 0);

        for (var number = 50000; number < 50063; number++)
        {
            rows[number] = (1, file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {(number == 50062 ? 90000 : number + 1)} 0 R >>\nstream\nxx\nendstream")), 0);
        }

        file.CompressedCrossReferenceStream(90001, 90002, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> object streams, 100 and on, each holding the next's filter, objects 200
    /// and on, <c>/FlateDecode</c>, and taking its own from the object the next holds, the last's written directly: the
    /// first holds object 3, <c>(three)</c>, the one before the last object 5, <c>(five)</c>. Read first, 3 loads each stream
    /// in turn, a level deeper each (ISO 32000-1 7.5.7 allows it). The last's data is padded with spaces to
    /// <paramref name="lastPadding"/> bytes once decoded; <paramref name="more"/>, where given, writes more objects, below
    /// 900, and their rows.
    /// </summary>
    internal static byte[] ObjectStreamsTakingTheirFilterFromTheNext(
        int streams, int lastPadding = 0, Action<HandWrittenFile, Dictionary<int, (int Type, long Field2, int Field3)>>? more = null)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        for (var k = 0; k < streams; k++)
        {
            List<(int Number, string Body)> members = [(200 + k, "/FlateDecode")];

            if (k == 0)
            {
                members.Add((3, "(three)"));
            }

            if (k == streams - 2)
            {
                members.Add((5, "(five)"));
            }

            var header = new StringBuilder();
            var contents = new StringBuilder();

            foreach (var (member, body) in members)
            {
                header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
                contents.Append(body).Append(' ');
            }

            var text = header.ToString() + contents;
            var data = Compress(Encoding.Latin1.GetBytes(k == streams - 1 ? text.PadRight(lastPadding) : text));
            var filter = k == streams - 1 ? "/FlateDecode" : string.Create(CultureInfo.InvariantCulture, $"{201 + k} 0 R");
            rows[100 + k] = (1, file.Object(100 + k, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {members.Count} /First {header.Length} /Filter {filter} /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);

            for (var index = 0; index < members.Count; index++)
            {
                rows[members[index].Number] = (2, 100 + k, index);
            }
        }

        more?.Invoke(file, rows);
        file.CompressedCrossReferenceStream(900, 901, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> object streams, 100 and on, each taking its <c>/Length</c> and its
    /// <c>/N</c> from objects the next holds, 1000 and 2000 and on, and its <c>/First</c> from object 4000 and on, which a
    /// helper object stream holds, 300 and on, whose own <c>/N</c> is a third object the next holds, 3000 and on; the last
    /// written directly. The first holds object 3, <c>(three)</c>. Decoded from a depth, each asks for the next from two
    /// depths in turn: a level deeper for its <c>/Length</c>, read as it is loaded, and for its helper's <c>/N</c>; as deep
    /// for its <c>/N</c>.
    /// </summary>
    internal static byte[] ObjectStreamsAskingTheNextFromTwoDepths(int streams)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        // Each stream's /Length is written six digits wide, in place of the zeros, so that what a stream's data weighs does
        // not depend on the previous one's.
        var data = new string[streams];
        var firsts = new int[streams];

        for (var i = 0; i < streams; i++)
        {
            List<(int Number, string Body)> members = i == 0
                ? [(3, "(three)")]
                : [(999 + i, "000000"), (1999 + i, i == 1 ? "1" : "3"), (2999 + i, "1")];
            var header = new StringBuilder();
            var contents = new StringBuilder();

            foreach (var (member, body) in members)
            {
                header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
                contents.Append(body).Append(' ');
            }

            data[i] = header.ToString() + contents;
            firsts[i] = header.Length;

            for (var index = 0; index < members.Count; index++)
            {
                rows[members[index].Number] = (2, 100 + i, index);
            }
        }

        for (var i = 1; i < streams; i++)
        {
            data[i] = data[i].Replace("000000", data[i - 1].Length.ToString(CultureInfo.InvariantCulture).PadLeft(6), StringComparison.Ordinal);
        }

        for (var i = 0; i < streams; i++)
        {
            var last = i == streams - 1;
            var entries = last
                ? string.Create(CultureInfo.InvariantCulture, $"/N {(i == 0 ? 1 : 3)} /First {firsts[i]} /Length {data[i].Length}")
                : string.Create(CultureInfo.InvariantCulture, $"/N {2000 + i} 0 R /First {4000 + i} 0 R /Length {1000 + i} 0 R");
            rows[100 + i] = (1, file.Object(100 + i, $"<< /Type /ObjStm {entries} >>\nstream\n{data[i]}\nendstream"), 0);

            if (!last)
            {
                var header = string.Create(CultureInfo.InvariantCulture, $"{4000 + i} 0 ");
                var helper = string.Create(CultureInfo.InvariantCulture, $"{header}{firsts[i]} ");
                rows[300 + i] = (1, file.Object(300 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {3000 + i} 0 R /First {header.Length} /Length {helper.Length} >>\nstream\n{helper}\nendstream")), 0);
                rows[4000 + i] = (2, 300 + i, 0);
            }
        }

        file.CompressedCrossReferenceStream(9000, 9001, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file of a complete binary tree of object streams over <paramref name="levels"/> levels, 101 and on in heap
    /// order: stream 100 + i holds object 1000 + i, <c>1</c> where i is even and <c>7</c> where it is odd, and takes its
    /// <c>/N</c> and <c>/First</c> from 1000 + 2i and 1001 + 2i, which its children hold; a leaf gives them directly and takes
    /// its <c>/Filter</c> from object 99, an array nested <paramref name="nesting"/> deep. Object 1001, in the root, reads
    /// through every stream.
    /// </summary>
    internal static byte[] ObjectStreamTreeOverADeepArray(int levels, int nesting)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [99] = (new string('[', nesting) + new string(']', nesting), null),
        };
        var members = new Dictionary<int, (int Stream, int Index)>();
        var nodes = (1 << levels) - 1;

        for (var i = 1; i <= nodes; i++)
        {
            var (data, _) = ConvergenceShapes.ObjectStreamData((1000 + i, i % 2 == 0 ? "1" : "7"));
            members[1000 + i] = (100 + i, 0);
            var entries = 2 * i <= nodes
                ? string.Create(CultureInfo.InvariantCulture, $"/N {1000 + (2 * i)} 0 R /First {1001 + (2 * i)} 0 R")
                : "/N 1 /First 7 /Filter 99 0 R";
            objects[100 + i] = ($"/Type /ObjStm {entries} /Length @L", Encoding.Latin1.GetBytes(data));
        }

        return ConvergenceShapes.StreamsAndMembers(objects, members);
    }

    /// <summary>
    /// Writes a file of <paramref name="streams"/> object streams, 100 and on, each giving its <c>/N</c> and <c>/First</c>
    /// directly, taking its <c>/Length</c> from object 1000 and on, which the next holds, and passing its data through two
    /// Flate steps, the first's parameters object 2000 and on, which the next holds, the second's object 4000 and on, which a
    /// helper object stream holds, 300 and on, whose own <c>/N</c> is object 3000 and on, which the next holds; the last's
    /// written directly. Each decodes to its members padded with spaces to <paramref name="padding"/> bytes; the first holds
    /// object 3, <c>(three)</c>. Decoded from a depth, each asks for the next from two depths in turn, and decodes whatever
    /// its loads read as null.
    /// </summary>
    internal static byte[] ObjectStreamsDecodingThroughTheNextFromTwoDepths(int streams, int padding)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var data = new byte[streams][];

        for (var i = 0; i < streams; i++)
        {
            // Each stream's /Length, the previous one's, is known once that one is compressed.
            List<(int Number, string Body)> members = i == 0
                ? [(3, "(three)")]
                : [(999 + i, data[i - 1].Length.ToString(CultureInfo.InvariantCulture)), (1999 + i, "<< /Predictor 1 >>"), (2999 + i, "1")];
            var header = new StringBuilder();
            var contents = new StringBuilder();

            foreach (var (member, body) in members)
            {
                header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
                contents.Append(body).Append(' ');
            }

            data[i] = Compress(Compress(Encoding.Latin1.GetBytes((header.ToString() + contents).PadRight(padding))));
            var entries = i == streams - 1
                ? string.Create(CultureInfo.InvariantCulture, $"/Length {data[i].Length}")
                : string.Create(CultureInfo.InvariantCulture, $"/Length {1000 + i} 0 R /DecodeParms [{2000 + i} 0 R {4000 + i} 0 R]");
            rows[100 + i] = (1, file.Object(100 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {members.Count} /First {header.Length} /Filter [/FlateDecode /FlateDecode] {entries} >>\nstream\n{Encoding.Latin1.GetString(data[i])}\nendstream")), 0);

            for (var index = 0; index < members.Count; index++)
            {
                rows[members[index].Number] = (2, 100 + i, index);
            }

            if (i < streams - 1)
            {
                var helperHeader = string.Create(CultureInfo.InvariantCulture, $"{4000 + i} 0 ");
                var helper = helperHeader + "<< /Predictor 1 >> ";
                rows[300 + i] = (1, file.Object(300 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {3000 + i} 0 R /First {helperHeader.Length} /Length {helper.Length} >>\nstream\n{helper}\nendstream")), 0);
                rows[4000 + i] = (2, 300 + i, 0);
            }
        }

        file.CompressedCrossReferenceStream(9000, 9001, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose object 90000, which object stream 20 holds, is reached through stream 50000, the first of 63 each
    /// taking its <c>/Length</c> from the next, the last from 90000: loaded there, 90000 is 64 loads deep, and 20 one deeper.
    /// 20's first Flate filter takes its parameters from object 7000, whose predictor garbles the second filter's data, so
    /// that a read of 90000 that loads 7000 does not find it, and one that reads 7000 as null decodes 90000 as <c>&lt;&lt;
    /// &gt;&gt;</c>.
    /// </summary>
    internal static byte[] MemberAChainReachesPastTheNesting()
    {
        var file = new HandWrittenFile(version: "1.5");
        var data = Compress(Compress(Encoding.ASCII.GetBytes("90000 0 << >> ".PadRight(4096))));
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [20] = (1, file.Object(20, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 8 /Filter [/FlateDecode /FlateDecode] /DecodeParms [7000 0 R null] /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0),
            [90000] = (2, 20, 0),
            [7000] = (1, file.Object(7000, "<< /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 4 >>"), 0),
        };

        for (var number = 50000; number < 50063; number++)
        {
            rows[number] = (1, file.Object(number, string.Create(CultureInfo.InvariantCulture, $"<< /Length {(number == 50062 ? 90000 : number + 1)} 0 R >>\nstream\nxx\nendstream")), 0);
        }

        file.CompressedCrossReferenceStream(90001, 90002, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose <c>/Root</c> names a string, and whose <paramref name="count"/> candidates for a catalog, objects
    /// 1000 and on, take their <c>/Type</c> from stream 61, whose dictionary holds a 4 MB string and whose <c>/Length</c> is
    /// object 29, which object stream 20 holds, decoding to 2 MB; the catalog comes after the candidates.
    /// </summary>
    internal static byte[] CandidatesThroughAHeavyStreamOverABomb(int count)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "(not a catalog)"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [20] = (1, file.PaddedObjectStream(20, [(29, "5")], 2 * 1024 * 1024), 0),
            [29] = (2, 20, 0),
            [61] = (1, file.Object(61, "<< /Big (" + new string('x', 4 * 1024 * 1024) + ") /Length 29 0 R >>\nstream\nhello\nendstream"), 0),
        };

        for (var number = 1000; number < 1000 + count; number++)
        {
            rows[number] = (1, file.Object(number, "<< /Type 61 0 R >>"), 0);
        }

        rows[1000 + count] = (1, file.Object(1000 + count, "<< /Type /Catalog /Pages 2 0 R >>"), 0);
        file.CompressedCrossReferenceStream(5000, 5001, number => rows.TryGetValue(number, out var row) ? row : (0, 0, 0), "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose object stream holds <paramref name="members"/> members one byte apart, objects 1000 and on, over
    /// as many open brackets: read to the end of the data, each would take every bracket after it (#200).
    /// </summary>
    internal static byte[] MembersOneByteApart(int members)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };
        var header = new StringBuilder();

        for (var i = 0; i < members; i++)
        {
            header.Append(CultureInfo.InvariantCulture, $"{1000 + i} {i} ");
            rows[1000 + i] = (2, 5, i);
        }

        var data = Compress(Encoding.ASCII.GetBytes(header.ToString() + new string('[', members)));
        rows[5] = (1, file.Object(5, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N {members} /First {header.Length} /Filter /FlateDecode /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")), 0);
        file.CrossReferenceStream(3, 1000 + members, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Writes a file whose index is a cross-reference stream, with <paramref name="streams"/> object streams holding
    /// <paramref name="objectsPerStream"/> small dictionaries each, padded with white space to decode to at least
    /// <paramref name="decodedLength"/> bytes; with <paramref name="everyIndexWrong"/>, every entry gives index 0.
    /// </summary>
    internal static byte[] ObjectStreams(int streams, int decodedLength, int objectsPerStream, bool everyIndexWrong)
    {
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));

        Write("%PDF-1.5\n");
        var offsets = new Dictionary<int, long>();
        var packed = new Dictionary<int, (int Stream, int Index)>();
        offsets[1] = output.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = output.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        for (var k = 0; k < streams; k++)
        {
            var header = new StringBuilder();
            var body = new StringBuilder();

            for (var i = 0; i < objectsPerStream; i++)
            {
                var number = PackedNumber(k, i, objectsPerStream);
                packed[number] = (StreamNumber(k), everyIndexWrong ? 0 : i);
                header.Append(CultureInfo.InvariantCulture, $"{number} {body.Length} ");
                body.Append("<< /K (thing) >>\n");
            }

            using var compressed = new MemoryStream();
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(Encoding.ASCII.GetBytes(header.ToString() + body));
                zlib.Write(new byte[Math.Max(0, decodedLength - header.Length - body.Length)].AsSpan());
            }

            var data = compressed.ToArray();
            offsets[StreamNumber(k)] = output.Position;
            Write(string.Create(
                CultureInfo.InvariantCulture,
                $"{StreamNumber(k)} 0 obj\n<< /Type /ObjStm /N {objectsPerStream} /First {header.Length} /Filter /FlateDecode /Length {data.Length} >>\nstream\n"));
            output.Write(data);
            Write("\nendstream\nendobj\n");
        }

        var xrefNumber = PackedNumber(streams, 0, objectsPerStream);
        var xrefOffset = output.Position;
        offsets[xrefNumber] = xrefOffset;
        using var rows = new MemoryStream();

        for (var number = 0; number <= xrefNumber; number++)
        {
            if (offsets.TryGetValue(number, out var offset))
            {
                rows.Write([1, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
            }
            else if (packed.TryGetValue(number, out var entry))
            {
                rows.Write([2, (byte)(entry.Stream >> 24), (byte)(entry.Stream >> 16), (byte)(entry.Stream >> 8), (byte)entry.Stream, (byte)(entry.Index >> 8), (byte)entry.Index]);
            }
            else
            {
                rows.Write([0, 0, 0, 0, 0, 0, 0]);
            }
        }

        using var compressedRows = new MemoryStream();
        using (var zlib = new ZLibStream(compressedRows, CompressionLevel.Optimal, leaveOpen: true))
        {
            rows.Position = 0;
            rows.CopyTo(zlib);
        }

        Write(string.Create(
            CultureInfo.InvariantCulture,
            $"{xrefNumber} 0 obj\n<< /Type /XRef /Size {xrefNumber + 1} /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {compressedRows.Length} >>\nstream\n"));
        output.Write(compressedRows.ToArray());
        Write(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return output.ToArray();
    }

    /// <summary>
    /// The catalog and a page tree whose root, giving a media box and resources, lists <paramref name="kids"/> kids written
    /// as <paramref name="kid"/> — or lists <paramref name="nodes"/> nodes, each listing them —: <c>0 </c> by default, a
    /// number, which stands for a page the tree cannot read.
    /// </summary>
    internal static byte[] Kids(int kids, int nodes = 1, string kid = "0 ")
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long> { [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>") };
        var listed = new StringBuilder(kids * kid.Length);

        for (var k = 0; k < kids; k++)
        {
            listed.Append(kid);
        }

        if (nodes == 1)
        {
            rows[2] = file.Object(2, $"<< /Type /Pages /Count 1 /MediaBox [0 0 10 10] /Resources << >> /Kids [{listed}] >>");
        }
        else
        {
            var below = new StringBuilder();

            for (var node = 3; node < nodes + 3; node++)
            {
                below.Append(CultureInfo.InvariantCulture, $"{node} 0 R ");
                rows[node] = file.Object(node, $"<< /Type /Pages /Parent 2 0 R /Count 1 /Kids [{listed}] >>");
            }

            rows[2] = file.Object(2, string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /Pages /Count {nodes} /MediaBox [0 0 10 10] /Resources << >> /Kids [{below}] >>"));
        }

        var size = nodes == 1 ? 3 : nodes + 3;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// The catalog and a page tree whose root, giving neither a media box nor resources, lists <paramref name="kids"/> kids
    /// written in its array as <paramref name="kid"/>: an empty dictionary by default, a page with neither.
    /// </summary>
    internal static byte[] KidsWrittenInTheArray(int kids, string kid = "<<>> ")
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long> { [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>") };
        var listed = new StringBuilder(kids * kid.Length);

        for (var k = 0; k < kids; k++)
        {
            listed.Append(kid);
        }

        rows[2] = file.Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Count {kids} /Kids [{listed}] >>"));
        file.Table(3, rows, "/Size 3 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// The catalog, an empty page tree, <paramref name="objects"/> written as objects of their own, and a Flate cross-reference
    /// stream, <c>/W [1 4 2]</c>, whose rows place every other number from 3 to <paramref name="entries"/> + 2 as
    /// <paramref name="row"/> says.
    /// </summary>
    internal static byte[] CompressedRows(int entries, Func<int, (int Type, long Field2, int Field3)> row, params (int Number, string Body)[] objects)
    {
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        Write("%PDF-1.5\n");
        var offsets = new Dictionary<int, long> { [1] = output.Position };
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = output.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");

        foreach (var (number, body) in objects)
        {
            offsets[number] = output.Position;
            Write(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        var xref = entries + 3;
        var xrefOffset = output.Position;
        var rows = new byte[(xref + 1) * 7];

        for (var number = 0; number <= xref; number++)
        {
            var (type, field2, field3) = number == 0 ? (0, 0L, 65535)
                : number == xref ? (1, xrefOffset, 0)
                : offsets.TryGetValue(number, out var at) ? (1, at, 0)
                : row(number);
            rows[number * 7] = (byte)type;
            BinaryPrimitives.WriteUInt32BigEndian(rows.AsSpan((number * 7) + 1), (uint)field2);
            BinaryPrimitives.WriteUInt16BigEndian(rows.AsSpan((number * 7) + 5), (ushort)field3);
        }

        var data = Compress(rows);
        Write(string.Create(
            CultureInfo.InvariantCulture,
            $"{xref} 0 obj\n<< /Type /XRef /Size {xref + 1} /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {data.Length} >>\nstream\n"));
        output.Write(data);
        Write(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xrefOffset}\n%%EOF\n"));
        return output.ToArray();
    }

    /// <summary>A cross-reference stream whose <paramref name="entries"/> rows place their objects outside the file.</summary>
    internal static byte[] EntriesOutsideTheFile(int entries) => CompressedRows(entries, _ => (1, 0x7FFF_FFF0L, 0));

    /// <summary>
    /// A cross-reference stream that places objects 3 to <paramref name="entries"/> + 2 in object stream 5, each at the index
    /// its number less 3 gives, where the stream lists object 3 alone: every other is a member its header does not list.
    /// </summary>
    internal static byte[] MembersTheHeaderDoesNotList(int entries) =>
        CompressedRows(entries, number => (2, 5, number - 3), (5, "<< /Type /ObjStm /N 1 /First 4 /Length 9 >>\nstream\n3 0 <<>> \nendstream"));

    /// <summary>A cross-reference stream whose <paramref name="rows"/> rows each place an object in an object stream the index lacks.</summary>
    internal static byte[] ObjectStreamsTheIndexLacks(int rows) => CompressedRows(rows, number => (2, 4_000_000 + number, 0));

    /// <summary>A classic table whose <paramref name="entries"/> rows past object 2 each place their object where object 1's header is.</summary>
    internal static byte[] EntriesAtObjectOne(int entries)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>(entries + 2) { [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>") };
        rows[2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < entries + 3; number++)
        {
            rows[number] = rows[1];
        }

        file.Table(entries + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {entries + 3} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// The catalog and an empty page tree, indexed by a chain of <paramref name="sections"/> classic tables, each placing both
    /// again under a trailer that gives <c>/Size 99</c> where 3 is right, and names the table before it through
    /// <c>/Prev</c>. Gives where each table starts, the oldest first.
    /// </summary>
    internal static (byte[] File, long[] Tables) SectionsGivingAWrongSize(int sections)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long> { [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>") };
        rows[2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var tables = new long[sections];

        for (var section = 0; section < sections; section++)
        {
            tables[section] = file.Table(
                3,
                rows,
                section == 0
                    ? "/Size 99 /Root 1 0 R"
                    : string.Create(CultureInfo.InvariantCulture, $"/Size 99 /Root 1 0 R /Prev {tables[section - 1]}"));
        }

        return (file.Bytes, tables);
    }

    /// <summary>
    /// The catalog and an empty page tree, indexed by cross-reference stream 3, whose <c>/Index</c> gives its one subsection,
    /// then <paramref name="pairs"/> subsections of no rows, each a pair of <paramref name="element"/>.
    /// </summary>
    private static byte[] EmptySubsections(int pairs, string element)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, (int, long, int)> { [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0) };
        rows[2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0);
        var index = new StringBuilder("/Root 1 0 R /Index [0 4");

        for (var pair = 0; pair < pairs; pair++)
        {
            index.Append(' ').Append(element).Append(' ').Append(element);
        }

        file.CrossReferenceStream(3, 4, rows, index.Append(']').ToString());
        return file.Bytes;
    }

    /// <summary>
    /// A catalog that lists <paramref name="objects"/> objects, each holding <paramref name="held"/>: by default, a reference
    /// to an object the file lacks, and a key with a null character.
    /// </summary>
    internal static byte[] ObjectsHolding(int objects, string held = "/M 9999999 0 R /N#00 1")
    {
        var file = new HandWrittenFile();
        var listed = new StringBuilder(objects * 10);

        for (var number = 3; number < objects + 3; number++)
        {
            listed.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
        }

        var rows = new Dictionary<int, long>(objects + 2) { [1] = file.Object(1, $"<< /Type /Catalog /Pages 2 0 R /All [{listed}] >>") };
        rows[2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < objects + 3; number++)
        {
            rows[number] = file.Object(number, $"<< {held} >>");
        }

        file.Table(objects + 3, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {objects + 3} /Root 1 0 R"));
        return file.Bytes;
    }

    /// <summary>
    /// The catalog, an empty page tree and a cross-reference stream of <paramref name="rows"/> rows of one byte, under
    /// two Flate filters: rows 1 to 3 place objects 1 to 3, every other row an object at offset 0. Built a piece at a
    /// time, so that the rows are never held whole.
    /// </summary>
    private static byte[] OneByteRows(int rows, out long section)
    {
        var head = new StringBuilder("%PDF-1.7\n");
        var catalog = head.Length;
        head.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = head.Length;
        head.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        section = head.Length;

        using var inner = new MemoryStream();
        using (var zlib = new ZLibStream(inner, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write([0, (byte)catalog, (byte)pages, (byte)section]);
            var zeros = new byte[64 * 1024];

            for (long written = 4; written < rows; written += zeros.Length)
            {
                zlib.Write(zeros, 0, (int)Math.Min(zeros.Length, rows - written));
            }
        }

        using var outer = new MemoryStream();
        using (var zlib = new ZLibStream(outer, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(inner.GetBuffer(), 0, (int)inner.Length);
        }

        var data = outer.ToArray();
        head.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"3 0 obj\n<< /Type /XRef /Size {rows} /W [0 1 0] /Root 1 0 R /Filter [/FlateDecode /FlateDecode] /Length {data.Length} >>\nstream\n"));

        return
        [
            .. Encoding.ASCII.GetBytes(head.ToString()),
            .. data,
            .. Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{section}\n%%EOF\n")),
        ];
    }

    /// <summary>
    /// The catalog and an empty page tree, indexed by a cross-reference stream whose <c>/Size</c> claims
    /// <paramref name="declared"/> rows, a classic table whose subsection claims them, or a chain of two classic sections
    /// whose newest trailer's <c>/Size</c> claims them; the file holds rows for the objects it has.
    /// </summary>
    private static byte[] SizeClaimed(string shape, int declared)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var claim = declared.ToString(CultureInfo.InvariantCulture);

        if (shape == DeclaredSize.Stream)
        {
            return Encoding.Latin1.GetBytes(
                Encoding.Latin1.GetString(builder.BuildWithXRefStream(rootNumber: 1)).Replace("/Size 5 ", $"/Size {claim} ", StringComparison.Ordinal));
        }

        var classic = builder.BuildClassic(rootNumber: 1);

        if (shape == DeclaredSize.Table)
        {
            return Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(classic).Replace("xref\n0 3\n", $"xref\n0 {claim}\n", StringComparison.Ordinal));
        }

        var text = Encoding.Latin1.GetString(TestPdfBuilder.AppendIncrementalUpdate(classic, rootNumber: 1, [(1, "<< /Type /Catalog /Pages 2 0 R >>")]));
        var newest = text.LastIndexOf("/Size 3 ", StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, newest), $"/Size {claim} ", text.AsSpan(newest + "/Size 3 ".Length)));
    }

    /// <summary>The ways <see cref="SizeClaimed"/> claims its rows.</summary>
    private static class DeclaredSize
    {
        public const string Stream = "a cross-reference stream's /Size";
        public const string Table = "a classic table's subsection";
        public const string Chain = "a chain's newest /Size";
    }

    /// <summary>
    /// The catalog, an empty page tree and a cross-reference stream of <paramref name="rows"/> rows of two bytes under one
    /// Flate filter: rows 1 to 3 place objects 1 to 3, every other row is of type 3, which reads as a reference to the null
    /// object, its number indexed as a free one's is (#221).
    /// </summary>
    private static byte[] ReservedTypeRows(int rows)
    {
        var head = new StringBuilder("%PDF-1.7\n");
        var catalog = head.Length;
        head.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = head.Length;
        head.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var section = head.Length;

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write([0, 0, 1, (byte)catalog, 1, (byte)pages, 1, (byte)section]);
            var reserved = new byte[64 * 1024];
            reserved.AsSpan().Fill(3);

            for (long written = 8; written < 2L * rows; written += reserved.Length)
            {
                zlib.Write(reserved, 0, (int)Math.Min(reserved.Length, (2L * rows) - written));
            }
        }

        var data = compressed.ToArray();
        head.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"3 0 obj\n<< /Type /XRef /Size {rows} /W [1 1 0] /Root 1 0 R /Filter /FlateDecode /Length {data.Length} >>\nstream\n"));

        return
        [
            .. Encoding.ASCII.GetBytes(head.ToString()),
            .. data,
            .. Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{section}\n%%EOF\n")),
        ];
    }

    /// <summary>
    /// The catalog, an empty page tree and a cross-reference stream whose rows place them, then <paramref name="refused"/>
    /// rows for objects 4 onward whose offsets need all of eight bytes, past what a long holds — or that give
    /// <paramref name="offset"/>, where one a long holds is given, and stand.
    /// </summary>
    private static byte[] RefusedRows(int refused, out long section, ulong offset = ulong.MaxValue)
    {
        var head = new StringBuilder("%PDF-1.7\n");
        var catalog = head.Length;
        head.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = head.Length;
        head.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        section = head.Length;

        var rows = new List<byte>();
        Row(0, 0);
        Row(1, (ulong)catalog);
        Row(1, (ulong)pages);
        Row(1, (ulong)section);

        for (var i = 0; i < refused; i++)
        {
            Row(1, offset);
        }

        head.Append(string.Create(
            CultureInfo.InvariantCulture,
            $"3 0 obj\n<< /Type /XRef /Size {4 + refused} /W [1 8 1] /Root 1 0 R /Length {rows.Count} >>\nstream\n"));

        return
        [
            .. Encoding.Latin1.GetBytes(head.ToString()),
            .. rows,
            .. Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{section}\n%%EOF\n")),
        ];

        void Row(byte type, ulong offset)
        {
            rows.Add(type);

            for (var shift = 56; shift >= 0; shift -= 8)
            {
                rows.Add((byte)(offset >> shift));
            }

            rows.Add(0);
        }
    }

    /// <summary>The catalog and an empty page tree, then objects 3 to 20,002, each <paramref name="body"/>, packed or written directly.</summary>
    private static byte[] ManyObjects(bool packed, string body)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < 20_003; number++)
        {
            builder.WithObject(number, body);
        }

        return packed
            ? builder.BuildWithXRefStream(rootNumber: 1, compressedObjects: [.. Enumerable.Range(3, 20_000)])
            : builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>Opens <paramref name="file"/> and reads its objects 3 to 20,002, and gives what reading them allocated.</summary>
    private static long AllocatedReadingEveryObject(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        for (var number = 3; number < 20_003; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        return GC.GetAllocatedBytesForCurrentThread() - allocated;
    }

    /// <summary>
    /// Opens the catalog and an empty page tree followed by <paramref name="keywords"/> copies of <paramref name="tail"/>,
    /// and no table, so that opening rebuilds the index, and gives what opening allocated, and the document's diagnostics.
    /// </summary>
    private static long AllocatedOpening(int keywords, string tail, PdfReaderOptions options, out PdfDiagnostics diagnostics)
    {
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw(string.Concat(Enumerable.Repeat(tail, keywords)));
        var bytes = file.Bytes;

        var allocated = Allocations.Least(
            () =>
            {
                using var document = Measure(() => new PdfReader(options).Open(bytes));
                return document.Diagnostics;
            },
            out diagnostics);

        return allocated;
    }

    /// <summary>Compresses <paramref name="data"/> with zlib, as a <c>/FlateDecode</c> stream holds it.</summary>
    internal static byte[] Compress(byte[] data)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return compressed.ToArray();
    }

    /// <summary>Runs <paramref name="action"/>, holding the processor time it takes on this thread to <see cref="Budget"/>.</summary>
    private static T Measure<T>(Func<T> action) => Measure(action, Budget);

    /// <summary>Runs <paramref name="action"/>, holding the processor time it takes on this thread to <paramref name="budget"/>.</summary>
    private static T Measure<T>(Func<T> action, TimeSpan budget)
    {
        var started = ThreadCpuTime.Used;
        var result = action();
        var used = ThreadCpuTime.Used - started;

        used.Should().BeLessThan(budget, "A hostile input must not be allowed to take unbounded time.");
        return result;
    }

    /// <summary>
    /// Writes <paramref name="innermost"/> as the value of <paramref name="depth"/> nested dictionaries:
    /// <c>&lt;&lt; /A &lt;&lt; /A … &gt;&gt; &gt;&gt;</c>.
    /// </summary>
    private static string NestedDictionaries(int depth, string innermost) =>
        string.Concat(Enumerable.Repeat("<< /A ", depth)) + innermost + string.Concat(Enumerable.Repeat(" >>", depth));

    /// <summary>
    /// Opens <paramref name="file"/> and reads its object 3 on the suite's small stack: what was read, and the document's
    /// diagnostics.
    /// </summary>
    /// <remarks>
    /// The thread asks for 256 KB, and the C library could give it a stack another thread left, of up to four times that:
    /// a chain these tests nest to run short of 256 KB, but not of four times that, could then be read uncut, as the
    /// streams nested in 32 arrays were in the full suite under coverage. No thread of the suite asks for such a stack
    /// (<see cref="Stacks"/>).
    /// </remarks>
    private static (PdfObject First, PdfDiagnostics Diagnostics) ReadObject3OnASmallStack(byte[] file) =>
        Stacks.Run(
            Stacks.Small,
            () =>
            {
                using var document = new PdfReader().Open(file);
                return (document.GetObject(new PdfObjectId(3)), document.Diagnostics);
            });

    /// <summary>A file in memory that records each window read from it: where it starts, and how many bytes it holds.</summary>
    private sealed class WindowLoggingSource(byte[] data) : PdfFileSource
    {
        /// <summary>Gets the windows read, in order.</summary>
        public List<(long Offset, int Length)> Windows { get; } = [];

        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var count = (int)Math.Clamp(data.Length - offset, 0, buffer.Length);
            data.AsSpan((int)offset, count).CopyTo(buffer);
            Windows.Add((offset, count));
            return count;
        }
    }

    /// <summary>How an object stream's data is written.</summary>
    private enum PackedData
    {
        /// <summary>As it is, with no filter.</summary>
        Plain,

        /// <summary>In hexadecimal, for a filter the stream's dictionary names.</summary>
        Hex,

        /// <summary>Flate-compressed, with /Filter /FlateDecode.</summary>
        Flate,
    }

    /// <summary>
    /// An object stream to write: its number, what its dictionary adds, the objects it holds and its data, and its
    /// <c>/Length</c> when it is not that of its data.
    /// </summary>
    private sealed record PackedStream(int Number, string Dictionary, IReadOnlyList<(int Number, string Body)> Members, PackedData Data, int Padding = 0, string? Length = null);

    [Fact]
    public void References_to_an_object_waiting_in_the_Arlington_walk_s_queue_weigh_it_once()
    {
        // A page lists one annotation 5,000 times, the annotation holding 5,000 keys. The walk types an object once its
        // claim comes off the queue; every reference met while it waited weighed it again, copying its keys, in time the
        // square of the file (#309). One claim waiting as good as any a reference could make, the reference is passed over.
        const int Count = 5_000;
        var keys = string.Join(' ', Enumerable.Range(0, Count).Select(index => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"/K{index} 1")));
        var annots = string.Join(' ', Enumerable.Repeat("5 0 R", Count));
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [" + annots + "] >>")
            .WithObject(5, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] " + keys + " >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        var walk = Validation.ArlingtonWalk.Run(document, Validation.PageTreeWalk.Run(document));

        (walk.ChosenByPlan + walk.ChosenByScore).Should().BeLessThan(10);
    }

    /// <summary>
    /// A rebuild over millions of repeated headers, held to <see cref="Budget"/> in the <see cref="TimingCollection"/>,
    /// alone: the collections another test's allocations cause run on whichever thread allocates then, this one's included,
    /// and its processor time counted them, up to 12 s on a loaded runner (#948).
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class RepeatedHeaders
    {
        [Fact]
        public void A_rebuild_finds_a_document_behind_millions_of_repeated_headers_of_one_object()
        {
            // #183: a rebuild counted every header it read, and stopped after two million, once the 1 MB piece it was
            // reading was done, so that 2,200,000 copies of "1 0 obj" hid the document after them, which nothing reported.
            // A header for a number the index holds takes no room: the scan reads to the file's end, and the last
            // definition wins.
            const int Copies = 2_200_000;
            var prefix = Encoding.ASCII.GetBytes("%PDF-1.7\n" + string.Concat(Enumerable.Repeat("1 0 obj\n", Copies)));
            byte[] file =
            [
                .. prefix,
                .. "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n"u8,
                .. "trailer\n<< /Root 1 0 R >>\nstartxref\n999999999\n%%EOF\n"u8,
            ];

            var allocated = GC.GetAllocatedBytesForCurrentThread();
            using var document = Measure(() => new PdfReader().Open(file));
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

            document.WasRepaired.Should().BeTrue();
            document.Catalog.Required().IsOfType(PdfName.Catalog).Should().BeTrue();
            document.ObjectCount.Should().Be(2);
            document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries);
            allocated.Should().BeLessThan(1024 * 1024, "a header read again replaces an entry, and allocates nothing");
        }
    }
}
