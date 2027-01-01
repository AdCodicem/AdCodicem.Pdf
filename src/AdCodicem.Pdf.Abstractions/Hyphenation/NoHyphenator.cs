using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Hyphenation;

/// <summary>Cuts no word: what <see cref="Html.PdfRenderOptionsBuilder.HyphenateNothing"/> sets, which options that name no hyphenator are not.</summary>
internal sealed class NoHyphenator : IPdfHyphenator
{
    public static readonly NoHyphenator Instance = new();

    private NoHyphenator()
    {
    }

    public bool Supports(PdfLanguage language)
    {
        ThrowIfNone(language);
        return false;
    }

    public int Hyphenate(ReadOnlySpan<char> word, PdfLanguage language, Span<int> positions)
    {
        ThrowIfNone(language);
        return positions.Length >= word.Length ? 0 : throw new ArgumentException("The places of a word need a buffer as long as the word.", nameof(positions));
    }

    private static void ThrowIfNone(PdfLanguage language)
    {
        if (language.Value.Length == 0)
        {
            throw new ArgumentException("The value is the default one, which is no language.", nameof(language));
        }
    }
}
