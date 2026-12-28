using System.Buffers.Binary;
using System.Numerics;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Writes an sfnt of TrueType outlines from its tables: the directory, each table on four bytes, and the checksums.</summary>
internal static class SfntWriter
{
    private const int Header = 12;
    private const int Record = 16;

    /// <summary>What the sum of a whole font and the number its <c>head</c> table holds for it make.</summary>
    private const uint CheckSumMagic = 0xB1B0AFBA;

    /// <summary>Where <c>head</c> has that number.</summary>
    private const int CheckSumAdjustment = 8;

    /// <summary>Writes <paramref name="tables"/>, which hold <c>head</c>, in the order of their tags.</summary>
    /// <param name="tables">The tables, no two of a tag.</param>
    public static byte[] Write(List<(uint Tag, ReadOnlyMemory<byte> Table)> tables)
    {
        tables.Sort(static (one, other) => one.Tag.CompareTo(other.Tag));
        var start = Header + (Record * tables.Count);
        var length = start;

        foreach (var (_, table) in tables)
        {
            length = checked(length + Padded(table.Length));
        }

        var font = new byte[length];
        var power = BitOperations.Log2((uint)tables.Count);
        BinaryPrimitives.WriteUInt32BigEndian(font, FontTag.TrueType);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(4), (ushort)tables.Count);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(6), (ushort)(Record << power));
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(8), (ushort)power);
        BinaryPrimitives.WriteUInt16BigEndian(font.AsSpan(10), (ushort)(Record * (tables.Count - (1 << power))));

        var (at, head) = (start, 0);

        for (var i = 0; i < tables.Count; i++)
        {
            var (tag, table) = tables[i];
            table.Span.CopyTo(font.AsSpan(at));

            if (tag == FontTag.Head)
            {
                head = at;
                font.AsSpan(at + CheckSumAdjustment, sizeof(uint)).Clear();
            }

            var record = font.AsSpan(Header + (Record * i), Record);
            BinaryPrimitives.WriteUInt32BigEndian(record, tag);
            BinaryPrimitives.WriteUInt32BigEndian(record[4..], CheckSumOf(font.AsSpan(at, Padded(table.Length))));
            BinaryPrimitives.WriteUInt32BigEndian(record[8..], (uint)at);
            BinaryPrimitives.WriteUInt32BigEndian(record[12..], (uint)table.Length);
            at += Padded(table.Length);
        }

        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(head + CheckSumAdjustment), CheckSumMagic - CheckSumOf(font));
        return font;
    }

    private static int Padded(int length) => checked(length + 3) & ~3;

    /// <summary>Sums the 32-bit words of <paramref name="bytes"/>, a whole number of them.</summary>
    private static uint CheckSumOf(ReadOnlySpan<byte> bytes)
    {
        var sum = 0u;

        for (var at = 0; at < bytes.Length; at += sizeof(uint))
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
        }

        return sum;
    }
}
