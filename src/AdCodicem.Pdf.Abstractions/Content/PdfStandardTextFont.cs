using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>One of the 14 fonts every reader has, never embedded: a case of <see cref="PdfTextFont"/>.</summary>
/// <remarks>Its weight and its slope are the font's own, which its name says.</remarks>
public sealed record PdfStandardTextFont : PdfTextFont
{
    /// <summary>The four faces of each family, the bold ones odd and the leaning ones last: the two fonts of symbols have one each.</summary>
    private static readonly PdfStandardFont[] Faces =
    [
        PdfStandardFont.Helvetica, PdfStandardFont.HelveticaBold, PdfStandardFont.HelveticaOblique, PdfStandardFont.HelveticaBoldOblique,
        PdfStandardFont.TimesRoman, PdfStandardFont.TimesBold, PdfStandardFont.TimesItalic, PdfStandardFont.TimesBoldItalic,
        PdfStandardFont.Courier, PdfStandardFont.CourierBold, PdfStandardFont.CourierOblique, PdfStandardFont.CourierBoldOblique,
    ];

    private const int Bold = 1;
    private const int Leaning = 2;

    /// <summary>Names the font.</summary>
    /// <param name="font">The font.</param>
    /// <exception cref="ArgumentException"><paramref name="font"/> is the default value.</exception>
    public PdfStandardTextFont(PdfStandardFont font)
    {
        if (font.Value.Length == 0)
        {
            throw new ArgumentException("The font is the default value, which names none of the 14.", nameof(font));
        }

        Font = font;
    }

    /// <summary>Gets the font.</summary>
    public PdfStandardFont Font { get; }

    /// <summary>Gives the font of the same family that has <paramref name="weight"/>.</summary>
    /// <exception cref="ArgumentException">The weight is the default value.</exception>
    /// <exception cref="InvalidOperationException">The family has no font of that weight.</exception>
    internal PdfStandardTextFont OfWeight(PdfFontWeight weight)
    {
        if (weight.Value == 0)
        {
            throw new ArgumentException("The value is the default one, which is no weight.", nameof(weight));
        }

        return weight == PdfFontWeight.Regular ? Face(Bold, false)
            : weight == PdfFontWeight.Bold ? Face(Bold, true)
            : !Faces.Contains(Font) ? throw RefuseFace()
            : throw new InvalidOperationException($"The standard font {Font} is regular or bold, and has no weight {weight}: InFamily names a registered font that may have it.");
    }

    /// <summary>Gives the font of the same family that leans, or stands upright: an italic and an oblique are one, the one it has.</summary>
    /// <exception cref="InvalidOperationException">The family has no font that leans.</exception>
    internal PdfStandardTextFont OfSlope(PdfFontSlope slope) => Face(Leaning, slope != PdfFontSlope.Upright);

    /// <summary>Gives this font, where <paramref name="width"/> is the one a standard font has.</summary>
    /// <exception cref="ArgumentException">The width is the default value.</exception>
    /// <exception cref="InvalidOperationException">It is another.</exception>
    internal PdfStandardTextFont OfWidth(PdfFontWidth width) =>
        width == PdfFontWidth.Normal ? this
            : width.Value == 0 ? throw new ArgumentException("The value is the default one, which is no width.", nameof(width))
            : throw new InvalidOperationException($"The standard font {Font} has the normal width alone: InFamily names a registered font that may have another, and ScaleHorizontallyTo draws the letters narrower or wider.");

    /// <summary>Gives the refusal of a word on imitated styles, of which a standard font has none.</summary>
    internal InvalidOperationException RefuseSynthesis() =>
        new($"The standard font {Font} is drawn as it is, none of its styles imitated: whether one may be is said of a registered font, after InFamily.");

    private InvalidOperationException RefuseFace() =>
        new($"The standard font {Font} has one face, neither bold nor leaning: InFamily names a registered font that may have another.");

    private PdfStandardTextFont Face(int trait, bool has)
    {
        var index = Array.IndexOf(Faces, Font);

        if (index < 0)
        {
            return has
                ? throw RefuseFace()
                : this;
        }

        return new PdfStandardTextFont(Faces[has ? index | trait : index & ~trait]);
    }

    /// <summary>Gives the font's name.</summary>
    /// <returns>The name.</returns>
    public override string ToString() => Font.ToString();
}
