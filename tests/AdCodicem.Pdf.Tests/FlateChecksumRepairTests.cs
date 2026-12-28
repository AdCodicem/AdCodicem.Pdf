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
/// What a zlib checksum says beyond its disagreement (#142, #143): a Flate stream whose checksum an end-of-line conversion
/// broke is repaired by the one edit that makes it agree, within a bound; a stream that ends inside its checksum is
/// compared with the bytes of it it keeps.
/// </summary>
public class FlateChecksumRepairTests
{
    private const string ChecksumPartial =
        "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it.";

    private const ulong Seed = 0x5EED_0142UL;

    /// <summary>The second half of FsCheck's random state, which must be odd.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    /// <summary>The conversions a tool that changes line endings makes, each at the first CR LF of stored data.</summary>
    public static TheoryData<string> Conversions => ["CR LF to LF", "CR to LF", "LF to CR LF", "CR LF to CR"];

    [Theory]
    [MemberData(nameof(Conversions))]
    public void Undoes_the_end_of_line_conversion_that_broke_a_stream_s_checksum_and_keeps_the_data_it_restores(string conversion)
    {
        // Stored data holds the text as it is: the conversion changes the line ending of the first line, the stored block
        // keeps its length, and the data decodes to its end against a checksum that disagrees — four bytes misread where a
        // byte was inserted or replaced, three left where one was dropped. One edit makes it agree again.
        var plain = Lines(40);
        var compressed = Compress(plain, CompressionLevel.NoCompression);
        var cr = compressed.AsSpan().IndexOf(plain.AsSpan(0, 16)) + plain.AsSpan().IndexOf("\r\n"u8);
        var (damaged, edit) = conversion switch
        {
            "CR LF to LF" => (Without(compressed, cr), "a carriage return is inserted before the line feed at byte {0} of its {1}"),
            "CR to LF" => (Replaced(compressed, cr, 0x0A), "the line feed at byte {0} of its {1} is read as a carriage return"),
            "LF to CR LF" => (Inserted(compressed, cr + 1, 0x0D), "the carriage return at byte {0} of its {1}, before a line feed, is dropped"),
            _ => (Without(compressed, cr + 1), "a line feed is inserted after the carriage return at byte {0} of its {1}"),
        };
        var at = conversion == "LF to CR LF" ? cr + 2 : cr + 1;
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(damaged, diagnostics);

        decoded.ToArray().Should().Equal(plain);
        var report = diagnostics.Should().ContainSingle().Which;
        report.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
        report.Code.Should().Be(PdfDiagnosticCode.FilterChecksumMismatch);
        report.Message.Should().Be(
            "A Flate stream's checksum disagreed with its data, and agrees once " +
            string.Format(CultureInfo.InvariantCulture, edit, at, damaged.Length) + ", " +
            $"undoing a conversion of its line endings; the {plain.Length} bytes it then decodes to were kept.");
    }

    [Fact]
    public void Repairs_a_carriage_return_turned_into_a_line_feed_inside_compressed_codes()
    {
        // Data compressed with Huffman codes: a carriage return turned into a line feed changes a code, and the data
        // decodes to something close to what was compressed, or turns corrupt. Wherever it decodes to its end, the checksum
        // finds the byte: what it restores is what was compressed.
        var plain = Text(20_000);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        var repaired = 0;
        var failures = new List<string>();

        for (var i = 2; i < compressed.Length; i++)
        {
            if (compressed[i] != 0x0D)
            {
                continue;
            }

            var diagnostics = new PdfDiagnostics();
            var decoded = Decode(Replaced(compressed, i, 0x0A), diagnostics);
            var codes = diagnostics.Select(d => d.Code).ToArray();

            if (codes.SequenceEqual([PdfDiagnosticCode.FilterChecksumMismatch]))
            {
                repaired += diagnostics.Single().Severity == PdfDiagnosticSeverity.Repair && decoded.Span.SequenceEqual(plain) ? 1 : 0;
                failures.AddRange(diagnostics.Single().Severity == PdfDiagnosticSeverity.Repair ? [] : [$"byte {i}: {diagnostics.Single().Message}"]);
            }
        }

        failures.Should().BeEmpty("every carriage return turned into a line feed that decodes to the end is found");
        repaired.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Takes_no_edit_whose_data_decodes_past_the_bound()
    {
        // Byte 5,404 of this compressed text is a carriage return; turned into a line feed, the data decodes to its end,
        // short of what was compressed, against a checksum that disagrees. Under a bound a byte short of what was
        // compressed, the edit that restores the data decodes past the bound, so its checksum cannot be checked, and it is
        // no repair; without the bound, it is one.
        var plain = Text(65_352);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        compressed[5404].Should().Be(0x0D);
        var damaged = Replaced(compressed, 5404, 0x0A);
        var bounded = new PdfDiagnostics();
        var whole = new PdfDiagnostics();

        var kept = Within(damaged, plain.Length - 1, bounded);
        var repaired = Within(damaged, int.MaxValue, whole);

        kept.Length.Should().BeLessThan(plain.Length);
        bounded.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Code == PdfDiagnosticCode.FilterChecksumMismatch && d.Severity == PdfDiagnosticSeverity.Warning);
        repaired.ToArray().Should().Equal(plain);
        whole.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
    }

    [Fact]
    public void Tries_the_edits_of_a_checksum_whose_deflate_data_ends_where_the_inflater_stopped_taking_bytes()
    {
        // Stored bytes whose deflate data ends exactly at the end of the first piece the inflater takes, and whose checksum
        // holds a carriage return, turned into a line feed: the reading that finds the body whole was handed nothing of the
        // checksum, whose four bytes past it are searched all the same.
        var length = (int)FlateInput.ChunkLength - 5;

        for (var seed = 0; seed < 10_000; seed++)
        {
            var plain = new byte[length];
            new Random(seed).NextBytes(plain);

            // No line ending before the checksum, so that its edits are the first the search tries.
            plain.AsSpan().Replace((byte)0x0A, (byte)0x20);
            plain.AsSpan().Replace((byte)0x0D, (byte)0x20);
            var compressed = Compress(plain, CompressionLevel.NoCompression);
            compressed.Length.Should().Be(2 + FlateInput.ChunkLength + 4, "one stored block holds the bytes");
            var cr = compressed.AsSpan(compressed.Length - 4).IndexOf((byte)0x0D);

            if (cr < 0)
            {
                continue;
            }

            var diagnostics = new PdfDiagnostics();
            var decoded = Decode(Replaced(compressed, compressed.Length - 4 + cr, 0x0A), diagnostics);

            decoded.ToArray().Should().Equal(plain);
            diagnostics.Should().ContainSingle().Which.Message.Should().Contain("is read as a carriage return");
            return;
        }

        Assert.Fail("no checksum held a carriage return");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(30)]
    [InlineData(199)]
    public void Repairs_an_edit_wherever_it_lies_in_stored_text(int line)
    {
        // An edit of stored data that changes its length never falls back in step: each of those after the damage is decoded to
        // the end of the data, which two hundred lines leave the room for.
        var plain = Lines(200);
        var compressed = Compress(plain, CompressionLevel.NoCompression);
        var damage = compressed.AsSpan().IndexOf(plain.AsSpan(0, 16)) +
            Encoding.ASCII.GetString(plain).IndexOf($"\r\nBT (Line {line})", StringComparison.Ordinal);
        var diagnostics = new PdfDiagnostics();

        Decode(Replaced(compressed, damage, 0x0A), diagnostics).ToArray().Should().Equal(plain);

        diagnostics.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
    }


    [Fact]
    public void Leaves_a_stream_whose_damage_lies_past_what_the_search_may_spend_as_it_decoded()
    {
        // Sixty thousand stored line feeds, each of which allows an edit that is decoded to the end of the data: the search, which
        // starts at that end, spends its budget among them, well before the carriage return in their middle, and the edits decoded
        // whole, from the start, spend theirs before it too. The same conversion after them is repaired.
        byte[] plain = [.. Enumerable.Repeat((byte)'\n', 30_000), .. "middle\r\n"u8, .. Enumerable.Repeat((byte)'\n', 30_000), .. "last\r\n"u8];
        var compressed = Compress(plain, CompressionLevel.NoCompression);
        var start = compressed.AsSpan().IndexOf("middle"u8);
        var far = new PdfDiagnostics();
        var near = new PdfDiagnostics();

        var leftAsDecoded = Decode(Replaced(compressed, start + 6, 0x0A), far);
        var repaired = Decode(Replaced(compressed, compressed.AsSpan(0, compressed.Length - 4).LastIndexOf((byte)0x0D), 0x0A), near);

        leftAsDecoded.Length.Should().Be(plain.Length);
        leftAsDecoded.Span.SequenceEqual(plain).Should().BeFalse();
        far.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        far.Single().Message.Should().Be(
            $"A Flate stream's checksum disagrees with the {plain.Length} bytes its data decoded to; all were kept, and some may be wrong.");
        repaired.ToArray().Should().Equal(plain);
        near.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
    }


    [Fact]
    public void Allocates_no_more_for_a_search_than_its_pooled_arrays()
    {
        // A megabyte of text, its checksum wrong in a way no edit undoes: some 1,600 bytes are edited, and no edit keeps an
        // output, a copy of the data, an inflater or an exception. The search's arrays are the pool's, whose arrays of 32 and
        // 64 KB the tests running beside this one may all have taken: the budget has room for the search's own, and none for a
        // hundred bytes an edit.
        var plain = Text(1024 * 1024);
        var sound = Compress(plain, CompressionLevel.Optimal);
        byte[] damaged = [.. sound];
        damaged[^1] ^= 1;
        Decode(damaged, new PdfDiagnostics()).Length.Should().Be(plain.Length);

        var decoding = Allocations.Least(static () => new PdfDiagnostics(), diagnostics => Decode(sound, diagnostics.Required()), out var none, out _);
        var searching = Allocations.Least(static () => new PdfDiagnostics(), diagnostics => Decode(damaged, diagnostics.Required()), out var reports, out _);

        none.Should().BeEmpty();
        reports.Should().ContainSingle().Which.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        (searching - decoding).Should().BeLessThan(160 * 1024);
    }


    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Compares_a_stream_that_ends_inside_its_checksum_with_the_bytes_of_it_it_keeps(int kept)
    {
        // The bytes kept agree: a repair, nothing lost. One of them wrong: the disagreement #56 reports, all of the data
        // kept — three bytes are searched for an edit first, which finds none.
        var plain = Text(5_000);
        var compressed = Compress(plain, CompressionLevel.Optimal);
        var cut = compressed.AsSpan(0, compressed.Length - 4 + kept).ToArray();
        byte[] wrong = [.. cut];
        wrong[^1] ^= 0x01;
        var agreeing = new PdfDiagnostics();
        var disagreeing = new PdfDiagnostics();

        Decode(cut, agreeing).ToArray().Should().Equal(plain);
        Decode(wrong, disagreeing).ToArray().Should().Equal(plain);

        agreeing.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Severity == PdfDiagnosticSeverity.Repair && d.Code == PdfDiagnosticCode.FilterFailed && d.Message == ChecksumPartial);
        disagreeing.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Severity == PdfDiagnosticSeverity.Warning && d.Code == PdfDiagnosticCode.FilterChecksumMismatch);
    }

    [Fact]
    public void The_damaged_federal_regulation_keeps_two_bytes_of_its_checksum_which_agree()
    {
        // GovDocs1's DEA extract: object 29's data ends two bytes into its checksum, 8C 30, and the 84 bytes it decodes to
        // have the checksum 8C300F1A (#143).
        using var document = new PdfReader().Open(Corpus.Read("vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf"));
        var stream = document.GetObject(new PdfObjectId(29)).AsStream().Required();
        var diagnostics = new PdfDiagnostics();

        var decoded = stream.Decode(diagnostics);

        stream.GetRawBytes().Span[^2..].ToArray().Should().Equal(0x8C, 0x30);
        decoded.Length.Should().Be(84);
        Adler32.Update(Adler32.Initial, decoded.Span).Should().Be(0x8C300F1Au);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Severity == PdfDiagnosticSeverity.Repair && d.Code == PdfDiagnosticCode.FilterFailed && d.Message == ChecksumPartial);
    }

    /// <summary>
    /// The committed streams an end-of-line edit repairs, measured on 2026-12-10: each lost the carriage return of one
    /// CR LF, as a transfer that turns CR LF into LF leaves it, and decodes whole once it is inserted again.
    /// </summary>
    public static TheoryData<string, int, int, int, int> CommittedRepairs => new()
    {
        { "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf", 43, 873, 2874, 7829 },
        { "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf", 46, 2740, 3035, 7930 },
        { "vendor/opf-format-corpus/distiller3-dea-cfr-damaged.pdf", 84, 731, 3165, 10147 },
        { "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf", 30, 765, 2297, 6305 },
        { "vendor/opf-format-corpus/distiller4-congress-hr1904-enrolled-bill.pdf", 114, 3833, 4713, 4979 },
        { "vendor/opf-format-corpus/distiller405-gpo-house-committee-markup.pdf", 63, 866, 2282, 5611 },
        { "vendor/opf-format-corpus/distiller7-pscript5-census-housing-units-2005.pdf", 8, 2267, 3361, 11559 },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 3, 8854, 16979, 17972 },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 9, 5645, 8204, 55460 },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 25, 2166, 6071, 37508 },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 65, 5575, 6861, 43307 },
        { "vendor/opf-format-corpus/pdfmaker707-word-law-library-iraq-legal-history.pdf", 80, 5974, 12919, 13831 },
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 12, 1804, 6297, 30684 },
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 54, 797, 2158, 5982 },
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 66, 1083, 3026, 11220 },
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 219, 1352, 2632, 8202 },
        { "vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf", 246, 1831, 3963, 14329 },
    };

    [Theory]
    [MemberData(nameof(CommittedRepairs))]
    public void A_committed_stream_whose_line_endings_were_converted_is_repaired(string file, int number, int at, int encoded, int decoded)
    {
        using var document = new PdfReader().Open(Corpus.Read(file));
        var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();
        var diagnostics = new PdfDiagnostics();

        var data = stream.Decode(diagnostics);

        data.Length.Should().Be(decoded);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Severity == PdfDiagnosticSeverity.Repair && d.Code == PdfDiagnosticCode.FilterChecksumMismatch &&
            d.Message == $"A Flate stream's checksum disagreed with its data, and agrees once a carriage return is inserted before the line feed at byte {at} of its {encoded}, undoing a conversion of its line endings; the {decoded} bytes it then decodes to were kept.");
    }

    [Fact]
    public void The_committed_corpus_repairs_seventeen_streams_and_leaves_two_as_they_decoded()
    {
        // Every stream of every committed document that opens without a password, decoded: seventeen checksums agree once an
        // edit undoes a conversion of line endings, the CMap of the DEA extract keeps two agreeing bytes of its checksum,
        // and two of groff's, which no single edit repairs, still disagree (#142, #143, #810).
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var file in Corpus.Paths.Where(path => !path.StartsWith("remote/", StringComparison.Ordinal)))
        {
            PdfDocument document;

            try
            {
                document = new PdfReader().Open(Corpus.Read(file));
            }
            catch (PdfEncryptedException)
            {
                continue;
            }

            using var opened = document;

            foreach (var number in document.ObjectNumbers.ToList())
            {
                if (document.GetObject(new PdfObjectId(number)) is not PdfStream stream)
                {
                    continue;
                }

                var diagnostics = new PdfDiagnostics();
                stream.Decode(diagnostics);

                foreach (var report in diagnostics)
                {
                    var kind = report switch
                    {
                        { Code.Value: PdfDiagnosticCodes.FilterChecksumMismatch, Severity: PdfDiagnosticSeverity.Repair } => "repaired",
                        { Code.Value: PdfDiagnosticCodes.FilterChecksumMismatch } => "disagreeing",
                        _ when report.Message == ChecksumPartial => "partial",
                        _ => null,
                    };

                    if (kind is not null)
                    {
                        counts[kind] = counts.GetValueOrDefault(kind) + 1;
                    }
                }
            }
        }

        counts.Should().BeEquivalentTo(new Dictionary<string, int> { ["repaired"] = 17, ["disagreeing"] = 2, ["partial"] = 1 });
    }

    /// <summary>The remote streams the measurement of #142 and #143 confirmed in the bytes: those fetched here join the theory.</summary>
    public static TheoryData<string, int, int, string> RemoteStreams
    {
        get
        {
            var data = new TheoryData<string, int, int, string>();
            (string File, int Number, int Decoded, string Message)[] rows =
            [
                ("remote/pdfjs/typeset-sh-corrupt-flate-issue11651.pdf", 8, 480, "is read as a carriage return"),
                ("remote/opf-format-corpus/quartz-word-samhsa-prevention-pathways-fact-sheet.pdf", 16, 1388, "before a line feed, is dropped"),
                ("remote/opf-format-corpus/xyvision-distiller5-census-statistical-abstract-domestic-trade.pdf", 66, 4651, ChecksumPartial),
            ];

            foreach (var (file, number, decoded, message) in rows)
            {
                if (Corpus.Paths.Contains(file))
                {
                    data.Add(file, number, decoded, message);
                }
            }

            return data;
        }
    }

    [Theory(SkipTestWithoutData = true)]
    [MemberData(nameof(RemoteStreams))]
    public void A_remote_stream_the_measurement_confirmed_is_repaired_or_checked_as_it_found(string file, int number, int decoded, string message)
    {
        // typeset.sh's ToUnicode CMap verifies once a line feed is read as a carriage return, two decoded bytes reading UCS
        // again; the Quartz ICC profile once the carriage return of a CR LF is dropped, at the size its header gives; and
        // XyVision's object 66 keeps three bytes of its checksum, its fourth merged into the end-of-line before endstream.
        using var document = new PdfReader().Open(Corpus.Read(file));
        var diagnostics = new PdfDiagnostics();

        var data = document.GetObject(new PdfObjectId(number)).AsStream().Required().Decode(diagnostics);

        data.Length.Should().Be(decoded);
        diagnostics.Should().ContainSingle(d => d.Code == PdfDiagnosticCode.FilterChecksumMismatch || d.Message.Contains("checksum", StringComparison.Ordinal))
            .Which.Should().Match<PdfDiagnostic>(d => d.Severity == PdfDiagnosticSeverity.Repair && d.Message.Contains(message, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("", 0x00000001u)]
    [InlineData("a", 0x00620062u)]
    [InlineData("abc", 0x024D0127u)]
    [InlineData("Wikipedia", 0x11E60398u)]
    public void Computes_the_checksum_zlib_writes(string text, uint expected)
    {
        Adler32.Update(Adler32.Initial, Encoding.ASCII.GetBytes(text)).Should().Be(expected);
    }

    [Fact]
    public void Computes_over_pieces_what_it_computes_at_once_and_what_zlib_writes()
    {
        // Any data, of a length past several reductions of its sums, all bytes 0xFF among them, split anywhere: the
        // checksum goes on over the pieces, and is the one the framework's zlib writes after the data.
        var cases =
            from length in Gen.Choose(0, 40_000)
            from ones in Gen.Elements(true, false)
            from split in Gen.Choose(0, 40_000)
            select (length, ones, split);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(100).WithReplay(Seed, Gamma).WithQuietOnSuccess(true),
            Prop.ForAll(cases.ToArbitrary(), c =>
            {
                var data = new byte[c.length];
                new Random(c.length).NextBytes(data);

                if (c.ones)
                {
                    data.AsSpan().Fill(0xFF);
                }

                var at = Math.Min(c.split, data.Length);
                var whole = Adler32.Update(Adler32.Initial, data);
                var pieces = Adler32.Update(Adler32.Update(Adler32.Initial, data.AsSpan(0, at)), data.AsSpan(at));
                var written = Compress(data, CompressionLevel.Fastest)[^4..];

                return whole == pieces && whole == (uint)((written[0] << 24) | (written[1] << 16) | (written[2] << 8) | written[3]);
            }));
    }

    [Fact]
    public void What_the_damaged_data_decoded_to_is_told_beside_its_repair()
    {
        // As written, a first block of five stored bytes, and a run of 16 MB among those after it. With the carriage return the
        // line feed lost, the fifth byte starts a block, and every block after it is read one further: the run is stored bytes.
        byte[] run;

        using (var encoded = new MemoryStream())
        using (var deflate = new DeflateStream(encoded, CompressionLevel.Optimal))
        {
            deflate.Write(new byte[16 * 1024 * 1024]);
            deflate.Flush();
            run = encoded.ToArray();
        }

        byte[] body =
        [
            .. Stored([.. "\n   \0"u8]),
            .. Stored([.. Lengths(0xFF01), .. new byte[0xFF00 - 4]]),
            .. Stored([0, .. Lengths(run.Length + 5)]),
            .. run,
            .. Stored([1, .. Lengths(0)], final: true),
        ];
        var repaired = Inflated([.. body.AsSpan(0, 5), (byte)'\r', .. body.AsSpan(5)]);
        var checksum = Adler32.Update(Adler32.Initial, repaired);
        byte[] damaged = [0x78, 0x01, .. body, (byte)(checksum >> 24), (byte)(checksum >> 16), (byte)(checksum >> 8), (byte)checksum];

        var count = new PdfLimitGuard.DecodingCount();
        FlateFilter.TryDecode(damaged, discard: false, out var decoded, out _, out _, out var ending, out _, out _, out _, int.MaxValue, count).Should().BeTrue();

        ending.Should().Be(FlateEnding.LineEndingRepaired);
        decoded.Should().Equal(repaired);
        count.Repeated.Should().BeGreaterThan(2 * 16 * 1024 * 1024, "the run is read as zlib, then as deflate");

        static byte[] Lengths(int length) => [(byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8)];

        static byte[] Stored(byte[] data, bool final = false) => [(byte)(final ? 1 : 0), .. Lengths(data.Length), .. data];

        static byte[] Inflated(byte[] data)
        {
            using var deflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            using var output = new MemoryStream();
            deflate.CopyTo(output);
            return output.ToArray();
        }
    }

    [Fact]
    public void Data_read_once_is_told_to_repeat_nothing()
    {
        var count = new PdfLimitGuard.DecodingCount();
        FlateFilter.TryDecode(Compress(new byte[100_000], CompressionLevel.Optimal), discard: false, out _, out _, out _, out _, out _, out _, out _, int.MaxValue, count).Should().BeTrue();

        count.Repeated.Should().Be(0);
    }

    [Fact]
    public void Data_that_ends_inside_its_checksum_is_told_to_be_read_once_more()
    {
        // Where the deflate data ends is learned from a second reading.
        var count = new PdfLimitGuard.DecodingCount();
        FlateFilter.TryDecode(Compress(new byte[100_000], CompressionLevel.Optimal).AsMemory()[..^2], discard: false, out _, out _, out _, out _, out _, out _, out _, int.MaxValue, count).Should().BeTrue();

        count.Repeated.Should().BeInRange(100_000, 100_500, "what the data decodes to, and its few encoded bytes");
    }

    [Fact]
    public void Data_whose_end_a_guard_hides_costs_each_search_for_a_line_ending()
    {
        // Eighty stored line feeds, none of which makes the checksum agree, searched as the data was taken and without the
        // white space it ends with.
        var data = Compress([.. Enumerable.Repeat((byte)'\n', 80), .. new byte[1 << 16]], CompressionLevel.NoCompression);
        data[^1] ^= 2;
        byte[] taken = [.. data, (byte)' '];
        var file = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").Stream(3, "", taken).BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);

        Cost(endHidden: true).Should().BeGreaterThan(19 * Cost(endHidden: false) / 10);

        long Cost(bool endHidden)
        {
            var held = ((IPdfStreamDataProvider)document.Reader).Create(file.AsSpan().IndexOf(taken), taken.Length, endHidden: endHidden);
            _ = PdfFilterPipeline.TryDecodeWhole(new PdfStream(dictionary, held), out _, out var cost);
            return cost;
        }
    }

    [Fact]
    public void A_search_the_budget_ends_tells_what_its_last_edit_spent()
    {
        // The edits of one line feed, in a megabyte stored in blocks of 64 KB. The search tells what the budget let the first
        // spend, beside the reading of the data itself; then each is decoded whole, one to the end, the other, which shifts
        // the first block, to the start of the second.
        var data = Compress([(byte)'\n', .. new byte[1 << 20]], CompressionLevel.NoCompression);
        data[^1] ^= 1;
        const int Budget = 4_000;

        var count = new PdfLimitGuard.DecodingCount();
        LineEndingRepair.TryFind(data, (1 << 20) + 1, Budget, int.MaxValue, new byte[1024], out _, out _, count).Should().BeFalse();

        var read = data.Length + (1 << 20);
        count.Inflated.Should().BeInRange((2 * read) + (1 << 16) + (Budget / 2), (2 * read) + (1 << 16) + (2 * Budget) + (2 * LineEndingSearch.StepLength));
    }

    [Fact]
    public void An_edit_whose_checksum_agrees_is_no_repair_once_what_it_costs_passes_the_budget()
    {
        // Stored text whose one CR LF lost its carriage return. What the search spends to find it, the decoding that confirms it
        // included, is a budget that finds it; one less does not.
        var plain = "abc\r\ndef"u8.ToArray();
        var damaged = Without(Compress(plain, CompressionLevel.NoCompression), 7 + 3);
        var buffer = new byte[1024];
        long spent;

        using (var search = new LineEndingSearch(damaged, plain.Length, long.MaxValue))
        {
            search.TryFind((int _, LineEndingEdit _, long _, out long cost) => (cost = damaged.Length + 1 + plain.Length) > 0, out _, out _).Should().BeTrue();
            spent = search.Spent;
        }

        LineEndingRepair.TryFind(damaged, plain.Length, spent, int.MaxValue, buffer, out var index, out var edit).Should().BeTrue();
        LineEndingRepair.TryFind(damaged, plain.Length, spent - 1, int.MaxValue, buffer, out var none, out var noEdit).Should().BeFalse();

        index.Should().Be(10);
        edit.Should().Be(LineEndingEdit.CarriageReturnInserted);
        none.Should().Be(-1);
        noEdit.Should().Be(LineEndingEdit.None);
    }


    [Fact]
    public void Finds_a_carriage_return_lost_before_a_line_feed_that_is_the_first_byte_past_the_header()
    {
        // As written, 78 01 0D 0A 21…: one block of its own codes that decodes to nothing, its checksum 00000001. Without the
        // carriage return, the line feed starts a block of fixed codes, and the data decodes to its end.
        var damaged = Convert.FromHexString(
            "78010A21098000608063DCA0A022AAAAA22A8A88282AAAAA8268718805BCA060D20FA237C4A02008221EF8010000000101020304");
        var diagnostics = new PdfDiagnostics();

        var decoded = Decode(damaged, diagnostics);

        decoded.Length.Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(d =>
            d.Severity == PdfDiagnosticSeverity.Repair && d.Message.Contains("inserted before the line feed at byte 3 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(nameof(LineEndingEdit.CarriageReturnInserted), 2, "ab\r\ncd")]
    [InlineData(nameof(LineEndingEdit.LineFeedReplaced), 2, "ab\rcd")]
    [InlineData(nameof(LineEndingEdit.CarriageReturnDropped), 2, "ab\ncd")]
    [InlineData(nameof(LineEndingEdit.LineFeedInserted), 2, "ab\r\ncd")]
    public void The_edited_input_hands_over_the_data_as_the_edit_leaves_it(string name, int index, string expected)
    {
        var edit = Enum.Parse<LineEndingEdit>(name);
        var data = edit switch
        {
            LineEndingEdit.CarriageReturnInserted or LineEndingEdit.LineFeedReplaced => "ab\ncd"u8.ToArray(),
            LineEndingEdit.CarriageReturnDropped => "ab\r\ncd"u8.ToArray(),
            _ => "ab\rcd"u8.ToArray(),
        };
        using var input = new EditedFlateInput(data, index, edit);
        var read = new List<byte>();
        var buffer = new byte[2];
        int count;

        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            read.AddRange(buffer.AsSpan(0, count).ToArray());
            input.ReadPastEnd.Should().BeFalse();
        }

        Encoding.ASCII.GetString([.. read]).Should().Be(expected);
        input.BytesRead.Should().Be(expected.Length);
        input.ReadPastEnd.Should().BeTrue();
    }

    [Fact]
    public void The_edited_input_hands_over_no_more_than_a_piece_at_once_and_only_reads_forward()
    {
        var data = new byte[(2 * FlateInput.ChunkLength) + 1];
        data[^1] = 0x0D;
        using var input = new EditedFlateInput(data, data.Length - 1, LineEndingEdit.LineFeedInserted);
        var buffer = new byte[4 * FlateInput.ChunkLength];

        input.Read(buffer.AsSpan()).Should().Be(FlateInput.ChunkLength);
        input.Read(buffer, 0, 0).Should().Be(0);
        input.ReadPastEnd.Should().BeFalse("asking for nothing is not asking past the end");
        input.Read(buffer.AsSpan()).Should().Be(FlateInput.ChunkLength);
        input.Read(buffer.AsSpan()).Should().Be(1);
        input.Read(buffer.AsSpan()).Should().Be(1);
        buffer[0].Should().Be(0x0A, "the line feed is inserted after the last byte");

        input.CanRead.Should().BeTrue();
        input.CanSeek.Should().BeFalse();
        input.CanWrite.Should().BeFalse();
        FluentActions.Invoking(() => input.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Position).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Position = 1).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.SetLength(1)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => input.Write([1], 0, 1)).Should().Throw<NotSupportedException>();
        input.Flush();
    }

    /// <summary>Lines of a content stream, each ended by CR LF.</summary>
    private static byte[] Lines(int count)
    {
        var text = new StringBuilder();

        for (var line = 0; line < count; line++)
        {
            text.Append("BT (Line ").Append(line).Append(") Tj ET\r\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>The first <paramref name="length"/> bytes of a content stream whose lines end with LF.</summary>
    private static byte[] Text(int length)
    {
        var text = new StringBuilder(length + 64);

        for (var line = 0; text.Length < length; line++)
        {
            text.Append("BT /F1 12 Tf 72 ").Append(720 - (line % 700)).Append(" Td (Line ").Append(line).Append(" of a content stream) Tj ET\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString(0, length));
    }

    private static byte[] Compress(byte[] data, CompressionLevel level)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, level, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return compressed.ToArray();
    }

    private static byte[] Without(byte[] data, int index) => [.. data.AsSpan(0, index), .. data.AsSpan(index + 1)];

    private static byte[] Inserted(byte[] data, int index, byte value) => [.. data.AsSpan(0, index), value, .. data.AsSpan(index)];

    private static byte[] Replaced(byte[] data, int index, byte value)
    {
        byte[] copy = [.. data];
        copy[index] = value;
        return copy;
    }

    private static ReadOnlyMemory<byte> Within(byte[] data, int maxLength, PdfDiagnostics diagnostics)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxDecodedStreamLength = maxLength }, throwOnLimit: false);
        return PdfFilterPipeline.Decode(new PdfStream(dictionary, PdfStreamData.FromMemory(data)), diagnostics, guard);
    }

    private static ReadOnlyMemory<byte> Decode(byte[] data, PdfDiagnostics diagnostics)
    {
        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, PdfName.FlateDecode);
        return new PdfStream(dictionary, PdfStreamData.FromMemory(data)).Decode(diagnostics);
    }
}
