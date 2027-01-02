using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Where the style of something has it on its line, up and down (CSS 2.2, section 10.8.1).</summary>
internal static class VerticalAlignment
{
    /// <summary>Gives whether it is put at the top or the bottom of the line, and not by the letters around it.</summary>
    /// <param name="style">Its style.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsWithLine(ComputedStyle style) => style.Box.VerticalAlign is KeywordValue { Keyword: Keyword.Top or Keyword.Bottom };

    /// <summary>Gives whether it is put at the top of the line.</summary>
    /// <param name="style">Its style.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsAtTop(ComputedStyle style) => style.Box.VerticalAlign is KeywordValue { Keyword: Keyword.Top };

    /// <summary>Gives how far down from where the letters around it stand its own do. A box is put by its height with all that is in it, as browsers have it.</summary>
    /// <param name="style">Its style.</param>
    /// <param name="ascent">How far up it goes, with all that is in it.</param>
    /// <param name="descent">How far down.</param>
    /// <param name="own">Its font.</param>
    /// <param name="around">The style of what it is in.</param>
    /// <param name="font">The font of that.</param>
    /// <returns>The distance, in CSS pixels.</returns>
    public static double ShiftOf(ComputedStyle style, double ascent, double descent, LineFont own, ComputedStyle around, LineFont font) => style.Box.VerticalAlign switch
    {
        KeywordValue { Keyword: Keyword.Sub } => (around.Font.FontSize / 5) + 1,
        KeywordValue { Keyword: Keyword.Super } => -(around.Font.FontSize / 3) - 1,
        KeywordValue { Keyword: Keyword.Middle } => ((ascent - descent) / 2) - (font.XHeight / 2),
        KeywordValue { Keyword: Keyword.WebkitBaselineMiddle } => (ascent - descent) / 2,
        KeywordValue { Keyword: Keyword.TextTop } => ascent - font.Ascent,
        KeywordValue { Keyword: Keyword.TextBottom } => font.Descent - descent,
        LengthValue length => -length.Pixels,
        PercentageValue share => -share.Percent * LineFonts.LineHeightOf(style, own) / 100,
        MathValue math => -math.PixelsOf(LineFonts.LineHeightOf(style, own)),
        _ => 0,
    };

    /// <summary>Gives how far up and down a text of a style goes: what its line height adds to its font is shared between above and below.</summary>
    /// <param name="style">The style.</param>
    /// <param name="font">The font.</param>
    /// <returns>Both.</returns>
    public static (double Ascent, double Descent) HeightsOf(ComputedStyle style, LineFont font)
    {
        var height = LineFonts.LineHeightOf(style, font);

        // Browsers have the half above whole.
        var ascent = font.Ascent + Math.Floor((height - font.Ascent - font.Descent) / 2);

        return (ascent, height - ascent);
    }
}
