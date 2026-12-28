namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>The metrics of one of the standard 14 fonts (ISO 32000-1, 9.6.2.2), which a reader has and a file does not embed.</summary>
internal sealed class StandardFontMetrics
{
    private static readonly StandardFontMetrics[] Fonts =
    [
        new("Helvetica", StandardGlyphs.Latin, StandardFontData.HelveticaWidths, StandardFontData.HelveticaShape),
        new("Helvetica-Bold", StandardGlyphs.Latin, StandardFontData.HelveticaBoldWidths, StandardFontData.HelveticaBoldShape),
        new("Helvetica-Oblique", StandardGlyphs.Latin, StandardFontData.HelveticaObliqueWidths, StandardFontData.HelveticaObliqueShape),
        new("Helvetica-BoldOblique", StandardGlyphs.Latin, StandardFontData.HelveticaBoldObliqueWidths, StandardFontData.HelveticaBoldObliqueShape),
        new("Times-Roman", StandardGlyphs.Latin, StandardFontData.TimesRomanWidths, StandardFontData.TimesRomanShape),
        new("Times-Bold", StandardGlyphs.Latin, StandardFontData.TimesBoldWidths, StandardFontData.TimesBoldShape),
        new("Times-Italic", StandardGlyphs.Latin, StandardFontData.TimesItalicWidths, StandardFontData.TimesItalicShape),
        new("Times-BoldItalic", StandardGlyphs.Latin, StandardFontData.TimesBoldItalicWidths, StandardFontData.TimesBoldItalicShape),
        new("Courier", StandardGlyphs.Latin, StandardFontData.CourierWidths, StandardFontData.CourierShape),
        new("Courier-Bold", StandardGlyphs.Latin, StandardFontData.CourierBoldWidths, StandardFontData.CourierBoldShape),
        new("Courier-Oblique", StandardGlyphs.Latin, StandardFontData.CourierObliqueWidths, StandardFontData.CourierObliqueShape),
        new("Courier-BoldOblique", StandardGlyphs.Latin, StandardFontData.CourierBoldObliqueWidths, StandardFontData.CourierBoldObliqueShape),
        new("Symbol", StandardGlyphs.Symbol, StandardFontData.SymbolWidths, StandardFontData.SymbolShape),
        new("ZapfDingbats", StandardGlyphs.Dingbats, StandardFontData.ZapfDingbatsWidths, StandardFontData.ZapfDingbatsShape),
    ];

    private readonly ushort[] _widths;

    private StandardFontMetrics(string name, StandardGlyphs glyphs, ReadOnlySpan<ushort> widths, StandardFontShape shape) =>
        (Name, Glyphs, _widths, Shape) = (name, glyphs, widths.ToArray(), shape);

    /// <summary>Gets the 14 fonts.</summary>
    public static ReadOnlySpan<StandardFontMetrics> All => Fonts;

    /// <summary>Gets the font's PostScript name, which <c>/BaseFont</c> gives.</summary>
    public string Name { get; }

    /// <summary>Gets the glyphs the font has.</summary>
    public StandardGlyphs Glyphs { get; }

    /// <summary>Gets what the metrics say of the font as a whole.</summary>
    public StandardFontShape Shape { get; }

    /// <summary>Gets the encoding the library writes the font in: <c>WinAnsiEncoding</c>, or a font of symbols' own.</summary>
    public SimpleEncoding Encoding => Glyphs switch
    {
        StandardGlyphs.Latin => SimpleEncoding.WinAnsi,
        StandardGlyphs.Symbol => SimpleEncoding.Symbol,
        _ => SimpleEncoding.Dingbats,
    };

    /// <summary>Gives the font named <paramref name="name"/>, or null where none of the 14 is.</summary>
    public static StandardFontMetrics? Find(string name)
    {
        foreach (var font in Fonts)
        {
            if (font.Name == name)
            {
                return font;
            }
        }

        return null;
    }

    /// <summary>Gives the width of a glyph, in thousandths of the size.</summary>
    public int WidthOf(int glyph) => _widths[glyph];

    /// <summary>Gives the width of what <paramref name="code"/> shows in <paramref name="encoding"/>, in thousandths of the size; 0 where it shows nothing.</summary>
    public int WidthOf(byte code, SimpleEncoding encoding) => encoding.GlyphOf(code) is >= 0 and var glyph ? _widths[glyph] : 0;
}
