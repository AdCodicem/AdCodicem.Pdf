using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>The hyphenation patterns of a language, which the application gives. Immutable, and safe to share.</summary>
/// <remarks>
/// <para>
/// The text is in TeX's format, as the files of hyph-utf8 are: <c>\patterns{…}</c>, and <c>\hyphenation{…}</c> for the words the patterns get wrong. It is read
/// when the instance is built, and may come from anyone: what is malformed is refused. No command of TeX is run: the characters are written as they are,
/// not as <c>^^e9</c> or <c>\'e</c>.
/// </para>
/// <para>A text has 4,194,304 characters at most, and a pattern 63 letters, the most TeX reads of one.</para>
/// <para>A pattern about a hyphen is read and never met: a hyphen ends a word.</para>
/// </remarks>
public sealed class PdfHyphenationPatterns
{
    /// <summary>Reads the patterns of a language.</summary>
    /// <param name="language">The language, <c>(PdfLanguage)"sv"</c>. It is used for the language's regions too, but for one that has patterns of its own, as <c>en-US</c> has.</param>
    /// <param name="text">The patterns, in TeX's format.</param>
    /// <param name="minimumBefore">The fewest letters a word keeps before a cut, 1 or more: TeX's <c>\lefthyphenmin</c>, which a file of hyph-utf8 gives in its header.</param>
    /// <param name="minimumAfter">The fewest letters a word keeps after a cut, 1 or more: TeX's <c>\righthyphenmin</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value, which is no language.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="minimumBefore"/> or <paramref name="minimumAfter"/> is below 1.</exception>
    /// <exception cref="PdfHyphenationPatternsException"><paramref name="text"/> is not in TeX's format.</exception>
    public PdfHyphenationPatterns(PdfLanguage language, string text, int minimumBefore = 2, int minimumAfter = 2)
    {
        HyphenationLanguages.ThrowIfNone(language, nameof(language));
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumBefore, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumAfter, 1);

        Language = language;
        MinimumBefore = minimumBefore;
        MinimumAfter = minimumAfter;
        Trie = TeXPatternReader.Read(text);
    }

    /// <summary>Gets the language.</summary>
    public PdfLanguage Language { get; }

    /// <summary>Gets the fewest letters a word keeps before a cut.</summary>
    public int MinimumBefore { get; }

    /// <summary>Gets the fewest letters a word keeps after a cut.</summary>
    public int MinimumAfter { get; }

    /// <summary>Gets the patterns, as words are walked through them. The text itself is not kept.</summary>
    internal HyphenationTrie Trie { get; }
}
