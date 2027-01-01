using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Writes a text in the case its style asks for (<c>text-transform</c>; CSS Text 3, section 2.1), by the rules of Unicode and those of its language.</summary>
/// <remarks>
/// The rules of a language are those of Turkish and Azerbaijani, whose i keeps its dot; of Greek, whose capitals have no accent; of Dutch, whose ij is one letter. The text is one for all the elements
/// of a paragraph: a word goes on from one to the next.
/// </remarks>
internal static class LetterCase
{
    /// <summary>What stands for no character before the text.</summary>
    private const int None = -1;

    private const int ZeroWidthSpace = 0x200B;

    /// <summary>The ideographs, the kana and the syllables of Korean, each of which is as a word (UAX #29), are between these two, and from U+20000 on.</summary>
    private const int FirstOfEast = 0x2E80;
    private const int LastOfEast = 0xD7FF;

    /// <summary>Gives whether a style asks for another case than that of the document.</summary>
    /// <param name="style">The style.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsAsked(ComputedStyle style) => FormOf(style) != Keyword.None;

    /// <summary>Writes a part of a text.</summary>
    /// <param name="text">The text of the paragraph.</param>
    /// <param name="part">The part.</param>
    /// <param name="written">Where it is written.</param>
    /// <param name="places">Where the place in the text of each character written is added.</param>
    public static void Write(string text, InlineText part, StringBuilder written, List<int> places)
    {
        var language = ShapingLanguage.Of(part.Source.Language);
        var form = FormOf(part.Style);
        Span<char> units = stackalloc char[Capitals.Longest];
        Span<int> unused = stackalloc int[Capitals.Longest];

        for (var at = part.Start; at < part.Start + part.Length;)
        {
            var rune = Rune.TryGetRuneAt(text, at, out var read) ? read : Rune.ReplacementChar;
            var length = rune.Utf16SequenceLength;
            var isFirst = form == Keyword.Capitalize && IsFirstOfWord(text, at);

            if (form == Keyword.None || (form == Keyword.Capitalize && !isFirst && !IsSecondOfDutch(text, at, language)) || !Rune.TryGetRuneAt(text, at, out _))
            {
                Keep(text.AsSpan(at, length));
            }
            else if (form == Keyword.Lowercase)
            {
                Lower(rune);
            }
            else if (!rune.IsBmp)
            {
                length = rune.EncodeToUtf16(units);
                Rune.ToUpperInvariant(rune).EncodeToUtf16(units);
                Keep(units[..length]);
            }
            else if (isFirst && TitleOf(text[at]) is var title and not '\0')
            {
                Keep(new ReadOnlySpan<char>(in title));
            }
            else
            {
                var letter = language == "el" && form == Keyword.Uppercase ? WithoutAccent(text, at) : text[at];
                var count = Capitals.Write(new ReadOnlySpan<char>(in letter), language, units, unused);

                if (isFirst && count > 1)
                {
                    count = StartWord(text[at], units, count);
                }

                Keep(units[..count]);
            }

            at += length;

            void Keep(ReadOnlySpan<char> characters)
            {
                written.Append(characters);

                for (var i = 0; i < characters.Length; i++)
                {
                    places.Add(at + Math.Min(i, length - 1));
                }
            }

            void Lower(Rune letter)
            {
                switch (letter.Value)
                {
                    case 'I' when IsTurkic(language):
                        Keep("\u0131");
                        break;

                    case 0x130:
                        Keep(IsTurkic(language) ? "i" : "i\u0307");
                        break;

                    case 0x3A3 when EndsWord(text, at):
                        Keep("\u03C2");
                        break;

                    default:
                        Span<char> small = stackalloc char[2];
                        Keep(small[..Rune.ToLowerInvariant(letter).EncodeToUtf16(small)]);
                        break;
                }
            }
        }
    }

    /// <summary>Gives the case a style asks for: it is one of four keywords.</summary>
    private static Keyword FormOf(ComputedStyle style) => ((KeywordValue)style.Text.TextTransform).Keyword;

    /// <summary>Leaves one capital to a letter whose capitals are several: a sharp s is Ss, an alpha with its iota below keeps it there.</summary>
    /// <returns>How many letters it is.</returns>
    private static int StartWord(char letter, Span<char> units, int count)
    {
        if (char.ToUpperInvariant(letter) is var one && one != letter)
        {
            units[0] = one;

            return 1;
        }

        for (var index = 1; char.IsUpper(units[0]) && index < count; index++)
        {
            units[index] = char.ToLowerInvariant(units[index]);
        }

        return count;
    }

    private static bool IsTurkic(string language) => language is "tr" or "az";

    /// <summary>
    /// Gives whether a letter is the first of a word: what is before it is no letter, mark nor digit, nor a sign that goes on between two letters, as an apostrophe does (UAX #29). A full stop does not,
    /// as browsers have it: each part of a name of the web has its capital.
    /// </summary>
    private static bool IsFirstOfWord(string text, int at)
    {
        if (!Rune.TryGetRuneAt(text, at, out var rune) || !(Rune.IsLetterOrDigit(rune) || IsMark(rune)))
        {
            return false;
        }

        var before = Before(text, ref at);

        return !IsOfWord(before) && !(before is '\'' or 0x2019 or 0xB7 or '_' && IsOfWord(Before(text, ref at)));
    }

    /// <summary>Gives whether a capital sigma is the last letter of a word, where its small letter is another (the Unicode Standard, section 3.13, Final_Sigma).</summary>
    private static bool EndsWord(string text, int at)
    {
        int before;
        var after = at;

        do
        {
            before = Before(text, ref at);
        }
        while (IsPassedOver(before));

        do
        {
            after += after < text.Length && char.IsHighSurrogate(text[after]) ? 2 : 1;
        }
        while (after < text.Length && Rune.TryGetRuneAt(text, after, out var next) && IsPassedOver(next.Value));

        return HasCase(before) && !(after < text.Length && Rune.TryGetRuneAt(text, after, out var letter) && HasCase(letter.Value));
    }

    private static bool HasCase(int codePoint) => Rune.TryCreate(codePoint, out var rune) && Rune.GetUnicodeCategory(rune) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter;

    /// <summary>Gives whether a character says nothing of where a word ends: a mark, or a sign that goes on between two letters.</summary>
    private static bool IsPassedOver(int codePoint) => codePoint is '\'' or '.' or ':' or 0xB7 or 0x2019
        || (Rune.TryCreate(codePoint, out var rune) && Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.ModifierLetter);

    /// <summary>Gives whether a letter is the j of a Dutch ij that starts a word: both are capitals.</summary>
    private static bool IsSecondOfDutch(string text, int at, string language) =>
        language == "nl" && text[at] == 'j' && at > 0 && text[at - 1] is 'i' or 'I' && IsFirstOfWord(text, at - 1);

    /// <summary>Goes to the character before a place, and gives it: those that only say where a word may be cut are not there.</summary>
    private static int Before(string text, ref int at)
    {
        while (at > 0)
        {
            at -= at > 1 && char.IsSurrogatePair(text[at - 2], text[at - 1]) ? 2 : 1;

            if (Rune.TryGetRuneAt(text, at, out var rune) && (rune.Value == ZeroWidthSpace || Rune.GetUnicodeCategory(rune) != UnicodeCategory.Format))
            {
                return rune.Value;
            }
        }

        return None;
    }

    private static bool IsOfWord(int codePoint) => codePoint is < FirstOfEast or > LastOfEast and < 0x20000 && Rune.TryCreate(codePoint, out var rune) && (Rune.IsLetterOrDigit(rune) || IsMark(rune));

    private static bool IsMark(Rune rune) => Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

    /// <summary>Gives the form of two letters in one that starts a word, or a null character.</summary>
    private static char TitleOf(char letter) => letter switch
    {
        >= '\u01C4' and <= '\u01C6' => '\u01C5',
        >= '\u01C7' and <= '\u01C9' => '\u01C8',
        >= '\u01CA' and <= '\u01CC' => '\u01CB',
        >= '\u01F1' and <= '\u01F3' => '\u01F2',
        _ => '\0',
    };

    /// <summary>
    /// Gives a letter of modern Greek without the accent its capital does not have; its dieresis stays. An iota or an upsilon after an accented vowel takes one, the accent being all that kept the two
    /// apart; and the word that is an eta alone keeps its accent, which says it is no article.
    /// </summary>
    private static char WithoutAccent(string text, int at)
    {
        var letter = WithoutAccent(text[at]);

        if (letter is '\u03B9' or '\u0399' or '\u03C5' or '\u03A5' && at > 0 && WithoutAccent(text[at - 1]) != text[at - 1] && text[at - 1] is not ('\u0390' or '\u03B0'))
        {
            return letter is '\u03B9' or '\u0399' ? '\u03AA' : '\u03AB';
        }

        return text[at] is '\u0389' or '\u03AE' && IsFirstOfWord(text, at) && !(at + 1 < text.Length && IsOfWord(text[at + 1])) ? '\u0389' : letter;
    }

    /// <summary>Gives a letter without its accent.</summary>
    private static char WithoutAccent(char letter) => letter switch
    {
        '\u0386' or '\u03AC' => '\u0391',
        '\u0388' or '\u03AD' => '\u0395',
        '\u0389' or '\u03AE' => '\u0397',
        '\u038A' or '\u03AF' => '\u0399',
        '\u038C' or '\u03CC' => '\u039F',
        '\u038E' or '\u03CD' => '\u03A5',
        '\u038F' or '\u03CE' => '\u03A9',
        '\u0390' => '\u03AA',
        '\u03B0' => '\u03AB',
        _ => letter,
    };
}
