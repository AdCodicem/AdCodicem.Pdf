using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>
/// Writes an sfnt or a collection: the bytes in order, each at most once, and the numbers of its directories once they are
/// known. It grows with what is written, never past the longest the caller takes.
/// </summary>
/// <param name="maxLength">The longest the file may be.</param>
internal sealed class SfntBuilder(int maxLength) : IDisposable
{
    /// <summary>The length of the header of an sfnt, before its directory.</summary>
    public const int HeaderLength = 12;

    /// <summary>The length of an entry of the directory.</summary>
    public const int EntryLength = 16;

    /// <summary>What the checksum of a whole font is to be, <c>checksumAdjustment</c> included.</summary>
    private const uint WholeChecksum = 0xB1B0AFBA;

    /// <summary>Where <c>head</c> has its <c>checksumAdjustment</c>.</summary>
    private const int AdjustmentOffset = 8;

    private byte[] _bytes = ArrayPool<byte>.Shared.Rent(4096);

    /// <summary>Gets how many bytes were written.</summary>
    public int Length { get; private set; }

    /// <summary>Gives <paramref name="length"/> bytes at the end of the file to write into, which hold anything until then.</summary>
    public Span<byte> Append(long length)
    {
        if (length > maxLength - Length)
        {
            throw WebFontException.TooLong(maxLength);
        }

        var end = Length + (int)length;

        if (end > _bytes.Length)
        {
            var grown = ArrayPool<byte>.Shared.Rent((int)Math.Min(maxLength, Math.Max(end, 2L * _bytes.Length)));
            _bytes.AsSpan(0, Length).CopyTo(grown);
            ArrayPool<byte>.Shared.Return(_bytes);
            _bytes = grown;
        }

        var appended = _bytes.AsSpan(Length, (int)length);
        Length = end;
        return appended;
    }

    /// <summary>Writes a number of 16 bits at the end.</summary>
    public void AppendUInt16(int value) => BinaryPrimitives.WriteUInt16BigEndian(Append(sizeof(ushort)), (ushort)value);

    /// <summary>Writes a number of 32 bits at the end.</summary>
    public void AppendUInt32(uint value) => BinaryPrimitives.WriteUInt32BigEndian(Append(sizeof(uint)), value);

    /// <summary>Writes zeros up to the next multiple of four bytes after <paramref name="start"/>.</summary>
    public void Pad(int start = 0) => Append(-(Length - start) & 3).Clear();

    /// <summary>Gives what was written from <paramref name="start"/>, <paramref name="length"/> bytes, to read or to write again.</summary>
    public Span<byte> Written(int start, int length) => _bytes.AsSpan(0, Length).Slice(start, length);

    /// <summary>Writes the header of a font of <paramref name="tables"/> tables, and leaves the room of its directory.</summary>
    /// <returns>Where the directory starts.</returns>
    public int AppendHeader(uint flavor, int tables)
    {
        var selector = tables == 0 ? 0 : BitOperations.Log2((uint)tables);
        var range = EntryLength << selector;
        AppendUInt32(flavor);
        AppendUInt16(tables);
        AppendUInt16(range);
        AppendUInt16(selector);
        AppendUInt16((tables * EntryLength) - range);
        var directory = Length;
        Append((long)tables * EntryLength).Clear();
        return directory;
    }

    /// <summary>Writes the entry <paramref name="index"/> of the directory at <paramref name="directory"/>.</summary>
    public void WriteEntry(int directory, int index, in SfntTable table)
    {
        var entry = Written(directory + (index * EntryLength), EntryLength);
        BinaryPrimitives.WriteUInt32BigEndian(entry, table.Tag);
        BinaryPrimitives.WriteUInt32BigEndian(entry[4..], table.Checksum);
        BinaryPrimitives.WriteUInt32BigEndian(entry[8..], (uint)table.Offset);
        BinaryPrimitives.WriteUInt32BigEndian(entry[12..], (uint)table.Length);
    }

    /// <summary>Computes the checksum of the bytes from <paramref name="start"/> on, <paramref name="length"/> of them, the last word filled with zeros.</summary>
    public uint Checksum(int start, int length)
    {
        var bytes = Written(start, length);
        uint sum = 0;

        while (bytes.Length >= sizeof(uint))
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(bytes);
            bytes = bytes[sizeof(uint)..];
        }

        for (var i = 0; i < bytes.Length; i++)
        {
            sum += (uint)bytes[i] << (24 - (8 * i));
        }

        return sum;
    }

    /// <summary>Clears the <c>checksumAdjustment</c> of the <c>head</c> table at <paramref name="start"/>, which its checksum is computed without.</summary>
    public void ClearAdjustment(int start, int length)
    {
        if (length >= AdjustmentOffset + sizeof(uint))
        {
            Written(start + AdjustmentOffset, sizeof(uint)).Clear();
        }
    }

    /// <summary>Writes the <c>checksumAdjustment</c> of the <c>head</c> table at <paramref name="start"/>, once the rest of the font is written.</summary>
    public void WriteAdjustment(int start, int length)
    {
        if (length >= AdjustmentOffset + sizeof(uint))
        {
            BinaryPrimitives.WriteUInt32BigEndian(Written(start + AdjustmentOffset, sizeof(uint)), WholeChecksum - Checksum(0, Length));
        }
    }

    /// <summary>Gives the file.</summary>
    public SfntData Build() => new(_bytes.AsSpan(0, Length).ToArray());

    /// <inheritdoc/>
    public void Dispose()
    {
        ArrayPool<byte>.Shared.Return(_bytes);
        _bytes = [];
        Length = 0;
    }
}
