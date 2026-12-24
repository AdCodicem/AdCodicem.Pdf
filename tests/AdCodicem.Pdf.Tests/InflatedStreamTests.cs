using System.IO.Compression;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="InflatedStream"/> gives of data that is damaged, wherever the inflater's own reads end, and of a file that changes under it.</summary>
public class InflatedStreamTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void Damage_where_a_read_of_the_file_ends_adds_nothing(int reads)
    {
        // The inflater is given all of the block and none of the damage, then the damage alone.
        var length = (8192 * reads) - 5;

        Read(PdfFileSource.FromMemory(Stored(length))).Should().Equal(Enumerable.Repeat((byte)7, length));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(32_767)]
    [InlineData(32_768)]
    [InlineData(33_025)]
    [InlineData(40_000)]
    public void Every_byte_before_the_damage_is_given_wherever_it_lies_in_a_block(int length) =>
        Read(PdfFileSource.FromMemory(Stored(length))).Should().Equal(Enumerable.Repeat((byte)7, length));

    [Fact]
    public void A_last_byte_of_zero_before_the_damage_is_given_and_none_that_is_not_there()
    {
        foreach (var length in (ReadOnlySpan<int>)[1, 2, 100, 255, 256, 257, 300, 511, 512, 513, 5_000, 32_767, 32_768, 32_769, 40_000])
        {
            foreach (var last in (ReadOnlySpan<byte>)[0, 1, 0xFF])
            {
                // Compressed up to the last byte, all of it, then a block of a type there is none of.
                var samples = PngFiles.Samples(length, 1, 8, 0);
                samples[^1] = last;
                byte[] data = [.. Flushed(samples), 0xFF, 0xFF, 0xFF, 0xFF];

                Read(PdfFileSource.FromMemory(data)).Should().Equal(samples, $"{length} bytes end in {last}");
            }
        }
    }

    [Theory]
    [InlineData(0, 99)]
    [InlineData(200, 100)]
    public void Data_changed_before_its_last_byte_is_told_from_none_costs_none_before_it_and_adds_none_past_it(int then, int given)
    {
        // A hundred bytes, the last one zero, then damage: read, read again by steps then by bytes, and once more for that byte.
        var opened = 0;
        byte[] data = [.. Flushed(new byte[100]), 0xFF, 0xFF, 0xFF, 0xFF];
        using var inflater = new InflatedStream(() => new MemoryStream(opened++ < 3 ? data : Flushed(new byte[then])), long.MaxValue);

        inflater.Read(new byte[1_000]).Should().Be(given);
        inflater.Read(new byte[1_000]).Should().Be(0);
        opened.Should().Be(4);
    }

    [Fact]
    public void Data_that_no_longer_decodes_at_the_second_reading_adds_nothing()
    {
        for (var reads = 1; reads < 12; reads++)
        {
            var data = Stored(40_000);
            var file = new ChangingFile(data, reads, () => data[2] = 0xFF);

            Read(file, each => each.Should().BeGreaterThan(1, $"changed after {reads} reads")).Should().OnlyContain(value => value == 7);
        }
    }

    [Theory]
    [InlineData(200, 200)]
    [InlineData(long.MaxValue, 32 * 1024)]
    public void Damage_gone_at_the_second_reading_gives_a_block_at_most_or_what_is_asked_for(long length, int given)
    {
        // A hundred bytes, damage, and what a sound block of 40,000 would hold after it: sound once the first reading is over.
        byte[] data = [.. Stored(100), .. Enumerable.Repeat((byte)7, 40_000)];
        var file = new ChangingFile(data, reads: 2, () => new byte[] { 1, 0x40, 0x9C, 0xBF, 0x63 }.CopyTo(data, 107));

        Read(file, length: length).Should().Equal(Enumerable.Repeat((byte)7, given));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(32 * 1024, 1)]
    [InlineData(39_999, 1)]
    [InlineData(40_000, 3)] // The inflater reads the start of the block after the last byte: damage there is reached, and costs the bytes asked for.
    public void Damage_past_what_is_asked_for_is_not_reached(int length, int openings)
    {
        // Decoded, it would have the data read again, a byte at a time, for a strip of a sample or two.
        var opened = 0;
        using var inflater = new InflatedStream(() => { opened++; return new MemoryStream(Stored(40_000)); }, length);
        var given = 0;

        while (inflater.Read(new byte[50_000]) is > 0 and var read)
        {
            given += read;
        }

        given.Should().Be(length);
        opened.Should().Be(openings);
    }

    [Fact]
    public void Data_is_not_read_again_once_it_ended_in_damage()
    {
        var file = new ChangingFile(Stored(100), int.MaxValue, () => { });
        using var inflater = Over(file);
        while (inflater.Read(new byte[64]) > 0)
        {
        }

        var reads = file.Reads;
        inflater.Read(new byte[64]).Should().Be(0);
        file.Reads.Should().Be(reads);
    }

    [Fact]
    public void An_inflater_disposed_of_gives_nothing()
    {
        var inflater = Over(PdfFileSource.FromMemory(Stored(100)));
        inflater.Dispose();
        inflater.Dispose();

        inflater.Read(new byte[1]).Should().Be(0);
        inflater.Skip(1).Should().Be(0);
    }

    /// <summary>Gives <paramref name="bytes"/> compressed up to the last of them, the data not ended.</summary>
    private static byte[] Flushed(byte[] bytes)
    {
        var compressed = new MemoryStream();
        using var compressor = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true);
        compressor.Write(bytes);
        compressor.Flush();
        return compressed.ToArray();
    }

    /// <summary>Data of one block of sevens, stored as they are, then a block of a type there is none of.</summary>
    private static byte[] Stored(int length) =>
        [0x78, 0x01, 0, (byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8), .. Enumerable.Repeat((byte)7, length), 0xFF, 0xFF, 0xFF, 0xFF];

    private static InflatedStream Over(PdfFileSource file, long length = long.MaxValue)
    {
        var pieces = new ImagePieces(new ImagePieceBudget(PdfLimitGuard.Default));
        pieces.Add(0, file.Length);
        return InflatedStream.Over(file, pieces, length);
    }

    private static List<byte> Read(PdfFileSource file, Action<int>? each = null, long length = long.MaxValue)
    {
        using var inflater = Over(file, length);
        var decoded = new List<byte>();
        var buffer = new byte[64 * 1024];

        while (inflater.Read(buffer) is > 0 and var read)
        {
            each?.Invoke(read);
            decoded.AddRange(buffer.AsSpan(0, read));
        }

        return decoded;
    }

    /// <summary>A file changed by another after so many reads.</summary>
    private sealed class ChangingFile(byte[] data, int reads, Action change) : PdfFileSource
    {
        public int Reads { get; private set; }

        public override long Length => data.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            if (Reads++ == reads)
            {
                change();
            }

            var part = data.AsSpan((int)offset, buffer.Length);
            part.CopyTo(buffer);
            return part.Length;
        }
    }
}
