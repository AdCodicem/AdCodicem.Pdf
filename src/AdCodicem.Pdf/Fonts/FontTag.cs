using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The four-character tags of an sfnt font, each as the number its bytes make.</summary>
internal static class FontTag
{
    /// <summary>The version of an sfnt of TrueType outlines.</summary>
    public const uint TrueType = 0x00010000;

    /// <summary>The version some old TrueType fonts carry, which FreeType reads as <see cref="TrueType"/>.</summary>
    public const uint TrueType2 = 0x00020000;

    /// <summary>The version Apple's TrueType fonts carry.</summary>
    public const uint AppleTrueType = 0x74727565; // true

    /// <summary>The version of an sfnt that wraps a Type 1 program.</summary>
    public const uint Type1 = 0x74797031; // typ1

    /// <summary>The version of an sfnt of CFF outlines.</summary>
    public const uint OpenType = 0x4F54544F; // OTTO

    /// <summary>What a collection of faces starts with.</summary>
    public const uint Collection = 0x74746366; // ttcf

    public const uint Cff = 0x43464620; // CFF
    public const uint Cff2 = 0x43464632; // CFF2
    public const uint Cmap = 0x636D6170; // cmap
    public const uint Cvt = 0x63767420; // cvt
    public const uint Fpgm = 0x6670676D; // fpgm
    public const uint Fvar = 0x66766172; // fvar
    public const uint Gdef = 0x47444546; // GDEF
    public const uint Glyf = 0x676C7966; // glyf
    public const uint Gpos = 0x47504F53; // GPOS
    public const uint Gsub = 0x47535542; // GSUB
    public const uint Head = 0x68656164; // head
    public const uint Hhea = 0x68686561; // hhea
    public const uint Hmtx = 0x686D7478; // hmtx
    public const uint Kern = 0x6B65726E; // kern
    public const uint Loca = 0x6C6F6361; // loca
    public const uint Maxp = 0x6D617870; // maxp
    public const uint Name = 0x6E616D65; // name
    public const uint Os2 = 0x4F532F32; // OS/2
    public const uint Post = 0x706F7374; // post
    public const uint Prep = 0x70726570; // prep

    /// <summary>Gives a tag as it is written, for a tag the library knows.</summary>
    public static string TextOf(uint tag)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, tag);
        return System.Text.Encoding.ASCII.GetString(bytes).TrimEnd();
    }
}
