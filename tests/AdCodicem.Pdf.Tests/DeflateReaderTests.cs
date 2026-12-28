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
/// The library's own reader of deflate data, which the search for an end-of-line edit resumes (#810), held to the framework's
/// inflater: over the same data both decode the same bytes to the same end, or both refuse it.
/// </summary>
public class DeflateReaderTests
{
    private const ulong Seed = 0x5EED_0810UL;

    /// <summary>The second half of FsCheck's random state, which must be odd.</summary>
    private const ulong Gamma = 0x9E37_79B9_7F4A_7C15UL;

    [Fact]
    public void Reads_every_flate_stream_of_the_committed_corpus_as_the_framework_does()
    {
        var read = 0;
        var failures = new List<string>();

        Parallel.ForEach(
            Corpus.Paths.Where(path => !path.StartsWith("remote/", StringComparison.Ordinal)),
            new ParallelOptions { CancellationToken = TestContext.Current.CancellationToken },
            file =>
            {
                PdfDocument document;

                try
                {
                    document = new PdfReader().Open(Corpus.Read(file));
                }
                catch (Exception exception) when (exception is PdfEncryptedException or PdfFormatException)
                {
                    return;
                }

                using var opened = document;

                foreach (var number in document.ObjectNumbers.ToList())
                {
                    if (document.GetObject(new PdfObjectId(number)) is not PdfStream stream)
                    {
                        continue;
                    }

                    var data = stream.GetRawBytes();

                    if (!FlateFilter.HasPlainZlibHeader(data.Span))
                    {
                        continue;
                    }

                    Interlocked.Increment(ref read);

                    if (Disagreement(data[2..].ToArray()) is { } disagreement)
                    {
                        lock (failures)
                        {
                            failures.Add($"{file} {number}: {disagreement}");
                        }
                    }
                }
            });

        failures.Should().BeEmpty();
        read.Should().BeGreaterThan(1000);
    }

    [Fact]
    public void Reads_what_the_framework_compresses_whatever_the_data_and_the_level()
    {
        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(300).WithReplay(Seed, Gamma).WithQuietOnSuccess(true),
            Prop.ForAll(Compressed().ToArbitrary(), data => Disagreement(data) is null));
    }

    [Fact]
    public void Refuses_and_reads_damaged_data_as_the_framework_does()
    {
        // Bytes changed, dropped and inserted anywhere, the headers of blocks more often than chance would.
        var cases =
            from data in Compressed()
            from edits in Gen.Choose(1, 3)
            from random in Gen.Choose(0, int.MaxValue)
            select Damaged(data, edits, random);

        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(3_000).WithReplay(Seed, Gamma).WithQuietOnSuccess(true),
            Prop.ForAll(cases.ToArbitrary(), data => Disagreement(data) is null));
    }

    [Fact]
    public void Refuses_and_reads_bytes_that_were_never_compressed_as_the_framework_does()
    {
        var random = new Random(810);

        for (var i = 0; i < 50_000; i++)
        {
            var data = new byte[random.Next(1, 200)];
            random.NextBytes(data);

            // A header of each kind of block in turn: a third of random bytes starts none.
            data[0] = (byte)((data[0] & ~7) | (i % 3 << 1) | (i & 1));
            Disagreement(data).Should().BeNull("of {0}", Convert.ToHexString(data));
        }
    }

    public static TheoryData<string, string> Shapes => new()
    {
        { "more than 286 codes of literals and lengths", "1111 0 10" },
        { "nothing", "" },
        { "a block of the kind there is none of", "1 11" },
        { "a stored block whose length is wrong", "1 00 00000 1000000000000000 1000000000000000" },
        { "a stored block that ends past the data", "1 00 00000 1111000000000000 0000111111111111 00000000" },
        { "a stored block of nothing", "1 00 00000 0000000000000000 1111111111111111" },
        { "a copy from before the first byte", "1 10 0000001 00000 0000000" },
        { "a length no code should give", "1 10 11000110 00000 0000000" },
        { "a distance no code should give", "1 10 00110000 0000001 11110 0000000" },
        { "data that ends inside a code", "1 10 00110000 0011" },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Refuses_and_reads_shapes_made_by_hand_as_the_framework_does(string shape, string bits)
    {
        Disagreement(Packed(bits)).Should().BeNull("of {0}", shape);
    }

    [Fact]
    public void Takes_the_codes_of_a_block_the_framework_takes()
    {
        // A literal and the block's end, each on one bit; then the same with as many codes as a block may give.
        Takes(Codes(Lengths(257, (0, 1), (256, 1)), [0]) + "0 1");
        Takes(Codes(Lengths(286, (0, 1), (256, 1)), new int[30]) + "0 1");

        // A lone code of one bit, for the block's end and for a distance.
        Takes(Codes(Lengths(257, (256, 1)), [0]) + "0");
        Takes(Codes(Lengths(258, (0, 2), (256, 2), (257, 1)), [1]) + "10 0 0 11");

        static void Takes(string bits)
        {
            Disagreement(Packed(bits)).Should().BeNull("of {0}", bits);
            Decode(Packed(bits), new DeflatePosition(0), [], null).Whole.Should().BeTrue("of {0}", bits);
        }
    }

    [Fact]
    public void Refuses_the_codes_of_a_block_the_framework_refuses_before_any_is_used()
    {
        int[] sound = Lengths(257, (0, 1), (256, 1));

        // More codes of literals and lengths, or of distances, than there are symbols.
        Refuses(Codes(Lengths(287, (0, 1), (256, 1)), [0]) + "0 1");
        Refuses(Codes(sound, new int[31]) + "0 1");

        // Codes that leave some bits without a symbol: of the lengths, of the literals, of the distances; and none for the end.
        Refuses(Codes(sound, [0], lengthCodes: 15) + "0 1");
        Refuses(Codes(Lengths(257, (0, 1), (256, 2)), [0]) + "0 10");
        Refuses(Codes(sound, [2]) + "0 1");
        Refuses(Codes(Lengths(257, (0, 1), (1, 1)), [0]) + "0 1");

        // More codes than their bits hold.
        Refuses(Codes(Lengths(257, (0, 1), (1, 1), (256, 1)), [0]) + "0 1");

        static void Refuses(string bits)
        {
            Disagreement(Packed(bits)).Should().BeNull("of {0}", bits);

            // By a reader that holds nothing of the codes of the block before.
            var reader = new DeflateReader();
            var position = new DeflatePosition(0);
            reader.Read(new DeflateData(Packed(Codes(Lengths(257, (0, 1), (256, 1)), [0]) + "0 1")), ref position, out _, out _).Should().Be(DeflateElement.BlockStart);
            position = new DeflatePosition(0);
            reader.Read(new DeflateData(Packed(bits)), ref position, out _, out _).Should().Be(DeflateElement.Fault, "of {0}", bits);
        }
    }

    [Fact]
    public void Refuses_bits_that_a_lone_code_or_none_does_not_have()
    {
        Refuses(Codes(Lengths(257, (256, 1)), [0]) + "1 0");
        Refuses(Codes(Lengths(257, (256, 1)), [0]) + "1 000000000000000 0");
        Refuses(Codes(Lengths(258, (0, 2), (256, 2), (257, 1)), [1]) + "10 0 1 11 0");
        Refuses(Codes(Lengths(258, (0, 2), (256, 2), (257, 1)), [0]) + "10 0 0 11 0");

        static void Refuses(string bits)
        {
            Disagreement(Packed(bits)).Should().BeNull("of {0}", bits);
            Decode(Packed(bits), new DeflatePosition(0), [], null).Whole.Should().BeFalse("of {0}", bits);
        }
    }

    [Fact]
    public void Resumes_from_any_position_it_kept()
    {
        // The position kept at each element, and nothing else of the reader, is what another goes on from, to the same end.
        var plain = Text(30_000, 7);
        var compressed = Deflate(plain, CompressionLevel.Optimal);
        byte[] data = [.. compressed.AsSpan(0, compressed.Length)];
        var positions = new List<(DeflatePosition Position, int Decoded)>();
        var whole = Decode(data, new DeflatePosition(0), [], positions);
        whole.Whole.Should().BeTrue();
        whole.Output.Should().Equal(plain);

        for (var i = 0; i < positions.Count; i += 1 + (i % 97))
        {
            var (position, decoded) = positions[i];
            var resumed = Decode(data, position, plain.AsSpan(0, decoded), null);

            resumed.Whole.Should().BeTrue();
            resumed.End.Should().Be(whole.End);
            resumed.Output.AsSpan().SequenceEqual(plain).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(nameof(LineEndingEdit.CarriageReturnInserted), 0x0A)]
    [InlineData(nameof(LineEndingEdit.LineFeedReplaced), 0x0A)]
    [InlineData(nameof(LineEndingEdit.CarriageReturnDropped), 0x0D)]
    [InlineData(nameof(LineEndingEdit.LineFeedInserted), 0x0D)]
    public void Edited_data_reads_as_the_bytes_the_edit_leaves(string name, byte at)
    {
        // Every byte, every bit and every run of bytes, around an edit made anywhere, the first and the last byte included.
        var edit = Enum.Parse<LineEndingEdit>(name);

        for (var index = 0; index < 20; index++)
        {
            byte[] data = [.. Enumerable.Range(0x41, 20).Select(i => (byte)i)];
            data[index] = at;
            byte[] expected = edit switch
            {
                LineEndingEdit.CarriageReturnInserted => [.. data[..index], 0x0D, .. data[index..]],
                LineEndingEdit.LineFeedReplaced => [.. data[..index], 0x0D, .. data[(index + 1)..]],
                LineEndingEdit.CarriageReturnDropped => [.. data[..index], .. data[(index + 1)..]],
                _ => [.. data[..(index + 1)], 0x0A, .. data[(index + 1)..]],
            };
            var edited = new DeflateData(data, index, edit);
            var plain = new DeflateData(expected);

            edited.Length.Should().Be(expected.Length);

            for (var i = 0; i < expected.Length; i++)
            {
                edited[i].Should().Be(expected[i]);
                var run = new byte[Math.Min(expected.Length - i, 1 + (i % 9))];
                edited.CopyTo(i, run);
                run.Should().Equal(expected.AsSpan(i, run.Length).ToArray());
            }

            for (var bit = 0; bit < 8 * (expected.Length + 1); bit++)
            {
                edited.Bits(bit).Should().Be(plain.Bits(bit));
            }
        }
    }

    [Fact]
    public void Adds_up_bytes_times_their_weights_whatever_their_number()
    {
        var random = new Random(810);

        foreach (var length in (int[])[0, 1, 31, 32, 33, 63, 64, 255, 256, 257, 8191, 8192, 8193, 32768])
        {
            var values = new byte[length];
            var weights = new ushort[length];
            random.NextBytes(values);
            long expected = 0;

            for (var i = 0; i < length; i++)
            {
                weights[i] = (ushort)random.Next(65_521);
                expected += (long)values[i] * weights[i];
            }

            WeightedSum.Of(values, weights).Should().Be(expected);
            values.AsSpan().Fill(0xFF);
            weights.AsSpan().Fill(0xFFFF);
            WeightedSum.Of(values, weights).Should().Be(length * 0xFFL * 0xFFFF, "the largest products do not overflow");
        }
    }

    /// <summary>Data of several kinds, a few bytes to a few blocks long, compressed as raw deflate at each level.</summary>
    internal static Gen<byte[]> Compressed() =>
        from length in Gen.Frequency((3, Gen.Choose(0, 600)), (2, Gen.Choose(0, 20_000)), (1, Gen.Choose(0, 150_000)))
        from kind in Gen.Choose(0, 5)
        from level in Gen.Elements(CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize)
        from seed in Gen.Choose(0, int.MaxValue)
        select Deflate(Plain(kind, length, seed), level);

    internal static byte[] Plain(int kind, int length, int seed)
    {
        var random = new Random(seed);
        var data = new byte[length];

        switch (kind)
        {
            case 0:
                return Text(length, seed);

            case 1:
                random.NextBytes(data);
                break;

            case 2:
                // Runs, whose copies overlap what they write.
                for (var i = 0; i < length;)
                {
                    var run = Math.Min(length - i, random.Next(1, 2_000));
                    data.AsSpan(i, run).Fill((byte)random.Next(256));
                    i += run;
                }

                break;

            case 3:
                // Few symbols, whose codes are short.
                for (var i = 0; i < length; i++)
                {
                    data[i] = (byte)(random.Next(4) == 0 ? random.Next(16) : 0);
                }

                break;

            case 4:
                // Text, then bytes of no order, then text: blocks of several kinds.
                Text(length, seed).CopyTo(data, 0);
                random.NextBytes(data.AsSpan(length / 3, length / 3));
                break;

            default:
                // Symbols of very unequal frequencies, whose codes are long.
                for (var i = 0; i < length; i++)
                {
                    data[i] = (byte)Math.Min(255, -Math.Log2(1 - random.NextDouble()) * 9);
                }

                break;
        }

        return data;
    }

    internal static byte[] Text(int length, int seed)
    {
        var random = new Random(seed);
        var text = new StringBuilder(length + 80);

        while (text.Length < length)
        {
            text.Append("BT /F1 12 Tf ").Append(random.Next(700)).Append(' ').Append(random.Next(700)).Append(" Td (Line ").Append(random.Next()).Append(") Tj ET\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString(0, length));
    }

    internal static byte[] Deflate(byte[] plain, CompressionLevel level)
    {
        using var compressed = new MemoryStream();

        using (var deflate = new DeflateStream(compressed, level, leaveOpen: true))
        {
            deflate.Write(plain);
        }

        return compressed.ToArray();
    }

    /// <summary>Decodes raw deflate data with the framework's inflater, and says whether it read it to the end of its last block.</summary>
    internal static (bool Whole, byte[] Output) Framework(byte[] data)
    {
        using var input = new FlateInput(data);
        using var deflate = new DeflateStream(input, CompressionMode.Decompress, leaveOpen: true);
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];

        try
        {
            // Read as the library does: a copy to a stream asks for the data after the last block too.
            int read;

            while ((read = deflate.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
            }
        }
        catch (Exception exception) when (FlateFilter.IsInflaterFault(exception))
        {
            return (false, []);
        }

        return (!input.ReadPastEnd, output.ToArray());
    }

    private static string? Disagreement(byte[] data)
    {
        var expected = Framework(data);
        var actual = Decode(data, new DeflatePosition(0), [], null);

        // The framework decodes nothing of no data, without a fault.
        return data.Length == 0 ? (actual.Whole ? "read whole" : null)
            : expected.Whole != actual.Whole ? $"the framework {(expected.Whole ? "reads" : "refuses")} it"
            : expected.Whole && !expected.Output.AsSpan().SequenceEqual(actual.Output) ? "other bytes"
            : expected.Whole && Framework(data[..(actual.End - 1)]).Whole ? "another end"
            : expected.Whole && !Framework(data[..actual.End]).Whole ? "another end"
            : null;
    }

    private static (bool Whole, byte[] Output, int End) Decode(
        byte[] encoded, DeflatePosition position, ReadOnlySpan<byte> before, List<(DeflatePosition Position, int Decoded)>? positions)
    {
        var data = new DeflateData(encoded);
        var reader = new DeflateReader();
        var output = new List<byte>(before.ToArray());
        reader.Resume(data, position);

        while (!position.Ended)
        {
            positions?.Add((position, output.Count));
            var element = reader.Read(data, ref position, out var length, out var value);

            if (element == DeflateElement.Fault || (element == DeflateElement.Copy && value > output.Count))
            {
                return (false, [], 0);
            }

            for (var i = 0; i < length; i++)
            {
                output.Add(element switch
                {
                    DeflateElement.Literal => (byte)value,
                    DeflateElement.Stored => encoded[value + i],
                    _ => output[^value],
                });
            }
        }

        return (true, [.. output], (int)((position.Bit + 7) >> 3));
    }

    private static byte[] Damaged(byte[] data, int edits, int seed)
    {
        var random = new Random(seed);
        var damaged = new List<byte>(data);

        for (var i = 0; i < edits && damaged.Count > 0; i++)
        {
            var at = random.Next(random.Next(2) == 0 ? Math.Min(damaged.Count, 80) : damaged.Count);

            switch (random.Next(4))
            {
                case 0:
                    damaged.RemoveAt(at);
                    break;

                case 1:
                    damaged.Insert(at, (byte)random.Next(256));
                    break;

                case 2:
                    damaged.RemoveRange(at, damaged.Count - at);
                    break;

                default:
                    damaged[at] ^= (byte)(1 << random.Next(8));
                    break;
            }
        }

        return [.. damaged];
    }

    /// <summary>Gives the lengths of the codes of <paramref name="count"/> symbols, 0 but for those <paramref name="given"/>.</summary>
    private static int[] Lengths(int count, params ReadOnlySpan<(int Symbol, int Length)> given)
    {
        var lengths = new int[count];

        foreach (var (symbol, length) in given)
        {
            lengths[symbol] = length;
        }

        return lengths;
    }

    /// <summary>
    /// Writes the start of a last block of its own codes: the lengths 0 to 15 have codes of four bits, each the length itself,
    /// or the first <paramref name="lengthCodes"/> of them.
    /// </summary>
    private static string Codes(int[] literals, int[] distances, int lengthCodes = 16)
    {
        var bits = new StringBuilder("101");
        Put(literals.Length - 257, 5);
        Put(distances.Length - 1, 5);
        Put(15, 4);

        foreach (var symbol in (int[])[16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1, 15])
        {
            Put(symbol < lengthCodes ? 4 : 0, 3);
        }

        foreach (var length in literals.Concat(distances))
        {
            bits.Append(Convert.ToString(length, 2).PadLeft(4, '0'));
        }

        return bits.ToString();

        void Put(int value, int count)
        {
            for (var i = 0; i < count; i++)
            {
                bits.Append((value >> i) & 1);
            }
        }
    }

    /// <summary>Packs bits, written in the order they are read, into bytes.</summary>
    internal static byte[] Packed(string bits)
    {
        bits = bits.Replace(" ", "", StringComparison.Ordinal);
        var data = new byte[(bits.Length + 7) / 8];

        for (var i = 0; i < bits.Length; i++)
        {
            data[i / 8] |= (byte)((bits[i] - '0') << (i % 8));
        }

        return data;
    }
}
