using System.Globalization;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Unicode;

/// <summary>The characters that a letter and its accents make, and those Unicode holds equal to others: its normalization form C (UAX #15).</summary>
/// <remarks>
/// It is not asked of <see cref="string.Normalize()"/>, which leaves a text as it is where the application runs without globalization
/// data: the same text would then give another document.
/// </remarks>
internal static class UnicodeComposition
{
    /// <summary>How many characters <see cref="Compose"/> takes at most: more marks than any writing puts on a letter.</summary>
    public const int MaxCharacters = 16;

    /// <summary>How many code points <see cref="Compose"/> needs room for: no character is made of more than four.</summary>
    public const int Room = 4 * MaxCharacters;

    private const int FirstSyllable = 0xAC00;
    private const int FirstLeading = 0x1100;
    private const int FirstVowel = 0x1161;
    private const int FirstTrailing = 0x11A7;
    private const int Leadings = 19;
    private const int Vowels = 21;
    private const int Trailings = 28;

    /// <summary>Gives the characters some others are once composed, without those that show nothing.</summary>
    /// <param name="text">The characters, which a reader sees as one.</param>
    /// <param name="composed">Where to write them: <see cref="Room"/> code points.</param>
    /// <returns>How many there are; -1 where <paramref name="text"/> shows more than <see cref="MaxCharacters"/>.</returns>
    public static int Compose(ReadOnlySpan<char> text, Span<int> composed)
    {
        var count = Decompose(text, composed);
        return count < 0 ? count : Join(composed[..count], null);
    }

    /// <summary>Gives the characters of a font some others are made of, as few as it has: a letter, and its accents apart where the font has them apart.</summary>
    /// <param name="text">The characters, which a reader sees as one.</param>
    /// <param name="coverage">What the font has.</param>
    /// <param name="parts">Where to write them: <see cref="Room"/> code points.</param>
    /// <returns>How many there are; 0 where the font lacks one, or for more characters than any writing puts together.</returns>
    public static int TakeApart(ReadOnlySpan<char> text, PdfFontCoverage coverage, Span<int> parts)
    {
        var count = Decompose(text, parts);
        count = count < 0 ? 0 : Join(parts[..count], coverage);

        foreach (var part in parts[..count])
        {
            if (!coverage.Covers(part))
            {
                return 0;
            }
        }

        return count;
    }

    /// <summary>Writes what some characters are made of, in their order; gives how many there are, or -1.</summary>
    private static int Decompose(ReadOnlySpan<char> text, Span<int> composed)
    {
        var (count, shown) = (0, 0);

        for (var at = 0; at < text.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(text, at, out var length);
            at += length;

            if (UnicodeText.IsIgnorable(codePoint))
            {
                continue;
            }

            if (++shown > MaxCharacters)
            {
                return -1;
            }

            Decompose(codePoint, composed, ref count);
        }

        Order(composed[..count]);
        return count;
    }

    /// <summary>Determines whether a character is made of no other.</summary>
    public static bool IsWhole(int codePoint) =>
        codePoint is < FirstSyllable or >= FirstSyllable + (Leadings * Vowels * Trailings) && Find(UnicodeCompositionData.Decompositions, codePoint, null) < 0;

    /// <summary>Writes what a character is made of. The tables go four deep at most, and hold no character that is made of itself.</summary>
    private static void Decompose(int codePoint, Span<int> into, ref int count)
    {
        if (codePoint is >= FirstSyllable and < FirstSyllable + (Leadings * Vowels * Trailings))
        {
            var syllable = codePoint - FirstSyllable;
            into[count++] = FirstLeading + (syllable / (Vowels * Trailings));
            into[count++] = FirstVowel + (syllable / Trailings % Vowels);

            if (syllable % Trailings != 0)
            {
                into[count++] = FirstTrailing + (syllable % Trailings);
            }

            return;
        }

        var rows = UnicodeCompositionData.Decompositions;
        var row = Find(rows, codePoint, null);

        if (row < 0)
        {
            into[count++] = codePoint;
            return;
        }

        Decompose(rows[row + 1], into, ref count);

        if (rows[row + 2] != 0)
        {
            into[count++] = rows[row + 2];
        }
    }

    /// <summary>Puts the marks on a letter in the order of their classes, those of one class as they were.</summary>
    private static void Order(Span<int> codePoints)
    {
        for (var at = 1; at < codePoints.Length; at++)
        {
            var codePoint = codePoints[at];
            var mark = ClassOf(codePoint);
            var place = at;

            while (mark != 0 && place > 0 && ClassOf(codePoints[place - 1]) > mark)
            {
                codePoints[place] = codePoints[place - 1];
                place--;
            }

            codePoints[place] = codePoint;
        }
    }

    /// <summary>Joins each letter with the marks that compose with it, in place; gives how many code points are left.</summary>
    /// <param name="codePoints">The letters and the marks.</param>
    /// <param name="coverage">What may be made; null for all.</param>
    private static int Join(Span<int> codePoints, PdfFontCoverage? coverage)
    {
        var (count, letter, last) = (0, -1, 0);

        foreach (var codePoint in codePoints)
        {
            var mark = ClassOf(codePoint);

            // A mark reaches its letter past those of lesser classes alone, and a letter another only where nothing is between them.
            if (letter >= 0 && (letter == count - 1 || last < mark) && TryJoin(codePoints[letter], codePoint, out var joined)
                && coverage?.Covers(joined) != false)
            {
                codePoints[letter] = joined;
                continue;
            }

            if (mark == 0)
            {
                letter = count;
            }

            last = mark;
            codePoints[count++] = codePoint;
        }

        return count;
    }

    private static bool TryJoin(int first, int second, out int joined)
    {
        if (first is >= FirstLeading and < FirstLeading + Leadings && second is >= FirstVowel and < FirstVowel + Vowels)
        {
            joined = FirstSyllable + ((((first - FirstLeading) * Vowels) + second - FirstVowel) * Trailings);
            return true;
        }

        if (first is >= FirstSyllable and < FirstSyllable + (Leadings * Vowels * Trailings) && (first - FirstSyllable) % Trailings == 0
            && second is > FirstTrailing and < FirstTrailing + Trailings)
        {
            joined = first + second - FirstTrailing;
            return true;
        }

        var rows = UnicodeCompositionData.Compositions;
        var row = Find(rows, first, second);
        joined = row < 0 ? 0 : rows[row + 2];
        return row >= 0;
    }

    /// <summary>Gives where the row of three numbers is that starts with one, and has the other second where one is asked; negative for none.</summary>
    private static int Find(ReadOnlySpan<int> rows, int first, int? second)
    {
        var (low, high) = (0, (rows.Length / 3) - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var order = first.CompareTo(rows[3 * middle]);
            order = order == 0 && second is { } asked ? asked.CompareTo(rows[(3 * middle) + 1]) : order;

            if (order == 0)
            {
                return 3 * middle;
            }

            (low, high) = order < 0 ? (low, middle - 1) : (middle + 1, high);
        }

        return -1;
    }

    /// <summary>Tells whether the marks among some characters all go through, over or under their letter: not a tie between two, nor one beside it.</summary>
    public static bool CentersMarks(ReadOnlySpan<char> text)
    {
        for (var at = 0; at < text.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(text, at, out var length);
            at += length;

            // None, through, the points of Hebrew but those of a shin, which stand at its sides, those of Arabic, attached below, below and
            // above. A vowel of its own width has no class, and stands where the font draws it even where it declares none.
            if (ClassOf(codePoint) is not (0 or 1 or (>= 10 and <= 23) or (>= 27 and <= 35) or 202 or 220 or 230)
                || CharUnicodeInfo.GetUnicodeCategory(codePoint) == UnicodeCategory.SpacingCombiningMark)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a character is a mark that goes on the letter before it, and takes no room beside it.</summary>
    /// <remarks>
    /// Unicode holds for such marks some vowels and viramas that the fonts of the scripts of India and its neighbors draw after the letter, as
    /// the u of Malayalam: those stay where the font puts them. Every one of Thai and Lao goes over the letter or under it.
    /// </remarks>
    public static bool IsOnLetter(int codePoint)
    {
        if (CharUnicodeInfo.GetUnicodeCategory(codePoint) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark))
        {
            return false;
        }

        var script = UnicodeScript.Of(codePoint);
        return ClassOf(codePoint) is not (0 or 9) || !UnicodeScript.NeedsShaping(script) || script == UnicodeScript.Thai || script == UnicodeScript.Lao;
    }

    /// <summary>Tells whether a mark goes over, or under, its letter and the next one together.</summary>
    public static bool IsTie(int codePoint) => ClassOf(codePoint) is 233 or 234;

    /// <summary>Gives the class that orders a mark among those of its letter (Canonical_Combining_Class); 0 for what is no such mark.</summary>
    private static int ClassOf(int codePoint)
    {
        var place = UnicodeCompositionData.ClassStarts.BinarySearch(codePoint);
        return UnicodeCompositionData.Classes[place >= 0 ? place : ~place - 1];
    }
}
