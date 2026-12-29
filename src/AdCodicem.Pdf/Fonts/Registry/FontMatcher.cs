namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>Chooses the face of a family that is nearest to a style, as CSS does (CSS Fonts 4, 5.2).</summary>
internal static class FontMatcher
{
    /// <summary>From this weight on, a face is bold, and one asked for is.</summary>
    private const int BoldFrom = 600;

    /// <summary>Gives the face of <paramref name="family"/>, which holds one at least, nearest to a width, then to a slope, then to a weight.</summary>
    public static RegisteredFont Match(List<RegisteredFont> family, PdfFontWeight weight, PdfFontWidth width, PdfFontSlope slope)
    {
        var best = family[0];

        for (var i = 1; i < family.Count; i++)
        {
            var (face, held) = (family[i].Face, best.Face);
            var order = Distance(face.Width, width).CompareTo(Distance(held.Width, width));
            order = order != 0 ? order : Distance(face.Slope, slope).CompareTo(Distance(held.Slope, slope));
            order = order != 0 ? order : Distance(face.Weight, weight).CompareTo(Distance(held.Weight, weight));

            if (order < 0)
            {
                best = family[i];
            }
        }

        return best;
    }

    /// <summary>Tells whether a face is thickened for <paramref name="weight"/>.</summary>
    public static bool SynthesizesBold(PdfFontFace face, PdfFontWeight weight) => IsBold(weight) && face.Weight < BoldFrom;

    /// <summary>Tells whether a weight is one a lighter face is drawn thicker for.</summary>
    public static bool IsBold(PdfFontWeight weight) => weight >= BoldFrom;

    /// <summary>Tells whether a face is slanted for <paramref name="slope"/>.</summary>
    public static bool SynthesizesOblique(PdfFontFace face, PdfFontSlope slope) => slope != PdfFontSlope.Upright && face.Slope == PdfFontSlope.Upright;

    /// <summary>How soon a width is taken: the nearest of those narrower first for a normal or a narrow one, of those wider for a wide one.</summary>
    private static (int Side, double Distance) Distance(PdfFontWidth held, PdfFontWidth asked)
    {
        var isPreferred = asked <= PdfFontWidth.Normal ? held <= asked : held >= asked;
        return (isPreferred ? 0 : 1, Math.Abs(held - asked));
    }

    /// <summary>How soon a slope is taken: that asked for, then, for a leaning one, the other way to lean, and an italic last for an upright one.</summary>
    private static int Distance(PdfFontSlope held, PdfFontSlope asked) => (asked, held) switch
    {
        _ when asked == held => 0,
        (PdfFontSlope.Upright, PdfFontSlope.Oblique) or (PdfFontSlope.Italic, PdfFontSlope.Oblique) or (PdfFontSlope.Oblique, PdfFontSlope.Italic) => 1,
        _ => 2,
    };

    /// <summary>
    /// How soon a weight is taken: the nearest of those heavier first for a bold one, of those lighter for a light one; for a regular or a
    /// medium one, those up to medium, then the lighter ones, then the heavier.
    /// </summary>
    private static (int Side, int Distance) Distance(PdfFontWeight held, PdfFontWeight asked)
    {
        const int Medium = 500;
        var distance = Math.Abs(held - asked);

        if (asked >= 400 && asked <= Medium)
        {
            return (held >= asked && held <= Medium ? 0 : held < asked ? 1 : 2, distance);
        }

        return ((asked < 400 ? held <= asked : held >= asked) ? 0 : 1, distance);
    }
}
