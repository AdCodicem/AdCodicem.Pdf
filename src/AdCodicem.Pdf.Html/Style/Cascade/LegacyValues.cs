using System.Globalization;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads what the attributes of HTML that say how an element looks have (HTML, section 2.3): each rule takes the start of the text, and leaves what it does not know.</summary>
internal static class LegacyValues
{
    private const string WhiteSpace = " \t\n\f\r";

    /// <summary>The most characters a color is read from.</summary>
    private const int MostColor = 128;

    /// <summary>Reads a length in pixels, or a share (2.3.4.4): <c>100</c>, <c>50%</c>.</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The value; null where there is none.</returns>
    internal static StyleValue? ReadDimension(ReadOnlySpan<char> text)
    {
        text = text.TrimStart(WhiteSpace);
        var length = DigitsOf(text);

        if (length == 0)
        {
            return null;
        }

        if (length + 1 < text.Length && text[length] == '.')
        {
            length += 1 + DigitsOf(text[(length + 1)..]);
        }

        var number = Math.Min(double.Parse(text[..length].TrimEnd('.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture), StyleValue.MaxPixels);

        return length < text.Length && text[length] == '%' ? new PercentageValue(number) : LengthValue.Of(number);
    }

    /// <summary>Reads a length in pixels, or a share, where zero is none (2.3.4.5).</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The value; null where there is none.</returns>
    internal static StyleValue? ReadNonzeroDimension(ReadOnlySpan<char> text) => ReadDimension(text) is var read && read is LengthValue { Pixels: 0 } or PercentageValue { Percent: 0 } ? null : read;

    /// <summary>Reads an integer (2.3.4.1).</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The integer, held to what an <see cref="int"/> has; null where there is none.</returns>
    internal static int? ReadInteger(ReadOnlySpan<char> text)
    {
        text = text.TrimStart(WhiteSpace);
        var isNegative = text is ['-', ..];
        text = text is ['-' or '+', ..] ? text[1..] : text;
        var digits = text[..DigitsOf(text)];

        if (digits.IsEmpty)
        {
            return null;
        }

        // One more than an int has is too many for both signs.
        var number = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var read) ? read : int.MaxValue;

        return isNegative ? -number : number;
    }

    /// <summary>Reads an integer that is not negative (2.3.4.2).</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The integer; null where there is none.</returns>
    internal static int? ReadCount(ReadOnlySpan<char> text) => ReadInteger(text) is >= 0 and var count ? count : null;

    /// <summary>Reads the size of a <c>font</c> element (15.3.4): <c>1</c> to <c>7</c>, or how many steps from <c>3</c>.</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The size; null where there is none.</returns>
    internal static Keyword? ReadFontSize(ReadOnlySpan<char> text)
    {
        text = text.TrimStart(WhiteSpace);
        var sign = text is ['+' or '-', ..] ? text[0] : ' ';

        if (ReadCount(sign == ' ' ? text : text[1..]) is not { } number || (sign != ' ' && !char.IsAsciiDigit(text[1])))
        {
            return null;
        }

        return Math.Clamp(sign switch { '+' => 3L + number, '-' => 3L - number, _ => number }, 1, 7) switch
        {
            1 => Keyword.XSmall,
            2 => Keyword.Small,
            3 => Keyword.Medium,
            4 => Keyword.Large,
            5 => Keyword.XLarge,
            6 => Keyword.XxLarge,
            _ => Keyword.XxxLarge,
        };
    }

    /// <summary>Reads a color (2.3.6), which nearly any text is: what is no digit is a zero.</summary>
    /// <param name="text">The attribute's value.</param>
    /// <returns>The color; null where there is none.</returns>
    internal static ColorValue? ReadColor(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return null;
        }

        text = text.Trim(WhiteSpace);

        if (text.Equals("transparent", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (NamedColors.Find(text) is { } named)
        {
            return named;
        }

        if (text is ['#', var r, var g, var b] && char.IsAsciiHexDigit(r) && char.IsAsciiHexDigit(g) && char.IsAsciiHexDigit(b))
        {
            return new ColorValue((byte)(17 * CssCharacters.HexadecimalValue(r)), (byte)(17 * CssCharacters.HexadecimalValue(g)), (byte)(17 * CssCharacters.HexadecimalValue(b)));
        }

        // Three parts of the same length, filled with zeros. What is past U+FFFF is two characters here, as it is two zeros there.
        Span<char> digits = stackalloc char[MostColor + 2];
        digits.Fill('0');
        text = text.Length > MostColor ? text[..MostColor] : text;
        text = text is ['#', ..] ? text[1..] : text;

        for (var index = 0; index < text.Length; index++)
        {
            digits[index] = char.IsAsciiHexDigit(text[index]) ? text[index] : '0';
        }

        var part = Math.Max((text.Length + 2) / 3, 1);
        var red = digits[..part];
        var green = digits.Slice(part, part);
        var blue = digits.Slice(2 * part, part);
        var start = Math.Max(part - 8, 0);

        while (part - start > 2 && red[start] == '0' && green[start] == '0' && blue[start] == '0')
        {
            start++;
        }

        var end = Math.Min(start + 2, part);

        return new ColorValue(ByteOf(red[start..end]), ByteOf(green[start..end]), ByteOf(blue[start..end]));
    }

    private static byte ByteOf(ReadOnlySpan<char> digits) => byte.Parse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    private static int DigitsOf(ReadOnlySpan<char> text)
    {
        var length = text.IndexOfAnyExceptInRange('0', '9');

        return length < 0 ? text.Length : length;
    }
}
