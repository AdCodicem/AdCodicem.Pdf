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

        Read(new MemoryStream(Stored(length))).Should().Equal(Enumerable.Repeat((byte)7, length));
    }

    [Fact]
    public void Data_that_no_longer_decodes_at_the_second_reading_adds_nothing()
    {
        for (var reads = 1; reads < 12; reads++)
        {
            var data = Stored(40_000);
            var stream = new UnsteadyStream(data, int.MaxValue);
            stream.ChangeAfter(reads, () => data[2] = 0xFF);

            Read(stream, each => each.Should().BeGreaterThan(1, $"changed after {reads} reads")).Should().OnlyContain(value => value == 7);
        }
    }

    [Fact]
    public void An_inflater_disposed_of_gives_nothing()
    {
        var inflater = Over(new MemoryStream(Stored(100)), 109);
        inflater.Dispose();
        inflater.Dispose();

        inflater.Read(new byte[1]).Should().Be(0);
        inflater.Skip(1).Should().Be(0);
    }

    /// <summary>Data of one block of sevens, stored as they are, then a block of a type there is none of.</summary>
    private static byte[] Stored(int length) =>
        [0x78, 0x01, 0, (byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8), .. Enumerable.Repeat((byte)7, length), 0xFF, 0xFF, 0xFF, 0xFF];

    private static PngInflater Over(Stream stream, long length)
    {
        var pieces = new ImagePieces(new PdfLimitGuard(PdfReaderLimits.Default, throwOnLimit: true));
        pieces.Add(0, length);
        return new PngInflater(PdfFileSource.FromStream(stream), pieces);
    }

    private static List<byte> Read(Stream stream, Action<int>? each = null)
    {
        using var inflater = Over(stream, stream.Length);
        var decoded = new List<byte>();
        var buffer = new byte[64 * 1024];

        while (inflater.Read(buffer) is > 0 and var read)
        {
            each?.Invoke(read);
            decoded.AddRange(buffer.AsSpan(0, read));
        }

        return decoded;
    }
}
