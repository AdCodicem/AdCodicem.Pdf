using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Reads the big-endian numbers of a font's table at an offset the font chose: past the table's end, they read as 0.</summary>
internal static class FontBytes
{
    /// <summary>Tells whether <paramref name="length"/> bytes at <paramref name="offset"/> lie within the table.</summary>
    public static bool Holds(this ReadOnlySpan<byte> table, long offset, int length) => offset >= 0 && offset <= table.Length - length;

    /// <summary>Reads an unsigned 16-bit number; 0 past the table's end.</summary>
    public static int UInt16At(this ReadOnlySpan<byte> table, long offset) =>
        table.Holds(offset, sizeof(ushort)) ? BinaryPrimitives.ReadUInt16BigEndian(table[(int)offset..]) : 0;

    /// <summary>Reads a signed 16-bit number; 0 past the table's end.</summary>
    public static int Int16At(this ReadOnlySpan<byte> table, long offset) => (short)table.UInt16At(offset);

    /// <summary>Reads an unsigned 24-bit number; 0 past the table's end.</summary>
    public static int UInt24At(this ReadOnlySpan<byte> table, long offset) =>
        table.Holds(offset, 3) ? (table[(int)offset] << 16) | BinaryPrimitives.ReadUInt16BigEndian(table[((int)offset + 1)..]) : 0;

    /// <summary>Reads an unsigned 32-bit number; 0 past the table's end.</summary>
    public static uint UInt32At(this ReadOnlySpan<byte> table, long offset) =>
        table.Holds(offset, sizeof(uint)) ? BinaryPrimitives.ReadUInt32BigEndian(table[(int)offset..]) : 0;
}
