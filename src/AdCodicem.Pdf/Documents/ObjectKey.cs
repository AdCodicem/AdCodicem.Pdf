using System.Buffers.Binary;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The structural key of an object the copier may share (<see cref="StructuralKeys"/>): a SHA-256 of its canonical form, held as
/// four words so that an index of keys stores no array.
/// </summary>
internal readonly record struct ObjectKey(ulong A, ulong B, ulong C, ulong D)
{
    /// <summary>The length of a key in bytes.</summary>
    public const int Length = 32;

    /// <summary>Gives the key whose bytes are <paramref name="hash"/>.</summary>
    public static ObjectKey From(ReadOnlySpan<byte> hash) =>
        new(
            BinaryPrimitives.ReadUInt64BigEndian(hash),
            BinaryPrimitives.ReadUInt64BigEndian(hash[8..]),
            BinaryPrimitives.ReadUInt64BigEndian(hash[16..]),
            BinaryPrimitives.ReadUInt64BigEndian(hash[24..]));

    /// <summary>Writes the key's bytes into <paramref name="destination"/>, <see cref="Length"/> bytes at least.</summary>
    public void CopyTo(Span<byte> destination)
    {
        BinaryPrimitives.WriteUInt64BigEndian(destination, A);
        BinaryPrimitives.WriteUInt64BigEndian(destination[8..], B);
        BinaryPrimitives.WriteUInt64BigEndian(destination[16..], C);
        BinaryPrimitives.WriteUInt64BigEndian(destination[24..], D);
    }
}
