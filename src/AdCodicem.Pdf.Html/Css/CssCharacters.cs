using System.Buffers;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The classes of characters CSS Syntax 3 defines (section 4.2), asked of the text as it was written: its preprocessing (section 3.3)
/// — a carriage return and a form feed are line breaks, a null character and half a surrogate pair are U+FFFD — is part of the answers,
/// so that no copy of a stylesheet is made and an offset stays the author's.
/// </summary>
internal static class CssCharacters
{
    private static readonly SearchValues<char> AsciiNameCharacters = SearchValues.Create("-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");

    /// <summary>Gives the length of the run of ASCII characters a name may have that a text starts with.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The length.</returns>
    internal static int AsciiNameLength(ReadOnlySpan<char> text)
    {
        var length = text.IndexOfAnyExcept(AsciiNameCharacters);

        return length < 0 ? text.Length : length;
    }

    /// <summary>Gives whether a character ends a line.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it does.</returns>
    internal static bool IsNewLine(char character) => character is '\n' or '\r' or '\f';

    /// <summary>Gives whether a character is white space, a line break included.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsWhiteSpace(char character) => character is ' ' or '\t' or '\n' or '\r' or '\f';

    /// <summary>Gives whether a name may start with a character, a hyphen and an escape aside.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it may.</returns>
    internal static bool IsNameStart(char character) => char.IsAsciiLetter(character) || character is '_' or '\0' || (character >= 0x80 && IsNonAsciiName(character));

    /// <summary>Gives whether a name may have a character, an escape aside.</summary>
    /// <param name="character">The character.</param>
    /// <returns>Whether it may.</returns>
    internal static bool IsName(char character) => IsNameStart(character) || char.IsAsciiDigit(character) || character == '-';

    /// <summary>Gives whether a character is one an address without quotes may not have: a control character that is no white space.</summary>
    /// <param name="character">The character; the null character is U+FFFD, and is allowed.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsNonPrintable(char character) => character is (>= '\u0001' and <= '\u0008') or '\u000B' or (>= '\u000E' and <= '\u001F') or '\u007F';

    /// <summary>Gives the value of a hexadecimal digit.</summary>
    /// <param name="digit">The digit.</param>
    /// <returns>Its value.</returns>
    internal static int HexadecimalValue(char digit) => char.IsAsciiDigit(digit) ? digit - '0' : (digit | 0x20) - 'a' + 10;

    /// <summary>The characters past ASCII a name may have: every one past U+FFFF, and so every surrogate, half a pair being U+FFFD.</summary>
    private static bool IsNonAsciiName(char character) => character
        is '\u00B7'
        or (>= '\u00C0' and <= '\u00D6')
        or (>= '\u00D8' and <= '\u00F6')
        or (>= '\u00F8' and <= '\u037D')
        or (>= '\u037F' and <= '\u1FFF')
        or '\u200C' or '\u200D'
        or '\u203F' or '\u2040'
        or (>= '\u2070' and <= '\u218F')
        or (>= '\u2C00' and <= '\u2FEF')
        or (>= '\u3001' and <= '\uDFFF')
        or (>= '\uF900' and <= '\uFDCF')
        or (>= '\uFDF0' and <= '\uFFFD');
}
