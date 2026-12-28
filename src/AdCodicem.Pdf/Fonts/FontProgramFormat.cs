namespace AdCodicem.Pdf.Fonts;

/// <summary>What an embedded font program is, by its first bytes, whatever the entry that names it says.</summary>
internal enum FontProgramFormat
{
    /// <summary>Data that starts as no font program does.</summary>
    Unknown,

    /// <summary>A Type 1 program, as text or in its binary segments.</summary>
    Type1,

    /// <summary>A bare CFF.</summary>
    Cff,

    /// <summary>A TrueType font, or a collection of them.</summary>
    TrueType,

    /// <summary>An OpenType font with CFF outlines.</summary>
    OpenTypeCff,
}
