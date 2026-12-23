using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>Writes small PNG files (ISO/IEC 15948), chunk by chunk: what a test needs one to say, right or wrong.</summary>
public static class PngFiles
{
    private static readonly (int X, int Y, int Across, int Down)[] Passes =
        [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)];

    /// <summary>Gets the eight bytes a file starts with.</summary>
    public static byte[] Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>A chunk, with its checksum or one that disagrees.</summary>
    public static byte[] Chunk(string type, byte[] content, bool sound = true)
    {
        byte[] checkedBytes = [.. Encoding.ASCII.GetBytes(type), .. content];
        return [.. BigEndian((uint)content.Length), .. checkedBytes, .. BigEndian(Crc32(checkedBytes) ^ (sound ? 0u : 1u))];
    }

    /// <summary>The <c>IHDR</c> chunk.</summary>
    public static byte[] Header(uint width, uint height, int bits, int type, int interlace = 0, int compression = 0, int filter = 0, bool sound = true) =>
        Chunk("IHDR", [.. BigEndian(width), .. BigEndian(height), (byte)bits, (byte)type, (byte)compression, (byte)filter, (byte)interlace], sound);

    /// <summary>A file of <paramref name="chunks"/>, its end added.</summary>
    public static byte[] Of(params byte[][] chunks) => [.. Signature, .. chunks.SelectMany(chunk => chunk), .. Chunk("IEND", [])];

    /// <summary>A file of plain <paramref name="samples"/>, packed as its rows are, with <paramref name="chunks"/> before its data.</summary>
    public static byte[] File(int width, int height, int bits, int type, byte[] samples, bool interlaced = false, params byte[][] chunks) =>
        Of([Header((uint)width, (uint)height, bits, type, interlaced ? 1 : 0), .. chunks, Chunk("IDAT", Compressed(Filtered(width, height, bits, type, samples, interlaced)))]);

    /// <summary>Gives how many samples a pixel of <paramref name="type"/> takes.</summary>
    public static int Channels(int type) => type switch { 2 => 3, 4 => 2, 6 => 4, _ => 1 };

    /// <summary>Gives samples of every value, not the same twice for a seed, packed as the rows of an image are, their padding zero.</summary>
    public static byte[] Samples(int width, int height, int bits, int type, int seed = 1, int most = int.MaxValue)
    {
        var random = new Random(seed);
        var across = width * Channels(type);
        var row = ((across * bits) + 7) / 8;
        var samples = new byte[row * height];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < across; x++)
            {
                Put(samples.AsSpan(y * row, row), x, bits, random.Next(Math.Min(most, 1 << bits)));
            }
        }

        return samples;
    }

    /// <summary>Gives sample <paramref name="index"/> of a row.</summary>
    public static int Get(ReadOnlySpan<byte> row, int index, int bits) => bits == 16
        ? BinaryPrimitives.ReadUInt16BigEndian(row[(index * 2)..])
        : (row[index * bits / 8] >> (8 - bits - (index * bits % 8))) & ((1 << bits) - 1);

    /// <summary>The rows of <paramref name="samples"/> as the data holds them: each after the filter it names, the five in turn.</summary>
    public static byte[] Filtered(int width, int height, int bits, int type, byte[] samples, bool interlaced = false)
    {
        var channels = Channels(type);
        var row = ((width * channels * bits) + 7) / 8;
        var output = new List<byte>();

        foreach (var (x, y, across, down) in interlaced ? Passes : [(0, 0, 1, 1)])
        {
            var columns = (width - x + across - 1) / across;
            var length = ((columns * channels * bits) + 7) / 8;
            var above = new byte[length];

            for (var line = y; columns > 0 && line < height; line += down)
            {
                var pass = new byte[length];

                for (var column = 0; column < columns * channels; column++)
                {
                    var from = ((x + (column / channels * across)) * channels) + (column % channels);
                    Put(pass, column, bits, Get(samples.AsSpan(line * row, row), from, bits));
                }

                Filter(output, (line - y) / down % 5, pass, above, Math.Max(1, channels * bits / 8));
                above = pass;
            }
        }

        return [.. output];
    }

    /// <summary>Compresses <paramref name="data"/> with zlib.</summary>
    public static byte[] Compressed(byte[] data)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>The checksum of a chunk.</summary>
    public static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;

        foreach (var value in bytes)
        {
            crc ^= value;

            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc >> 1) ^ (0xEDB88320 & (0 - (crc & 1)));
            }
        }

        return ~crc;
    }

    /// <summary>The <c>pHYs</c> chunk.</summary>
    public static byte[] PhysicalSize(uint x, uint y, int unit) => Chunk("pHYs", [.. BigEndian(x), .. BigEndian(y), (byte)unit]);

    /// <summary>The <c>iCCP</c> chunk of <paramref name="profile"/>.</summary>
    public static byte[] Profile(byte[] profile) => Chunk("iCCP", [.. "a profile"u8, 0, 0, .. Compressed(profile)]);

    private static void Filter(List<byte> output, int filter, byte[] row, byte[] above, int pixel)
    {
        output.Add((byte)filter);

        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= pixel ? row[i - pixel] : 0, up = above[i], corner = i >= pixel ? above[i - pixel] : 0;
            var predicted = filter switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Nearest(left, up, corner), _ => 0 };
            output.Add((byte)(row[i] - predicted));
        }
    }

    private static int Nearest(int left, int up, int corner)
    {
        var estimate = left + up - corner;
        return new[] { left, up, corner }.MinBy(value => Math.Abs(estimate - value));
    }

    private static void Put(Span<byte> row, int index, int bits, int value)
    {
        if (bits == 16)
        {
            BinaryPrimitives.WriteUInt16BigEndian(row[(index * 2)..], (ushort)value);
        }
        else
        {
            row[index * bits / 8] |= (byte)(value << (8 - bits - (index * bits % 8)));
        }
    }

    private static byte[] BigEndian(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
