using System.Buffers.Binary;
using System.Text;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// Image files written byte by byte, for what no file of the corpus holds: their headers are those of a sound file, and their
/// coded data stands for pixels nothing here decodes.
/// </summary>
public static class ImageFiles
{
    /// <summary>The coded data of the JPEG files made here: a stuffed byte 255, then a restart marker, which end no scan.</summary>
    private static readonly byte[] Scan = [0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD0, 0x56];

    /// <summary>Gives a marker and its segment, the length counted.</summary>
    public static byte[] Segment(int marker, params byte[] content) =>
        [0xFF, (byte)marker, .. BigEndian16(content.Length + 2), .. content];

    /// <summary>Gives a JFIF segment, a thumbnail of <paramref name="thumbnail"/> pixels a side with it.</summary>
    public static byte[] Jfif(int unit, int x, int y, int thumbnail = 0) =>
        Segment(0xE0, [.. "JFIF\0"u8, 1, 2, (byte)unit, .. BigEndian16(x), .. BigEndian16(y), (byte)thumbnail, (byte)thumbnail, .. new byte[3 * thumbnail * thumbnail]]);

    /// <summary>Gives an Adobe segment, its transform as given: 0 none, 1 YCbCr, 2 YCCK.</summary>
    public static byte[] Adobe(int transform) => Segment(0xEE, [.. "Adobe"u8, 0, 100, 0, 0, 0, 0, (byte)transform]);

    /// <summary>
    /// Gives an EXIF segment whose first directory holds an orientation and a resolution, each where it is given. The
    /// orientation and the unit are of the TIFF type <paramref name="whole"/>, a short unless another is given.
    /// </summary>
    public static byte[] Exif(int? orientation = null, (uint Over, uint Under)? x = null, (uint Over, uint Under)? y = null, int? unit = null, bool little = false, int whole = 3) =>
        Segment(0xE1, [.. "Exif\0\0"u8, .. Tiff(orientation, x, y, unit, little, whole)]);

    /// <summary>Gives a frame header: 8 bits a component, one byte 17 of sampling each, the components named from 1.</summary>
    public static byte[] Frame(int width, int height, int components, int marker = 0xC0, int bits = 8, string? names = null)
    {
        var content = new List<byte> { (byte)bits };
        content.AddRange(BigEndian16(height));
        content.AddRange(BigEndian16(width));
        content.Add((byte)components);

        for (var i = 0; i < components; i++)
        {
            content.AddRange([names is null ? (byte)(i + 1) : (byte)names[i], 0x11, 0]);
        }

        return Segment(marker, [.. content]);
    }

    /// <summary>Gives a JPEG file: its segments, a frame header, one scan, and what follows the image.</summary>
    public static byte[] Jpeg(int width, int height, int components, params byte[][] segments) =>
        JpegOf([.. segments, Frame(width, height, components)]);

    /// <summary>Gives a JPEG file of the segments given, its frame header among them, and one scan.</summary>
    public static byte[] JpegOf(params byte[][] segments) =>
        [0xFF, 0xD8, .. segments.SelectMany(segment => segment), .. Segment(0xDA, 1, 1, 0, 0, 63, 0), .. Scan, 0xFF, 0xD9];

    /// <summary>Gives <paramref name="jpeg"/> with <paramref name="segments"/> right after its first marker.</summary>
    public static byte[] WithSegments(ReadOnlySpan<byte> jpeg, params byte[][] segments) =>
        [.. jpeg[..2], .. segments.SelectMany(segment => segment), .. jpeg[2..]];

    /// <summary>Gives the header of an ICC profile, and as much as it takes to be <paramref name="length"/> bytes long.</summary>
    public static byte[] Icc(string space, string kind = "mntr", byte major = 2, byte minor = 0x10, int length = 200)
    {
        var profile = new byte[length];
        BinaryPrimitives.WriteInt32BigEndian(profile, length);
        profile[8] = major;
        profile[9] = minor;
        Encoding.ASCII.GetBytes(kind).CopyTo(profile, 12);
        Encoding.ASCII.GetBytes(space.PadRight(4)).CopyTo(profile, 16);
        "XYZ "u8.CopyTo(profile.AsSpan(20));
        "acsp"u8.CopyTo(profile.AsSpan(36));

        for (var i = 128; i < length; i++)
        {
            profile[i] = (byte)i;
        }

        return profile;
    }

    /// <summary>Gives the segment of one piece of a profile, <paramref name="number"/> of <paramref name="count"/>.</summary>
    public static byte[] IccSegment(int number, int count, params byte[] piece) =>
        Segment(0xE2, [.. "ICC_PROFILE\0"u8, (byte)number, (byte)count, .. piece]);

    /// <summary>Gives a box of a JPEG 2000 file.</summary>
    public static byte[] Box(string type, params byte[] content) =>
        [.. BigEndian32((uint)(content.Length + 8)), .. Encoding.ASCII.GetBytes(type), .. content];

    /// <summary>Gives a JPEG 2000 codestream: its size marker, the markers given, and one tile of a few bytes.</summary>
    public static byte[] Codestream(int width, int height, int components, int capabilities = 0, params byte[][] markers)
    {
        var size = new List<byte>();
        size.AddRange(BigEndian16(capabilities));
        size.AddRange([.. BigEndian32((uint)width + 3), .. BigEndian32((uint)height + 5), .. BigEndian32(3), .. BigEndian32(5)]);
        size.AddRange([.. BigEndian32((uint)width + 3), .. BigEndian32((uint)height + 5), .. BigEndian32(0), .. BigEndian32(0)]);
        size.AddRange(BigEndian16(components));

        for (var i = 0; i < components; i++)
        {
            size.AddRange([7, 1, 1]);
        }

        return
        [
            0xFF, 0x4F, .. Segment(0x51, [.. size]), .. markers.SelectMany(marker => marker),
            .. Segment(0x90, 0, 0, 0, 0, 0, 16, 0, 1), 0xFF, 0x93, 0x12, 0x34, 0xFF, 0xD9,
        ];
    }

    /// <summary>Gives a JP2 file: its signature, its type, a header of <paramref name="header"/>, then the boxes given.</summary>
    public static byte[] Jp2(byte[][] header, params byte[][] boxes) =>
        [.. Signature, .. Box("ftyp", [.. "jp2 "u8, 0, 0, 0, 0, .. "jp2 "u8]), .. Box("jp2h", [.. header.SelectMany(box => box)]), .. boxes.SelectMany(box => box)];

    /// <summary>The box every JPEG 2000 file starts with.</summary>
    public static byte[] Signature => Box("jP  ", 0x0D, 0x0A, 0x87, 0x0A);

    /// <summary>Gives a box that says the colors are those of an enumerated color space: 16 is sRGB, 17 gray.</summary>
    public static byte[] Colors(int space, byte method = 1) => Box("colr", [method, 0, 0, .. BigEndian32((uint)space)]);

    /// <summary>Gives a resolution box holding boxes of <paramref name="resolutions"/>, <c>resc</c> or <c>resd</c>, in dots a meter.</summary>
    public static byte[] Resolutions(params (string Type, int Y, int X, int Exponent)[] resolutions) =>
        Box("res ", [.. resolutions.SelectMany(r => Box(r.Type, [.. BigEndian16(r.Y), .. BigEndian16(1), .. BigEndian16(r.X), .. BigEndian16(1), (byte)(sbyte)r.Exponent, (byte)(sbyte)r.Exponent]))]);

    /// <summary>Gives a TIFF header and one directory: what an EXIF segment holds.</summary>
    private static byte[] Tiff(int? orientation, (uint Over, uint Under)? x, (uint Over, uint Under)? y, int? unit, bool little, int whole)
    {
        var entries = new List<(int Tag, int Type, uint Value)>();
        var rationals = new List<byte>();
        var count = (orientation is null ? 0 : 1) + (x is null ? 0 : 1) + (y is null ? 0 : 1) + (unit is null ? 0 : 1);
        var values = (uint)(8 + 2 + (12 * count) + 4);

        Integer(0x0112, orientation);
        Rational(0x011A, x);
        Rational(0x011B, y);
        Integer(0x0128, unit);

        return
        [
            .. little ? "II"u8 : "MM"u8, .. Two(42), .. Four(8), .. Two(count),
            .. entries.SelectMany(entry => (byte[])[.. Two(entry.Tag), .. Two(entry.Type), .. Four(1), .. Value(entry.Type, entry.Value)]),
            .. Four(0), .. rationals,
        ];

        void Integer(int tag, int? value)
        {
            if (value is { } number)
            {
                entries.Add((tag, whole, (uint)number));
            }
        }

        void Rational(int tag, (uint Over, uint Under)? value)
        {
            if (value is { } quotient)
            {
                entries.Add((tag, 5, values + (uint)rationals.Count));
                rationals.AddRange([.. Four(quotient.Over), .. Four(quotient.Under)]);
            }
        }

        // A value shorter than its four bytes takes the first of them, in either order of bytes.
        byte[] Value(int type, uint value) => type switch
        {
            1 or 2 or 6 or 7 => [(byte)value, 0, 0, 0],
            3 or 8 => [.. Two((int)value), 0, 0],
            _ => Four(value),
        };

        byte[] Two(int value) => Ordered(BigEndian16(value));
        byte[] Four(uint value) => Ordered(BigEndian32(value));
        byte[] Ordered(byte[] bytes) => little ? [.. bytes.Reverse()] : bytes;
    }

    private static byte[] BigEndian16(int value) => [(byte)(value >> 8), (byte)value];

    private static byte[] BigEndian32(uint value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
}
