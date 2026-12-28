namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>The tags of the tables that decoding a web font reads or writes.</summary>
internal static class SfntTags
{
    /// <summary><c>glyf</c>.</summary>
    public const uint Glyf = 0x676C7966;

    /// <summary><c>head</c>.</summary>
    public const uint Head = 0x68656164;

    /// <summary><c>hhea</c>.</summary>
    public const uint Hhea = 0x68686561;

    /// <summary><c>hmtx</c>.</summary>
    public const uint Hmtx = 0x686D7478;

    /// <summary><c>loca</c>.</summary>
    public const uint Loca = 0x6C6F6361;

    /// <summary><c>maxp</c>.</summary>
    public const uint Maxp = 0x6D617870;

    /// <summary><c>ttcf</c>, which a collection starts with.</summary>
    public const uint Collection = 0x74746366;
}
