using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>A line drawn along a text, as the box that asks for it has it: a text in another font, or higher, has it at the same place.</summary>
/// <param name="Kind">Which: <c>underline</c>, <c>overline</c> or <c>line-through</c>.</param>
/// <param name="Style">How it is drawn.</param>
/// <param name="Color">Its color.</param>
/// <param name="Top">Where its top is, from where the letters of the text stand, downward, in CSS pixels.</param>
/// <param name="Thickness">How thick it is, in the same.</param>
internal readonly record struct TextDecoration(Keyword Kind, Keyword Style, ColorValue Color, double Top, double Thickness)
{
    /// <summary>The least thickness that is not asked for: a pixel.</summary>
    private const double Least = 1;

    /// <summary>Reads those a style asks for, from where the letters of its own box stand.</summary>
    /// <param name="style">The style.</param>
    /// <param name="font">Its font.</param>
    /// <returns>Them, in the order they are painted in; none for most.</returns>
    public static IReadOnlyList<TextDecoration> Of(ComputedStyle style, LineFont font)
    {
        var decoration = style.Decoration;

        if (decoration.TextDecorationLine is KeywordValue { Keyword: Keyword.None })
        {
            return [];
        }

        List<TextDecoration> found = [];
        var thickness = ThicknessOf(decoration.TextDecorationThickness, font);
        var color = decoration.TextDecorationColor as ColorValue ?? style.Text.Color as ColorValue ?? new ColorValue(0, 0, 0);

        foreach (var kind in (ReadOnlySpan<Keyword>)[Keyword.Underline, Keyword.Overline, Keyword.LineThrough])
        {
            if (Asks(decoration.TextDecorationLine, kind))
            {
                found.Add(new TextDecoration(kind, decoration.TextDecorationStyle, color, TopOf(kind, style.Text, font, thickness), thickness));
            }
        }

        return found;
    }

    private static bool Asks(StyleValue value, Keyword kind)
    {
        if (value is not ListValue several)
        {
            return value is KeywordValue one && one.Keyword == kind;
        }

        foreach (var item in several.Items)
        {
            if (Asks(item, kind))
            {
                return true;
            }
        }

        return false;
    }

    private static double ThicknessOf(StyleValue value, LineFont font) => value switch
    {
        LengthValue length => Math.Max(length.Pixels, 0),
        PercentageValue share => Math.Max(share.Percent * font.Size / 100, Least),
        MathValue math => Math.Max(math.PixelsOf(font.Size), 0),
        KeywordValue { Keyword: Keyword.FromFont } when font.Face.Underline is { } line => line.Thickness * font.Size / font.Face.UnitsPerEm,
        _ => Math.Max(font.Size / 10, Least),
    };

    private static double TopOf(Keyword kind, TextGroup text, LineFont font, double thickness) => kind switch
    {
        // Browsers draw the first a third of the way up, and the other on top of the letters.
        Keyword.LineThrough => -(font.Ascent / 3) - (thickness / 2),
        Keyword.Overline => -font.Ascent,
        _ when Asks(text.TextUnderlinePosition, Keyword.Under) => font.Descent + (OffsetOf(text, font) ?? 0),
        _ when Asks(text.TextUnderlinePosition, Keyword.FromFont) && font.Face.Underline is { } line => (-line.Position * font.Size / font.Face.UnitsPerEm) + (OffsetOf(text, font) ?? 0),

        // A given offset is from where the letters stand; where none is, the line is half its thickness below.
        _ => OffsetOf(text, font) ?? Math.Max(Least, Math.Ceiling(thickness / 2)),
    };

    private static double? OffsetOf(TextGroup text, LineFont font) => text.TextUnderlineOffset switch
    {
        LengthValue length => length.Pixels,
        PercentageValue share => share.Percent * font.Size / 100,
        MathValue math => math.PixelsOf(font.Size),
        _ => null,
    };
}
