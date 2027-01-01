using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>Finds where the words of a language may be cut at the end of a line.</summary>
/// <remarks>
/// <para>A hyphenator does not change once built: one instance serves any number of threads, and is registered as a singleton.</para>
/// <para>
/// <c>PdfHyphenator</c>, in the package <c>AdCodicem.Pdf.Hyphenation</c>, implements it with patterns. An application that has a dictionary of its own
/// implements it over that, and gives it to a renderer the same way (<see cref="Html.PdfRenderOptions.Hyphenator"/>).
/// </para>
/// </remarks>
public interface IPdfHyphenator
{
    /// <summary>Tells whether the words of a language are cut.</summary>
    /// <param name="language">The language, <c>(PdfLanguage)"fr-CA"</c>.</param>
    /// <returns>True where <see cref="Hyphenate"/> knows the language, or one it stands for; false where it cuts none of its words.</returns>
    /// <exception cref="ArgumentException"><paramref name="language"/> is the default value, which is no language.</exception>
    bool Supports(PdfLanguage language);

    /// <summary>Finds where a word may be cut.</summary>
    /// <param name="word">The word, in the case it is written in.</param>
    /// <param name="language">The language of the word.</param>
    /// <param name="positions">
    /// Where the places are written, in order: each is the index in <paramref name="word"/> of the first character after the cut, above 0 and below its length.
    /// As long as the word, or longer.
    /// </param>
    /// <returns>How many places were written; 0 where the word is not cut, or its language not known (<see cref="Supports"/>).</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="positions"/> is shorter than <paramref name="word"/>; or <paramref name="language"/> is the default value, which is no language.
    /// </exception>
    int Hyphenate(ReadOnlySpan<char> word, PdfLanguage language, Span<int> positions);
}
