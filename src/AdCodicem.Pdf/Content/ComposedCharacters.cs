namespace AdCodicem.Pdf.Content;

/// <summary>
/// The characters of the standard fonts' encodings that Unicode has another way to write: a letter and its accent, or a character equal to
/// it (Unicode's canonical equivalence).
/// </summary>
/// <remarks>
/// They are listed rather than asked of <see cref="string.Normalize()"/>, which leaves a text as it is where the application runs without
/// globalization data: the same text would then give another document.
/// </remarks>
internal static class ComposedCharacters
{
    /// <summary>The marks, each with the letters it joins, and what each makes with it, in the same order.</summary>
    private static readonly (char Mark, string Letters, string Composed)[] Marks =
    [
        ('\u0300', "AEIOUaeiou", "ÀÈÌÒÙàèìòù"),
        ('\u0301', "AEIOUYaeiouy", "ÁÉÍÓÚÝáéíóúý"),
        ('\u0302', "AEIOUaeiou", "ÂÊÎÔÛâêîôû"),
        ('\u0303', "ANOano", "ÃÑÕãñõ"),
        ('\u0308', "AEIOUYaeiouy", "ÄËÏÖÜŸäëïöüÿ"),
        ('\u030A', "Aa", "Åå"),
        ('\u030C', "SZsz", "ŠŽšž"),
        ('\u0327', "Cc", "Çç"),
        ('\u0338', "=∈⊂", "≠∉⊄"),
    ];

    /// <summary>The characters equal to another, and those.</summary>
    private const string Equal = "\u212B\u212A\u037E\u0387\u1FEF\u1FFD\u2126\u1FBE";
    private const string EqualTo = "\u00C5K;\u00B7`\u00B4\u03A9\u03B9";

    /// <summary>Gives the character that <paramref name="first"/>, and <paramref name="second"/> after it, are.</summary>
    /// <param name="first">A character.</param>
    /// <param name="second">The mark on it, or U+0000 for none.</param>
    /// <param name="composed">The character.</param>
    /// <returns>False where the two are none that a standard font has.</returns>
    public static bool TryCompose(char first, char second, out char composed)
    {
        composed = Equal.IndexOf(first) is >= 0 and var equal ? EqualTo[equal] : first;

        if (second == '\0')
        {
            return true;
        }

        // The two accents Unicode gave a second number.
        second = second switch { '\u0340' => '\u0300', '\u0341' => '\u0301', _ => second };

        foreach (var (mark, letters, made) in Marks)
        {
            if (mark == second && letters.IndexOf(composed) is >= 0 and var letter)
            {
                composed = made[letter];
                return true;
            }
        }

        return false;
    }
}
