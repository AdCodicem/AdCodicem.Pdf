namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>
/// An encoding a simple font has (ISO 32000-1, 9.6.6 and Annex D): the glyph each of 256 codes shows, and the code that shows a
/// character.
/// </summary>
internal sealed class SimpleEncoding
{
    /// <summary>What the Greek letters are in Symbol, whose glyph names Adobe's list gives the signs that look like them.</summary>
    private static readonly (char Letter, char Sign)[] GreekLetters = [('\u0394', '\u2206'), ('\u03A9', '\u2126'), ('\u03BC', '\u00B5')];

    private readonly ushort[] _glyphs;

    /// <summary>The characters the encoding has, in order, and the code of each.</summary>
    private readonly char[] _characters;
    private readonly byte[] _codes;

    private SimpleEncoding(string name, StandardGlyphs set, ReadOnlySpan<ushort> glyphs, params ReadOnlySpan<(int Code, char Character)> own)
    {
        Name = name;
        Glyphs = set;
        _glyphs = glyphs.ToArray();
        var codes = new SortedDictionary<char, byte>();

        foreach (var (code, character) in own)
        {
            codes.Add(character, (byte)code);
        }

        for (var code = 0; code < _glyphs.Length; code++)
        {
            // A character shown by several codes has the first.
            if (GlyphOf((byte)code) is >= 0 and var glyph)
            {
                codes.TryAdd((char)set.Characters[glyph], (byte)code);
            }
        }

        if (set == StandardGlyphs.Symbol)
        {
            foreach (var (letter, sign) in GreekLetters)
            {
                codes.Add(letter, codes[sign]);
            }
        }

        _characters = [.. codes.Keys];
        _codes = [.. codes.Values];
    }

    /// <summary>Gets the encoding the twelve Latin fonts have of their own.</summary>
    public static SimpleEncoding Standard { get; } = new("StandardEncoding", StandardGlyphs.Latin, StandardFontData.StandardCodes);

    /// <summary>
    /// Gets <c>WinAnsiEncoding</c>, whose code 160 is a no-break space and 173 a soft hyphen, though they show a space and a hyphen,
    /// and whose bullet is 149, though every code it leaves unused shows one.
    /// </summary>
    public static SimpleEncoding WinAnsi { get; } = new("WinAnsiEncoding", StandardGlyphs.Latin, StandardFontData.WinAnsiCodes, (160, '\u00A0'), (173, '\u00AD'), (149, '\u2022'));

    /// <summary>Gets <c>MacRomanEncoding</c>, whose code 202 is a no-break space.</summary>
    public static SimpleEncoding MacRoman { get; } = new("MacRomanEncoding", StandardGlyphs.Latin, StandardFontData.MacRomanCodes, (202, '\u00A0'));

    /// <summary>Gets the encoding Symbol has of its own.</summary>
    public static SimpleEncoding Symbol { get; } = new("Symbol", StandardGlyphs.Symbol, StandardFontData.SymbolCodes);

    /// <summary>Gets the encoding ZapfDingbats has of its own.</summary>
    public static SimpleEncoding Dingbats { get; } = new("ZapfDingbats", StandardGlyphs.Dingbats, StandardFontData.DingbatsCodes);

    /// <summary>Gets the encoding's name: what <c>/Encoding</c> says, for <see cref="WinAnsi"/> and <see cref="MacRoman"/>.</summary>
    public string Name { get; }

    /// <summary>Gets the glyphs the encoding shows.</summary>
    public StandardGlyphs Glyphs { get; }

    /// <summary>Gives the glyph <paramref name="code"/> shows, or -1 where it shows none.</summary>
    public int GlyphOf(byte code) => _glyphs[code] - 1;

    /// <summary>Gives the character <paramref name="code"/> is, or null where it shows none; in Symbol, a Greek letter rather than the sign that looks like it.</summary>
    public char? CharacterOf(byte code)
    {
        if (GlyphOf(code) is not (>= 0 and var glyph))
        {
            return null;
        }

        var character = (char)Glyphs.Characters[glyph];

        if (Glyphs == StandardGlyphs.Symbol)
        {
            foreach (var (letter, sign) in GreekLetters)
            {
                if (sign == character)
                {
                    return letter;
                }
            }
        }

        return character;
    }

    /// <summary>Gives the code that shows <paramref name="character"/>.</summary>
    /// <returns>False where the encoding has none.</returns>
    public bool TryEncode(char character, out byte code)
    {
        var index = _characters.AsSpan().BinarySearch(character);
        code = index >= 0 ? _codes[index] : default;
        return index >= 0;
    }
}
