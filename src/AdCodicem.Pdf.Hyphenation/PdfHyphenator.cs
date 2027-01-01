using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>Cuts words by the patterns of their language, with Liang's algorithm, as TeX does (<see cref="IPdfHyphenator"/>).</summary>
/// <remarks>
/// <para>
/// It ships with French, American and British English, German in its 1996 orthography, Spanish, Italian and Dutch, from the files of hyph-utf8; the application gives
/// any other (<see cref="PdfHyphenatorOptionsBuilder.AddPatterns"/>).
/// </para>
/// <para>
/// A region or a script with no patterns of its own takes its language's: <c>fr-CA</c>, those of <c>fr</c>. <c>en</c> and the territories of the United States take
/// the American ones, and every other region, such as <c>en-AU</c>, the British. <c>de-1901</c>, the orthography before 1996, is not known unless it is given.
/// </para>
/// <para>
/// The patterns of a language are read with the first word asked for in it, and kept: build one instance, and share it. It serves any number of threads.
/// Finding the places of a word allocates nothing.
/// </para>
/// <para>
/// A word keeps at least as many letters on each side of a cut as its language asks: two, and in English three after it. What separates words, a hyphen or a comma, may be
/// left in: each word is cut apart, and none beside a hyphen. An apostrophe, typewritten or curly, is part of a French or an Italian word.
/// </para>
/// </remarks>
public sealed class PdfHyphenator : IPdfHyphenator
{
    private readonly HyphenationLanguages _languages;

    /// <summary>Initializes a hyphenator.</summary>
    /// <param name="options">What it knows beside the languages it ships with; <see cref="PdfHyphenatorOptions.Default"/>, nothing, when null.</param>
    // A null converts to a callback too: the options come first, so that a call that gives it stays one.
    [OverloadResolutionPriority(1)]
    public PdfHyphenator(PdfHyphenatorOptions? options = null)
    {
        Options = options ?? PdfHyphenatorOptions.Default;
        _languages = new HyphenationLanguages(Options.Patterns);
    }

    /// <summary>Initializes a hyphenator with the options <paramref name="configure"/> builds.</summary>
    /// <param name="configure">Adds the patterns of languages, from <see cref="PdfHyphenatorOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfHyphenator(Action<PdfHyphenatorOptionsBuilder> configure)
        : this(PdfHyphenatorOptionsBuilder.Apply(PdfHyphenatorOptions.Default, configure))
    {
    }

    /// <summary>Gets the options it was built with.</summary>
    public PdfHyphenatorOptions Options { get; }

    /// <summary>Gets the languages it has patterns for, those it ships with and those given, in the order of their tags.</summary>
    public IReadOnlyList<PdfLanguage> Languages => _languages.Tags;

    /// <inheritdoc/>
    public bool Supports(PdfLanguage language)
    {
        HyphenationLanguages.ThrowIfNone(language, nameof(language));
        return _languages.TryFind(language, out _);
    }

    /// <inheritdoc/>
    public int Hyphenate(ReadOnlySpan<char> word, PdfLanguage language, Span<int> positions)
    {
        HyphenationLanguages.ThrowIfNone(language, nameof(language));

        if (positions.Length < word.Length)
        {
            throw new ArgumentException("The places of a word need a buffer as long as the word.", nameof(positions));
        }

        return _languages.TryFind(language, out var found) ? found.Trie.Value.Hyphenate(word, found.MinimumBefore, found.MinimumAfter, positions) : 0;
    }
}
