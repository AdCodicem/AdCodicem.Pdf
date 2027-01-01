using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Takes the measures of fonts from those an application registered. One for a document, which keeps what it has measured.</summary>
/// <param name="fonts">The fonts.</param>
internal sealed class RegisteredFontMeasures(IPdfFontRegistry fonts) : IFontMeasures
{
    /// <summary>The size a character is measured at, in points: the larger, the less of a width is lost when it is rounded.</summary>
    private const double Size = 1000;

    /// <summary>How many fonts are kept at most, each with all the families it asks for: more than a document has, unless each element has its own.</summary>
    internal const int MostKept = 1024;

    /// <summary>How many families are asked for at most, the first of the list: more than any stylesheet names, for the list is read again for each font.</summary>
    internal const int MostFamilies = 64;

    /// <summary>What measuring a font costs, in steps, for each of the families asked for.</summary>
    private const int Measured = 32;

    /// <summary>How long the name of a family may be to be asked for: more than any font's.</summary>
    private const int LongestName = 256;

    private readonly Dictionary<AskedFont, FontRatios> _ratios = [];

    /// <inheritdoc/>
    public FontRatios RatiosOf(FontGroup font, CssSteps steps)
    {
        // By the families as the style has them: they may be many, and their names long.
        var asked = new AskedFont(font.FontFamily, WeightOf(font), WidthOf(font), SlopeOf(font));

        if (!_ratios.TryGetValue(asked, out var ratios))
        {
            // A document may have a font for each element.
            if (!steps.TrySpendOwn((long)Measured * (1 + Math.Min(font.FontFamily.Weight, MostFamilies)) * CssSteps.Step))
            {
                return FontRatios.Assumed;
            }

            if (_ratios.Count == MostKept)
            {
                _ratios.Clear();
            }

            _ratios.Add(asked, ratios = Measure(ToTextFont(font)));
        }

        return ratios;
    }

    /// <summary>Gives the font to ask the registry for.</summary>
    /// <param name="font">What the style says of it.</param>
    /// <returns>The font, of <see cref="MostFamilies"/> at most.</returns>
    internal static PdfFamilyTextFont ToTextFont(FontGroup font)
    {
        ReadOnlySpan<StyleValue> names = font.FontFamily is ListValue { Separator: ListSeparator.Comma } list ? list.Items : [font.FontFamily];
        List<PdfFontFamily> families = [];

        foreach (var name in names[..Math.Min(names.Length, MostFamilies)])
        {
            if (FamilyOf(name) is { } family)
            {
                families.Add(family);
            }
        }

        if (families.Count == 0)
        {
            families.Add(PdfFontFamily.Serif);
        }

        return new PdfFamilyTextFont([.. families])
        {
            Weight = WeightOf(font),
            Width = WidthOf(font),
            Slope = SlopeOf(font),
        };
    }

    private static PdfFontWeight WeightOf(FontGroup font) => (PdfFontWeight)(int)Math.Round(font.FontWeight);

    /// <summary>None is of no width: the narrowest one is asked for.</summary>
    private static PdfFontWidth WidthOf(FontGroup font) => font.FontWidth > 0 ? (PdfFontWidth)font.FontWidth : PdfFontWidth.UltraCondensed;

    private static PdfFontSlope SlopeOf(FontGroup font) => font.FontStyle switch
    {
        KeywordValue { Keyword: Keyword.Italic } => PdfFontSlope.Italic,
        KeywordValue { Keyword: Keyword.Oblique } => PdfFontSlope.Oblique,
        KeywordValue => PdfFontSlope.Upright,
        ListValue { Items: [_, AngleValue { Degrees: 0 }] } => PdfFontSlope.Upright,
        _ => PdfFontSlope.Oblique,
    };

    /// <summary>Gives the family a name is, null for one no font can have, or a generic one nothing registered stands for.</summary>
    private static PdfFontFamily? FamilyOf(StyleValue name) => name switch
    {
        KeywordValue { Keyword: Keyword.Serif or Keyword.UiSerif } => PdfFontFamily.Serif,
        KeywordValue { Keyword: Keyword.SansSerif or Keyword.SystemUi or Keyword.UiSansSerif or Keyword.UiRounded } => PdfFontFamily.SansSerif,
        KeywordValue { Keyword: Keyword.Monospace or Keyword.UiMonospace } => PdfFontFamily.Monospace,
        // The generic ones are keywords: what has the name of one otherwise was between quotes, and is a font of that name, which the registry cannot tell from
        // the generic family. It is taken for one that is not there.
        IdentValue { Name: { Length: <= LongestName } text } when PdfFontFamily.TryCreate(text, out var family) && !IsGeneric(family) => family,

        StringValue { Text: var text } when PdfFontFamily.TryCreate(text, out var family) && !IsGeneric(family) => family,
        _ => null,
    };

    private static bool IsGeneric(PdfFontFamily family) => family == PdfFontFamily.Serif || family == PdfFontFamily.SansSerif || family == PdfFontFamily.Monospace;

    private FontRatios Measure(PdfFamilyTextFont font)
    {
        // The first font that has a space is the one units are of (CSS Fonts 4, section 5.3).
        var face = fonts.Resolve(" ", font)[0].Face;
        double unitsPerEm = face.UnitsPerEm;
        var style = new PdfTextStyle { Font = font, Size = (PdfLength)Size };

        return new FontRatios(
            Positive(face.XHeight / unitsPerEm, FontRatios.Assumed.XHeight),
            WidthOf("0", FontRatios.Assumed.ZeroWidth),
            Positive(face.CapHeight / unitsPerEm, Positive(face.Ascender / unitsPerEm, FontRatios.Assumed.CapHeight)),
            WidthOf("\u6C34", FontRatios.Assumed.IdeographWidth),
            Positive((face.Ascender - face.Descender + face.LineGap) / unitsPerEm, FontRatios.Assumed.LineHeight));

        double WidthOf(string character, double assumed) =>
            fonts.Resolve(character, font)[0].IsMissing ? assumed : Positive(fonts.Measure(character, style) / Size, assumed);
    }

    private static double Positive(double? measure, double assumed) => measure is > 0 and < double.PositiveInfinity ? measure.Value : assumed;

    /// <summary>What a font is asked for by, its families as a style has them.</summary>
    private readonly record struct AskedFont(StyleValue Family, PdfFontWeight Weight, PdfFontWidth Width, PdfFontSlope Slope)
    {
        /// <inheritdoc/>
        public bool Equals(AskedFont other) => Weight == other.Weight && Width == other.Width && Slope == other.Slope && StyleValue.AreEqual(Family, other.Family);

        /// <inheritdoc/>
        public override int GetHashCode() => HashCode.Combine(Family, Weight, Width, Slope);
    }
}
