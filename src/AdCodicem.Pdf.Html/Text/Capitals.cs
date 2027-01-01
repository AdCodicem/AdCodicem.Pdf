using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>The capitals small capitals are imitated by.</summary>
internal static class Capitals
{
    /// <summary>How many capitals a letter has at most.</summary>
    public const int Longest = CapitalData.Longest;

    /// <summary>Gives whether a letter has a capital.</summary>
    /// <param name="letter">The letter.</param>
    /// <returns>Whether it is a lowercase letter that has one.</returns>
    public static bool Has(char letter) => Of(letter, isTurkic: false) != letter || !SeveralOf(letter).IsEmpty;

    /// <summary>Gives whether a letter has a capital a face can draw.</summary>
    /// <param name="letter">The letter.</param>
    /// <param name="language">Its language.</param>
    /// <param name="face">The face.</param>
    /// <returns>Whether it is a lowercase letter that has one, and the face too; all of them where it has several.</returns>
    public static bool Has(char letter, string language, PdfFontFace face)
    {
        var several = SeveralOf(letter);

        foreach (var capital in several)
        {
            if (!face.Coverage.Covers(capital))
            {
                return false;
            }
        }

        return !several.IsEmpty || (Of(letter, IsTurkic(language)) is var single && single != letter && face.Coverage.Covers(single));
    }

    /// <summary>Writes a text with its capitals.</summary>
    /// <param name="text">The text.</param>
    /// <param name="language">Its language: the capital of i has a dot in Turkish and in Azerbaijani.</param>
    /// <param name="capitals">Where to write it: <see cref="Longest"/> times as long as the text.</param>
    /// <param name="places">Where to write the place in the text of each character written, as long.</param>
    /// <returns>How many characters are written.</returns>
    public static int Write(ReadOnlySpan<char> text, string language, Span<char> capitals, Span<int> places)
    {
        var isTurkic = IsTurkic(language);
        var count = 0;

        for (var at = 0; at < text.Length; at++)
        {
            var one = Of(text[at], isTurkic);
            var several = SeveralOf(text[at]);

            foreach (var capital in several.IsEmpty ? new ReadOnlySpan<char>(in one) : several)
            {
                places[count] = at;
                capitals[count++] = capital;
            }
        }

        return count;
    }

    /// <summary>Gives the capitals of a lowercase letter that has several: nothing for any other. A sharp s is one, whose own capital is in few fonts and few texts.</summary>
    private static ReadOnlySpan<char> SeveralOf(char letter)
    {
        // Some of them are capitals already, with a small letter beside.
        var at = letter < CapitalData.Letters[0] || !char.IsLower(letter) ? -1 : CapitalData.Letters.BinarySearch(letter);

        return at < 0 ? [] : CapitalData.Capitals.Slice(at * Longest, Longest).TrimEnd('\0');
    }

    private static bool IsTurkic(string language) => language is "tr" or "az";

    /// <summary>Gives the capital of a letter that has one, or the letter.</summary>
    private static char Of(char letter, bool isTurkic) => letter switch
    {
        '\u0131' => 'I',
        'i' when isTurkic => '\u0130',
        _ => char.IsLower(letter) ? char.ToUpperInvariant(letter) : letter,
    };
}
