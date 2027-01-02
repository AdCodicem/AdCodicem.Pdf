using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Gives where the words of a document may be cut where no character of them says so (<c>hyphens: auto</c>, CSS Text 4, section 6.3).</summary>
/// <param name="hyphenator">What knows the languages; null where the options name none.</param>
/// <param name="findings">Where a language whose words are not cut is said to be one.</param>
internal sealed class WordHyphens(IPdfHyphenator? hyphenator, RenderFindings findings)
{
    /// <summary>How long a word that is cut may be, in UTF-16 units: a longer one is none, and would be asked for again on each line it takes.</summary>
    internal const int LongestWord = 128;

    /// <summary>How many languages are kept at most.</summary>
    internal const int MostKept = 1024;

    /// <summary>How long a tag that a finding quotes may be: as long as any in use (RFC 5646, section 4.4.1).</summary>
    private const int LongestTag = 35;

    private const char SoftHyphen = '\u00AD';

    private readonly Dictionary<string, PdfLanguage?> _languages = [];
    private readonly int[] _places = new int[LongestWord];

    /// <summary>The word asked for last, its language, and which of the places are its own: a line that is measured is laid out after.</summary>
    private readonly char[] _word = new char[LongestWord];
    private int _length;
    private string _language = string.Empty;
    private Range _own;

    /// <summary>How many characters the word has before each place of it: a line asks for them at every place the word may be cut, and each line of a long word does.</summary>
    private readonly int[] _charactersBefore = new int[LongestWord + 1];

    /// <summary>Gets how many languages are kept.</summary>
    internal int Kept => _languages.Count;

    /// <summary>Finds the word a character is in: letters, the marks on them, and the apostrophes between them, which the patterns of French and of Italian know.</summary>
    /// <param name="text">The text.</param>
    /// <param name="at">The place of the character.</param>
    /// <param name="start">Where the word starts; the place itself where the character is of none.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>Whether it may be cut: one that has a soft hyphen is cut there alone.</returns>
    public static bool TryFind(string text, int at, out int start, out int end)
    {
        (start, end) = (at, at);

        while (end < text.Length && end - at <= LongestWord && IsOfWord(text, end))
        {
            end++;
        }

        if (end == at)
        {
            return false;
        }

        while (start > 0 && end - start <= LongestWord && IsOfWord(text, start - 1))
        {
            start--;
        }

        return end - start <= LongestWord && !(start > 0 && text[start - 1] == SoftHyphen) && !(end < text.Length && text[end] == SoftHyphen);
    }

    /// <summary>Gives where a word may be cut, which the next call writes over.</summary>
    /// <param name="word">The word, no longer than one may be.</param>
    /// <param name="language">Its language, as its <c>lang</c> says; empty for none.</param>
    /// <returns>The places, from the start of the word, in their order. What the application answers is held to the word: each has a character of it on both sides.</returns>
    public ReadOnlySpan<int> PlacesIn(ReadOnlySpan<char> word, string language)
    {
        if (!word.SequenceEqual(_word.AsSpan(0, _length)) || _language != language)
        {
            word.CopyTo(_word);
            (_length, _language) = (word.Length, language);
            CountCharacters();
            _own = LanguageOf(language) is { } known ? OwnOf(Math.Clamp(hyphenator!.Hyphenate(word, known, _places), 0, _places.Length)) : default;
        }

        return _places.AsSpan(_own);
    }

    /// <summary>Gives whether a style lets the word asked for last be cut at a place (CSS Text 4, section 6.3.4).</summary>
    /// <param name="place">The place.</param>
    /// <param name="style">The style.</param>
    /// <returns>Whether it does: the word has the characters it asks for, and so has each side.</returns>
    public bool HasEnough(int place, ComputedStyle style)
    {
        var (least, leastBefore, leastAfter) = style.Text.HyphenateLimitChars is ListValue { Items: [var all, var left, var right] }
            ? (NumberOf(all, 5), NumberOf(left, 2), NumberOf(right, 2))
            : (5, 2, 2);
        var (before, whole) = (_charactersBefore[place], _charactersBefore[_length]);

        return before >= leastBefore && whole - before >= leastAfter && whole >= least;

        static double NumberOf(StyleValue value, double otherwise) => value is NumberValue { Number: var number } ? number : otherwise;
    }

    /// <summary>Puts the places answered in order, and gives which of them are in the word.</summary>
    private Range OwnOf(int count)
    {
        var (first, last) = (0, count);
        _places.AsSpan(0, count).Sort();

        while (first < last && _places[first] <= 0)
        {
            first++;
        }

        while (last > first && _places[last - 1] >= _length)
        {
            last--;
        }

        return first..last;
    }

    /// <summary>Counts the characters before each place of the word, the marks on them and the apostrophes aside.</summary>
    private void CountCharacters()
    {
        var (place, count) = (0, 0);

        foreach (var character in _word.AsSpan(0, _length).EnumerateRunes())
        {
            count += Rune.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || IsApostrophe(character.Value) ? 0 : 1;
            _charactersBefore.AsSpan(place + 1, character.Utf16SequenceLength).Fill(count);
            place += character.Utf16SequenceLength;
        }
    }

    private static bool IsApostrophe(int character) => character is '\'' or '\u2019';

    private static bool IsOfWord(string text, int at) => IsApostrophe(text[at])
        ? at > 0 && at + 1 < text.Length && IsLetter(text, at - 1) && IsLetter(text, at + 1)
        : IsLetter(text, at);

    private static bool IsLetter(string text, int at) => CharUnicodeInfo.GetUnicodeCategory(text, char.IsLowSurrogate(text[at]) && at > 0 ? at - 1 : at) is
        UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
        or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Gives a language whose words are cut; null for another, which is said once.</summary>
    private PdfLanguage? LanguageOf(string language)
    {
        if (_languages.TryGetValue(language, out var known))
        {
            return known;
        }

        if (_languages.Count == MostKept)
        {
            _languages.Clear();
        }

        known = PdfLanguage.TryCreate(language, out var tag) && hyphenator?.Supports(tag) == true ? tag : null;
        _languages.Add(language, known);

        // A caller that asked for no word to be cut is told nothing.
        if (known is null && hyphenator is not NoHyphenator)
        {
            findings.Record(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.TextHyphenationUnavailable,
                hyphenator is null ? "The document asks for its words to be cut at the end of lines, and the options name no hyphenator: they are cut at their soft hyphens alone."
                : tag.Value is { Length: > 0 and <= LongestTag } ? $"The hyphenator does not know the language {tag.Value}: its words are cut at their soft hyphens alone."
                : "The document asks for words to be cut at the end of lines, and does not say what language they are in, or not by a tag of one: they are cut at their soft hyphens alone.");
        }

        return known;
    }
}
