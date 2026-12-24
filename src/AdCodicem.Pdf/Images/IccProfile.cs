using System.Buffers.Binary;

namespace AdCodicem.Pdf.Images;

/// <summary>An ICC profile an image file holds, where it lies in the file.</summary>
/// <param name="Data">The profile's bytes.</param>
/// <param name="Components">How many components its colors have.</param>
/// <param name="Version">The version of PDF that takes a profile of its version, ten times its value; one past 4.2 takes that of 4.2, its header and tags being read the same.</param>
internal sealed record IccProfile(ImagePieces Data, int Components, int Version)
{
    /// <summary>Gets the name of the filter that decodes the profile's bytes; null where the file holds them plain.</summary>
    public string? Filter { get; init; }

    /// <summary>The length of a profile's header (ICC.1, 7.2).</summary>
    public const int HeaderLength = 128;

    /// <summary>
    /// Reads the header of a profile, its first <see cref="HeaderLength"/> bytes in <paramref name="header"/>, and gives the
    /// profile where an image of <paramref name="components"/> components can name it; otherwise null, with
    /// <paramref name="why"/>. The profile is <paramref name="length"/> bytes long once decoded.
    /// </summary>
    public static IccProfile? Read(ReadOnlySpan<byte> header, ImagePieces data, long length, int components, out string why)
    {
        if (header.Length < HeaderLength || !header.Slice(36, 4).SequenceEqual("acsp"u8) || BinaryPrimitives.ReadUInt32BigEndian(header) > length)
        {
            why = "it is damaged";
            return null;
        }

        var space = header.Slice(16, 4);
        var described = space.SequenceEqual("GRAY"u8) ? 1 : space.SequenceEqual("RGB "u8) ? 3 : space.SequenceEqual("CMYK"u8) ? 4 : 0;

        if (described != components)
        {
            why = "it describes colors of another kind than the image's";
            return null;
        }

        // An input, display, output or color space profile: the classes an ICCBased color space takes.
        var kind = header.Slice(12, 4);

        if (!kind.SequenceEqual("scnr"u8) && !kind.SequenceEqual("mntr"u8) && !kind.SequenceEqual("prtr"u8) && !kind.SequenceEqual("spac"u8))
        {
            why = "it is not a profile of a device's colors";
            return null;
        }

        var version = (header[8], header[9] >> 4) switch
        {
            ( <= 3, _) => 14,
            (4, 0) => 15,
            (4, 1) => 16,
            (4, _) => 17,
            _ => 0,
        };

        why = version == 0 ? "its version is one PDF does not take" : string.Empty;
        return version == 0 ? null : new IccProfile(data, components, version);
    }
}
