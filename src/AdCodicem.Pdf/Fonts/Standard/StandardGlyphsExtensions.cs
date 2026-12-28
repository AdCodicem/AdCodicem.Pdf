using System.Text;

namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>What a set of glyphs says of each.</summary>
internal static class StandardGlyphsExtensions
{
    extension(StandardGlyphs glyphs)
    {
        /// <summary>Gets the glyphs' names.</summary>
        public NameTable Names => glyphs switch
        {
            StandardGlyphs.Latin => new(StandardFontData.LatinNames, StandardFontData.LatinNameStarts),
            StandardGlyphs.Symbol => new(StandardFontData.SymbolNames, StandardFontData.SymbolNameStarts),
            _ => new(StandardFontData.DingbatsNames, StandardFontData.DingbatsNameStarts),
        };

        /// <summary>Gets the character each glyph stands for.</summary>
        public ReadOnlySpan<ushort> Characters => glyphs switch
        {
            StandardGlyphs.Latin => StandardFontData.LatinCharacters,
            StandardGlyphs.Symbol => StandardFontData.SymbolCharacters,
            _ => StandardFontData.DingbatsCharacters,
        };

        /// <summary>Gives a glyph's name.</summary>
        public string NameOf(int glyph) => Encoding.ASCII.GetString(glyphs.Names[glyph]);
    }
}
