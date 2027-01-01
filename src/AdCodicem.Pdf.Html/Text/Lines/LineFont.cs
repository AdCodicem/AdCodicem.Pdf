using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What a font at a size says of a line, in CSS pixels. Its heights are whole, as browsers have them: lines are then as far apart as theirs, over pages of them.</summary>
/// <param name="Face">The font.</param>
/// <param name="Size">The size.</param>
/// <param name="Ascent">How far up its letters go from the baseline.</param>
/// <param name="Descent">How far down.</param>
/// <param name="LineHeight">How far apart two lines of it are.</param>
/// <param name="XHeight">How high its small letters are.</param>
internal sealed record LineFont(PdfFontFace Face, double Size, double Ascent, double Descent, double LineHeight, double XHeight)
{
    /// <summary>What a small letter is to the size where the font does not say.</summary>
    private const double UsualXHeight = 0.5;

    /// <summary>The most any of them is: what a length of the layout holds.</summary>
    private const double Most = Style.StyleValue.MaxPixels;

    /// <summary>Gives what a font says at a size.</summary>
    /// <param name="face">The font.</param>
    /// <param name="size">The size.</param>
    /// <returns>It.</returns>
    public static LineFont Of(PdfFontFace face, double size)
    {
        var scale = size / face.UnitsPerEm;
        var (ascent, descent) = (Whole(face.Ascender), Whole(-face.Descender));

        return new LineFont(face, size, ascent, descent, ascent + descent + Whole(Math.Max(face.LineGap, 0)), (face.XHeight ?? (UsualXHeight * face.UnitsPerEm)) * scale);

        double Whole(int units) => Math.Clamp(Math.Round(units * scale, MidpointRounding.AwayFromZero), -Most, Most);
    }
}
