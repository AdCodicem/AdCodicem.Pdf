namespace AdCodicem.Pdf.Fonts;

/// <summary>A font program that holds the glyphs a document draws, and no other.</summary>
/// <param name="Program">The program: an sfnt of TrueType outlines, or a CFF font keyed by CIDs.</param>
/// <param name="IsCff">Whether it is a CFF font, embedded as <c>CIDFontType0C</c>, rather than an sfnt.</param>
/// <param name="Tag">
/// The six capital letters the font's name is preceded by: taken from the SHA-256 of <paramref name="Program"/>, so that two subsets share
/// one only where they are the same.
/// </param>
/// <param name="Glyphs">The glyph of the source each glyph is, the one of number 0 first; those a composite glyph is made of are last.</param>
/// <param name="Blanks">How many glyphs that draw nothing follow them.</param>
internal sealed record FontSubset(ReadOnlyMemory<byte> Program, bool IsCff, string Tag, IReadOnlyList<int> Glyphs, int Blanks);
