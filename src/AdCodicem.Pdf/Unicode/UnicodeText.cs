namespace AdCodicem.Pdf.Unicode;

/// <summary>The characters a text is drawn with otherwise than with a glyph each.</summary>
internal static class UnicodeText
{
    /// <summary>Determines whether <paramref name="codePoint"/> shows nothing where nothing shapes the text (Unicode's Default_Ignorable_Code_Point).</summary>
    public static bool IsIgnorable(int codePoint) =>
        codePoint is 0xAD or 0x34F or 0x61C or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or (>= 0x180B and <= 0x180F) or (>= 0x200B and <= 0x200F)
            or (>= 0x202A and <= 0x202E) or (>= 0x2060 and <= 0x206F) or 0x3164 or (>= 0xFE00 and <= 0xFE0F) or 0xFEFF or 0xFFA0
            or (>= 0xFFF0 and <= 0xFFF8) or (>= 0x1BCA0 and <= 0x1BCA3) or (>= 0x1D173 and <= 0x1D17A) or (>= 0xE0000 and <= 0xE0FFF);

    /// <summary>Determines whether <paramref name="character"/> ends a line.</summary>
    public static bool IsLineBreak(char character) => character is (>= '\n' and <= '\r') or '\u0085' or '\u2028' or '\u2029';

    /// <summary>Determines whether <paramref name="codePoint"/> is a white space other than U+0020, which a font may lack.</summary>
    public static bool IsWhiteSpace(int codePoint) =>
        codePoint is 0xA0 or 0x1680 or (>= 0x2000 and <= 0x200A) or 0x202F or 0x205F or 0x3000;

    /// <summary>Determines whether <paramref name="codePoint"/> chooses how the character before it is drawn.</summary>
    public static bool IsVariationSelector(int codePoint) => codePoint is (>= 0x180B and <= 0x180D) or 0x180F or (>= 0xFE00 and <= 0xFE0F) or (>= 0xE0100 and <= 0xE01EF);

    /// <summary>Gives how wide a white space is in a font that lacks it, in thousandths of the size.</summary>
    /// <param name="character">The white space (<see cref="IsWhiteSpace"/>).</param>
    /// <param name="space">How wide the font's space is.</param>
    /// <param name="digit">How wide its digits are.</param>
    /// <param name="period">How wide its period is.</param>
    public static double WhiteSpaceWidth(char character, double space, double digit, double period) => character switch
    {
        '\u2000' or '\u2002' => 500,
        '\u2001' or '\u2003' or '\u3000' => 1000,
        '\u2004' => 1000 / 3d,
        '\u2005' => 250,
        '\u2006' => 1000 / 6d,
        '\u2007' => digit,
        '\u2008' => period,
        '\u2009' or '\u202F' => 200,
        '\u200A' => 100,
        '\u205F' => 4000 / 18d,
        _ => space,
    };

    /// <summary>Gives the code point at <paramref name="at"/>, and how many characters it takes: half of a surrogate pair, alone, is one.</summary>
    public static int CodePointAt(ReadOnlySpan<char> text, int at, out int length)
    {
        length = char.IsHighSurrogate(text[at]) && at + 1 < text.Length && char.IsLowSurrogate(text[at + 1]) ? 2 : 1;
        return length == 2 ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];
    }
}
