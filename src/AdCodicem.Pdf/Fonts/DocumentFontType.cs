namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// What a font of a document is, as poppler's <c>pdffonts</c> tells them apart: by its dictionary, and by the program it embeds
/// where it embeds one, whatever the dictionary says of it.
/// </summary>
internal enum DocumentFontType
{
    /// <summary>
    /// A font whose <c>/Subtype</c> names no kind of font, or whose program is not one its kind draws with; a composite font not embedded
    /// whose CIDFont the file does not have, or not of either kind.
    /// </summary>
    Unknown,

    /// <summary>A Type 1 font, multiple master included, or one not embedded.</summary>
    Type1,

    /// <summary>A Type 1 font whose program is a bare CFF.</summary>
    Type1C,

    /// <summary>A Type 1 font whose program is an OpenType font with CFF outlines.</summary>
    Type1COpenType,

    /// <summary>A Type 3 font, whose glyphs are content streams.</summary>
    Type3,

    /// <summary>A TrueType font.</summary>
    TrueType,

    /// <summary>A composite font over a CIDFont of PostScript outlines that is not embedded.</summary>
    CidType0,

    /// <summary>A composite font whose program is a bare CFF.</summary>
    CidType0C,

    /// <summary>A composite font whose program is an OpenType font with CFF outlines.</summary>
    CidType0COpenType,

    /// <summary>A composite font over TrueType outlines.</summary>
    CidTrueType,
}
