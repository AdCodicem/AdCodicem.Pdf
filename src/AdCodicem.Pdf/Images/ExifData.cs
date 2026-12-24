using System.Buffers.Binary;

namespace AdCodicem.Pdf.Images;

/// <summary>What an EXIF segment says of how its image is shown: the orientation and the resolution of its first directory.</summary>
/// <param name="Orientation">The orientation, 1 to 8; 1 where the segment states none, or no such value.</param>
/// <param name="Resolution">The resolution; null where the segment states none.</param>
internal readonly record struct ExifData(int Orientation, ImageResolution? Resolution = null)
{
    private const int OrientationTag = 0x0112;
    private const int XResolutionTag = 0x011A;
    private const int YResolutionTag = 0x011B;
    private const int ResolutionUnitTag = 0x0128;
    private const int Byte = 1;
    private const int Short = 3;
    private const int Long = 4;
    private const int Rational = 5;
    private const int SignedShort = 8;
    private const int SignedLong = 9;

    /// <summary>
    /// Reads the first directory of <paramref name="tiff"/>, the segment's bytes from its byte order mark on. A segment that is
    /// damaged states what is read of it before the damage. The entries are walked once, each value read within the segment.
    /// </summary>
    public static ExifData Read(ReadOnlySpan<byte> tiff)
    {
        var none = new ExifData(1);

        if (tiff.Length < 8)
        {
            return none;
        }

        var little = tiff[..2].SequenceEqual("II"u8);

        if ((!little && !tiff[..2].SequenceEqual("MM"u8)) || UInt16(tiff, 2, little) != 42)
        {
            return none;
        }

        var directory = UInt32(tiff, 4, little);

        if (directory > tiff.Length - 2)
        {
            return none;
        }

        var at = (int)directory;
        var count = UInt16(tiff, at, little);
        at += 2;
        var (orientation, unit) = (1u, 2u);
        double? x = null, y = null;

        for (var i = 0; i < count && at <= tiff.Length - 12; i++, at += 12)
        {
            var tag = UInt16(tiff, at, little);
            var type = UInt16(tiff, at + 2, little);

            if (UInt32(tiff, at + 4, little) != 1)
            {
                continue;
            }

            switch (tag)
            {
                case OrientationTag when Whole(tiff.Slice(at + 8, 4), type, little) is { } value and >= 1 and <= 8:
                    orientation = value;
                    break;
                case ResolutionUnitTag when Whole(tiff.Slice(at + 8, 4), type, little) is { } value:
                    unit = value;
                    break;
                case XResolutionTag when type == Rational:
                    x = Quotient(tiff, UInt32(tiff, at + 8, little), little);
                    break;
                case YResolutionTag when type == Rational:
                    y = Quotient(tiff, UInt32(tiff, at + 8, little), little);
                    break;
            }
        }

        // One axis stated alone is taken for both.
        ImageResolution? resolution = (x ?? y, y ?? x, unit) switch
        {
            ({ } across, { } down, 2) => new ImageResolution(across, down),
            ({ } across, { } down, 3) => ImageResolution.PerCentimeter(across, down),
            _ => null,
        };

        return new ExifData((int)orientation, resolution);
    }

    /// <summary>
    /// Gives the whole number the four bytes of an entry of one value hold, in the integer types <see cref="TiffDirectory.Numbers"/>
    /// takes: some writers do not give a tag the type EXIF asks for. A negative one comes out past what any tag here can be.
    /// </summary>
    private static uint? Whole(ReadOnlySpan<byte> value, int type, bool little) => type switch
    {
        Byte => value[0],
        Short or SignedShort => (uint)UInt16(value, 0, little),
        Long or SignedLong => UInt32(value, 0, little),
        _ => null,
    };

    private static double? Quotient(ReadOnlySpan<byte> tiff, uint offset, bool little) =>
        offset <= tiff.Length - 8 && UInt32(tiff, (int)offset + 4, little) is > 0 and var divisor
            ? (double)UInt32(tiff, (int)offset, little) / divisor
            : null;

    private static int UInt16(ReadOnlySpan<byte> bytes, int at, bool little) =>
        little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes[at..]) : BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);

    private static uint UInt32(ReadOnlySpan<byte> bytes, int at, bool little) =>
        little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes[at..]) : BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);
}
