namespace AdCodicem.Pdf.Objects;

/// <summary>
/// PDFDocEncoding, the single-byte encoding of a text string with no byte order mark (ISO 32000-2 Annex D, Table D.2).
/// </summary>
/// <remarks>
/// It is Latin-1 but for 40 codes: 0x18 to 0x1F hold eight spacing accents, 0x80 to 0x9E typographic marks and the
/// letters Latin-1 lacks (Œ, Š, Ž, Ł, the ligatures fi and fl), and 0xA0 the euro sign. The table leaves 0x00 to 0x08,
/// 0x0B, 0x0C, 0x0E to 0x17, 0x7F, 0x9F and 0xAD undefined, and says nothing of how a reader takes them: one reads as the
/// character of its own number, as Latin-1 reads it, so that a producer's control character or soft hyphen is not lost.
/// No text is ever encoded into one of them.
/// </remarks>
internal static class PdfDocEncoding
{
    /// <summary>The first code past the eight accents, from which the table is Latin-1's until 0x80.</summary>
    private const int AfterAccents = 0x20;

    /// <summary>The characters of 0x18 to 0x1F, the eight spacing accents, where Latin-1 has control characters.</summary>
    private static ReadOnlySpan<char> Accents => ['\u02D8', '\u02C7', '\u02C6', '\u02D9', '\u02DD', '\u02DB', '\u02DA', '\u02DC'];

    /// <summary>
    /// The characters of 0x80 to 0xA0, where Latin-1 has its C1 controls and the no-break space; 0x9F, undefined, holds its
    /// own number, which no character above U+00FF finds.
    /// </summary>
    private static ReadOnlySpan<char> High =>
    [
        '\u2022', '\u2020', '\u2021', '\u2026', '\u2014', '\u2013', '\u0192', '\u2044',
        '\u2039', '\u203A', '\u2212', '\u2030', '\u201E', '\u201C', '\u201D', '\u2018',
        '\u2019', '\u201A', '\u2122', '\uFB01', '\uFB02', '\u0141', '\u0152', '\u0160',
        '\u0178', '\u017D', '\u0131', '\u0142', '\u0153', '\u0161', '\u017E', '\u009F',
        '\u20AC',
    ];

    /// <summary>Gives the character <paramref name="code"/> stands for; an undefined code, the character of its number.</summary>
    public static char Decode(byte code) => code switch
    {
        >= 0x18 and < AfterAccents => Accents[code - 0x18],
        >= 0x80 and <= 0xA0 => High[code - 0x80],
        _ => (char)code,
    };

    /// <summary>
    /// Gives the code of <paramref name="character"/>, or false when PDFDocEncoding defines none for it — the characters of
    /// its undefined codes among them, so that every code written is a defined one.
    /// </summary>
    public static bool TryEncode(char character, out byte code)
    {
        if (character is >= '\u00A1' and <= '\u00FF' and not '\u00AD'
            or >= ' ' and <= '~'
            or '\t' or '\n' or '\r')
        {
            code = (byte)character;
            return true;
        }

        if (character >= '\u0100')
        {
            var accent = Accents.IndexOf(character);
            if (accent >= 0)
            {
                code = (byte)(0x18 + accent);
                return true;
            }

            var high = High.IndexOf(character);
            if (high >= 0)
            {
                code = (byte)(0x80 + high);
                return true;
            }
        }

        code = 0;
        return false;
    }
}
