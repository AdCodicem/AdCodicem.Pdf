using System.Buffers.Binary;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A TIFF file written a piece at a time, for what no file of the corpus holds: data put anywhere, and directories of the
/// fields given, sound or not.
/// </summary>
/// <param name="little">Whether its numbers have their least significant byte first.</param>
public sealed class TiffFile(bool little = false)
{
    /// <summary>The types of a field's values.</summary>
    private const int Short = 3, Long = 4, Rational = 5, Undefined = 7;

    private readonly List<byte> _bytes = [.. little ? "II"u8 : "MM"u8, .. Ordered([0, 42], little), 0, 0, 0, 0];

    /// <summary>Where the offset of the next directory goes.</summary>
    private int _link = 4;

    /// <summary>Gets where the next piece starts.</summary>
    public int Length => _bytes.Count;

    /// <summary>Gets where the last directory starts.</summary>
    public int Last { get; private set; }

    /// <summary>Puts <paramref name="bytes"/> at the end of the file, and gives where they start.</summary>
    public int Put(params ReadOnlySpan<byte> bytes)
    {
        var at = _bytes.Count;
        _bytes.AddRange(bytes);
        return at;
    }

    /// <summary>Gives a field of numbers of 16 bits.</summary>
    public static (int Tag, int Type, long[] Values) Shorts(int tag, params long[] values) => (tag, Short, values);

    /// <summary>Gives a field of numbers of 32 bits.</summary>
    public static (int Tag, int Type, long[] Values) Longs(int tag, params long[] values) => (tag, Long, values);

    /// <summary>Gives a field that is one fraction.</summary>
    public static (int Tag, int Type, long[] Values) Fraction(int tag, long over, long under = 1) => (tag, Rational, [over, under]);

    /// <summary>Gives a field of bytes.</summary>
    public static (int Tag, int Type, long[] Values) Bytes(int tag, params byte[] values) => (tag, Undefined, [.. values.Select(value => (long)value)]);

    /// <summary>Adds a directory of <paramref name="fields"/>, which the one before names as the next.</summary>
    public TiffFile Directory(params (int Tag, int Type, long[] Values)[] fields)
    {
        var entries = new List<byte>();

        foreach (var (tag, type, values) in fields)
        {
            byte[] written = [.. values.SelectMany(value => type switch { Short or 8 => Two(value), 2 or Undefined => [(byte)value], _ => Four(value) })];
            entries.AddRange([.. Two(tag), .. Two(type), .. Four(type == Rational ? values.Length / 2 : values.Length)]);
            entries.AddRange(written.Length <= 4 ? [.. written, .. new byte[4 - written.Length]] : Four(Put(written)));
        }

        Last = Put([.. Two(fields.Length), .. entries, 0, 0, 0, 0]);
        Link(Last);
        _link = Length - 4;
        return this;
    }

    /// <summary>Has the last directory, or the header where there is none, name <paramref name="offset"/> as the next.</summary>
    public TiffFile Link(int offset)
    {
        var bytes = Four(offset);

        for (var i = 0; i < bytes.Length; i++)
        {
            _bytes[_link + i] = bytes[i];
        }

        return this;
    }

    /// <summary>Gives the file.</summary>
    public byte[] ToArray() => [.. _bytes];

    private byte[] Two(long value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
        return Ordered(bytes, little);
    }

    private byte[] Four(long value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)value);
        return Ordered(bytes, little);
    }

    private static byte[] Ordered(byte[] bytes, bool little) => little ? [.. bytes.Reverse()] : bytes;
}
