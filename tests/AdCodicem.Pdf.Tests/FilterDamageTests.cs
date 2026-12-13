using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What decoding says about data that stops short, turns corrupt, or uses what it never defined (T32, #56): a
/// Flate stream that lost its tail or its checksum, whose checksum is wrong, or that turns corrupt part of the
/// way, and an LZW stream that uses a code it has not defined.
/// </summary>
/// <remarks>
/// The framework's inflater takes the end of its input for the end of the data, so a Flate stream cut short
/// decoded to what was left without a word. What decodes is unchanged: the prefix is kept, as it always was.
/// What changed is that the loss is reported, and told apart from the loss of the checksum alone, which
/// loses nothing of the data. The same inflater throws from the read that meets a fault, losing what that read
/// decoded — a stream whose checksum alone was wrong lost its end, or was left encoded, and so was one that turned
/// corrupt within the first input the inflater took. Such data is read again, and keeps what decoded before the
/// byte the fault lies in.
/// </remarks>
public class FilterDamageTests
{
    private const string TailLost = "A Flate stream ends before its data does; what decoded before the end was kept.";
    private const string ChecksumMissing = "A Flate stream ends before its checksum does; its data decoded whole, unchecked.";
    private const string ChecksumPartial =
        "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it.";
    private const string NotZlib = "A Flate stream was not valid zlib data.";
    private const string NotDecoded = "A Flate stream could not be decoded.";

    /// <summary>The length of zlib's Adler-32 checksum, which ends a zlib stream.</summary>
    private const int ChecksumLength = 4;

    /// <summary>The first byte of a last block of the type deflate reserves, and defines no data for: BFINAL 1, BTYPE 3.</summary>
    private const byte UndefinedBlock = 0x07;

    /// <summary>The most input the framework's inflater takes at once.</summary>
    private const int InflaterInput = 8 * 1024;

    private const ulong Seed = 0x5EED_0056UL;

    /// <summary>The second half of FsCheck's random state, which must be odd.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    /// <summary>Data compressed with zlib, each chosen to reach a different part of the inflater.</summary>
    public static TheoryData<string, byte[]> Payloads => new()
    {
        // A few bytes: every cut lands in the header, the only block, or the checksum.
        { "a short text", Encoding.ASCII.GetBytes("Hello, PDF filters!Hello, PDF filters!Hello, PDF filters!") },
        // Nothing at all: the only block holds the end-of-block code and nothing else.
        { "nothing", [] },
        // More than one read of the caller's 64 KB buffer, from a few kilobytes of input.
        { "a content stream", ContentStream(3000) },
        // Stored blocks, and more input than the inflater reads from its source at once.
        { "random bytes", RandomBytes(40_000) },
    };

    [Theory]
    [MemberData(nameof(Payloads))]
    public void Reports_a_zlib_stream_cut_at_any_byte_and_keeps_what_decoded_before_the_cut(string payload, byte[] plain)
    {
        // Every cut from one byte to all but the last: a cut before the end of the last block loses data and
        // earns a warning; a cut inside the four bytes of the checksum loses none and earns a repair, which says the
        // bytes of the checksum the data keeps agree with it where it keeps any (#143). The bytes kept are always the
        // start of the data, and all of it once the last block is whole.
        var compressed = Compress(plain, CompressionLevel.Optimal);
        var bodyEnd = compressed.Length - ChecksumLength;
        var failures = new List<string>();

        foreach (var cut in Cuts(compressed.Length))
        {
            var diagnostics = new PdfDiagnostics();
            var decoded = Decode(compressed.AsSpan(0, cut).ToArray(), PdfName.FlateDecode, diagnostics).ToArray();
            var whole = cut >= bodyEnd;
            var expected = !whole
                ? Report(PdfDiagnosticSeverity.Warning, TailLost)
                : Report(PdfDiagnosticSeverity.Repair, cut == bodyEnd ? ChecksumMissing : ChecksumPartial);

            if (!plain.AsSpan().StartsWith(decoded) || (whole && decoded.Length != plain.Length) || Describe(diagnostics) != expected)
            {
                failures.Add($"cut at {cut} of {compressed.Length}: {decoded.Length} of {plain.Length} bytes, [{Describe(diagnostics)}]");
            }
        }

        failures.Should().BeEmpty($"{payload} must be reported wherever it is cut");
    }

    [Theory]
    [MemberData(nameof(Payloads))]
    public void Reads_a_whole_zlib_stream_and_whatever_its_length_took_in_after_it_without_a_word(string payload, byte[] plain)
    {
        // A stream's /Length often takes in the end-of-line before endstream, and some take in more. The
        // inflater stops at the end of the checksum, and asks for nothing past it.
        var compressed = Compress(plain, CompressionLevel.Optimal);
        byte[][] tails = [[], [0x0A], [0x0D], [0x0D, 0x0A], [0x20, 0x20], "endstream"u8.ToArray(), [0xFF, 0x00, 0x78, 0xDA]];
        var failures = new List<string>();

        foreach (var tail in tails)
        {
            var diagnostics = new PdfDiagnostics();
            var decoded = Decode([.. compressed, .. tail], PdfName.FlateDecode, diagnostics).ToArray();

            if (!decoded.AsSpan().SequenceEqual(plain) || diagnostics.Count != 0)
            {
                failures.Add($"followed by {Convert.ToHexString(tail)}: {decoded.Length} bytes, [{Describe(diagnostics)}]");
            }
        }

        failures.Should().BeEmpty($"{payload} is whole");
    }

    [Theory]
    [InlineData(CompressionLevel.NoCompression)]
    [InlineData(CompressionLevel.Fastest)]
    [InlineData(CompressionLevel.SmallestSize)]
    public void Tells_a_lost_checksum_from_lost_data_whatever_the_compression(CompressionLevel level)
    {
        // The last byte of the body holds the end of the last block: without it the data is unfinished —
        // whether any byte of output went with it the data cannot say, since the end-of-block code may be all
        // that byte held —; without anything after it, only the checksum is lost.
        var plain = ContentStream(2000);
        var compressed = Compress(plain, level);
        var bodyEnd = compressed.Length - ChecksumLength;
        var withoutChecksum = new PdfDiagnostics();
        var withoutLastByte = new PdfDiagnostics();

        var whole = Decode(compressed.AsSpan(0, bodyEnd).ToArray(), PdfName.FlateDecode, withoutChecksum).ToArray();
        var cut = Decode(compressed.AsSpan(0, bodyEnd - 1).ToArray(), PdfName.FlateDecode, withoutLastByte).ToArray();

        whole.Should().Equal(plain);
        Describe(withoutChecksum).Should().Be(Report(PdfDiagnosticSeverity.Repair, ChecksumMissing));
        plain.AsSpan().StartsWith(cut).Should().BeTrue();
        Describe(withoutLastByte).Should().Be(Report(PdfDiagnosticSeverity.Warning, TailLost));
    }

    [Fact]
    public void Reports_a_raw_deflate_stream_cut_short_beside_its_missing_header()
    {
        // Raw deflate has no checksum, so a cut is always data lost. A single byte is too short to be told
        // from a zlib header, and is read as one.
        var plain = ContentStream(200);
        var compressed = CompressRaw(plain);
        var failures = new List<string>();

        foreach (var cut in Cuts(compressed.Length + 1))
        {
            var diagnostics = new PdfDiagnostics();
            var decoded = Decode(compressed.AsSpan(0, cut).ToArray(), PdfName.FlateDecode, diagnostics).ToArray();
            var expected = cut switch
            {
                1 => Report(PdfDiagnosticSeverity.Warning, TailLost),
                _ when cut == compressed.Length => Report(PdfDiagnosticSeverity.Repair, NotZlib),
                _ => Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " + Report(PdfDiagnosticSeverity.Warning, TailLost),
            };

            if (!plain.AsSpan().StartsWith(decoded) || Describe(diagnostics) != expected)
            {
                failures.Add($"cut at {cut} of {compressed.Length}: {decoded.Length} bytes, [{Describe(diagnostics)}]");
            }
        }

        failures.Should().BeEmpty();
    }

    [Fact]
    public void Reads_a_whole_raw_deflate_stream_followed_by_other_bytes_as_whole()
    {
        var plain = ContentStream(200);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode([.. CompressRaw(plain), 0x01, 0x02, 0x03, 0x04], PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Repair, NotZlib));
    }

    [Theory]
    [InlineData(0xBB)]
    [InlineData(0x20)]
    public void Reports_a_zlib_header_that_asks_for_a_preset_dictionary_instead_of_throwing(int flags)
    {
        // A PDF stream cannot supply a preset dictionary. Its zlib raises an IOException rather than an
        // InvalidDataException for a header that asks for one; it escaped the filter, and a document whose
        // object stream or cross-reference stream began so could not be opened at all.
        var compressed = Compress(ContentStream(50), CompressionLevel.Optimal);
        compressed[1] = (byte)flags;
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(compressed, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(compressed, "data nothing could decode is left encoded");
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, NotDecoded));
    }

    [Fact]
    public void Decodes_damaged_data_with_nowhere_to_report_it()
    {
        // A stream built in memory and decoded without diagnostics has no document to report to: it decodes
        // as far as it goes all the same, and nothing is thrown for want of a report.
        var plain = ContentStream(100);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        byte[][] damaged =
        [
            compressed.AsSpan(0, compressed.Length / 2).ToArray(),
            compressed.AsSpan(0, compressed.Length - ChecksumLength).ToArray(),
            NineBitCodes(256, 'A', 300),
        ];

        foreach (var data in damaged)
        {
            var dictionary = new PdfDictionary();
            dictionary.Set(PdfName.Filter, data.Length < 16 ? PdfName.LZWDecode : PdfName.FlateDecode);
            var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(data));

            var decoded = stream.Decode();

            decoded.Length.Should().BeGreaterThan(0);
        }
    }

    [Fact]
    public void Never_takes_raw_deflate_that_ran_out_for_a_zlib_stream_that_lost_its_checksum()
    {
        // Four bytes that are not a zlib header, read as raw deflate: a stored block that ran out. Past its
        // first two bytes lies an empty last block, which a zlib stream's body could be — but raw deflate has
        // no checksum to lose.
        var diagnostics = new PdfDiagnostics();

        Decode([0x00, 0x00, 0x03, 0x00], PdfName.FlateDecode, diagnostics);

        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " + Report(PdfDiagnosticSeverity.Warning, TailLost));
    }

    [Theory]
    [InlineData(0, ChecksumMissing)]
    [InlineData(1, TailLost)]
    [InlineData(100, TailLost)]
    public void Reports_a_zlib_stream_after_white_space_that_ends_early(int bytesBeforeTheChecksum, string report)
    {
        // A generator that miscounts /Length leaves white space before the header; the stream after it is
        // judged like any other.
        var plain = ContentStream(500);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        var cut = compressed.Length - ChecksumLength - bytesBeforeTheChecksum;
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode([0x0D, 0x0A, .. compressed.AsSpan(0, cut)], PdfName.FlateDecode, diagnostics).ToArray();

        plain.AsSpan().StartsWith(decoded).Should().BeTrue();
        if (bytesBeforeTheChecksum == 0)
        {
            decoded.Length.Should().Be(plain.Length);
        }

        var severity = report == ChecksumMissing ? PdfDiagnosticSeverity.Repair : PdfDiagnosticSeverity.Warning;
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " + Report(severity, report));
    }

    [Theory]
    [MemberData(nameof(Payloads))]
    public void Keeps_all_of_a_zlib_stream_whose_checksum_is_wrong_and_reports_the_disagreement(string payload, byte[] plain)
    {
        // A whole checksum that disagrees with whole data: the framework throws from the read that meets it, and
        // what that read decoded was lost with it — all of it for data one read takes, which was left encoded. The
        // body read again as raw deflate reads to its end, so every byte is kept, as other readers keep it; the
        // disagreement is a warning of its own, which says some of the data may be wrong, since it may be wrong
        // anywhere — or, of data that decoded to nothing, only that it did. Whatever the stream's length took in
        // after the checksum changes nothing.
        var compressed = WithWrongChecksum(Compress(plain, CompressionLevel.Optimal));
        byte[][] tails = [[], [0x0A], [0x0D], [0x0D, 0x0A]];
        var failures = new List<string>();

        foreach (var tail in tails)
        {
            var diagnostics = new PdfDiagnostics();
            var decoded = Decode([.. compressed, .. tail], PdfName.FlateDecode, diagnostics).ToArray();

            if (!decoded.AsSpan().SequenceEqual(plain) || Describe(diagnostics) != ChecksumReport(plain.Length))
            {
                failures.Add($"followed by {Convert.ToHexString(tail)}: {decoded.Length} bytes, [{Describe(diagnostics)}]");
            }
        }

        failures.Should().BeEmpty($"{payload} decoded whole");
    }

    [Fact]
    public void Decodes_a_short_zlib_stream_whose_checksum_is_wrong_rather_than_leaving_it_encoded()
    {
        // The inflater takes the whole of it at once, and decodes it in the one read that meets the checksum: that
        // read lost everything, and the data was left encoded as if nothing could decode it.
        var plain = ContentStream(100);
        var compressed = WithWrongChecksum(Compress(plain, CompressionLevel.Optimal));
        compressed.Length.Should().BeLessThan(InflaterInput);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(compressed, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(ChecksumReport(plain.Length));
    }

    [Fact]
    public void Keeps_every_byte_decoded_before_the_fault_of_a_stream_that_turns_corrupt_and_says_where_it_lies()
    {
        // 131,071 zeros take a few hundred bytes of input and two reads of 64 KB: the read that met the fault had
        // decoded the last 65,535, and lost them. Read again one byte at a time through the input the fault was met
        // in, the stream keeps all of them. The fault lies in the byte after the flushed zeros, which the stream
        // was made to hold: that is the one reported, among all the data.
        var plain = new byte[131_071];
        var data = CorruptAfter(plain, out var faultAt, after: [0x00, 0x00, 0x00]);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, plain.Length)));
    }

    [Fact]
    public void Keeps_what_decoded_before_a_fault_in_the_first_input_the_inflater_took_rather_than_leaving_it_encoded()
    {
        // The whole stream is one input and one read: the read that met the fault lost everything before it, and
        // the data was left encoded as if nothing could decode it.
        var plain = ContentStream(50);
        var data = CorruptAfter(plain, out var faultAt);
        data.Length.Should().BeLessThan(InflaterInput);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, plain.Length)));
    }

    [Fact]
    public void A_flate_stream_that_keeps_one_byte_says_so_in_the_singular()
    {
        // One byte decodes, then a checksum disagrees with it, or the data turns corrupt: each report says what it kept in
        // the singular (#241).
        byte[] plain = [(byte)'A'];
        var data = CorruptAfter(plain, out var faultAt);
        var mismatched = new PdfDiagnostics();
        var corrupt = new PdfDiagnostics();

        Decode(WithWrongChecksum(Compress(plain, CompressionLevel.Optimal)), PdfName.FlateDecode, mismatched).ToArray().Should().Equal(plain);
        Decode(data, PdfName.FlateDecode, corrupt).ToArray().Should().Equal(plain);

        Describe(mismatched).Should().Be(Report(
            PdfDiagnosticSeverity.Warning,
            "A Flate stream's checksum disagrees with the 1 byte its data decoded to; it was kept, and may be wrong.",
            PdfDiagnosticCodes.FilterChecksumMismatch));
        Describe(corrupt).Should().Be(Report(
            PdfDiagnosticSeverity.Warning,
            $"A Flate stream is corrupt at byte {faultAt} of its {data.Length}; the 1 byte decoded before the fault was found was kept."));
    }

    [Theory]
    [InlineData("78DA030000000002")]
    [InlineData("789C0300FFFFFFFF")]
    [InlineData("789C010000FFFF00000002")]
    public void A_flate_stream_that_decodes_to_nothing_against_a_wrong_checksum_says_it_decoded_to_nothing(string hex)
    {
        // A last block that is empty, fixed or stored, then a checksum other than empty data's: nothing decoded, so nothing
        // kept may be wrong, and the report says only that the data decoded to nothing, not that all of no bytes were kept.
        var diagnostics = new PdfDiagnostics();

        Decode(Convert.FromHexString(hex), PdfName.FlateDecode, diagnostics).ToArray().Should().BeEmpty();

        Describe(diagnostics).Should().Be(Report(
            PdfDiagnosticSeverity.Warning,
            "A Flate stream's checksum disagrees with its data, which decoded to nothing.",
            PdfDiagnosticCodes.FilterChecksumMismatch));
    }

    [Fact]
    public void Leaves_encoded_a_stream_that_turns_corrupt_before_anything_decodes()
    {
        // A header, then a first block deflate does not define: nothing decoded before the fault, read any way.
        byte[] data = [0x78, 0x9C, UndefinedBlock, 0x00, 0x00, 0x00];
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(data, "data nothing could decode is left encoded");
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, NotDecoded));
    }

    [Theory]
    [InlineData("raw deflate")]
    [InlineData("zlib after white space")]
    public void Keeps_what_decoded_before_the_fault_of_a_stream_that_is_not_zlib_as_the_file_wrote_it(string form)
    {
        // Raw deflate is read again one byte at a time from the input the fault was met in, as a zlib body is; zlib
        // after white space as zlib is. The byte reported counts from the start of the data the filter was given,
        // the white space included.
        var plain = ContentStream(3000);
        var raw = CorruptAfter(plain, out var rawFault, zlib: false);
        var zlib = CorruptAfter(plain, out var zlibFault);
        var (data, faultAt) = form == "raw deflate" ? (raw, rawFault) : ([0x0D, 0x0A, .. zlib], zlibFault + 2);
        data.Length.Should().BeGreaterThan(InflaterInput, "the fault must lie past the first input the inflater takes");
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(
            Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " + Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, plain.Length)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_zlib_after_white_space_rather_than_the_bytes_raw_deflate_decodes_from_it_before_a_fault(bool corrupt)
    {
        // A line feed reads as the first byte of a block of fixed codes, which decodes a byte from the white space and
        // the header after it before it faults. Once lost with the read that met the fault, that byte is now kept:
        // the zlib stream after the white space reads further, whole or up to a fault of its own, and is taken over
        // it.
        var plain = Encoding.ASCII.GetBytes("Hello, PDF filters!Hello, PDF filters!Hello, PDF filters!");
        var faultAt = 0;
        var zlib = corrupt ? CorruptAfter(plain, out faultAt, level: CompressionLevel.SmallestSize) : Compress(plain, CompressionLevel.SmallestSize);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode([0x0A, 0x20, .. zlib], PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(
            Report(PdfDiagnosticSeverity.Repair, NotZlib) +
            (corrupt ? "; " + Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt + 2, zlib.Length + 2, plain.Length)) : string.Empty));
    }

    [Fact]
    public void Keeps_raw_deflate_that_starts_with_a_line_feed_over_the_few_bytes_a_zlib_header_after_it_passes_for()
    {
        // A block of fixed codes that holds six bytes, then a flush: its first byte is a line feed, and the two after it
        // pass for a zlib header, behind which the bytes decode to four bytes before they fault — long before the raw
        // deflate, which goes on with a content stream and turns corrupt at its end. The reading that goes further is
        // what the data is: the zlib reading after the white space is not taken over it.
        byte[] head = [0x0A, 0x08, 0x5B, 0x72, 0xD2, 0xFF, 0x22, 0x00, 0x00, 0x00, 0xFF, 0xFF];
        byte[] headPlain = [0x50, 0x56, 0xA4, 0xC9, 0x4F, 0xD1];
        var content = ContentStream(3000);
        byte[] data = [.. head, .. CorruptAfter(content, out var contentFault, zlib: false)];
        FlateFilter.HasPlainZlibHeader(data.AsSpan(1)).Should().BeTrue();
        FlateFilter.TryDecode(data.AsMemory(1), out var passedFor, out _, out var passedForEnding, out var passedForFault, out _, int.MaxValue)
            .Should().BeTrue();
        passedForEnding.Should().Be(FlateEnding.Corrupt);
        passedFor.Length.Should().BeLessThan(headPlain.Length);
        passedForFault.Should().BeLessThan(head.Length + 4, "the zlib reading faults within the first bytes after the head");
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal([.. headPlain, .. content]);
        Describe(diagnostics).Should().Be(
            Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " +
            Report(PdfDiagnosticSeverity.Warning, CorruptAt(head.Length + contentFault, data.Length, headPlain.Length + content.Length)));
    }

    [Theory]
    [InlineData(false, 0, "An ASCIIHex stream holds a byte that encodes nothing, at byte 1 of its 10; it was passed over.")]
    [InlineData(true, 0, "An ASCIIHex stream holds a byte that encodes nothing, at byte 1 of its 10; it was passed over.")]
    [InlineData(true, ChecksumLength, "An ASCIIHex stream holds a byte that encodes nothing, at byte 1 of its 10; it was passed over.")]
    [InlineData(true, ChecksumLength + 2, "An ASCIIHex stream holds a byte that encodes nothing in the part of its data read, at byte 1; it was passed over.")]
    public void A_filter_after_a_flate_body_that_ended_is_given_data_whose_end_is_the_file_s(bool endHidden, int cut, string expected)
    {
        // /Filter [/FlateDecode /ASCIIHexDecode] over zlib of x41424344>, a stray x first, whose end the caller says is
        // hidden or not, and which loses its checksum, or more. A deflate body that ended decoded whole: the ASCIIHex data is
        // whole, and its fault is reported with its length, its end the file's; one cut short leaves the ASCIIHex data's end
        // the cut's (#401).
        var dictionary = new PdfObjectParser("<< /Filter [/FlateDecode /ASCIIHexDecode] >>"u8.ToArray()).ParseObject().AsDictionary().Required();
        var data = Compress("x41424344>"u8.ToArray(), CompressionLevel.Optimal);
        var diagnostics = new PdfDiagnostics();

        _ = PdfFilterPipeline.Decode(
            new PdfStream(dictionary, PdfStreamData.FromMemory(data.AsMemory(0, data.Length - cut))), diagnostics, endHidden, reachedBefore: false, out _, out var cutByGuard, out _);

        diagnostics.Where(entry => entry.Message.StartsWith("An ASCIIHex", StringComparison.Ordinal)).Select(entry => entry.Message).Should().Equal(expected);
        cutByGuard.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reads_raw_deflate_that_starts_with_a_byte_of_white_space_as_raw_deflate(bool corrupt)
    {
        // Bytes that do not compress are stored: the first block, not the last, starts with a zero byte, which is
        // white space. Nothing after it reads as zlib, and the data is raw deflate, whole or turned corrupt.
        var plain = RandomBytes(100_000);
        var faultAt = 0;
        var data = corrupt ? CorruptAfter(plain, out faultAt, zlib: false) : CompressRaw(plain);
        data[0].Should().Be(0x00);
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        Describe(diagnostics).Should().Be(
            Report(PdfDiagnosticSeverity.Repair, NotZlib) +
            (corrupt ? "; " + Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, plain.Length)) : string.Empty));
    }

    [Fact]
    public void Keeps_exactly_what_decoded_before_a_block_deflate_does_not_define_wherever_the_inflater_meets_it()
    {
        // Data of any kind and length, compressed at any level and flushed to a byte boundary, then a block deflate
        // does not define: whatever read and whichever input of the inflater's the fault falls in, the data is kept
        // whole, and the fault is reported at the byte after it — both known from how the stream was made, not from
        // how it was read. Raw deflate, and zlib after white space, alike.
        var cases =
            from length in Gen.Choose(1, 200_000)
            from text in Gen.Elements(true, false)
            from level in Gen.Elements(CompressionLevel.Optimal, CompressionLevel.Fastest, CompressionLevel.NoCompression, CompressionLevel.SmallestSize)
            from form in Gen.Elements("zlib", "raw deflate", "zlib after white space")
            from last in Gen.Elements(true, false)
            from after in Gen.Choose(0, 16)
            select (length, text, level, form, last, after);

        Check.One(Properties(100), Prop.ForAll(cases.ToArbitrary(), c =>
        {
            var plain = c.text ? Text(c.length) : RandomBytes(c.length);
            var data = CorruptAfter(plain, out var faultAt, zlib: c.form != "raw deflate", c.level, new byte[c.after], c.last);
            var expected = Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, plain.Length));

            if (c.form == "zlib after white space")
            {
                data = [0x0D, 0x0A, .. data];
                expected = Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt + 2, data.Length, plain.Length));
            }

            if (c.form != "zlib")
            {
                expected = Report(PdfDiagnosticSeverity.Repair, NotZlib) + "; " + expected;
            }

            var diagnostics = new PdfDiagnostics();
            var decoded = Decode(data, PdfName.FlateDecode, diagnostics);

            return decoded.Span.SequenceEqual(plain) && Describe(diagnostics) == expected;
        }));
    }

    [Fact]
    public void Keeps_all_of_any_zlib_stream_whose_checksum_is_wrong()
    {
        // Data of any kind and length, compressed at any level, one byte of its checksum wrong, and what a stream's
        // length often takes in after it: all of it is kept, and the disagreement reported — or, where the byte made
        // wrong is a carriage return turned into a line feed, repaired (#142).
        var cases =
            from length in Gen.Choose(0, 200_000)
            from text in Gen.Elements(true, false)
            from level in Gen.Elements(CompressionLevel.Optimal, CompressionLevel.Fastest, CompressionLevel.NoCompression, CompressionLevel.SmallestSize)
            from wrong in Gen.Choose(1, ChecksumLength)
            from flip in Gen.Choose(1, 255)
            from tail in Gen.Elements(Array.Empty<byte>(), [0x0A], [0x0D], [0x0D, 0x0A])
            select (length, text, level, wrong, flip, tail);

        Check.One(Properties(100), Prop.ForAll(cases.ToArbitrary(), c =>
        {
            var plain = c.text ? Text(c.length) : RandomBytes(c.length);
            var compressed = Compress(plain, c.level);
            var undone = compressed[^c.wrong] == 0x0D && (compressed[^c.wrong] ^ c.flip) == 0x0A;
            compressed[^c.wrong] ^= (byte)c.flip;
            var diagnostics = new PdfDiagnostics();

            var decoded = Decode([.. compressed, .. c.tail], PdfName.FlateDecode, diagnostics);

            return decoded.Span.SequenceEqual(plain) &&
                (undone ? diagnostics.Single().Severity == PdfDiagnosticSeverity.Repair : Describe(diagnostics) == ChecksumReport(plain.Length));
        }));
    }

    [Fact]
    public void A_chain_of_filters_decodes_to_its_data_or_to_the_start_of_it_with_the_guard_alone_reported()
    {
        // Any chain of the filters the library decodes, over any data, under any bound: what comes back is the data,
        // whole and with nothing reported when the bound holds every filter's output — the filters before the last
        // together, the last alone —, and otherwise the start of it, with the guard reported once and nothing the reader
        // cut taken for damage (#166, #199).
        string[] names = ["FlateDecode", "LZWDecode", "ASCII85Decode", "ASCIIHexDecode", "RunLengthDecode"];
        var cases =
            from length in Gen.Choose(0, 600)
            from text in Gen.Elements(true, false)
            from chain in Gen.Choose(1, 4).SelectMany(count => Gen.ArrayOf(Gen.Elements(names), count))
            from bound in Gen.Frequency((3, Gen.Choose(1, 3_000)), (1, Gen.Constant(1 << 20)))
            select (length, text, chain, bound);

        Check.One(Properties(300), Prop.ForAll(cases.ToArbitrary(), c =>
        {
            var plain = c.text ? Text(c.length) : RandomBytes(c.length);
            var layers = new List<byte[]> { plain };

            for (var step = c.chain.Length - 1; step >= 0; step--)
            {
                var inner = layers[^1];
                layers.Add(c.chain[step] switch
                {
                    "FlateDecode" => Compress(inner, CompressionLevel.Optimal),
                    "LZWDecode" => LzwEncode(inner),
                    _ => Encode(inner, c.chain[step]),
                });
            }

            // layers[^1] is the data as written; what the filters before the last pass along are the layers between.
            var passed = 0L;

            for (var layer = 1; layer < layers.Count - 1; layer++)
            {
                passed += layers[layer].Length;
            }

            var diagnostics = new PdfDiagnostics();
            var decoded = DecodeChainWithin(layers[^1], c.bound, diagnostics, [.. c.chain.Select(PdfName.Get)]).ToArray();
            var codes = diagnostics.Select(d => d.Code).ToArray();
            var holds = passed <= c.bound && plain.Length <= c.bound;

            return holds
                ? decoded.AsSpan().SequenceEqual(plain) && codes.Length == 0
                : plain.AsSpan().StartsWith(decoded) && codes.SequenceEqual([PdfDiagnosticCodes.LimitDecodedStream]);
        }));
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("corrupt")]
    public void Reading_damaged_data_again_up_to_the_bound_reports_only_the_bound(string damage)
    {
        // The reading that met the fault kept less than the bound, and reading again reaches it. That stops short of
        // the fault, which is never seen: only the reader's guard is reported, as for any data that reaches it.
        var (data, bound) = BoundByReadingAgain(damage);
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeWithin(data, bound, diagnostics);

        decoded.Length.Should().Be(bound);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("corrupt")]
    public void Reading_damaged_data_again_up_to_the_bound_throws_when_the_document_asked_for_it(string damage)
    {
        var (data, bound) = BoundByReadingAgain(damage);
        var diagnostics = new PdfDiagnostics();

        var thrown = FluentActions.Invoking(() => DecodeWithin(data, bound, diagnostics, throwOnLimit: true))
            .Should().Throw<PdfLimitExceededException>().Which;

        thrown.Code.Should().Be(PdfDiagnosticCodes.LimitDecodedStream);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("sound")]
    [InlineData("checksum")]
    [InlineData("corrupt")]
    public void Reading_damaged_data_again_allocates_no_second_output_and_sound_data_nothing_to_read_it_again_with(string damage)
    {
        // Within a bound equal to what 2 MB of data that does not compress decode to, the output is one array of
        // exactly that size, handed back as it is. Sound data allocates what the least decoding of it does — that
        // array and one inflater's own objects — and the stream it is read from. Data read again after a fault — its
        // body as raw deflate, then one byte at a time — adds what it decodes to the same array: give or take the
        // inflaters' own objects, it allocates what sound data does, neither a second output nor a copy of its input.
        // That sound data is read once the margin cannot show: a second reading costs a few hundred bytes, its input
        // pooled and its inflater's state native. The count of reads below shows it.
        // The data whose checksum is wrong is stored and holds no line ending but in its checksum, so that the search for
        // an end-of-line edit that makes it agree (#142) has next to nothing to try: what that search allocates is held
        // by a test of its own.
        const int Length = 2 * 1024 * 1024;
        var plain = RandomBytes(Length);
        var sound = Compress(plain, CompressionLevel.Optimal);
        var data = damage switch
        {
            "sound" => sound,
            "checksum" => WithWrongChecksum(Compress(WithoutLineEndings(plain), CompressionLevel.NoCompression)),
            _ => CorruptAfter(plain, out _),
        };
        LeastAllocation(sound, Length);
        DecodeWithin(data, Length, new PdfDiagnostics());

        var least = LeastAllocation(sound, Length);
        var allocated = LeastAllocated(reports => DecodeWithin(data, Length, reports), out var decoded, out var diagnostics);
        var excess = allocated - least;

        decoded.Length.Should().Be(Length);
        diagnostics.Select(d => d.Code).Should().NotContain(PdfDiagnosticCodes.LimitDecodedStream);
        excess.Should().BeLessThan(damage == "sound" ? 1024 : 16 * 1024);
    }

    [Fact]
    public void Tries_raw_deflate_that_starts_with_white_space_and_turns_corrupt_as_zlib_after_it_only_behind_a_zlib_header()
    {
        // Bytes that do not compress are stored, and raw deflate of them starts with a zero byte, which is white space;
        // turned corrupt, it is read as zlib after the white space only when a zlib header follows, and none does here.
        // Within a bound equal to what the data decodes to, it allocates the output it keeps, and the one the zlib
        // reading from its first byte takes before it meets the header: not a third, which a zlib reading after the
        // white space would take before it met its header.
        const int Length = 2 * 1024 * 1024;
        var plain = RandomBytes(Length);
        var data = CorruptAfter(plain, out _, zlib: false);
        data[0].Should().Be(0x00);
        FlateFilter.HasPlainZlibHeader(data.AsSpan(1)).Should().BeFalse();
        var least = LeastAllocation(Compress(plain, CompressionLevel.Optimal), Length);
        DecodeWithin(data, Length, new PdfDiagnostics());

        var allocated = LeastAllocated(reports => DecodeWithin(data, Length, reports), out var decoded, out _);
        var excess = allocated - least;

        decoded.ToArray().Should().Equal(plain);
        excess.Should().BeLessThan(Length + (16 * 1024));
    }

    [Fact]
    public void Reads_sound_data_once()
    {
        // The inflater takes its input a piece at a time, and each piece is one look at the memory behind the data:
        // one reading of 2 MB takes 257 pieces, and a second would take as many again. A few looks more are the
        // filter's own, at the data's first bytes.
        var sound = Compress(RandomBytes(2 * 1024 * 1024), CompressionLevel.Optimal);
        using var memory = new UnexposedMemory(sound);

        var decoded = DecodeWithin(memory.Memory, int.MaxValue, new PdfDiagnostics());

        decoded.Length.Should().Be(2 * 1024 * 1024);
        memory.Looks.Should().BeLessThanOrEqualTo(Pieces(sound.Length) + 4);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_again_a_byte_at_a_time_only_the_piece_of_input_the_fault_was_met_in(bool zlib)
    {
        // 2 MB that do not compress, turned corrupt at their end: read again after the fault, the data is handed over
        // at full speed up to the piece the fault was met in, and a byte at a time through that piece alone — never
        // more than one, whatever the data's length. Each reading at full speed takes as many pieces as the first;
        // zlib's body is read again once more than raw deflate.
        var plain = RandomBytes(2 * 1024 * 1024);
        var data = CorruptAfter(plain, out var faultAt, zlib);
        using var memory = new UnexposedMemory(data);

        FlateFilter.TryDecode(memory.Memory, out var decoded, out _, out var ending, out var reported, out _, int.MaxValue)
            .Should().BeTrue();

        decoded.Should().Equal(plain);
        ending.Should().Be(FlateEnding.Corrupt);
        reported.Should().Be(faultAt);
        memory.Looks.Should().BeLessThanOrEqualTo((3 * Pieces(data.Length)) + FlateInput.ChunkLength + 16);
    }

    [Fact]
    public void A_cut_stream_that_reaches_the_bound_reports_the_bound_and_one_whose_rest_fits_reports_the_cut()
    {
        // Decoding that stops at the bound never reaches the end of the data, so it cannot say the data was
        // cut: only the reader's limit is reported. A bound exactly as large as what the cut data decodes
        // to holds all of it, and the cut is reported.
        var compressed = Compress(ContentStream(2000), CompressionLevel.Optimal);
        var cut = compressed.AsSpan(0, compressed.Length / 2).ToArray();
        var decodedLength = Decode(cut, PdfName.FlateDecode, new PdfDiagnostics()).Length;
        var belowIt = new PdfDiagnostics();
        var atIt = new PdfDiagnostics();

        var bounded = DecodeWithin(cut, decodedLength - 1, belowIt);
        var fitting = DecodeWithin(cut, decodedLength, atIt);

        bounded.Length.Should().Be(decodedLength - 1);
        belowIt.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
        fitting.Length.Should().Be(decodedLength);
        Describe(atIt).Should().Be(Report(PdfDiagnosticSeverity.Warning, TailLost));
    }

    [Fact]
    public void Telling_a_lost_checksum_from_lost_data_keeps_nothing_it_decodes_the_second_time()
    {
        // A zlib stream that ran out is read again as raw deflate to learn whether its last block was whole.
        // That second reading keeps nothing, and copies nothing: decoding 2 MB of data that does not compress,
        // whose checksum is missing, allocates what decoding them whole does, give or take the inflater's own
        // objects — not a second output, nor a copy of the 2 MB body.
        const int Length = 2 * 1024 * 1024;
        var compressed = Compress(RandomBytes(Length), CompressionLevel.Optimal);
        var withoutChecksum = compressed.AsSpan(0, compressed.Length - ChecksumLength).ToArray();
        Decode(compressed, PdfName.FlateDecode, new PdfDiagnostics());

        var whole = LeastAllocated(reports => Decode(compressed, PdfName.FlateDecode, reports), out _, out _);
        var cut = LeastAllocated(reports => Decode(withoutChecksum, PdfName.FlateDecode, reports), out var decoded, out var diagnostics);
        var excess = cut - whole;

        excess.Should().BeLessThan(16 * 1024);
        decoded.Length.Should().Be(Length);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Repair, ChecksumMissing));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_body_is_whole_only_when_it_reaches_the_end_of_its_last_block(int bytesCut, bool whole)
    {
        var plain = ContentStream(500);
        var body = CompressRaw(plain);

        FlateFilter.IsWholeDeflate(body.AsMemory(0, body.Length - bytesCut), plain.Length, new byte[1024], out _, out _)
            .Should().Be(whole);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void A_body_is_not_the_one_read_first_when_it_decodes_to_another_length(int difference)
    {
        // The body read again is the data the zlib reading decoded; decoding to more or to less, it is not.
        var plain = ContentStream(500);

        FlateFilter.IsWholeDeflate(CompressRaw(plain), plain.Length + difference, new byte[64], out _, out _)
            .Should().BeFalse();
    }

    [Fact]
    public void A_body_that_is_not_deflate_is_not_whole()
    {
        FlateFilter.IsWholeDeflate(new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }, 0, new byte[64], out _, out _).Should().BeFalse();
    }

    [Fact]
    public void The_flate_input_says_the_end_was_asked_past_only_when_bytes_were_asked_for_there()
    {
        using var input = new FlateInput("abcde"u8.ToArray());
        var buffer = new byte[3];

        input.Read(buffer, 0, 3).Should().Be(3);
        input.Read(buffer.AsSpan()).Should().Be(2);
        buffer.AsSpan(0, 2).ToArray().Should().Equal("de"u8.ToArray());
        input.ReadPastEnd.Should().BeFalse("the reader took the last byte, and asked for nothing after it");

        input.Read(buffer, 0, 0).Should().Be(0);
        input.ReadPastEnd.Should().BeFalse("asking for nothing is not asking past the end");

        input.Read(buffer, 0, 3).Should().Be(0);
        input.ReadPastEnd.Should().BeTrue();
    }

    [Fact]
    public void The_flate_input_reads_memory_that_no_array_holds_as_it_is()
    {
        // Encoded data can come from a file's own buffer rather than an array; it is read in place.
        using var owner = new UnexposedMemory("abc"u8.ToArray());
        System.Runtime.InteropServices.MemoryMarshal.TryGetArray<byte>(owner.Memory, out _).Should().BeFalse();
        using var input = new FlateInput(owner.Memory);
        var buffer = new byte[8];

        input.Read(buffer.AsSpan()).Should().Be(3);
        buffer.AsSpan(0, 3).ToArray().Should().Equal("abc"u8.ToArray());
        input.CanSeek.Should().BeFalse();
        input.CanWrite.Should().BeFalse();
    }

    [Fact]
    public void The_flate_input_only_reads_forward()
    {
        // The inflater reads its input once, from the start: the stream neither seeks, nor says its length or
        // position, nor takes writes, and flushing it does nothing.
        using var input = new FlateInput("abc"u8.ToArray());

        input.CanRead.Should().BeTrue();
        FluentActions.Invoking(() => input.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Position).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Position = 1).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.SetLength(1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Write([1], 0, 1)).Should().Throw<NotSupportedException>();
        input.Flush();
        input.ReadByte().Should().Be('a');
    }

    [Fact]
    public void The_flate_input_hands_its_bytes_over_one_at_a_time_from_where_it_is_told_and_says_where_the_last_started()
    {
        using var input = new FlateInput("abcdefgh"u8.ToArray(), slowFrom: 5);
        var buffer = new byte[4];

        input.Read(buffer, 0, 4).Should().Be(4);
        input.LastReadStart.Should().Be(0);
        input.Read(buffer, 0, 4).Should().Be(1, "a read at full speed stops where reading one byte at a time starts");
        input.LastReadStart.Should().Be(4);
        input.Read(buffer, 0, 4).Should().Be(1);
        buffer[0].Should().Be((byte)'f');
        input.LastReadStart.Should().Be(5);
        input.BytesRead.Should().Be(6);

        input.Read(buffer, 0, 4).Should().Be(1);
        input.Read(buffer, 0, 4).Should().Be(1);
        input.Read(buffer, 0, 4).Should().Be(0);
        input.ReadPastEnd.Should().BeTrue();
        input.BytesRead.Should().Be(8);
        input.LastReadStart.Should().Be(7, "asking past the end hands nothing over");
    }

    [Fact]
    public void The_flate_input_hands_over_no_more_than_a_piece_at_once_however_much_is_asked_for()
    {
        // The piece is what the framework's inflater asks for at once; a reader that asked for more would make the
        // part read again a byte at a time after a fault longer, and it is not given more.
        using var input = new FlateInput(new byte[(3 * FlateInput.ChunkLength) + 1]);
        var buffer = new byte[4 * FlateInput.ChunkLength];

        input.Read(buffer.AsSpan()).Should().Be(FlateInput.ChunkLength);
        input.Read(buffer.AsSpan()).Should().Be(FlateInput.ChunkLength);
        input.LastReadStart.Should().Be(FlateInput.ChunkLength);
    }

    [Theory]
    [InlineData(new byte[] { 0x78, 0x9C }, true)]
    [InlineData(new byte[] { 0x78, 0xDA }, true)]
    [InlineData(new byte[] { 0x08, 0x1D }, true)]
    [InlineData(new byte[] { 0x78 }, false)]
    [InlineData(new byte[] { 0x79, 0x18 }, false)]
    [InlineData(new byte[] { 0x88, 0x1C }, false)]
    [InlineData(new byte[] { 0x78, 0x9D }, false)]
    [InlineData(new byte[] { 0x78, 0xBB }, false)]
    public void A_zlib_header_is_read_past_only_with_deflate_a_window_of_at_most_32_KB_a_check_that_holds_and_no_preset_dictionary(
        byte[] header,
        bool plain)
    {
        // Deflate, a window of 256 bytes to 32 KB, a check that holds, and no preset dictionary. A byte alone is
        // refused, and each of the other refused headers fails one of these alone.
        FlateFilter.HasPlainZlibHeader(header).Should().Be(plain);
    }

    /// <summary>Codes after the table was cleared and 'A' and 'B' read: 258 is "AB", and 259 the next to define.</summary>
    [Theory]
    [InlineData(258, "ABABC", -1)]
    [InlineData(259, "ABBBC", -1)]
    [InlineData(260, "AB", 260)]
    [InlineData(511, "AB", 511)]
    public void Decodes_an_lzw_code_up_to_the_next_one_to_define_and_stops_at_any_past_it(int code, string expected, int undefined)
    {
        // Code 259 is the one the encoder was defining when it used it: the previous sequence and its own
        // first byte. Any code past it has no meaning yet; decoding it as if it were 259 made up data.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(NineBitCodes(256, 'A', 'B', code, 'C', 257), PdfName.LZWDecode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        Describe(diagnostics).Should().Be(undefined < 0 ? string.Empty : Report(PdfDiagnosticSeverity.Warning, LzwUndefined(undefined)));
    }

    /// <summary>
    /// Codes after a table that held "AB", "BC" and "CD" was cleared and 'X' read: 258 is again the next to define,
    /// while the table still holds what it defined before the clear.
    /// </summary>
    [Theory]
    [InlineData(258, "ABCDXXXY", -1)]
    [InlineData(259, "ABCDX", 259)]
    [InlineData(260, "ABCDX", 260)]
    public void Decodes_nothing_the_table_held_before_it_was_cleared(int code, string expected, int undefined)
    {
        // A clear starts the table again but leaves its old entries in place: 258 after it is the sequence
        // being defined, "XX", not the "AB" it held before, and 259 and 260 are not defined at all.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(NineBitCodes(256, 'A', 'B', 'C', 'D', 256, 'X', code, 'Y', 257), PdfName.LZWDecode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        Describe(diagnostics).Should().Be(undefined < 0 ? string.Empty : Report(PdfDiagnosticSeverity.Warning, LzwUndefined(undefined)));
    }

    [Fact]
    public void Extends_a_longer_sequence_with_its_first_byte_when_its_code_is_the_one_being_defined()
    {
        // 'A', 'B', then 258 ("AB") defines 259 as "BA"; 260 is being defined by that very sequence: "AB" and
        // its own first byte, "ABA" — not its last.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(NineBitCodes(256, 'A', 'B', 258, 260, 257), PdfName.LZWDecode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be("ABABABA");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Reads_an_lzw_stream_whose_code_width_grows_on_time_when_it_says_so()
    {
        // /EarlyChange 0 grows the code width one code later than the default. Read with the default, the
        // same data is read at the wrong width from the 511th code on.
        var plain = ContentStream(40);
        var encoded = LzwEncode(plain, earlyChange: 0);
        var parameters = new PdfDictionary();
        parameters.Set(PdfName.EarlyChange, PdfInteger.Create(0));
        var onTime = new PdfDiagnostics();

        var decoded = Decode(encoded, PdfName.LZWDecode, onTime, parameters).ToArray();
        var early = Decode(encoded, PdfName.LZWDecode, new PdfDiagnostics()).ToArray();

        decoded.Should().Equal(plain);
        onTime.Should().BeEmpty();
        early.Should().NotEqual(plain);
    }

    [Fact]
    public void Decodes_no_flate_data_to_nothing_whole_and_sound()
    {
        // Decoding stops before a filter is given nothing to decode, so only a caller of the filter itself meets this:
        // no data is no damage.
        FlateFilter.TryDecode(ReadOnlyMemory<byte>.Empty, out var decoded, out var repaired, out var ending, out var faultAt, out var limited, 16)
            .Should().BeTrue();

        decoded.Should().BeEmpty();
        (repaired, ending, faultAt, limited).Should().Be((false, FlateEnding.Whole, 0, false));
    }

    [Fact]
    public void Gives_a_dictionary_of_parameters_beside_a_chain_to_its_flate_and_its_lzw_steps_alike()
    {
        // [/FlateDecode /LZWDecode] beside one dictionary, which serves every step: the LZW step reads its /EarlyChange 0
        // from it though a Flate step read the dictionary first, and the data decodes whole.
        var plain = ContentStream(40);
        var dictionary = new PdfObjectParser("<< /Filter [/FlateDecode /LZWDecode] /DecodeParms << /EarlyChange 0 >> >>"u8.ToArray())
            .ParseObject().AsDictionary().Required();
        var encoded = Compress(LzwEncode(plain, earlyChange: 0), CompressionLevel.Optimal);
        var diagnostics = new PdfDiagnostics();

        var decoded = new PdfStream(dictionary, PdfStreamData.FromMemory(encoded)).Decode(diagnostics);

        decoded.ToArray().Should().Equal(plain);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/EarlyChange 4294967296", "lzw", "/EarlyChange 4294967296, which ISO 32000-1 does not allow; it was read as 1.")]
    [InlineData("/EarlyChange -4294967296.0", "lzw", "/EarlyChange -4294967296, which ISO 32000-1 does not allow; it was read as 1.")]
    [InlineData("/Predictor 4294967297 /Columns 4", "png", "/Predictor 4294967297, which ISO 32000-1 does not allow; it was read as a PNG predictor.")]
    public void Reads_a_parameter_past_an_int_as_the_int_nearest_it_rather_than_its_low_bits(string entries, string data, string given)
    {
        // A multiple of 2^32 narrowed to an int is 0, and 2^32 + 1 is 1: /EarlyChange 4294967296 read as 0, and a
        // /Predictor of 4294967297 as no predictor. Neither value is the one its low bits name: an /EarlyChange that is
        // not 0 is 1, and a predictor past an int is a PNG one, whose rows are undone. Neither is a value ISO 32000-1
        // allows, which is reported (#162).
        byte[] rows = [2, 1, 2, 3, 4, 2, 1, 1, 1, 1];
        var plain = ContentStream(40);
        var dictionary = new PdfObjectParser(Encoding.ASCII.GetBytes($"<< /Filter /{(data == "lzw" ? "LZWDecode" : "FlateDecode")} /DecodeParms << {entries} >> >>"))
            .ParseObject().AsDictionary().Required();
        var encoded = data == "lzw" ? LzwEncode(plain) : Compress(rows, CompressionLevel.Optimal);
        var diagnostics = new PdfDiagnostics();

        var decoded = new PdfStream(dictionary, PdfStreamData.FromMemory(encoded)).Decode(diagnostics);

        decoded.ToArray().Should().Equal(data == "lzw" ? plain : [1, 2, 3, 4, 2, 3, 4, 5]);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, "The /DecodeParms entry gives " + given, PdfDiagnosticCodes.FilterParametersInvalid));
    }

    [Theory]
    [InlineData("4294967300")]
    [InlineData("4294967300.0")]
    public void Reads_columns_past_an_int_as_the_most_an_int_holds_rather_than_their_low_bits(string columns)
    {
        // /Columns 2^32 + 4 narrowed to an int is 4, and the rows would be undone as rows of four: the parameters describe
        // rows wider than the data holds, which is said, and the data is left as decoded.
        byte[] rows = [2, 1, 2, 3, 4, 2, 1, 1, 1, 1];
        var dictionary = new PdfObjectParser(Encoding.ASCII.GetBytes($"<< /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns {columns} >> >>"))
            .ParseObject().AsDictionary().Required();
        var diagnostics = new PdfDiagnostics();

        var decoded = new PdfStream(dictionary, PdfStreamData.FromMemory(Compress(rows, CompressionLevel.Optimal))).Decode(diagnostics);

        decoded.ToArray().Should().Equal(rows);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.FilterFailed);
    }

    [Theory]
    [InlineData(258)]
    [InlineData(300)]
    public void Stops_at_an_lzw_code_used_with_nothing_before_it_to_define_it_from(int code)
    {
        // The first code of the data, with no clear before it, has no previous sequence: even the next code
        // to define means nothing.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(NineBitCodes(code, 'A', 257), PdfName.LZWDecode, diagnostics);

        decoded.Length.Should().Be(0);
        Describe(diagnostics).Should().Be(Report(PdfDiagnosticSeverity.Warning, LzwUndefined(code)));
    }

    [Theory]
    [InlineData("whole", "ABAB", PdfDiagnosticSeverity.Repair, "An LZW stream ends without its end-of-data code; it decoded to the end of its data.")]
    [InlineData("set bits", "ABAB", PdfDiagnosticSeverity.Warning, "An LZW stream ends without its end-of-data code, inside a code, whose bits were dropped; data may have been lost.")]
    [InlineData("whole byte", "ABCDEFG", PdfDiagnosticSeverity.Warning, "An LZW stream ends without its end-of-data code, inside a code, whose bits were dropped; data may have been lost.")]
    public void Decodes_an_lzw_stream_without_its_end_of_data_code_to_its_end_and_says_whether_a_code_was_cut(
        string tail, string expected, PdfDiagnosticSeverity severity, string message)
    {
        // Without the end-of-data code, data that lost its tail after a whole code cannot be told from data whose encoder
        // left the code out; qpdf, like this reader, decodes both to their end. The format asks for the code all the same,
        // as it asks ASCII85, ASCIIHex and RunLength for their end markers (#141): nothing decoded is known lost, a repair.
        // An encoder pads the last code to the byte with zero bits, so a bit that is set past the last code, or a whole
        // byte no code completes, is part of a code the data lost: a warning.
        var data = tail switch
        {
            "whole" => NineBitCodes(256, 'A', 'B', 258),
            "set bits" => NineBitCodes(256, 'A', 'B', 258, 'B')[..^1],
            _ => [.. NineBitCodes(256, 'A', 'B', 'C', 'D', 'E', 'F', 'G'), 0x00],
        };
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.LZWDecode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(severity);
        report.Code.Should().Be(PdfDiagnosticCodes.FilterFailed);
        report.Message.Should().Be(message);
    }

    [Fact]
    public void Decodes_an_lzw_stream_whose_codes_grow_past_nine_bits_without_a_word()
    {
        // Past 511 codes each is read ten bits wide. A decoder that grew its width a code too late or too
        // early would read codes past the next one to define, and report sound data as corrupt.
        var plain = ContentStream(40);
        var encoded = LzwEncode(plain);
        encoded.Length.Should().BeGreaterThan(512 * 9 / 8, "the data must use codes past nine bits");
        var sound = new PdfDiagnostics();

        Decode(encoded, PdfName.LZWDecode, sound).ToArray().Should().Equal(plain);

        sound.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7~>", "Hello World")]
    [InlineData("ASCII85Decode", "87cUR D]i,\"\r\nEbo7 ~\n>\r\n", "Hello World")]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7~>xyz{", "Hello World")]
    [InlineData("ASCII85Decode", "8\07cURD]i,\"Ebo7~>", "Hello World")]
    [InlineData("ASCIIHexDecode", "48 65\n6c\t6C 6F>", "Hello")]
    [InlineData("ASCIIHexDecode", "48656C6C6F\0>", "Hello")]
    [InlineData("ASCIIHexDecode", "48656C6C6F>GG", "Hello")]
    [InlineData("ASCIIHexDecode", "48656C6C6>", "Hell`")]
    public void Decodes_sound_text_data_and_what_follows_its_end_marker_in_silence(string filter, string encoded, string expected)
    {
        // White space, NUL among it, may stand anywhere, between the ~ and the > of the end marker too; an odd digit
        // before the marker is completed with a 0, as the format says; and what follows the marker is no part of the data,
        // as no other reader reports it either (#141).
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(Encoding.Latin1.GetBytes(encoded), PdfName.Get(filter), diagnostics);

        Encoding.Latin1.GetString(decoded.Span).Should().Be(expected);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Decodes_sound_run_length_data_and_what_follows_its_end_of_data_byte_in_silence()
    {
        // qpdf decodes past the end-of-data byte; this reader stops there, as MuPDF does, and says nothing of what follows.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode([0x01, 0x48, 0x49, 0xFC, 0x41, 0x80, 0x6A, 0x75, 0x6E, 0x6B], PdfName.RunLengthDecode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be("HIAAAAA");
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ASCII85Decode", "87cURD]{i,\"Ebo7~>", "Hello World", "An ASCII85 stream holds a byte that encodes nothing, at byte 8 of its 17; it was passed over.")]
    [InlineData("ASCII85Decode", "87cUzRD]i,\"Ebo7~>", "Hello World", "An ASCII85 stream holds a byte that encodes nothing, at byte 5 of its 17; it was passed over.")]
    [InlineData("ASCII85Decode", "87c{URD]i,v\"Ebo7~>", "Hello World", "An ASCII85 stream holds 2 bytes that encode nothing, the first at byte 4 of its 18; they were passed over.")]
    [InlineData("ASCIIHexDecode", "4865G6C6C6F>", "Hello", "An ASCIIHex stream holds a byte that encodes nothing, at byte 5 of its 12; it was passed over.")]
    public void Passes_over_the_bytes_that_encode_nothing_and_reports_where_the_first_lies(string filter, string encoded, string expected, string message)
    {
        // A byte outside the alphabet, or a z inside a group, which only a group's start may hold, encodes nothing where
        // it stands. qpdf and MuPDF stop there and keep what decoded before; this reader passes over it, as it always did,
        // and now says so (#141): what the rest decodes to may not be what was encoded.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(Encoding.ASCII.GetBytes(encoded), PdfName.Get(filter), diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Code.Should().Be(PdfDiagnosticCodes.FilterFailed);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("uuuuu~>", "08780EC4", "An ASCII85 stream holds a group whose value does not fit in four bytes, ending at byte 5 of its 7; it was decoded to the four low-order bytes of its value, which may be wrong.")]
    [InlineData("uuuu~>", "08780E", "An ASCII85 stream holds a group whose value does not fit in four bytes, ending at byte 4 of its 6; it was decoded to the four low-order bytes of its value, which may be wrong.")]
    [InlineData("uuuuuuuuuu~>", "08780EC408780EC4", "An ASCII85 stream holds 2 groups whose values do not fit in four bytes, the first ending at byte 5 of its 12; each was decoded to the four low-order bytes of its value, which may be wrong.")]
    public void Reports_an_ascii85_group_whose_value_does_not_fit_in_four_bytes(string encoded, string expected, string message)
    {
        // Five digits reach 85^5 - 1, past 2^32 - 1, which ISO 32000-1 makes an error. Every reader measured decodes such a
        // group to the four low-order bytes of its value, and so does this one; a last group short of five is completed
        // with u, and may overflow too.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(Encoding.ASCII.GetBytes(encoded), PdfName.ASCII85Decode, diagnostics);

        Convert.ToHexString(decoded.Span).Should().Be(expected);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("87cUR~xD]i,\"Ebo7~>", "Hell", PdfDiagnosticSeverity.Warning, "An ASCII85 stream holds a ~ that no > follows, at byte 6 of its 18; decoding stopped there, and what follows was not decoded.")]
    [InlineData("87cURD]i,\"Ebo7~", "Hello World", PdfDiagnosticSeverity.Repair, "An ASCII85 stream ends on a ~ that no > follows; it decoded to the end of its data.")]
    [InlineData("<~87cURD]i,\"Ebo7~>", "Hello World", PdfDiagnosticSeverity.Repair, "An ASCII85 stream starts with the <~ PostScript writes and PDF does not; it was passed over.")]
    [InlineData("87cURD]i,\"E~>", "Hello Wo", PdfDiagnosticSeverity.Warning, "An ASCII85 stream ends, before the ~ that closes it, with a group of a single digit, which encodes no byte; it was dropped.")]
    public void Reads_an_ascii85_marker_out_of_place_as_other_readers_do_and_reports_it(
        string encoded, string expected, PdfDiagnosticSeverity severity, string message)
    {
        // A ~ ends the data, whatever follows it, as qpdf and MuPDF end it: what came after it is lost, unless nothing did.
        // The <~ PostScript opens its data with is passed over and the data read as meant, where qpdf and MuPDF read
        // nothing. A single digit encodes no byte, and is dropped as every reader drops it.
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(Encoding.ASCII.GetBytes(encoded), PdfName.ASCII85Decode, diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(severity);
        report.Code.Should().Be(PdfDiagnosticCodes.FilterFailed);
        report.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("ASCII85Decode", "87cURD]i,\"", "48656C6C6F20576F", PdfDiagnosticSeverity.Repair, "An ASCII85 stream ends without its ~> end marker; it decoded to the end of its data.")]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7", "48656C6C6F20576F726C64", PdfDiagnosticSeverity.Warning, "An ASCII85 stream ends without its ~> end marker, inside a group of 4 digits; the group was completed as a last one is, and data may have been lost.")]
    [InlineData("ASCII85Decode", "87cURD]i,\"E", "48656C6C6F20576F", PdfDiagnosticSeverity.Warning, "An ASCII85 stream ends without its ~> end marker, after a group of a single digit, which encodes no byte; it was dropped, and data may have been lost.")]
    [InlineData("ASCIIHexDecode", "48656C6C6F", "48656C6C6F", PdfDiagnosticSeverity.Repair, "An ASCIIHex stream ends without its > end marker; it decoded to the end of its data.")]
    [InlineData("ASCIIHexDecode", "48656C6C6", "48656C6C60", PdfDiagnosticSeverity.Warning, "An ASCIIHex stream ends without its > end marker, after a digit without its pair; it was completed with a 0 as a last one is, and data may have been lost.")]
    [InlineData("RunLengthDecode", "hex:014849", "4849", PdfDiagnosticSeverity.Repair, "A RunLength stream ends without its end-of-data byte; it decoded to the end of its data.")]
    [InlineData("RunLengthDecode", "hex:044849", "4849", PdfDiagnosticSeverity.Warning, "A RunLength stream ends inside a run of 5 bytes, of which it holds 2; they were kept, and data may have been lost.")]
    [InlineData("RunLengthDecode", "hex:0248", "48", PdfDiagnosticSeverity.Warning, "A RunLength stream ends inside a run of 3 bytes, of which it holds 1; it was kept, and data may have been lost.")]
    [InlineData("RunLengthDecode", "hex:01484902", "4849", PdfDiagnosticSeverity.Warning, "A RunLength stream ends after the length of a run of 3 bytes, without any of them; data may have been lost.")]
    [InlineData("RunLengthDecode", "hex:014849FE", "4849", PdfDiagnosticSeverity.Warning, "A RunLength stream ends after the length of a run, without the byte the run repeats; data may have been lost.")]
    [InlineData("RunLengthDecode", "hex:01484900", "4849", PdfDiagnosticSeverity.Warning, "A RunLength stream ends after the length of a run of 1 byte, without that byte; data may have been lost.")]
    public void Decodes_data_without_its_end_marker_to_its_end_and_says_whether_any_may_be_lost(
        string filter, string encoded, string expected, PdfDiagnosticSeverity severity, string message)
    {
        // No reader measured reports a missing end marker, and each decodes such data to its end, as this one does. The
        // format asks for the marker all the same (#141): data that ends after a whole unit lost nothing anyone can tell,
        // a repair; data that ends inside one was likely cut short, and the unit is completed, or dropped, as a last one
        // is — a warning.
        var diagnostics = new PdfDiagnostics();
        var data = encoded.StartsWith("hex:", StringComparison.Ordinal) ? Convert.FromHexString(encoded[4..]) : Encoding.ASCII.GetBytes(encoded);

        var decoded = Decode(data, PdfName.Get(filter), diagnostics);

        Convert.ToHexString(decoded.Span).Should().Be(expected);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(severity);
        report.Code.Should().Be(PdfDiagnosticCodes.FilterFailed);
        report.Message.Should().Be(message);
    }

    [Fact]
    public void Reports_each_kind_of_fault_of_ascii85_data_once_however_often_the_data_holds_it()
    {
        // An introducer, bytes passed over, a group past four bytes, and no end marker after a part of a group: each kind
        // once, however often the data repeats it, the counts in its own report.
        var diagnostics = new PdfDiagnostics();

        Decode("<~87{cURuuuuu{D]i,\"Ebo7"u8.ToArray(), PdfName.ASCII85Decode, diagnostics);

        diagnostics.Select(d => $"{d.Severity} {d.Message}").Should().Equal(
            "Repair An ASCII85 stream starts with the <~ PostScript writes and PDF does not; it was passed over.",
            "Warning An ASCII85 stream holds 2 bytes that encode nothing, the first at byte 5 of its 23; they were passed over.",
            "Warning An ASCII85 stream holds a group whose value does not fit in four bytes, ending at byte 13 of its 23; it was decoded to the four low-order bytes of its value, which may be wrong.",
            "Warning An ASCII85 stream ends without its ~> end marker, inside a group of 4 digits; the group was completed as a last one is, and data may have been lost.");
    }

    [Fact]
    public void Counts_the_bytes_a_report_names_in_the_data_its_own_filter_was_given()
    {
        // The ASCII85 data travels in hex: the byte the report names is the ASCII85 filter's, in what the hex decoded to.
        var diagnostics = new PdfDiagnostics();
        var hex = Convert.ToHexString("87cURD]{i,\"Ebo7~>"u8) + ">";

        var decoded = DecodeChainWithin(Encoding.ASCII.GetBytes(hex), 1 << 20, diagnostics, PdfName.ASCIIHexDecode, PdfName.ASCII85Decode);

        Encoding.ASCII.GetString(decoded.Span).Should().Be("Hello World");
        diagnostics.Select(d => d.Message).Should().Equal(
            "An ASCII85 stream holds a byte that encodes nothing, at byte 8 of its 17; it was passed over.");
    }

    [Theory]
    [InlineData("ASCII85Decode", "hex:3837635552445D692C2245626F37", 10, "Hello Worl")]
    [InlineData("LZWDecode", "hex:8010485020", 2, "AB")]
    public void Reports_no_missing_end_marker_where_a_filter_stopped_at_the_bound_completing_its_last_unit(
        string filter, string encoded, int bound, string expected)
    {
        // ASCII85 data without its ~> reads to its end, and the group it completes there is what passes the bound; an LZW
        // stream without its end-of-data code stops at the bound before its data runs out. Either way the end is the
        // guard's.
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Convert.FromHexString(encoded[4..]), bound, diagnostics, PdfName.Get(filter));

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData("window")]
    [InlineData("filter before")]
    [InlineData("own bound")]
    public void Reports_no_missing_greater_than_sign_where_the_reader_cut_ascii85_data_after_its_tilde(string cut)
    {
        // The ~> closes the data, and the reader's cut falls between its two characters: the data MaxStreamLength lets the
        // reader read ends on the ~, or the hex filter before stops at the bound there. Or the filter stops at its own bound
        // in its last group, after the ~ was read. What lies past a cut is the guard's, and only the guard is reported
        // (#199).
        const string Encoded = "87cURD]i,\"Ebo7~>";
        var diagnostics = new PdfDiagnostics();
        string[] expected;

        if (cut == "window")
        {
            var file = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .Stream(3, "/Filter /ASCII85Decode", Encoded + new string(' ', 400))
                .BuildClassic(rootNumber: 1);
            var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = Encoded.Length - 1 } };
            using var document = new PdfReader(options).Open(file);

            Encoding.ASCII.GetString(document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(diagnostics).Span).Should().Be("Hello World");

            // The guard is reported once in the document's diagnostics, as the reader reads the data, and in the caller's own,
            // as decoding meets the cut.
            expected = [PdfDiagnosticCodes.LimitStreamLength];
            document.Diagnostics.Select(d => d.Code).Should().Equal(expected);
            diagnostics.Select(d => d.Code).Should().Equal(expected);
            return;
        }

        var decoded = cut == "filter before"
            ? DecodeChainWithin(Encoding.ASCII.GetBytes(Convert.ToHexString(Encoding.ASCII.GetBytes(Encoded)) + ">"), Encoded.Length - 1, diagnostics, PdfName.ASCIIHexDecode, PdfName.ASCII85Decode)
            : DecodeChainWithin(Encoding.ASCII.GetBytes(Encoded[..^1]), 10, diagnostics, PdfName.ASCII85Decode);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(cut == "filter before" ? "Hello World" : "Hello Worl");
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData("ASCIIHexDecode", "4G1424344G4G5>", 2, "4142", "An ASCIIHex stream holds a byte that encodes nothing before decoding stopped at the bound, at byte 2; it was passed over.")]
    [InlineData("ASCIIHexDecode", "4G1G424344>", 2, "4142", "An ASCIIHex stream holds 2 bytes that encode nothing before decoding stopped at the bound, the first at byte 2; they were passed over.")]
    [InlineData("ASCII85Decode", "uuuuu87cUR~>", 4, "08780EC4", "An ASCII85 stream holds a group whose value does not fit in four bytes before decoding stopped at the bound, ending at byte 5; it was decoded to the four low-order bytes of its value, which may be wrong.")]
    [InlineData("ASCII85Decode", "uuuuuuuuuu87cUR~>", 8, "08780EC408780EC4", "An ASCII85 stream holds 2 groups whose values do not fit in four bytes before decoding stopped at the bound, the first ending at byte 5; each was decoded to the four low-order bytes of its value, which may be wrong.")]
    public void Says_the_faults_a_filter_stopped_at_the_bound_counted_are_those_of_the_part_it_read(
        string filter, string encoded, int bound, string expected, string message)
    {
        // The bytes past the bound are not read: the count covers the part read, and the report says so, the guard's beside
        // it, and gives no length, which a decoding of more or less of the same data would give otherwise (#283).
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Encoding.ASCII.GetBytes(encoded), bound, diagnostics, PdfName.Get(filter));

        Convert.ToHexString(decoded.Span).Should().Be(expected);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.FilterFailed, PdfDiagnosticCodes.LimitDecodedStream);
        diagnostics[0].Message.Should().Be(message);
    }

    [Theory]
    [InlineData("ASCII85Decode")]
    [InlineData("ASCIIHexDecode")]
    [InlineData("RunLengthDecode")]
    [InlineData("LZWDecode")]
    public void Reports_no_missing_end_marker_where_a_filter_stopped_decoding_at_the_bound(string filter)
    {
        // A filter stopped at MaxDecodedStreamLength reads no further: the end of its data is the guard's, which is
        // reported, and the marker missing from it says nothing of the file.
        var plain = Text(400);
        var encoded = filter == "LZWDecode" ? LzwEncode(plain) : Encode(plain, filter);
        var unmarked = filter switch
        {
            "ASCII85Decode" => encoded[..^2],
            "ASCIIHexDecode" or "RunLengthDecode" => encoded[..^1],
            _ => encoded,
        };
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(unmarked, 100, diagnostics, PdfName.Get(filter));

        decoded.ToArray().Should().Equal(plain.AsSpan(0, 100).ToArray());
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData("RunLengthDecode", 41, false)]
    [InlineData("LZWDecode", 41, false)]
    [InlineData("ASCII85Decode", 41, false)]
    [InlineData("ASCII85Decode", 41, true)]
    [InlineData("RunLengthDecode", 41, true)]
    public void Reports_no_end_marker_a_guard_of_the_reader_cut_off_and_a_fault_in_what_it_read(string filter, int characters, bool stray)
    {
        // The data travels in hex, the reader's guard cutting it after the given number of digits: the filter behind the
        // hex is given data the reader cut, whose end, and whose missing marker, are the guard's. A byte that encodes
        // nothing in the part the reader read is the file's, and is reported beside the guard.
        var plain = Text(300);
        var inner = filter == "LZWDecode" ? LzwEncode(plain) : Encode(plain, filter);

        if (stray)
        {
            // A byte past every alphabet, early in the data the hex carries: ASCII85 passes over it; RunLength copies it
            // into a run, which the format allows, and reports nothing.
            inner = [.. inner[..3], 0x7B, .. inner[3..]];
        }

        var hex = Convert.ToHexString(inner) + ">";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, $"/Filter [/ASCIIHexDecode /{filter}]", hex)
            .BuildClassic(rootNumber: 1);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = characters } };

        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        string[] expected = stray && filter == "ASCII85Decode"
            ? [PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.FilterFailed]
            : [PdfDiagnosticCodes.LimitStreamLength];
        document.Diagnostics.Select(d => d.Code).Should().Equal(expected);
    }

    /// <summary>Damaged data a producer wrote whole, with a /Length that matches it: each report, its severity and message.</summary>
    public static TheoryData<string, bool> DocumentDamages => new()
    {
        { "tail", false }, { "tail", true },
        { "checksum", false }, { "checksum", true },
        { "wrong checksum", false }, { "wrong checksum", true },
        { "corrupt", false }, { "corrupt", true },
        { "lzw", false }, { "lzw", true },
    };

    [Theory]
    [MemberData(nameof(DocumentDamages))]
    public void Reports_a_document_s_damaged_stream_where_its_data_starts(string damage, bool callerCollects)
    {
        // The report goes where the caller asks, or to the document when the caller passes nowhere, and names
        // where the data starts. The data travels in hex, so that the file stays text.
        var plain = ContentStream(100);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        var corrupt = CorruptAfter(plain, out var faultAt);
        var (filter, data, code, severity, message) = damage switch
        {
            "tail" => ("/FlateDecode", compressed.AsSpan(0, compressed.Length / 2).ToArray(), PdfDiagnosticCodes.FilterFailed, PdfDiagnosticSeverity.Warning, TailLost),
            "checksum" => ("/FlateDecode", compressed.AsSpan(0, compressed.Length - ChecksumLength).ToArray(), PdfDiagnosticCodes.FilterFailed, PdfDiagnosticSeverity.Repair, ChecksumMissing),
            "wrong checksum" => ("/FlateDecode", WithWrongChecksum(compressed), PdfDiagnosticCodes.FilterChecksumMismatch, PdfDiagnosticSeverity.Warning, ChecksumMismatch(plain.Length)),
            "corrupt" => ("/FlateDecode", corrupt, PdfDiagnosticCodes.FilterFailed, PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, corrupt.Length, plain.Length)),
            _ => ("/LZWDecode", NineBitCodes(256, 'A', 'B', 300, 257), PdfDiagnosticCodes.FilterFailed, PdfDiagnosticSeverity.Warning, LzwUndefined(300)),
        };
        var hex = Convert.ToHexString(data) + ">";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, $"/Filter [/ASCIIHexDecode {filter}]", hex)
            .BuildClassic(rootNumber: 1);
        var dataStart = file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(hex));

        using var document = new PdfReader().Open(file);
        var collected = new PdfDiagnostics();
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(callerCollects ? collected : null);

        decoded.Length.Should().BeGreaterThan(0);
        (callerCollects ? document.Diagnostics : collected).Should().BeEmpty();
        var report = (callerCollects ? collected : document.Diagnostics).Should().ContainSingle().Which;
        report.Code.Should().Be(code);
        report.Severity.Should().Be(severity);
        report.Message.Should().Be(message);
        report.Position.Should().Be(dataStart);
    }

    [Theory]
    [InlineData("checksum")]
    [InlineData("corrupt")]
    [InlineData("tail")]
    public void Counts_the_bytes_a_damaged_stream_kept_before_its_predictor_takes_the_tag_off_each_row(string damage)
    {
        // 200 rows of four bytes, each behind the tag of the PNG predictor that changes nothing: 1,000 bytes decode,
        // and the predictor hands 800 on. The report counts what the Flate data decoded to, the tags included. Data that
        // lost its tail 503 bytes in, three bytes into the 101st row, keeps the two after its tag, the loss the lost tail's
        // to report (#162).
        var rows = new byte[1000];
        var predicted = new byte[800];
        for (var index = 0; index < predicted.Length; index++)
        {
            predicted[index] = (byte)(index * 7);
            rows[(index / 4 * 5) + 1 + (index % 4)] = predicted[index];
        }

        var faultAt = 0;
        var data = damage switch
        {
            "checksum" => WithWrongChecksum(Compress(rows, CompressionLevel.Optimal)),
            "tail" => Compress(rows, CompressionLevel.NoCompression)[..^(ChecksumLength + 497)],
            _ => CorruptAfter(rows, out faultAt),
        };
        var parameters = new PdfDictionary();
        parameters.Set(PdfName.Predictor, PdfInteger.Create(12));
        parameters.Set(PdfName.Columns, PdfInteger.Create(4));
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(data, PdfName.FlateDecode, diagnostics, parameters);

        decoded.ToArray().Should().Equal(damage == "tail" ? predicted[..402] : predicted);
        Describe(diagnostics).Should().Be(damage switch
        {
            "checksum" => ChecksumReport(1000),
            "tail" => Report(PdfDiagnosticSeverity.Warning, TailLost),
            _ => Report(PdfDiagnosticSeverity.Warning, CorruptAt(faultAt, data.Length, 1000)),
        });
    }

    [Fact]
    public void Reports_a_fault_in_the_part_of_a_stream_a_guard_of_the_reader_kept_and_counts_that_part()
    {
        // MaxStreamLength lets the reader read 10,000 bytes of the stream's hex data, well past the byte its Flate data
        // turns corrupt at. The guard is reported, and so is the fault, which lies in bytes the reader read and is the
        // file's: counted in the data the Flate filter was given, the part the guard kept, whose length is the guard's and
        // not given (#283).
        const int Kept = 10_000;
        var plain = ContentStream(200);
        var hex = Convert.ToHexString(CorruptAfter(plain, out var faultAt, after: RandomBytes(60_000))) + ">";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter [/ASCIIHexDecode /FlateDecode]", hex)
            .BuildClassic(rootNumber: 1);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = 2 * Kept } };
        faultAt.Should().BeLessThan(Kept);

        using var document = new PdfReader(options).Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        decoded.ToArray().Should().Equal(plain);
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.FilterFailed);
        document.Diagnostics[^1].Message.Should().Be(CorruptInThePartRead(faultAt, plain.Length));
    }

    [Fact]
    public void Says_nothing_of_the_tail_a_guard_of_the_reader_cut_off()
    {
        // The stream's data runs past what MaxStreamLength lets the reader read: the data is kept as far as the guard
        // allows, and the guard is reported. That the Flate data then runs out is the reader's doing, not the file's.
        var compressed = Compress(RandomBytes(100_000), CompressionLevel.Optimal);
        var hex = Convert.ToHexString(compressed) + ">";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter [/ASCIIHexDecode /FlateDecode]", hex)
            .BuildClassic(rootNumber: 1);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = 64 * 1024 } };

        using var cut = new PdfReader(options).Open(file);
        using var whole = new PdfReader().Open(file);
        cut.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(cut.Diagnostics);
        whole.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(whole.Diagnostics).Length.Should().Be(100_000);

        cut.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitStreamLength);
        whole.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("MaxStreamLength", "ASCIIHexDecode", "41x42", "An ASCIIHex stream holds a byte that encodes nothing in the part of its data read, at byte 3; it was passed over.")]
    [InlineData("MaxStreamLength", "ASCIIHexDecode", "41x4y2", "An ASCIIHex stream holds 2 bytes that encode nothing in the part of its data read, the first at byte 3; they were passed over.")]
    [InlineData("MaxStreamLength", "ASCII85Decode", "uuuuu", "An ASCII85 stream holds a group whose value does not fit in four bytes in the part of its data read, ending at byte 5; it was decoded to the four low-order bytes of its value, which may be wrong.")]
    [InlineData("MaxStreamLength", "ASCII85Decode", "uuuuuuuuuu", "An ASCII85 stream holds 2 groups whose values do not fit in four bytes in the part of its data read, the first ending at byte 5; each was decoded to the four low-order bytes of its value, which may be wrong.")]
    [InlineData("MaxStreamLength", "ASCII85Decode", "!!!!!~x", "An ASCII85 stream holds a ~ that no > follows, at byte 6; decoding stopped there, and what follows was not decoded.")]
    [InlineData("MaxObjectLength", "ASCIIHexDecode", "BT (endstream) Tj ET>", "An ASCIIHex stream holds 2 bytes that encode nothing in the part of its data read, the first at byte 2; they were passed over.")]
    public void Places_a_fault_in_data_a_guard_of_the_reader_cut_without_giving_the_cut_as_the_data_s_length(
        string limit, string filter, string data, string message)
    {
        // MaxStreamLength lets the reader read 50 bytes of the data, which goes on for 200 more; or MaxObjectLength cuts
        // object 4, which holds the stream's /Length, and the data is taken up to the endstream it spells. A fault in the
        // part read is the file's, and reported; how long the data is, the guard hides: the report gives no length, which
        // was once the cut's, and counts what the part read holds, as it says (#283).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var limits = PdfReaderLimits.Default with { MaxStreamLength = 50 };

        if (limit == "MaxObjectLength")
        {
            builder.WithObject(3, $"<< /Filter /{filter} /Length 4 0 R >>\nstream\n{data}\nendstream").WithObject(4, new string(' ', 2000) + data.Length.ToString(CultureInfo.InvariantCulture));
            limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 };
        }
        else
        {
            builder.Stream(3, $"/Filter /{filter}", data + (filter == "ASCIIHexDecode" ? new string('4', 200) + ">" : new string('!', 200) + "~>"));
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(builder.BuildClassic(rootNumber: 1));
        document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode();

        document.Diagnostics.Select(d => d.Code).Should().Equal(
            limit == "MaxObjectLength" ? PdfDiagnosticCodes.LimitObject : PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.FilterFailed);
        document.Diagnostics[^1].Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        document.Diagnostics[^1].Message.Should().Be(message);
    }

    [Theory]
    [InlineData("RunLengthDecode", 1_000, 993)]
    [InlineData("RunLengthDecode", 4_009, 4_000)]
    [InlineData("RunLengthDecode", 1_000_000, 4_000)]
    [InlineData("ASCIIHexDecode", 1_000, 993)]
    [InlineData("ASCIIHexDecode", 4_009, 4_000)]
    [InlineData("ASCII85Decode", 1_000, 993)]
    [InlineData("ASCII85Decode", 4_009, 4_000)]
    public void Says_nothing_of_the_end_of_data_a_filter_before_it_stopped_at_the_bound(string first, int bound, int kept)
    {
        // 4,000 bytes stored in zlib, 4,011 bytes, encoded once more. The first filter stops at the bound in the zlib
        // body, or in its checksum, and Flate decodes what it kept: that the data then runs out is the reader's doing,
        // which the guard reported, not the file's (#199). Within a bound past the data, nothing is reported.
        var plain = ContentStream(1000).AsSpan(0, 4_000).ToArray();
        var zlib = Compress(plain, CompressionLevel.NoCompression);
        zlib.Length.Should().Be(4_011);
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Encode(zlib, first), bound, diagnostics, PdfName.Get(first), PdfName.FlateDecode);

        decoded.ToArray().Should().Equal(plain.AsSpan(0, kept).ToArray());
        diagnostics.Select(d => d.Code).Should().Equal(bound < zlib.Length ? [PdfDiagnosticCodes.LimitDecodedStream] : []);
    }

    [Fact]
    public void Reports_a_fault_in_the_data_a_filter_kept_though_a_filter_before_it_stopped_at_the_bound()
    {
        // The hex stops at the bound past the byte the fault lies in: the fault is in bytes the reader read, and the
        // whole data would meet it at the same point. It is the file's, and is reported beside the guard, in data whose
        // length is the guard's and not given (#283).
        var prefix = RandomBytes(1_000);
        var data = CorruptAfter(prefix, out var faultAt, after: new byte[2_000]);
        var bound = faultAt + 500;
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Encode(data, "ASCIIHexDecode"), bound, diagnostics, PdfName.ASCIIHexDecode, PdfName.FlateDecode);

        decoded.ToArray().Should().Equal(prefix);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.FilterFailed);
        diagnostics[1].Message.Should().Be(CorruptInThePartRead(faultAt, prefix.Length));
    }

    [Fact]
    public void Reports_a_checksum_that_disagrees_with_data_a_filter_kept_whole_though_a_filter_before_it_stopped_at_the_bound()
    {
        // The whole zlib stream lies before where the hex stopped: its checksum is the file's to answer for.
        var plain = RandomBytes(1_000);
        var zlib = WithWrongChecksum(Compress(plain, CompressionLevel.Optimal));
        var bound = zlib.Length + 500;
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Encode([.. zlib, .. new byte[2_000]], "ASCIIHexDecode"), bound, diagnostics, PdfName.ASCIIHexDecode, PdfName.FlateDecode);

        decoded.ToArray().Should().Equal(plain);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.FilterChecksumMismatch);
    }

    [Theory]
    [InlineData("ASCIIHexDecode", "41424344454647>", 3, "A")]
    [InlineData("ASCIIHexDecode", "41424344454647>", 4, "AB")]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7~>", 7, "Hell")]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7~>", 5, "Hell")]
    public void Drops_the_unit_a_filter_before_it_parted_at_the_bound_rather_than_complete_it(
        string second, string encoded, int bound, string expected)
    {
        // The first filter keeps as many characters of the second's data as the bound allows: a hex digit without its
        // pair, or an ASCII85 group short of five, is one the cut parted, and completing it would make up a byte.
        var diagnostics = new PdfDiagnostics();

        var decoded = DecodeChainWithin(Encode(Encoding.ASCII.GetBytes(encoded), "RunLengthDecode"), bound, diagnostics, PdfName.RunLengthDecode, PdfName.Get(second));

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData("ASCIIHexDecode", 41)]
    [InlineData("ASCIIHexDecode", 42)]
    [InlineData("ASCII85Decode", 37)]
    [InlineData("ASCII85Decode", 40)]
    public void Drops_the_unit_a_guard_of_the_reader_parted_rather_than_complete_it(string filter, int characters)
    {
        // MaxStreamLength lets the reader read the given number of characters of the data: a digit without its pair, or a
        // group short of five, is one the guard parted, and what comes back is the start of the data, with the guard alone
        // reported.
        var plain = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("The quick brown fox. ", 20)));
        var encoded = Encoding.ASCII.GetString(Encode(plain, filter));
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, $"/Filter /{filter}", encoded)
            .BuildClassic(rootNumber: 1);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = characters } };

        using var document = new PdfReader(options).Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        var whole = filter == "ASCIIHexDecode" ? characters / 2 : characters / 5 * 4;
        decoded.ToArray().Should().Equal(plain.AsSpan(0, whole).ToArray());
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitStreamLength);
    }

    [Theory]
    [InlineData("ASCIIHexDecode", "4142434>", "ABC@")]
    [InlineData("ASCII85Decode", "87cURD]i,\"Ebo7~>", "Hello World")]
    public void Completes_the_unit_its_end_marker_closes_however_the_reader_cut_the_data_after_it(string filter, string encoded, string expected)
    {
        // The data MaxStreamLength lets the reader read ends a few characters past the end marker: the digit, or the short
        // group, before the marker is the file's last, which the marker closes, and is completed as in data nothing cut.
        var data = encoded + new string(' ', 400);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, $"/Filter /{filter}", data)
            .BuildClassic(rootNumber: 1);
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = encoded.Length + 5 } };

        using var document = new PdfReader(options).Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        Encoding.ASCII.GetString(decoded.Span).Should().Be(expected);
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitStreamLength);
    }

    [Fact]
    public void Undoes_a_predictor_over_the_rows_of_a_bounded_lzw_output_and_the_part_of_the_last_it_holds()
    {
        // Ten PNG-up rows of four bytes, LZW-encoded: the bound cuts LZW's output as it cuts Flate's, and the predictor
        // undoes the whole rows and, of the row cut, what follows its tag byte, with the guard alone reported.
        var predicted = new byte[50];
        for (var row = 0; row < 10; row++)
        {
            predicted[row * 5] = 2;
            for (var column = 1; column < 5; column++)
            {
                predicted[(row * 5) + column] = (byte)column;
            }
        }

        var parameters = new PdfDictionary();
        parameters.Set(PdfName.Predictor, PdfInteger.Create(12));
        parameters.Set(PdfName.Columns, PdfInteger.Create(4));
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.LZWDecode);
        dictionary.Set(PdfName.DecodeParms, parameters);
        var stream = new PdfStream(dictionary, PdfStreamData.FromMemory(LzwEncode(predicted)));
        var failures = new List<string>();

        for (var bound = 1; bound <= 50; bound++)
        {
            var diagnostics = new PdfDiagnostics();
            var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxDecodedStreamLength = bound }, throwOnLimit: false);
            var output = PdfFilterPipeline.Decode(stream, diagnostics, guard).ToArray();
            var expected = Enumerable.Range(0, bound).Where(at => at % 5 != 0).Select(at => (byte)(((at / 5) + 1) * (at % 5))).ToArray();

            if (!output.SequenceEqual(expected) ||
                !diagnostics.Select(d => d.Code).SequenceEqual(bound < 50 ? [PdfDiagnosticCodes.LimitDecodedStream] : []))
            {
                failures.Add($"bound {bound}: [{string.Join(",", output)}], [{string.Join(";", diagnostics.Select(d => d.Code))}]");
            }
        }

        failures.Should().BeEmpty();
    }

    [Fact]
    public void Says_nothing_of_the_end_of_data_a_filter_before_it_stopped_at_the_bound_in_a_document()
    {
        // #199's file: a stream whose first filter stops at the bound the document was opened with, and whose Flate
        // data then runs out, reports the guard alone.
        var plain = ContentStream(1000).AsSpan(0, 4_000).ToArray();
        var runs = Encode(Compress(plain, CompressionLevel.NoCompression), "RunLengthDecode");
        var placeholder = new string('#', runs.Length);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, $"<< /Filter [/RunLengthDecode /FlateDecode] /Length {runs.Length} >>\nstream\n{placeholder}\nendstream")
            .BuildClassic(rootNumber: 1);
        runs.CopyTo(file, file.AsSpan().IndexOf(Encoding.ASCII.GetBytes(placeholder)));
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1_000 } };

        using var document = new PdfReader(options).Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        decoded.Length.Should().Be(993);
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitDecodedStream);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(100)]
    public void Says_nothing_of_a_guard_s_cut_that_falls_in_the_checksum_or_after_the_data(int bytesPastTheBody)
    {
        // The data MaxStreamLength lets the reader read ends 2 bytes into the checksum, or in the white space after
        // the whole zlib stream: a checksum the reader cut is no repair of the file's, and data that ended
        // before the cut is whole. Only the guard is reported.
        var compressed = Compress(ContentStream(200), CompressionLevel.Optimal);
        var hex = Convert.ToHexString(compressed);
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Filter [/ASCIIHexDecode /FlateDecode]", hex + new string(' ', 400) + ">")
            .BuildClassic(rootNumber: 1);
        var bodyEnd = 2 * (compressed.Length - ChecksumLength);
        var cut = bytesPastTheBody < 0 ? bodyEnd + (2 * -bytesPastTheBody) : hex.Length + bytesPastTheBody;
        var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxStreamLength = cut } };

        using var document = new PdfReader(options).Open(file);
        var decoded = document.GetObject(new PdfObjectId(3)).AsStream().Required().Decode(document.Diagnostics);

        decoded.Length.Should().Be(ContentStream(200).Length);
        document.Diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCodes.LimitStreamLength);
    }

    [Theory]
    [InlineData(typeof(InvalidDataException), true)]
    [InlineData(typeof(EndOfStreamException), true)]
    [InlineData(typeof(InvalidOperationException), false)]
    public void Takes_only_the_inflater_s_complaints_about_its_data_as_faults(Type exception, bool fault)
    {
        // zlib raises an IOException for what it cannot go on with, such as a preset dictionary; anything else
        // is not the data's doing, and is not caught.
        FlateFilter.IsInflaterFault((Exception)Activator.CreateInstance(exception)!).Should().Be(fault);
    }

    private static string LzwUndefined(int code) =>
        $"An LZW stream uses code {code}, which it has not defined; what decoded before it was kept.";

    /// <summary>Every cut from one byte to <paramref name="length"/> - 1, or a sample of them that keeps both ends.</summary>
    private static IEnumerable<int> Cuts(int length)
    {
        var step = Math.Max(1, length / 2000);

        for (var cut = 1; cut < length; cut++)
        {
            if (cut <= 64 || cut >= length - 64 || cut % step == 0)
            {
                yield return cut;
            }
        }
    }

    private static string CorruptAt(int faultAt, int encoded, int kept) =>
        $"A Flate stream is corrupt at byte {faultAt} of its {encoded}; the {kept} bytes decoded before the fault was found were kept.";

    private static string CorruptInThePartRead(int faultAt, int kept) =>
        $"A Flate stream is corrupt at byte {faultAt} of the part of its data read; the {kept} bytes decoded before the fault was found were kept.";

    private static string ChecksumMismatch(int decoded) =>
        decoded == 0
            ? "A Flate stream's checksum disagrees with its data, which decoded to nothing."
            : $"A Flate stream's checksum disagrees with the {decoded} bytes its data decoded to; all were kept, and some may be wrong.";

    private static string ChecksumReport(int decoded) =>
        Report(PdfDiagnosticSeverity.Warning, ChecksumMismatch(decoded), PdfDiagnosticCodes.FilterChecksumMismatch);

    private static string Report(PdfDiagnosticSeverity severity, string message, string code = PdfDiagnosticCodes.FilterFailed) =>
        $"{severity} {code}: {message}";

    private static Config Properties(int cases) =>
        Config.QuickThrowOnFailure.WithMaxTest(cases).WithReplay(Seed, Gamma).WithQuietOnSuccess(true);

    /// <summary>
    /// Damaged data whose reading that met the fault keeps less than the bound, and reading again reaches it: a
    /// stream the inflater takes whole, whose checksum is wrong, and 131,071 zeros that turn corrupt, of which the
    /// reading that met the fault kept the first 65,536.
    /// </summary>
    private static (byte[] Data, int Bound) BoundByReadingAgain(string damage)
    {
        if (damage == "checksum")
        {
            var plain = ContentStream(500);
            return (WithWrongChecksum(Compress(plain, CompressionLevel.Optimal)), plain.Length - 1);
        }

        return (CorruptAfter(new byte[131_071], out _), 100_000);
    }

    /// <summary>Decodes <paramref name="data"/> through <paramref name="filters"/>, each bounded at <paramref name="bound"/>.</summary>
    private static ReadOnlyMemory<byte> DecodeChainWithin(byte[] data, int bound, PdfDiagnostics diagnostics, params PdfName[] filters)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray([.. filters]));
        var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxDecodedStreamLength = bound }, throwOnLimit: false);
        return PdfFilterPipeline.Decode(new PdfStream(dictionary, PdfStreamData.FromMemory(data)), diagnostics, guard);
    }

    /// <summary>Encodes <paramref name="data"/> as <paramref name="filter"/> does: RunLength in literal runs, hex, or ASCII85.</summary>
    private static byte[] Encode(byte[] data, string filter)
    {
        if (filter == "ASCIIHexDecode")
        {
            return Encoding.ASCII.GetBytes(Convert.ToHexString(data) + ">");
        }

        var encoded = new List<byte>();

        if (filter == "RunLengthDecode")
        {
            for (var start = 0; start < data.Length; start += 128)
            {
                var run = Math.Min(128, data.Length - start);
                encoded.Add((byte)(run - 1));
                encoded.AddRange(data.AsSpan(start, run).ToArray());
            }

            encoded.Add(0x80);
            return [.. encoded];
        }

        var digits = new byte[5];

        for (var start = 0; start < data.Length; start += 4)
        {
            var count = Math.Min(4, data.Length - start);
            var tuple = 0u;

            for (var i = 0; i < 4; i++)
            {
                tuple = (tuple << 8) | (i < count ? data[start + i] : 0u);
            }

            for (var i = 4; i >= 0; i--)
            {
                digits[i] = (byte)('!' + (tuple % 85));
                tuple /= 85;
            }

            encoded.AddRange(digits.AsSpan(0, count + 1).ToArray());
        }

        encoded.AddRange("~>"u8.ToArray());
        return [.. encoded];
    }

    private static string Describe(PdfDiagnostics diagnostics) =>
        string.Join("; ", diagnostics.Select(d => $"{d.Severity} {d.Code}: {d.Message}"));

    private static ReadOnlyMemory<byte> Decode(byte[] data, PdfName filter, PdfDiagnostics diagnostics, PdfDictionary? parameters = null)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, filter);

        if (parameters is not null)
        {
            dictionary.Set(PdfName.DecodeParms, parameters);
        }

        return new PdfStream(dictionary, PdfStreamData.FromMemory(data)).Decode(diagnostics);
    }

    /// <summary>How many pieces the framework's inflater takes <paramref name="length"/> bytes of input in.</summary>
    private static int Pieces(int length) => (length + FlateInput.ChunkLength - 1) / FlateInput.ChunkLength;

    private static ReadOnlyMemory<byte> DecodeWithin(ReadOnlyMemory<byte> data, int maxLength, PdfDiagnostics diagnostics, bool throwOnLimit = false)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxDecodedStreamLength = maxLength }, throwOnLimit);
        return PdfFilterPipeline.Decode(new PdfStream(dictionary, PdfStreamData.FromMemory(data)), diagnostics, guard);
    }

    private static byte[] ContentStream(int lines)
    {
        var text = new StringBuilder();

        for (var line = 0; line < lines; line++)
        {
            text.Append("BT /F1 12 Tf 72 ").Append(720 - (line % 700)).Append(" Td (Line ").Append(line).Append(" of a content stream) Tj ET\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>The first <paramref name="length"/> bytes of a content stream.</summary>
    private static byte[] Text(int length) => ContentStream((length / 50) + 1)[..length];

    private static byte[] RandomBytes(int length)
    {
        var bytes = new byte[length];
        new Random(32).NextBytes(bytes);
        return bytes;
    }

    private static byte[] Compress(byte[] data, CompressionLevel level)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, level, leaveOpen: true))
        {
            zlib.Write(data);
        }

        // The framework writes nothing at all for nothing; zlib itself writes an empty block and its checksum.
        return compressed.Length == 0 ? [0x78, 0xDA, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01] : compressed.ToArray();
    }

    /// <summary>What decoding zlib data allocates at the least: its output, and one inflater's own objects.</summary>
    private static long LeastAllocation(byte[] compressed, int length) =>
        Allocations.Least(
            () =>
            {
                var output = new byte[length];

                using (var zlib = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress))
                {
                    zlib.ReadExactly(output);
                }

                return output;
            },
            out _);

    /// <summary>
    /// What <paramref name="decode"/> allocates on this thread, as <see cref="Allocations"/> measures it: the least of
    /// three measures that no collection paused. Each measure is given diagnostics of its own, made before it starts.
    /// </summary>
    /// <remarks>
    /// One measure is not enough when the work allocates on the large-object heap: a collection that runs during it now
    /// and then has the thread's count take up to one allocation quantum, some 8 KB, that the thread never used (#247).
    /// The excess only ever adds, so the least of measures no collection paused is what the work allocated, to the byte,
    /// and the margins kept below it still catch a buffer that is no longer pooled.
    /// </remarks>
    private static long LeastAllocated(
        Func<PdfDiagnostics, ReadOnlyMemory<byte>> decode, out ReadOnlyMemory<byte> decoded, out PdfDiagnostics diagnostics) =>
        Allocations.Least(static () => new PdfDiagnostics(), decode, out diagnostics, out decoded);

    /// <summary><paramref name="data"/> with each carriage return and line feed turned into a space.</summary>
    private static byte[] WithoutLineEndings(byte[] data)
    {
        byte[] copy = [.. data];

        for (var i = 0; i < copy.Length; i++)
        {
            copy[i] = copy[i] is 0x0A or 0x0D ? (byte)0x20 : copy[i];
        }

        return copy;
    }

    private static byte[] WithWrongChecksum(byte[] compressed)
    {
        byte[] wrong = [.. compressed];
        wrong[^1] ^= 0xFF;
        return wrong;
    }

    /// <summary>
    /// Compresses <paramref name="prefix"/>, flushed so that its data ends at a byte, then a block of the type deflate
    /// reserves — the last one, or not —, and <paramref name="after"/>: an inflater decodes the whole prefix, and
    /// meets the fault in the byte after it, the <paramref name="faultAt"/>th of the data.
    /// </summary>
    private static byte[] CorruptAfter(
        byte[] prefix,
        out int faultAt,
        bool zlib = true,
        CompressionLevel level = CompressionLevel.Optimal,
        byte[]? after = null,
        bool last = true)
    {
        using var compressed = new MemoryStream();
        using Stream deflate = zlib
            ? new ZLibStream(compressed, level, leaveOpen: true)
            : new DeflateStream(compressed, level, leaveOpen: true);
        deflate.Write(prefix);
        deflate.Flush();
        var flushed = compressed.ToArray();
        faultAt = flushed.Length + 1;
        return [.. flushed, (byte)(last ? UndefinedBlock : UndefinedBlock - 1), .. after ?? []];
    }

    private static byte[] CompressRaw(byte[] data)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return compressed.ToArray();
    }

    /// <summary>
    /// Encodes as the PDF variant of LZW does: a clear first, the end-of-data code last unless
    /// <paramref name="endCode"/> says not to, and the code width growing one code early when
    /// <paramref name="earlyChange"/> is 1. When the table fills, a clear code starts it anew, as encoders write one, unless
    /// <paramref name="clearWhenFull"/> says not to: the codes then go on naming the entries it holds.
    /// </summary>
    internal static byte[] LzwEncode(byte[] data, int earlyChange = 1, bool endCode = true, bool clearWhenFull = true)
    {
        // An entry is keyed by the code of the entry it extends and its last byte.
        var table = new Dictionary<int, int>();
        var codes = new List<(int Code, int Bits)> { (256, 9) };
        var next = 258;
        var bits = 9;
        var current = -1;

        foreach (var value in data)
        {
            if (current < 0)
            {
                current = value;
                continue;
            }

            if (table.TryGetValue((current << 8) | value, out var longer))
            {
                current = longer;
                continue;
            }

            codes.Add((current, bits));

            if (next < 4096)
            {
                table[(current << 8) | value] = next++;

                if (next + earlyChange > 1 << bits && bits < 12)
                {
                    bits++;
                }
            }

            if (clearWhenFull && next == 4095)
            {
                codes.Add((256, bits));
                table.Clear();
                next = 258;
                bits = 9;
            }

            current = value;
        }

        if (current >= 0)
        {
            codes.Add((current, bits));

            // The decoder defines an entry on the last code too, which may widen the end-of-data code.
            if (next < 4096 && ++next + earlyChange > 1 << bits && bits < 12)
            {
                bits++;
            }
        }

        if (endCode)
        {
            codes.Add((257, bits));
        }

        return Pack(codes);
    }

    /// <summary>Packs LZW codes nine bits each, most significant bit first, as the filter reads them.</summary>
    internal static byte[] NineBitCodes(params int[] codes) => Pack([.. codes.Select(code => (code, 9))]);

    private static byte[] Pack(List<(int Code, int Bits)> codes)
    {
        var bytes = new List<byte>();
        var buffer = 0;
        var count = 0;

        foreach (var (code, bits) in codes)
        {
            buffer = (buffer << bits) | code;
            count += bits;

            while (count >= 8)
            {
                bytes.Add((byte)(buffer >> (count - 8)));
                count -= 8;
                buffer &= (1 << count) - 1;
            }
        }

        if (count > 0)
        {
            bytes.Add((byte)(buffer << (8 - count)));
        }

        return [.. bytes];
    }

    /// <summary>Memory that no array is exposed behind, as a file's own buffer may be, and that counts the looks at it.</summary>
    private sealed class UnexposedMemory(byte[] contents) : System.Buffers.MemoryManager<byte>
    {
        /// <summary>Gets how many times the memory was looked at: once each time a span of it was asked for.</summary>
        public int Looks { get; private set; }

        public override Span<byte> GetSpan()
        {
            Looks++;
            return contents;
        }

        public override System.Buffers.MemoryHandle Pin(int elementIndex = 0) => throw new NotSupportedException();

        public override void Unpin()
        {
        }

        protected override void Dispose(bool disposing)
        {
        }
    }
}
