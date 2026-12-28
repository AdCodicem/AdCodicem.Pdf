using System.Buffers;
using System.IO.Compression;
using AdCodicem.Pdf.IO.Filters;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Decodes WOFF 1.0 (W3C Recommendation, 13 December 2012): a font whose tables are each compressed by zlib, or stored.</summary>
internal static class WoffDecoder
{
    private const int HeaderLength = 44;

    /// <summary>Decodes <paramref name="data"/>.</summary>
    public static SfntData Decode(ReadOnlySpan<byte> data, int maxLength)
    {
        var header = new FontDataReader(data);
        header.ReadUInt32();
        var flavor = header.ReadUInt32();
        header.ReadUInt32();
        var count = header.ReadUInt16();
        header.Read(HeaderLength - header.Position);
        var tables = new Entry[header.Left / Entry.Size < count ? throw WebFontException.Malformed("ends inside its directory") : count];
        long length = SfntBuilder.HeaderLength + ((long)count * SfntBuilder.EntryLength);

        for (var i = 0; i < count; i++)
        {
            tables[i] = Entry.Read(ref header);

            if (tables[i].Compressed > tables[i].Length || tables[i].Offset > data.Length || tables[i].Compressed > data.Length - tables[i].Offset)
            {
                throw WebFontException.Malformed("has a table that lies outside it");
            }

            length += (tables[i].Length + 3L) & ~3L;
        }

        if (length > maxLength)
        {
            throw WebFontException.TooLong(maxLength);
        }

        using var font = new SfntBuilder(maxLength);
        var directory = font.AppendHeader(flavor, count);

        for (var i = 0; i < count; i++)
        {
            var (tag, offset, compressed, tableLength, checksum) = tables[i];
            var source = data.Slice((int)offset, (int)compressed);
            var start = font.Length;
            var table = font.Append(tableLength);

            if (compressed == tableLength)
            {
                source.CopyTo(table);
            }
            else if (!TryInflate(source, table))
            {
                throw WebFontException.Malformed("has a table that does not decompress to the length it gives");
            }

            font.Pad();
            font.WriteEntry(directory, i, new SfntTable(tag, checksum, start, (int)tableLength));
        }

        return font.Build();
    }

    private static bool TryInflate(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var rented = ArrayPool<byte>.Shared.Rent(source.Length);

        try
        {
            source.CopyTo(rented);
            using var input = new MemoryStream(rented, 0, source.Length, writable: false);
            using var zlib = new ZLibStream(input, CompressionMode.Decompress);
            return zlib.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false) == destination.Length && zlib.ReadByte() < 0;
        }
        catch (Exception exception) when (FlateFilter.IsInflaterFault(exception))
        {
            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>An entry of the directory: where the table lies, its length there and once decompressed, and its checksum.</summary>
    private readonly record struct Entry(uint Tag, uint Offset, uint Compressed, uint Length, uint Checksum)
    {
        public const int Size = 20;

        public static Entry Read(ref FontDataReader reader) =>
            new(reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32());
    }
}
