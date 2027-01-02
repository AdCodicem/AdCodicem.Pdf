namespace AdCodicem.Pdf.Html.Style;

/// <summary>Tells the data of a path of SVG (SVG 1.1, section 8.3.9) from any other text, as <c>path()</c> asks (CSS Shapes 1, section 3.1).</summary>
internal static class PathData
{
    /// <summary>Says whether a text is the data of a path, one that is not empty.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it is, to its end.</returns>
    internal static bool IsValid(ReadOnlySpan<char> text)
    {
        text = PassSpace(text);

        // A path starts somewhere.
        if (text is not ['M' or 'm', ..])
        {
            return false;
        }

        while (!text.IsEmpty)
        {
            var command = char.ToLowerInvariant(text[0]);
            var count = command switch
            {
                'z' => 0,
                'h' or 'v' => 1,
                'm' or 'l' or 't' => 2,
                's' or 'q' => 4,
                'c' => 6,
                'a' => 7,
                _ => -1,
            };
            text = PassSpace(text[1..]);

            if (count < 0 || (count > 0 && !PassArguments(ref text, count, isArc: command == 'a')))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Passes the arguments of a command, as many times as they are given, and the space after them.</summary>
    private static bool PassArguments(ref ReadOnlySpan<char> text, int count, bool isArc)
    {
        do
        {
            for (var index = 0; index < count; index++)
            {
                text = index == 0 ? text : PassSeparator(text);

                if (!(isArc && index is 3 or 4 ? PassFlag(ref text) : PassNumber(ref text, isSigned: !isArc || index > 1)))
                {
                    return false;
                }
            }

            // A comma is between two arguments only.
            if (PassSeparator(text) is not ['+' or '-' or '.' or (>= '0' and <= '9'), ..] next)
            {
                text = PassSpace(text);
                return true;
            }

            text = next;
        }
        while (true);
    }

    private static bool PassFlag(ref ReadOnlySpan<char> text)
    {
        if (text is not ['0' or '1', ..])
        {
            return false;
        }

        text = text[1..];

        return true;
    }

    private static bool PassNumber(ref ReadOnlySpan<char> text, bool isSigned)
    {
        var rest = isSigned && text is ['+' or '-', ..] ? text[1..] : text;
        var digits = CountDigits(rest);
        rest = rest[digits..];

        if (rest is ['.', .. var fraction])
        {
            var decimals = CountDigits(fraction);
            digits += decimals;
            rest = fraction[decimals..];
        }

        if (digits == 0)
        {
            return false;
        }

        if (rest is ['e' or 'E', .. var exponent])
        {
            exponent = exponent is ['+' or '-', ..] ? exponent[1..] : exponent;
            var powers = CountDigits(exponent);
            rest = powers == 0 ? rest : exponent[powers..];
        }

        text = rest;

        return true;
    }

    private static int CountDigits(ReadOnlySpan<char> text) => text.IndexOfAnyExceptInRange('0', '9') is >= 0 and var end ? end : text.Length;

    private static ReadOnlySpan<char> PassSeparator(ReadOnlySpan<char> text) => PassSpace(text) is [',', .. var after] ? PassSpace(after) : PassSpace(text);

    private static ReadOnlySpan<char> PassSpace(ReadOnlySpan<char> text) => text.TrimStart(" \t\r\n");
}
