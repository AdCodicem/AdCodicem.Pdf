using System.Buffers.Binary;
using System.IO.Compression;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The search for the end-of-line edits a checksum agrees with (#810): held to decoding every edit with the framework's
/// inflater, whatever the data and the length of its segments, and linear in the data and its edits.
/// </summary>
public class LineEndingSearchTests
{
    private const ulong Seed = 0x5EED_0811UL;

    /// <summary>The second half of FsCheck's random state, which must be odd.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    [Theory]
    [InlineData(1)]
    [InlineData(300)]
    [InlineData(5_000)]
    [InlineData(LineEndingSearch.SegmentLength)]
    public void Tells_of_every_edit_whether_the_checksum_agrees_with_what_the_framework_decodes(int segment)
    {
        // The checksum of data is set, for each edit in turn, to that of what the framework decodes once the edit is made: the
        // search finds that edit, and no other the framework does not agree with.
        var cases =
            from data in DeflateReaderTests.Compressed().Where(data => data.Length is > 4 and < 9_000)
            from random in Gen.Choose(0, int.MaxValue)
            select (data, random);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(segment == 1 ? 60 : 150).WithReplay(Seed, Gamma).WithQuietOnSuccess(true),
            Prop.ForAll(cases.ToArbitrary(), c =>
            {
                var body = WithLineEndings(c.data, c.random);
                return (DeflateReaderTests.Framework(body).Whole ? Disagreement(body, segment, new Random(c.random)) : null) switch
                {
                    null => true.ToProperty(),
                    { } disagreement => false.Label(disagreement),
                };
            }));
    }

    [Fact]
    public void Finds_an_edit_in_any_segment_of_a_long_stream()
    {
        // Four segments, an edit in each, the text around it falling back in step at once.
        var plain = DeflateReaderTests.Text(7 * LineEndingSearch.SegmentLength / 2, 3);
        var compressed = Zlib(plain, CompressionLevel.Optimal);
        var repaired = 0;

        for (var part = 0; part < 8; part++)
        {
            for (var at = 2 + (part * compressed.Length / 8); at < (part + 1) * compressed.Length / 8; at++)
            {
                if (compressed[at] != 0x0D)
                {
                    continue;
                }

                byte[] damaged = [.. compressed];
                damaged[at] = 0x0A;
                var (whole, output) = DeflateReaderTests.Framework(damaged[2..]);

                if (!whole)
                {
                    continue;
                }

                TryFind(damaged, output.Length, out var index, out var edit).Should().BeTrue();
                index.Should().Be(at);
                edit.Should().Be(LineEndingEdit.LineFeedReplaced);
                repaired++;
                break;
            }
        }

        repaired.Should().Be(8);
    }

    [Fact]
    public void Costs_what_the_data_and_its_edits_do_and_not_their_product()
    {
        // Compressed text, sixteen times as long: its edits, sixteen times as many, cost some sixteen times as much, where
        // decoding the data for each would cost two hundred and fifty-six times as much. Both are tried whole.
        var small = Cost(256 * 1024);
        var large = Cost(4 * 1024 * 1024);

        large.Should().BeLessThan(24 * small);

        static long Cost(int length)
        {
            var data = Zlib(DeflateReaderTests.Text(length, 5), CompressionLevel.Optimal);
            data[^1] ^= 1;
            var budget = LineEndingRepair.BudgetFor(data.Length, length);
            using var search = new LineEndingSearch(data, length, budget);
            search.TryFind(Refuse, out _, out _).Should().BeFalse();
            search.Spent.Should().BeLessThan(budget, "every edit is tried");
            search.BytesDecoded.Should().BeLessThan(3L * length, "the data is logged forward, then backward");
            return search.Spent;
        }
    }

    [Fact]
    public void Costs_a_stream_that_decodes_to_a_thousand_times_its_length_a_few_decodings()
    {
        // Line feeds near the end of data that decodes to 64 MB, whose checksum no edit makes agree: each used to cost a
        // decoding of all of it (the review of M05, R-18).
        using var body = new MemoryStream();
        body.Write([0x78, 0x01]);

        using (var deflate = new DeflateStream(body, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(new byte[64 * 1024 * 1024]);
            deflate.Flush();
        }

        byte[] text = [.. Enumerable.Repeat((byte)'\n', 2_000)];
        body.Write([1, 0xD0, 0x07, 0x2F, 0xF8]);
        body.Write(text);
        body.Write([1, 2, 3, 4]);
        var data = body.ToArray();
        var decoded = (64 * 1024 * 1024) + text.Length;
        var count = new PdfLimitGuard.DecodingCount();

        LineEndingRepair.TryFind(data, decoded, LineEndingRepair.BudgetFor(data.Length, decoded), int.MaxValue, new byte[1024], out _, out _, count).Should().BeFalse();

        count.Inflated.Should().BeLessThan(4L * decoded);
    }

    [Fact]
    public void Holds_no_more_for_a_long_stream_than_its_segments()
    {
        // 64 MB decoded: the arrays of one segment, some 13 MB, and a window for each segment before it, 2 MB.
        var plain = new byte[64 * 1024 * 1024];
        var data = Zlib(plain, CompressionLevel.Optimal);
        data[^1] ^= 1;
        data[^2] = 0x0A;
        TryFind(data, plain.Length, out _, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        TryFind(data, plain.Length, out _, out _);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(20L * 1024 * 1024);
    }

    [Fact]
    public void Allocates_nothing_for_an_edit()
    {
        // A hundred times the edits, the same arrays: what is allocated does not follow their number.
        var plain = new byte[60_000];
        var few = Zlib(plain, CompressionLevel.NoCompression);
        plain.AsSpan(0, 1_000).Fill((byte)'\n');
        var many = Zlib(plain, CompressionLevel.NoCompression);
        few[20] = (byte)'\n';
        few[^1] ^= 1;
        many[^1] ^= 1;

        var allocatedForFew = Allocations.Least(static () => 0, _ => TryFind(few, plain.Length, out var _, out var _), out _, out _);
        var allocatedForMany = Allocations.Least(static () => 0, _ => TryFind(many, plain.Length, out var _, out var _), out _, out _);

        allocatedForMany.Should().BeLessThanOrEqualTo(allocatedForFew + 256);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Finds_an_edit_of_any_byte_of_the_checksum(int place)
    {
        // Data whose checksum has a carriage return there, and one that a line feed followed at its end.
        foreach (var data in ChecksumsWith(place, 0x0D))
        {
            byte[] damaged = [.. data];
            damaged[^(4 - place)] = 0x0A;
            TryFind(damaged, sizeof(int), out var index, out var edit).Should().BeTrue();
            index.Should().Be(data.Length - 4 + place);
            edit.Should().Be(LineEndingEdit.LineFeedReplaced);
        }

        foreach (var data in ChecksumsWith(place, 0x0A).Where(data => place > 0 && data[^(5 - place)] == 0x0D))
        {
            byte[] damaged = [.. data[..^(4 - place)], .. data[^(3 - place)..]];
            TryFind(damaged, sizeof(int), out var index, out var edit).Should().BeTrue();
            index.Should().Be(data.Length - 5 + place);
            edit.Should().Be(LineEndingEdit.LineFeedInserted);
        }

        // Stored data of four bytes, whose checksum has the byte at the place.
        static IEnumerable<byte[]> ChecksumsWith(int place, byte value) =>
            Enumerable.Range(0, 200_000)
                .Select(i => Zlib(BitConverter.GetBytes(unchecked(i * 0x9E37_79B1)), CompressionLevel.NoCompression))
                .Where(data => data[^(4 - place)] == value && !data[..^4].AsSpan().ContainsAny((byte)0x0A, (byte)0x0D))
                .Take(200);
    }

    [Fact]
    public void Makes_no_edit_in_the_header()
    {
        // The header 48 0D; a line feed put after it gives other data, with the checksum of what that decodes to. Another line
        // feed has the search go back to the first byte.
        byte[] data = [0x48, 0x0D, 0x0A, 0x00, 0x0C, 0x20, 0x00, 0xF6, 0x00, 0xA3];
        byte[] edited = [.. data[..2], 0x0A, .. data[2..]];
        DeflateReaderTests.Framework(edited[2..]).Output.Should().Equal(0x52, 0x50);
        DeflateReaderTests.Framework(data[2..]).Output.Should().HaveCount(1);

        using var search = new LineEndingSearch(data, 1, long.MaxValue);
        search.TryFind(Accept, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Logs_blocks_that_decode_to_nothing_in_segments_as_it_does_others()
    {
        // Twenty thousand stored blocks of nothing, then a line the damage lies in, in segments of a hundred elements.
        const int Blocks = 20_000;
        var line = Zlib("one\r\ntwo"u8.ToArray(), CompressionLevel.NoCompression);
        byte[] data = [.. line[..2], .. Enumerable.Repeat<byte[]>([0, 0, 0, 0xFF, 0xFF], Blocks).SelectMany(block => block), .. line[2..]];
        var at = data.AsSpan().IndexOf((byte)0x0D);
        data[at] = 0x0A;
        using var search = new LineEndingSearch(data, 8, long.MaxValue, segmentLimit: 100);

        search.TryFind(Accept, out var index, out _).Should().BeTrue();
        index.Should().Be(at);
    }

    [Theory]
    [InlineData((64 * 1024) - (40 * 1024))]
    [InlineData((64 * 1024) - (32 * 1024) - 516)]
    public void Holds_what_a_segment_decodes_to_and_what_is_logged_past_it(int segmentLimit)
    {
        // The arrays are rented, in powers of two: with these segments, one that forgot what is logged past a segment, or how
        // far the last element goes, would hold too little for data that writes 258 bytes at a time.
        const int Zeros = 200_000;
        var zeros = Zlib(new byte[Zeros], CompressionLevel.Optimal);
        byte[] data = [.. zeros[..2], 0, 1, 0, 0xFE, 0xFF, (byte)'\n', .. zeros[2..]];

        using var search = new LineEndingSearch(data, Zeros + 1, long.MaxValue, segmentLimit);
        search.TryFind(Refuse, out _, out _);

        search.Spent.Should().BePositive();
    }

    [Theory]
    [InlineData(8190, false)]
    [InlineData(8191, true)]
    public void Settles_an_edit_that_falls_back_in_step_within_8192_bytes(int literals, bool left)
    {
        // A block of the fixed codes: four literals of nine bits; one of eight, which the line feed replaced makes nine; as many
        // of eight as given, which the edited data reads a bit further; one of nine, after which the two are in step; and three more.
        var bits = "110" + string.Concat(Enumerable.Repeat("110010000", 4)) + "10101000" +
            string.Concat(Enumerable.Repeat("01000000", literals)) + "110010000" + "010000000100000001000000" + "0000000";
        byte[] data = [0x78, 0x01, .. DeflateReaderTests.Packed(bits), 1, 2, 3, 4];
        var at = data.AsSpan().IndexOf((byte)'\n');

        using var search = new LineEndingSearch(data, literals + 9, long.MaxValue);
        search.TryFind(Refuse, out _, out _);

        at.Should().BePositive();
        search.Unsettled.Contains((at, LineEndingEdit.LineFeedReplaced)).Should().Be(left);
    }

    [Fact]
    public void Reads_nothing_of_data_without_a_line_ending()
    {
        var data = Zlib([.. new byte[1_000]], CompressionLevel.NoCompression);
        data[^1] = 0;
        using var search = new LineEndingSearch(data, 1_000, long.MaxValue);

        search.TryFind(Refuse, out _, out _).Should().BeFalse();

        search.BytesRead.Should().Be(0);
    }

    [Fact]
    public void Reads_again_no_segment_before_the_first_line_ending()
    {
        // Stored data in segments of 258 bytes, which one element gives. A line feed that starts the second leaves the first alone.
        BytesRead(258).Should().BeLessThan(BytesRead(257));

        static long BytesRead(int at)
        {
            var plain = new byte[20_000];
            plain[at] = (byte)'\n';
            using var search = new LineEndingSearch(Zlib(plain, CompressionLevel.NoCompression), plain.Length, long.MaxValue, segmentLimit: 258);
            search.TryFind(Refuse, out _, out _);
            return search.BytesRead;
        }
    }

    [Fact]
    public void Asks_of_an_edit_of_the_checksum_only_within_the_budget()
    {
        // Every edit costs 256: what is found with the budget spent is left to be decoded whole.
        var data = Enumerable.Range(1, 100_000)
            .Select(i => Zlib(BitConverter.GetBytes(i * 7_919), CompressionLevel.NoCompression))
            .First(data => data.AsSpan(^4).Contains((byte)0x0D) && data.AsSpan(2, data.Length - 6).IndexOfAny((byte)0x0A, (byte)0x0D) < 0);
        data[data.AsSpan().IndexOf((byte)0x0D)] = 0x0A;
        var asked = 0;

        using (var search = new LineEndingSearch(data, sizeof(int), budget: 255))
        {
            search.TryFind(Count, out _, out _).Should().BeFalse();
        }

        asked.Should().Be(0);

        using (var search = new LineEndingSearch(data, sizeof(int), budget: 256))
        {
            search.TryFind(Count, out _, out _).Should().BeTrue();
        }

        asked.Should().Be(1);

        bool Count(int index, LineEndingEdit edit, long left, out long cost)
        {
            asked++;
            cost = 0;
            return true;
        }
    }

    [Fact]
    public void Goes_on_after_an_edit_that_spends_the_budget_to_its_last_unit()
    {
        var data = Zlib("ab\ncd"u8.ToArray(), CompressionLevel.NoCompression);

        StoppedAt(2 * (256 + 8)).Should().Be(0);
        StoppedAt((2 * (256 + 8)) - 1).Should().BePositive();

        int StoppedAt(long budget)
        {
            using var search = new LineEndingSearch(data, 5, budget);
            search.TryFind(Refuse, out _, out _);
            return search.StoppedAt;
        }
    }

    [Fact]
    public void Asks_of_an_edit_found_only_within_the_budget()
    {
        var damaged = Zlib("abcd\r\ndefg"u8.ToArray(), CompressionLevel.NoCompression);
        damaged[damaged.AsSpan().IndexOf((byte)0x0D)] = 0x0A;
        const long Large = 1_000_000;
        long spent = 0;

        using (var search = new LineEndingSearch(damaged, 10, Large))
        {
            search.TryFind(Confirm, out _, out _).Should().BeTrue();
        }

        var needed = spent;

        using (var search = new LineEndingSearch(damaged, 10, needed))
        {
            search.TryFind(Accept, out _, out _).Should().BeTrue("all of the budget may be spent");
        }

        using (var search = new LineEndingSearch(damaged, 10, needed - 1))
        {
            search.TryFind(Accept, out _, out _).Should().BeFalse();
            search.StoppedAt.Should().BePositive();
        }

        bool Confirm(int index, LineEndingEdit edit, long left, out long cost)
        {
            spent = Large - left;
            cost = 0;
            return true;
        }
    }

    [Theory]
    [InlineData("7801000300FCFF0A0A0DEB590D1800036D01AF", 9, nameof(LineEndingEdit.LineFeedInserted))]
    [InlineData("7801DAFBE4D90A80000A040C00BA673B80", 6, nameof(LineEndingEdit.CarriageReturnInserted))]
    [InlineData("7801000100FEFF0A020C00006E0060", 7, nameof(LineEndingEdit.CarriageReturnInserted))]
    public void Finds_an_edit_that_leaves_other_blocks_than_the_data_has(string hexadecimal, int at, string edit)
    {
        // At a bit where both the data and the edited data start an element, one of them, or each, is in a block of its own:
        // they do not read on alike.
        var data = Convert.FromHexString(hexadecimal);
        using var search = new LineEndingSearch(data, DecodedLength(data), long.MaxValue);
        var found = new List<(int, LineEndingEdit)>();

        search.TryFind(
            (int index, LineEndingEdit tried, long _, out long cost) =>
            {
                found.Add((index, tried));
                cost = 0;
                return false;
            },
            out _,
            out _);

        found.Should().Contain((at, Enum.Parse<LineEndingEdit>(edit)));
    }

    [Fact]
    public void Finds_an_edit_that_falls_back_in_step_after_the_longest_stored_block()
    {
        // The line feed ends a block of the fixed codes. Edited, its codes end two bits further, and the stored block after it
        // starts at the same byte: the two are in step after it, where the edited data gave more than is held of it.
        var stored = new byte[ushort.MaxValue];
        new Random(810).NextBytes(stored);
        stored.AsSpan().Replace((byte)0x0A, (byte)0);
        stored.AsSpan().Replace((byte)0x0D, (byte)0);
        byte[] data = [0x78, 0x01, 0x3A, 0x71, 0xF2, 0xD4, 0xE9, 0x0A, 0x07, 0, 0, 0xFF, 0xFF, 0, 0, .. stored, 1, 0, 0, 0xFF, 0xFF, 0, 0, 0, 0];
        byte[] edited = [.. data];
        edited[7] = 0x0D;
        var (whole, output) = DeflateReaderTests.Framework(edited[2..]);
        whole.Should().BeTrue();
        output.Length.Should().Be(4 + 2 + stored.Length);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(^4), Adler32.Update(Adler32.Initial, output));

        TryFind(data, DecodedLength(data), out var index, out var edit).Should().BeTrue();
        index.Should().Be(7);
        edit.Should().Be(LineEndingEdit.LineFeedReplaced);
    }

    [Fact]
    public void Keeps_the_edits_left_of_the_byte_after_the_one_the_budget_ends_at()
    {
        // Data of the fixed codes, whose edits may stay unsettled: a line feed's is, and the budget ends at the line feed put
        // before it. The edit left is the repair, at the very byte the search stopped at.
        const int At = 3_182;
        var plain = new byte[240 * 1024];
        var random = new Random(1079);

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)random.Next(8, 32);
        }

        var data = Zlib(plain, CompressionLevel.Fastest);
        data[At].Should().Be((byte)'\n');
        data[At - 1] = (byte)'\n';
        var (whole, output) = DeflateReaderTests.Framework([.. data[2..At], (byte)'\r', .. data[At..]]);
        whole.Should().BeTrue();
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(^4), Adler32.Update(Adler32.Initial, output));
        var decoded = DecodedLength(data);
        long low = 0;
        var high = LineEndingRepair.BudgetFor(data.Length, decoded);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = Search(middle).StoppedAt > At ? (middle + 1, high) : (low, middle);
        }

        var (stoppedAt, unsettled) = Search(low);
        stoppedAt.Should().Be(At);
        unsettled.Should().Contain((At, LineEndingEdit.CarriageReturnInserted));

        // A budget that ends at that byte, whose first edit is left too, has both tried with those before it, and once.
        (stoppedAt, unsettled) = Search(low - 1);
        stoppedAt.Should().Be(At + 1);
        unsettled.Should().NotBeEmpty().And.OnlyContain(left => left.Item1 > At);

        LineEndingRepair.TryFind(data, decoded, low, int.MaxValue, new byte[64 * 1024], out var index, out var edit).Should().BeTrue();
        index.Should().Be(At);
        edit.Should().Be(LineEndingEdit.CarriageReturnInserted);

        (int StoppedAt, List<(int, LineEndingEdit)> Unsettled) Search(long budget)
        {
            using var search = new LineEndingSearch(data, decoded, budget);
            search.TryFind(Refuse, out _, out _);
            return (search.StoppedAt, search.Unsettled);
        }
    }

    [Fact]
    public void Decodes_whole_no_more_than_the_edits_it_leaves_may_cost()
    {
        // Stored line feeds, whose every edit is decoded whole once the search has spent its budget: a hundred thousand of them.
        var data = Zlib([.. Enumerable.Repeat((byte)'\n', 100_000)], CompressionLevel.NoCompression);
        data[^1] ^= 1;
        var count = new PdfLimitGuard.DecodingCount();

        LineEndingRepair.TryFind(data, 100_000, budget: 0, int.MaxValue, new byte[4096], out _, out _, count).Should().BeFalse();

        count.Inflated.Should().BeLessThan((LineEndingRepair.WholeDecodings + 4L) * (data.Length + 100_000));
    }

    [Theory]
    [InlineData("ab\ncd", nameof(LineEndingEdit.CarriageReturnDropped))]
    [InlineData("ab\r\n\ncd", nameof(LineEndingEdit.LineFeedInserted))]
    public void Tries_whole_both_edits_of_a_carriage_return_and_a_line_feed(string original, string edit)
    {
        // Either text, damaged, is the same two bytes in stored data; the search's budget is spent at once.
        var plain = System.Text.Encoding.Latin1.GetBytes(original + new string('.', 1_000));
        var whole = Zlib(plain, CompressionLevel.NoCompression);
        var at = whole.AsSpan().IndexOf("ab"u8) + 2;
        byte[] damaged = [.. whole[..at], (byte)'\r', (byte)'\n', .. whole[(at + original.Length - 4)..]];

        LineEndingRepair.TryFind(damaged, plain.Length, budget: 0, int.MaxValue, new byte[64], out var index, out var found).Should().BeTrue();
        index.Should().Be(at);
        found.ToString().Should().Be(edit);
    }

    [Fact]
    public void Decodes_whole_no_more_of_the_edits_left_unsettled_than_they_may_cost()
    {
        // Data of the fixed codes whose checksum no edit makes agree: the search reaches every edit, and leaves more unsettled than may be decoded.
        var plain = new byte[640 * 1024];
        var random = new Random(37);

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)random.Next(8, 32);
        }

        var data = Zlib(plain, CompressionLevel.Fastest);
        data[^4] ^= 0xFF;
        var budget = LineEndingRepair.BudgetFor(data.Length, plain.Length);

        using (var search = new LineEndingSearch(data, plain.Length, budget))
        {
            search.TryFind(Refuse, out _, out _).Should().BeFalse();
            search.StoppedAt.Should().Be(0);
            search.Unsettled.Should().HaveCountGreaterThan(LineEndingRepair.WholeDecodings);
        }

        TryFind(data, plain.Length, out var index, out var edit).Should().BeFalse();
        index.Should().Be(-1);
        edit.Should().Be(LineEndingEdit.None);
    }

    [Fact]
    public void Tries_whole_the_line_feed_missing_after_the_last_byte()
    {
        // The checksum of these bytes, whose sum is 3,337, ends with a carriage return and a line feed, which is dropped. The
        // budget is spent at once.
        byte[] plain = [.. Enumerable.Repeat((byte)33, 99), 70];
        var whole = Zlib(plain, CompressionLevel.NoCompression);
        whole[^2..].Should().Equal(0x0D, 0x0A);
        var data = whole[..^1];

        LineEndingRepair.TryFind(data, plain.Length, budget: 0, int.MaxValue, new byte[64], out var index, out var edit).Should().BeTrue();
        index.Should().Be(data.Length - 1);
        edit.Should().Be(LineEndingEdit.LineFeedInserted);
    }

    [Fact]
    public void Repairs_data_that_decodes_to_as_much_as_it_may_and_no_more()
    {
        var plain = "abcd\r\ndefg"u8.ToArray();
        var damaged = Zlib(plain, CompressionLevel.NoCompression);
        damaged[damaged.AsSpan().IndexOf((byte)0x0D)] = 0x0A;

        Repairs(plain.Length).Should().BeTrue();
        Repairs(plain.Length - 1).Should().BeFalse();

        bool Repairs(int maxLength) => LineEndingRepair.TryFind(damaged, plain.Length, 1_000_000, maxLength, new byte[64], out _, out _);
    }

    [Fact]
    public void Ends_an_edit_where_the_budget_is_spent()
    {
        // Stored data an edit shifts by a byte never falls back in step: without a bound it is read to its end.
        var data = Zlib([(byte)'\n', .. new byte[60_000]], CompressionLevel.NoCompression);
        const long Budget = 2_000;
        const long OneElement = 100;
        using var search = new LineEndingSearch(data, 60_001, Budget);

        search.TryFind(Refuse, out _, out _).Should().BeFalse();

        search.Spent.Should().BeInRange(Budget + 1, Budget + OneElement);
        search.StoppedAt.Should().Be(data.AsSpan().IndexOf((byte)'\n') + 1);
    }

    [Fact]
    public void Counts_each_edit_and_what_it_decodes()
    {
        // In units of half a nanosecond, about: the budget bounds time as long as they follow what the work takes.
        Spent([0x78, 0x01, 0x01, 0x01, 0x00, 0xFE, 0xFF, 0x41, 0x0A, 0x42, 0x00, 0x42], 1).Should().Be(2 * 256, "an edit of the checksum decodes nothing");
        Spent(Zlib("ab\ncd"u8.ToArray(), CompressionLevel.NoCompression), 5).Should().Be(2 * (256 + 8));

        // Two blocks of four literals each, the line feed in the second literal. Replaced, it changes that one: two literals are
        // read, 2 x (8 + 1), past two of the log, 2 x 1, which are weighed again, 2 x 8 + 2. Put after a carriage return, it
        // makes one more: two are read past one of the log.
        byte[] literals = [0x78, 0x01, 0x4A, 0x93, 0x0A, 0xF3, 0x07, 0x4C, 0xA6, 0x58, 0xC4, 0x14, 0x00, 0x09, 0xA3, 0x01, 0xFE];
        Spent(literals, 8).Should().Be(256 + 18 + 2 + 18 + 256 + 18 + 1 + 9);

        // A stored block whose line feed, put after a carriage return, starts a block of the fixed codes.
        Spent([0x78, 0x01, 0x00, 0x02, 0x00, 0xFD, 0xFF, 0x61, 0x0A, 0x03, 0x00, 1, 2, 3, 4], 2).Should().BeGreaterThan(256 + 256 + 4096);

        // A stored block before another. Replaced, its line feed changes no more than itself; put after a carriage return, it
        // has the block's last byte start one: of a kind there is none of, or of its own codes, refused by how many it gives.
        const long Refused = 256 + 8 + 1 + (8 + 3) + 256 + 8 + 1 + 8;
        Spent([0x78, 0x01, 0x00, 0x03, 0x00, 0xFC, 0xFF, 0x61, 0x0A, 0x66, 0x01, 0x00, 0x00, 0xFF, 0xFF, 1, 2, 3, 4], 3).Should().Be(Refused);
        Spent([0x78, 0x01, 0x00, 0x03, 0x00, 0xFC, 0xFF, 0x61, 0x0A, 0xFC, 0x01, 0x00, 0x00, 0xFF, 0xFF, 1, 2, 3, 4], 3).Should().Be(Refused);

        // A block of nothing after the one the line feed is in, which is no element of its own past its start.
        Decoded("7801000100FEFF0A010000FFFF000E000E").Should().Be(8757);

        // Data of a few bytes, one in step again at the very byte after the edit, one never, whose log is followed to its end.
        Decoded("78010208B00D00018200D1").Should().Be(265);
        Decoded("7801026CF30A000240018C").Should().Be(648);

        // An element refused inside a block, far from its start, had no codes read.
        Spent(Convert.FromHexString("78013B0A0000CC00CC"), 2).Should().Be(546);

        // An edit after 40,000 bytes has the 32,768 before it weighed, a quarter of a unit each.
        Spent(Zlib([.. new byte[40_000], (byte)'\n', .. new byte[300]], CompressionLevel.NoCompression), 40_301).Should().BeInRange(32_768 / 4, (32_768 / 4) + 2_000);

        static long Decoded(string hexadecimal) => Spent(Convert.FromHexString(hexadecimal), DecodedLength(Convert.FromHexString(hexadecimal)));

        static long Spent(byte[] data, long decoded)
        {
            using var search = new LineEndingSearch(data, decoded, long.MaxValue);
            search.TryFind(Refuse, out _, out _);
            return search.Spent;
        }
    }

    [Fact]
    public void Ends_where_an_edit_found_is_refused_and_the_budget_is_spent()
    {
        // The first edit found is confirmed at a cost that spends the budget: the search ends without going on to the others.
        var plain = "abcd\r\ndefg\r\nghi"u8.ToArray();
        var data = Zlib(plain, CompressionLevel.NoCompression);
        byte[] damaged = [.. data];
        damaged[data.AsSpan().IndexOf((byte)0x0D)] = 0x0A;
        var asked = 0;
        using var search = new LineEndingSearch(damaged, plain.Length, budget: 1_000_000);

        var found = search.TryFind(
            (int _, LineEndingEdit _, long left, out long cost) =>
            {
                asked++;
                cost = left + 1;
                return false;
            },
            out var index,
            out var edit);

        found.Should().BeFalse();
        asked.Should().Be(1);
        index.Should().Be(-1);
        edit.Should().Be(LineEndingEdit.None);
    }

    [Theory]
    [InlineData(37)]
    [InlineData(57)]
    public void Repairs_data_of_the_fixed_codes_whose_damage_the_search_leaves(int seed)
    {
        // The fixed codes give most literals eight bits: edited data stays eight bits apart from the data as it is, and an edit
        // may not be settled by the search. In these, the one that repairs the damage is not.
        var plain = new byte[240 * 1024];
        var random = new Random(seed);

        for (var i = 0; i < plain.Length; i++)
        {
            plain[i] = (byte)random.Next(8, 32);
        }

        var data = Zlib(plain, CompressionLevel.Fastest);
        var damagedAt = Enumerable.Range(2, data.Length - 7).Last(at => data[at] == '\r' && data[at + 1] == '\n');
        byte[] damaged = [.. data[..damagedAt], .. data[(damagedAt + 1)..]];
        var decoded = DecodedLength(damaged);

        using (var search = new LineEndingSearch(damaged, decoded, LineEndingRepair.BudgetFor(damaged.Length, decoded)))
        {
            search.TryFind(Refuse, out _, out _).Should().BeFalse();
            search.StoppedAt.Should().Be(0);
            search.Unsettled.Should().Contain((damagedAt, LineEndingEdit.CarriageReturnInserted));
        }

        TryFind(damaged, decoded, out var index, out var edit).Should().BeTrue();
        index.Should().Be(damagedAt);
        edit.Should().Be(LineEndingEdit.CarriageReturnInserted);
    }

    [Fact]
    public void Counts_the_codes_a_block_gives_before_they_are_refused()
    {
        // An edit in the lengths of a block's codes leaves them no code, which is known only once they are all read.
        const int Blocks = 20;
        const int BlockCost = 4096;
        var data = CodesOfLineFeeds(Blocks, out var lineFeeds, out var decoded);

        using var search = new LineEndingSearch(data, decoded, long.MaxValue / 2);
        search.TryFind(Refuse, out _, out _).Should().BeFalse();
        search.Spent.Should().BeGreaterThan((long)lineFeeds * BlockCost);
    }

    [Fact]
    public void Tries_from_the_start_the_edits_the_search_did_not_reach()
    {
        // Stored text, all line feeds but one line: each edit decodes the rest of the text, and the budget ends the search
        // before the damage, near the start.
        var plain = new byte[60_000];
        plain.AsSpan().Fill((byte)'\n');
        "first line\r"u8.CopyTo(plain);
        var data = Zlib(plain, CompressionLevel.NoCompression);
        var at = data.AsSpan().IndexOf((byte)'\r');
        data[at] = (byte)'\n';

        using (var search = new LineEndingSearch(data, plain.Length, LineEndingRepair.BudgetFor(data.Length, plain.Length)))
        {
            search.TryFind(Refuse, out _, out _).Should().BeFalse();
            search.StoppedAt.Should().BeInRange(at + 1, data.Length - 1);
        }

        TryFind(data, plain.Length, out var index, out var edit).Should().BeTrue();
        index.Should().Be(at);
        edit.Should().Be(LineEndingEdit.LineFeedReplaced);
    }

    [Fact]
    public void Counts_what_the_data_as_it_is_decodes_to_before_an_edit_falls_back_in_step()
    {
        // As it is, each byte is four copies of 258 bytes; edited, it is a literal, until a code further on brings both back in
        // step. The edited data decodes to little, but the log's own bytes up to there are weighed again for each edit.
        const int LineFeeds = 400;
        const int Fill = 600;
        var data = OutOfStep(LineFeeds, Fill, out var decoded);
        var weighed = (long)LineFeeds * Fill * 4 * DeflateReader.MaxElementLength;

        using var unbounded = new LineEndingSearch(data, decoded, long.MaxValue / 2);
        unbounded.TryFind(Refuse, out _, out _).Should().BeFalse();
        unbounded.Spent.Should().BeGreaterThan(weighed);

        // The budget ends it before the bytes that pass it are weighed.
        using var bounded = new LineEndingSearch(data, decoded, weighed);
        bounded.TryFind(Refuse, out _, out _).Should().BeFalse();
        bounded.Spent.Should().BeInRange(weighed + 1, weighed + (2 * decoded));
    }

    [Fact]
    public void Data_that_does_not_decode_as_it_was_said_to_is_not_searched()
    {
        // The framework said how much the data decodes to, which sizes what the search holds: data that decodes to more, faults or
        // copies from before its start ends the search, and writes past nothing.
        var data = Zlib([.. Enumerable.Repeat((byte)'\n', 5_000)], CompressionLevel.NoCompression);

        TryFind(data, 10, out _, out _).Should().BeFalse();
        TryFind(data.AsMemory(0, 100).ToArray(), 5_000, out _, out _).Should().BeFalse();
        TryFind([0x78, 0x01, 0x03, 0x02, 0x0A, 0x00, 0x00, 0x00], 5_000, out _, out _).Should().BeFalse();
    }

    /// <summary>
    /// Writes dynamic blocks whose lengths of codes are line feeds, each the lengths 7, 7, 0 and 0: made a carriage return, it
    /// gives 8, 9, 0 and 0, which leaves codes that no symbol has.
    /// </summary>
    private static byte[] CodesOfLineFeeds(int blocks, out int lineFeeds, out int decoded)
    {
        const int LineFeedsPerBlock = 63;
        List<byte> bytes = [0x78, 0x9C];
        var bits = 0;
        decoded = 0;
        lineFeeds = blocks * LineFeedsPerBlock;

        for (var block = 1; block <= blocks; block++)
        {
            Put(block == blocks ? 1 : 0, 1);
            Put(0b10, 2);

            // 258 lengths of codes of literals and one of distances: the lengths 0, 7, 8 and 9 have codes of two bits.
            Put(1, 5);
            Put(0, 5);
            Put(3, 4);

            foreach (var length in (int[])[0, 0, 0, 2, 2, 2, 2])
            {
                Put(length, 3);
            }

            Lengths(0);
            Put(0, 2 * LineFeedsPerBlock * 4, 0x0A);
            Lengths(0, 0, 0, 1, 1, 0);

            // Literals, the first symbol, until the block's end leaves the next one at the start of a byte.
            while ((bits + 7) % 8 != 0)
            {
                Put(0, 7);
                decoded++;
            }

            Put(0b011_1111, 7);
        }

        return [.. bytes, 1, 2, 3, 4];

        // The codes of the lengths 0, 7, 8 and 9 are 00, 01, 10 and 11, their first bit first.
        void Lengths(params int[] codes)
        {
            foreach (var code in codes)
            {
                Put(code >> 1, 1);
                Put(code & 1, 1);
            }
        }

        void Put(int value, int count, byte repeated = 0)
        {
            for (var i = 0; i < count; i++)
            {
                if (bits % 8 == 0)
                {
                    bytes.Add(0);
                }

                var bit = repeated != 0 ? repeated >> (bits % 8) : value >> i;
                bytes[^1] |= (byte)((bit & 1) << (bits++ % 8));
            }
        }
    }

    /// <summary>
    /// Writes one dynamic block whose code for a copy of 258 bytes is one bit long, whose literals' codes are eight and nine:
    /// a line feed made a carriage return shifts the codes by a bit, and each byte after it is a literal.
    /// </summary>
    private static byte[] OutOfStep(int lineFeeds, int fill, out long decoded)
    {
        const int LongLiteral = 0b1_0110_0000;
        const int EndOfBlock = 0b1_1111_1111;
        const int LengthCodes = 286;
        const int DistanceCodes = 2;
        List<byte> bytes = [0x78, 0x9C];
        var bits = 0;
        var made = 0L;

        // The last block, dynamic, of 286 length codes and 2 distance codes, whose lengths 0, 1, 8 and 9 have codes of 2 bits.
        Put(0b101, 3);
        Put(LengthCodes - 257, 5);
        Put(DistanceCodes - 1, 5);
        Put(15, 4);

        foreach (var symbol in (int[])[16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15])
        {
            Put(symbol is 0 or 1 or 8 or 9 ? 2 : 0, 3);
        }

        for (var symbol = 0; symbol < LengthCodes + DistanceCodes; symbol++)
        {
            Code(symbol switch { < 48 => 2, < 207 or 256 => 3, >= 285 => 1, _ => 0 }, 2);
        }

        // Literals to copy from, then up to a whole byte.
        for (var literal = 0; literal < 4; literal++)
        {
            Code(0b1000_0000, 8);
            made++;
        }

        while (bits != 0)
        {
            if (bits % 2 != 0)
            {
                Code(LongLiteral, 9);
                made++;
            }
            else
            {
                Copy();
            }
        }

        Fill((byte)'\n', lineFeeds);
        Fill(0x02, fill);
        Code(LongLiteral, 9);
        Copy();
        Code(LongLiteral, 9);
        made += 2;

        while (bits != 0)
        {
            Copy();
        }

        Code(EndOfBlock, 9);
        bytes.AddRange([1, 2, 3, 4]);
        decoded = made;
        return [.. bytes];

        void Copy()
        {
            Put(0, 2);
            made += DeflateReader.MaxElementLength;
        }

        void Fill(byte value, int count)
        {
            for (var at = 0; at < count; at++)
            {
                Put(value, 8);
                made += 4 * DeflateReader.MaxElementLength;
            }
        }

        void Code(int code, int length)
        {
            for (var bit = length - 1; bit >= 0; bit--)
            {
                Put((code >> bit) & 1, 1);
            }
        }

        void Put(int value, int length)
        {
            for (var bit = 0; bit < length; bit++)
            {
                if (bits == 0)
                {
                    bytes.Add(0);
                }

                bytes[^1] |= (byte)(((value >> bit) & 1) << bits);
                bits = (bits + 1) % 8;
            }
        }
    }

    /// <summary>Gives how many bytes the deflate data of <paramref name="data"/> decodes to, its checksum aside.</summary>
    private static long DecodedLength(byte[] data)
    {
        using var body = new MemoryStream(data, 2, data.Length - 2);
        using var inflater = new DeflateStream(body, CompressionMode.Decompress);
        using var plain = new MemoryStream();
        inflater.CopyTo(plain);
        return plain.Length;
    }

    private static bool Refuse(int index, LineEndingEdit edit, long budget, out long cost)
    {
        cost = 0;
        return false;
    }

    private static bool Accept(int index, LineEndingEdit edit, long budget, out long cost)
    {
        cost = 0;
        return true;
    }

    private static bool TryFind(byte[] data, long decoded, out int index, out LineEndingEdit edit) =>
        LineEndingRepair.TryFind(data, decoded, LineEndingRepair.BudgetFor(data.Length, decoded), int.MaxValue, new byte[64 * 1024], out index, out edit);

    /// <summary>
    /// Tries the edits of deflate data, some of them where it holds many, and says how the search disagrees with the framework,
    /// or null.
    /// </summary>
    private static string? Disagreement(byte[] body, int segment, Random random)
    {
        byte[] data = [0x78, 0x01, .. body, 0, 0, 0, 0];
        var edits = Edits(data).ToList();

        foreach (var (index, edit) in edits.OrderBy(_ => random.Next()).Take(12))
        {
            // Where the edited data ends, the checksum the framework's bytes have is written.
            if (Edited(data, index, edit) is not { } expected)
            {
                continue;
            }

            byte[] checked_ = [.. data];
            var end = expected.End - expected.Shift;

            if (end < index + 2 || end + 4 > checked_.Length)
            {
                continue;
            }

            for (var i = 0; i < 4; i++)
            {
                checked_[end + i] = (byte)(expected.Adler >> (24 - (8 * i)));
            }

            // Edited data that ends sooner has its checksum among the deflate data of the data as it is, which must still end.
            var (whole, output) = DeflateReaderTests.Framework(checked_[2..]);

            if (!whole)
            {
                continue;
            }

            var found = new List<(int, LineEndingEdit)>();
            using var search = new LineEndingSearch(checked_, output.Length, long.MaxValue, segment);
            search.TryFind(
                (int at, LineEndingEdit tried, long _, out long cost) =>
                {
                    found.Add((at, tried));
                    cost = 0;
                    return false;
                },
                out _,
                out _);

            if (!found.Contains((index, edit)))
            {
                return $"{edit} at {index} is not found in {Convert.ToHexString(checked_)}";
            }

            foreach (var (at, tried) in found)
            {
                if (Edited(checked_, at, tried) is not { } other || !other.Agrees)
                {
                    return $"{tried} at {at} is found in {Convert.ToHexString(checked_)}";
                }
            }
        }

        return null;
    }

    private static IEnumerable<(int Index, LineEndingEdit Edit)> Edits(byte[] data)
    {
        for (var i = 2; i < data.Length; i++)
        {
            if (data[i] == 0x0A)
            {
                yield return (i, LineEndingEdit.CarriageReturnInserted);
                yield return (i, LineEndingEdit.LineFeedReplaced);
            }
            else if (data[i] == 0x0D)
            {
                yield return (i, LineEndingEdit.LineFeedInserted);

                if (i + 1 < data.Length && data[i + 1] == 0x0A)
                {
                    yield return (i, LineEndingEdit.CarriageReturnDropped);
                }
            }
        }
    }

    /// <summary>Decodes edited zlib data with the framework: its checksum, where its deflate data ends, and whether the checksum there agrees.</summary>
    private static (uint Adler, int End, int Shift, bool Agrees)? Edited(byte[] data, int index, LineEndingEdit edit)
    {
        using var input = new EditedFlateInput(data, index, edit);
        using var bytes = new MemoryStream();
        input.CopyTo(bytes);
        var edited = bytes.ToArray();
        var (whole, output) = DeflateReaderTests.Framework(edited[2..]);

        if (!whole)
        {
            return null;
        }

        // The shortest data the framework still reads whole ends where its last block does.
        var low = 1;
        var high = edited.Length - 2;

        while (low < high)
        {
            var middle = (low + high) / 2;

            if (DeflateReaderTests.Framework(edited[2..(2 + middle)]).Whole)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        var adler = Adler32.Update(Adler32.Initial, output);
        var end = 2 + low;
        var agrees = end + 4 <= edited.Length && adler == (uint)((edited[end] << 24) | (edited[end + 1] << 16) | (edited[end + 2] << 8) | edited[end + 3]);
        return (adler, end, edited.Length - data.Length, agrees);
    }

    /// <summary>Turns bytes of deflate data into line endings where it still decodes whole, so that short data holds several edits.</summary>
    private static byte[] WithLineEndings(byte[] body, int seed)
    {
        var random = new Random(seed);
        byte[] data = [.. body];

        for (var i = 0; i < 40; i++)
        {
            var at = random.Next(data.Length);
            var kept = data[at];
            data[at] = random.Next(2) == 0 ? (byte)0x0A : (byte)0x0D;

            if (!DeflateReaderTests.Framework(data).Whole)
            {
                data[at] = kept;
            }
        }

        return data;
    }

    private static byte[] Zlib(byte[] plain, CompressionLevel level)
    {
        using var compressed = new MemoryStream();

        using (var zlib = new ZLibStream(compressed, level, leaveOpen: true))
        {
            zlib.Write(plain);
        }

        return compressed.ToArray();
    }
}
