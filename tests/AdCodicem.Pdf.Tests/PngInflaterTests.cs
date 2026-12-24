using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>What <see cref="PngInflater"/> gives of data that is damaged, wherever the inflater's own reads end, and of a file that changes under it.</summary>
public class PngInflaterTests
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

    [Fact]
    public void Damage_gone_at_the_second_reading_gives_a_block_at_most()
    {
        // A hundred bytes, damage, and what a sound block of 40,000 would hold after it: sound once the first reading is over.
        byte[] data = [.. Stored(100), .. Enumerable.Repeat((byte)7, 40_000)];
        var file = new ChangingFile(data, reads: 2, () => new byte[] { 1, 0x40, 0x9C, 0xBF, 0x63 }.CopyTo(data, 107));

        Read(file).Should().Equal(Enumerable.Repeat((byte)7, 32 * 1024));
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

    /// <summary>Data of one block of sevens, stored as they are, then a block of a type there is none of.</summary>
    private static byte[] Stored(int length) =>
        [0x78, 0x01, 0, (byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8), .. Enumerable.Repeat((byte)7, length), 0xFF, 0xFF, 0xFF, 0xFF];

    private static PngInflater Over(PdfFileSource file)
    {
        var pieces = new ImagePieces(new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: true));
        pieces.Add(0, file.Length);
        return new PngInflater(file, pieces);
    }

    private static List<byte> Read(PdfFileSource file, Action<int>? each = null)
    {
        using var inflater = Over(file);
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
