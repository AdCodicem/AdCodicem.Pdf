using System.Buffers;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>What the identifiers and the texts of a payment have in common.</summary>
internal static class PaymentCharacters
{
    // A space, and the no-break ones a word processor or a web page puts between groups.
    private const string Spaces = " \u00A0\u202F";

    private static readonly SearchValues<char> LettersAndDigits = SearchValues.Create("0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ");

    /// <summary>
    /// Brings an identifier to the form a code carries it in: without the spaces it is printed or copied with, no-break ones included, its ASCII letters
    /// in upper case. Whatever else it holds stays, for its rule to refuse.
    /// </summary>
    /// <param name="value">The identifier as written.</param>
    /// <returns><paramref name="value"/> itself where nothing changes.</returns>
    public static string Compact(string value)
    {
        if (!value.AsSpan().ContainsAny(Spaces) && !value.AsSpan().ContainsAnyInRange('a', 'z'))
        {
            return value;
        }

        var buffer = new char[value.Length];
        var length = 0;

        foreach (var character in value)
        {
            if (!Spaces.Contains(character))
            {
                buffer[length++] = char.IsAsciiLetterLower(character) ? (char)(character - 'a' + 'A') : character;
            }
        }

        return new(buffer, 0, length);
    }

    /// <summary>Gives a value object, refusing its type's default, which no rule accepted.</summary>
    /// <param name="value">The value object.</param>
    /// <param name="held">What it holds.</param>
    /// <param name="name">The parameter it came by.</param>
    public static T Given<T>(T value, string held, [CallerArgumentExpression(nameof(value))] string? name = null) =>
        string.IsNullOrEmpty(held) ? throw new ArgumentException("The value is its type's default, which says nothing.", name) : value;

    /// <summary>Tells whether every character is an upper case ASCII letter or a digit.</summary>
    public static bool AreLettersOrDigits(ReadOnlySpan<char> value) => !value.ContainsAnyExcept(LettersAndDigits);

    /// <summary>
    /// Gives the two check digits of ISO 7064's modulo 97-10, from 02 to 98, that an identifier whose third and fourth characters are its check digits must have.
    /// </summary>
    /// <param name="value">The identifier, of upper case letters and digits alone, its check digits those of anything.</param>
    /// <returns>The check digits, as a number.</returns>
    public static int CheckDigits(ReadOnlySpan<char> value)
    {
        var remainder = Remainder(value[..2], Remainder(value[4..], 0));
        return 98 - (remainder * 100 % 97);
    }

    /// <summary>Tells whether an identifier of upper case letters and digits has the check digits it must, third and fourth.</summary>
    public static bool HasCheckDigits(ReadOnlySpan<char> value) =>
        value.Length > 4 && char.IsAsciiDigit(value[2]) && char.IsAsciiDigit(value[3]) && ((value[2] - '0') * 10) + value[3] - '0' == CheckDigits(value);

    /// <summary>Counts the characters of a text as the guidelines do, one outside the Basic Multilingual Plane being one.</summary>
    /// <returns>Their number, or -1 where a surrogate is alone, which UTF-8 does not encode.</returns>
    public static int Count(string text)
    {
        var count = 0;

        for (var index = 0; index < text.Length; index++, count++)
        {
            if (char.IsSurrogate(text[index]) && (++index == text.Length || !char.IsSurrogatePair(text[index - 1], text[index])))
            {
                return -1;
            }
        }

        return count;
    }

    /// <summary>Tells whether a text would break the lines of a code: it holds a control character, or a line or a paragraph separator.</summary>
    public static bool BreaksLines(string text)
    {
        foreach (var character in text)
        {
            if (char.GetUnicodeCategory(character) is UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Goes on with the remainder by 97 of the number an identifier spells, a letter being two digits, from 10 for A.</summary>
    private static int Remainder(ReadOnlySpan<char> value, int remainder)
    {
        foreach (var character in value)
        {
            remainder = char.IsAsciiDigit(character)
                ? ((remainder * 10) + character - '0') % 97
                : ((remainder * 100) + character - 'A' + 10) % 97;
        }

        return remainder;
    }
}
