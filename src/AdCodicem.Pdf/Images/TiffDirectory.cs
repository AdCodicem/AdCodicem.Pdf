using System.Buffers.Binary;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// One directory of a TIFF file (TIFF 6.0, section 2): the fields an image is read by, each read where it lies when asked for.
/// </summary>
internal sealed class TiffDirectory
{
    /// <summary>How long an entry of a directory is.</summary>
    public const int EntryLength = 12;

    private readonly ImageCursor _cursor;
    private readonly bool _little;
    private readonly Dictionary<TiffTag, (int Type, uint Count, long At)> _fields = [];

    private TiffDirectory(ImageCursor cursor, bool little)
    {
        _cursor = cursor;
        _little = little;
    }

    /// <summary>Gets where the directory starts.</summary>
    public long Offset { get; private init; }

    /// <summary>Gets where the next directory starts, 0 for none; null where the file ends before it says.</summary>
    public long? Next { get; private set; }

    /// <summary>Gets how many bytes the directory takes, its values elsewhere aside.</summary>
    public long Length { get; private set; }

    /// <summary>Reads the directory at <paramref name="offset"/>.</summary>
    /// <param name="cursor">The file.</param>
    /// <param name="little">Whether its numbers have their least significant byte first.</param>
    /// <param name="offset">Where the directory starts.</param>
    /// <param name="left">How many bytes it may take.</param>
    /// <returns>The directory; null where the file ends before it does, it has no field, or it takes more than <paramref name="left"/>.</returns>
    public static TiffDirectory? Read(ImageCursor cursor, bool little, long offset, long left)
    {
        Span<byte> bytes = stackalloc byte[EntryLength];
        cursor.Position = offset;

        if (!cursor.TryRead(bytes[..2]))
        {
            return null;
        }

        var directory = new TiffDirectory(cursor, little) { Offset = offset };
        var count = directory.UInt16(bytes);
        directory.Length = 2 + ((long)count * EntryLength) + 4;

        // One field at least (TIFF 6.0, section 2): zeros where a directory should be are a hole in the file.
        if (count == 0 || directory.Length > left || cursor.Left < directory.Length - 6)
        {
            return null;
        }

        for (var i = 0; i < count; i++)
        {
            var at = cursor.Position;

            if (!cursor.TryRead(bytes))
            {
                return null;
            }

            var tag = (TiffTag)directory.UInt16(bytes);
            var type = directory.UInt16(bytes[2..]);
            var values = directory.UInt32(bytes[4..]);

            // The first of a tag stated twice, as readers take it; a type of no known size gives nothing to read.
            if (Enum.IsDefined(tag) && SizeOf(type) is > 0 and var size)
            {
                _ = directory._fields.TryAdd(tag, (type, values, size * values <= 4 ? at + 8 : directory.UInt32(bytes[8..])));
            }
        }

        directory.Next = cursor.TryRead(bytes[..4]) ? directory.UInt32(bytes) : null;
        return directory;
    }

    /// <summary>Gives how many values <paramref name="tag"/> has; 0 where the directory has none.</summary>
    public long CountOf(TiffTag tag) => _fields.TryGetValue(tag, out var field) ? field.Count : 0;

    /// <summary>Gives where the values of <paramref name="tag"/> start and how many bytes they take; null where the directory has none.</summary>
    public (long Offset, long Length)? BytesOf(TiffTag tag) =>
        _fields.TryGetValue(tag, out var field) && field.Count > 0 ? (field.At, field.Count * (long)SizeOf(field.Type)) : null;

    /// <summary>Gives the first whole number of <paramref name="tag"/>; <paramref name="otherwise"/> where the directory has none that reads.</summary>
    public long Number(TiffTag tag, long otherwise)
    {
        Span<long> value = stackalloc long[1];
        return Numbers(tag, value) == 1 ? value[0] : otherwise;
    }

    /// <summary>
    /// Reads the first whole numbers of <paramref name="tag"/> into <paramref name="values"/>. A negative one, which nothing
    /// read here can be, comes out past what any size or count is.
    /// </summary>
    /// <returns>How many were read: fewer than asked for where the tag has fewer, or the file ends before.</returns>
    public int Numbers(TiffTag tag, Span<long> values)
    {
        if (!_fields.TryGetValue(tag, out var field) || field.Type is not (Byte or Short or Long or SignedShort or SignedLong))
        {
            return 0;
        }

        Span<byte> bytes = stackalloc byte[4];
        bytes = bytes[..SizeOf(field.Type)];
        _cursor.Position = field.At;
        var read = 0;

        while (read < values.Length && read < field.Count && _cursor.TryRead(bytes))
        {
            values[read++] = field.Type switch
            {
                Byte => bytes[0],
                Short or SignedShort => UInt16(bytes),
                _ => UInt32(bytes),
            };
        }

        return read;
    }

    /// <summary>
    /// Gives the fraction <paramref name="tag"/> is, or the number where a writer gave it one of another type; null where the
    /// directory has none, or one over zero.
    /// </summary>
    public double? Fraction(TiffTag tag)
    {
        Span<byte> bytes = stackalloc byte[8];

        if (!_fields.TryGetValue(tag, out var field) || field.Count == 0)
        {
            return null;
        }

        if (field.Type is Short or Long)
        {
            return Number(tag, 0);
        }

        if (field.Type is not (Rational or Float))
        {
            return null;
        }

        _cursor.Position = field.At;

        if (field.Type == Float)
        {
            return _cursor.TryRead(bytes[..4]) && BitConverter.UInt32BitsToSingle(UInt32(bytes)) is var number && float.IsFinite(number) ? number : null;
        }

        return _cursor.TryRead(bytes) && UInt32(bytes[4..]) is > 0 and var divisor ? (double)UInt32(bytes) / divisor : null;
    }

    private const int Byte = 1;
    private const int Short = 3;
    private const int Long = 4;
    private const int Rational = 5;
    private const int SignedShort = 8;
    private const int SignedLong = 9;
    private const int Float = 11;

    private static int SizeOf(int type) => type switch
    {
        Byte or 2 or 6 or 7 => 1, // and text, signed bytes, bytes of any meaning
        Short or SignedShort => 2,
        Long or SignedLong or Float or 13 => 4, // and offsets of directories
        Rational or 10 or 12 => 8,
        _ => 0,
    };

    private int UInt16(ReadOnlySpan<byte> bytes) => _little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);

    private uint UInt32(ReadOnlySpan<byte> bytes) => _little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
}
