using System.Globalization;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads the colors CSS Color 3 has: in hexadecimal, by <c>rgb()</c> and by <c>hsl()</c>, in the syntax with commas and in that with spaces.</summary>
internal static class ColorFunctions
{
    private static readonly GrammarNode Number = GrammarCompiler.Compile("<number>");
    private static readonly GrammarNode Share = GrammarCompiler.Compile("<percentage>");
    private static readonly GrammarNode NumberOrShare = GrammarCompiler.Compile("<number> | <percentage>");
    private static readonly GrammarNode Component = GrammarCompiler.Compile("<number> | <percentage> | none");
    private static readonly GrammarNode OldHue = GrammarCompiler.Compile("<number> | <angle>");
    private static readonly GrammarNode Hue = GrammarCompiler.Compile("<number> | <angle> | none");

    /// <summary>Reads a color in hexadecimal: 3, 4, 6 or 8 digits (CSS Color 4, section 5.2).</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="token">The color's, after its number sign.</param>
    /// <returns>The color; null where it is none.</returns>
    internal static ColorValue? ReadHexadecimal(CssTokenList tokens, in CssToken token)
    {
        return tokens.TryDecode(token, stackalloc char[CssTokenList.NameLength], out var digits) && digits.Length is 3 or 4 or 6 or 8 ? ReadDigits(digits) : null;
    }

    /// <summary>Reads a color in hexadecimal without its number sign, as documents in quirks mode have (CSS Color 4, appendix B): 3 or 6 digits, where a number that starts has lost its zeros.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="token">The color's.</param>
    /// <returns>The color; null where it is none.</returns>
    internal static ColorValue? ReadQuirky(CssTokenList tokens, in CssToken token)
    {
        if (!(token.Kind == CssTokenKind.Ident || (token is { Kind: CssTokenKind.Number or CssTokenKind.Dimension, IsInteger: true, Number: >= 0 and < 1_000_000 })))
        {
            return null;
        }

        if (!tokens.TryDecode(token, stackalloc char[CssTokenList.NameLength], out var written))
        {
            return null;
        }

        // The value of a number is its text, which the number already says.
        written = token.Kind == CssTokenKind.Number ? [] : written;

        if (token.Kind == CssTokenKind.Ident)
        {
            return written.Length is 3 or 6 ? ReadDigits(written) : null;
        }

        Span<char> digits = stackalloc char[6];
        ((int)token.Number).TryFormat(digits, out var count, default, CultureInfo.InvariantCulture);

        if (count + written.Length > digits.Length)
        {
            return null;
        }

        written.CopyTo(digits[count..]);
        count += written.Length;
        digits[..count].CopyTo(digits[^count..]);
        digits[..^count].Fill('0');

        return ReadDigits(digits);
    }

    private static ColorValue? ReadDigits(ReadOnlySpan<char> digits)
    {
        foreach (var digit in digits)
        {
            if (!char.IsAsciiHexDigit(digit))
            {
                return null;
            }
        }

        var (red, green, blue) = (ReadChannel(digits, 0), ReadChannel(digits, 1), ReadChannel(digits, 2));

        return new ColorValue(red, green, blue, digits.Length is 4 or 8 ? ReadChannel(digits, 3) / 255.0 : 1);
    }

    /// <summary>Reads what is between the parentheses of a color (CSS Color 4, sections 5.1 and 7.1).</summary>
    /// <param name="reader">The value.</param>
    /// <param name="isHsl">Whether the function is <c>hsl()</c>, and not <c>rgb()</c>.</param>
    /// <returns>The color; null where it is none.</returns>
    internal static ColorValue? Read(ValueReader reader, bool isHsl)
    {
        if (reader.Read(isHsl ? Hue : Component) is not { } first)
        {
            return null;
        }

        var hasCommas = reader.ReadSeparator(ListSeparator.Comma);
        var next = (hasCommas, isHsl, first) switch
        {
            (false, _, _) => Component,
            (true, true, _) => Share,
            (true, false, PercentageValue) => Share,
            _ => Number,
        };

        if ((hasCommas && first is KeywordValue) || reader.Read(next) is not { } second || (hasCommas && !reader.ReadSeparator(ListSeparator.Comma)) || reader.Read(next) is not { } third)
        {
            return null;
        }

        var alpha = 1.0;

        if (!reader.IsAtEnd)
        {
            if (!reader.ReadSeparator(hasCommas ? ListSeparator.Comma : ListSeparator.Slash) || reader.Read(hasCommas ? NumberOrShare : Component) is not { } opacity || !TryMeasure(opacity, 1, out alpha))
            {
                return null;
            }

            alpha = Math.Clamp(alpha, 0, 1);
        }

        // What a unit of a font went into is no color: a color is settled before the fonts are. Browsers keep to 100 % a saturation written with commas, as CSS
        // Color 3 did.
        if (isHsl)
        {
            return TryMeasure(first, 360, out var hue) && TryMeasure(second, 100, out var saturation) && TryMeasure(third, 100, out var lightness)
                ? FromHsl(hue, Math.Clamp(saturation, 0, hasCommas ? 100 : double.MaxValue) / 100, Math.Clamp(lightness, 0, 100) / 100, alpha)
                : null;
        }

        return TryMeasure(first, 255, out var red) && TryMeasure(second, 255, out var green) && TryMeasure(third, 255, out var blue)
            ? new ColorValue(ToByte(red), ToByte(green), ToByte(blue), alpha)
            : null;
    }

    /// <summary>Gives a component, 100 % being worth <paramref name="whole"/>, and <c>none</c> nothing.</summary>
    private static bool TryMeasure(StyleValue value, double whole, out double number)
    {
        double? measure = value switch
        {
            NumberValue plain => plain.Number,
            PercentageValue share => share.Percent * whole / 100,
            AngleValue angle => angle.Degrees,
            KeywordValue => 0,
            _ => null,
        };
        number = measure ?? 0;

        return measure is not null;
    }

    /// <summary>Gives the color of a hue (CSS Color 4, section 7.1).</summary>
    private static ColorValue FromHsl(double hue, double saturation, double lightness, double alpha)
    {
        hue %= 360;
        hue = hue < 0 ? hue + 360 : hue;
        var reach = saturation * Math.Min(lightness, 1 - lightness);

        return new ColorValue(Channel(0), Channel(8), Channel(4), alpha);

        byte Channel(int offset)
        {
            var place = (offset + (hue / 30)) % 12;

            return ToByte(255 * (lightness - (reach * Math.Max(-1, Math.Min(Math.Min(place - 3, 9 - place), 1)))));
        }
    }

    /// <summary>Rounds to the nearest, the upper of two as near.</summary>
    private static byte ToByte(double channel) => (byte)Math.Floor(Math.Clamp(channel, 0, 255) + 0.5);

    private static byte ReadChannel(ReadOnlySpan<char> digits, int index) => digits.Length < 6
        ? (byte)(CssCharacters.HexadecimalValue(digits[index]) * 17)
        : (byte)((CssCharacters.HexadecimalValue(digits[2 * index]) << 4) | CssCharacters.HexadecimalValue(digits[(2 * index) + 1]));
}
