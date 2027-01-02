namespace AdCodicem.Pdf.Html.Style;

/// <summary>Computes the values of a font (CSS Fonts 4, section 2; CSS Inline 3, section 5.1).</summary>
internal static class FontValues
{
    /// <summary>The size <c>medium</c> is, in CSS pixels, as in every browser.</summary>
    internal const double MediumSize = 16;

    /// <summary>What <c>larger</c> multiplies by, and <c>smaller</c> divides by.</summary>
    private const double Step = 1.2;

    /// <summary>What the size of code is to that of the text around it.</summary>
    internal const double CodeScale = 13d / 16;

    /// <summary>Gives whether a family is that of code: <c>monospace</c> with no other, which authors name twice to keep the size.</summary>
    /// <param name="family">The value of <c>font-family</c>.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsCode(StyleValue family) => family is KeywordValue { Keyword: Keyword.Monospace };

    /// <summary>Gives where a size comes from.</summary>
    /// <param name="value">The value of <c>font-size</c>, before it is computed.</param>
    /// <param name="parent">Where the parent's comes from.</param>
    /// <returns>Where: a share of the parent's comes from a length where that does, and any other relative length is one.</returns>
    internal static FontSizeOrigin OriginOf(StyleValue value, FontSizeOrigin parent) => value switch
    {
        KeywordValue { Keyword: not (Keyword.Larger or Keyword.Smaller) and var size } => new KeywordOrigin(size),
        KeywordValue or PercentageValue or RelativeLengthValue { Unit: LengthUnit.Em or LengthUnit.Ex or LengthUnit.Ch or LengthUnit.Cap or LengthUnit.Ic } =>
            parent is LengthOrigin ? parent : ShareOrigin.Instance,
        _ => LengthOrigin.Instance,
    };

    /// <summary>Gives the size a keyword names.</summary>
    /// <param name="size">The keyword.</param>
    /// <returns>The size, in CSS pixels, as browsers have it.</returns>
    internal static double SizeOf(Keyword size) => size switch
    {
        Keyword.XxSmall => 9,
        Keyword.XSmall => 10,
        Keyword.Small => 13,
        Keyword.Large => 18,
        Keyword.XLarge => 24,
        Keyword.XxLarge => 32,
        Keyword.XxxLarge => 48,
        _ => MediumSize,
    };

    /// <summary>Gives the size a keyword names in the font of code, which is smaller.</summary>
    /// <param name="size">The keyword.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode, where three are others: no standard says it, Chromium has it so.</param>
    /// <returns>The size, in CSS pixels, as browsers have it.</returns>
    internal static double CodeSizeOf(Keyword size, bool isQuirky) => size switch
    {
        Keyword.XxSmall => 9,
        Keyword.XSmall => isQuirky ? 9 : 10,
        Keyword.Small => isQuirky ? 10 : 12,
        Keyword.Large => 16,
        Keyword.XLarge => 20,
        Keyword.XxLarge => 26,
        Keyword.XxxLarge => isQuirky ? 40 : 39,
        _ => MediumSize * CodeScale,
    };

    /// <summary>The largest size, in CSS pixels, which browsers stop at too: a line of a larger one would take thousands of pages.</summary>
    internal const double LargestSize = 10_000;

    /// <summary>Gives a size.</summary>
    /// <param name="value">The value of <c>font-size</c>.</param>
    /// <param name="lengths">What its units are worth, the font size being the parent's.</param>
    /// <returns>The size, a length.</returns>
    internal static StyleValue SizeOf(StyleValue value, LengthContext lengths) => value.Compute(lengths) switch
    {
        KeywordValue { Keyword: Keyword.Larger } => LengthValue.Of(lengths.FontSize * Step),
        KeywordValue { Keyword: Keyword.Smaller } => LengthValue.Of(lengths.FontSize / Step),
        KeywordValue { Keyword: var size } => LengthValue.Of(SizeOf(size)),
        PercentageValue share => LengthValue.Of(share.Percent * lengths.FontSize / 100),
        MathValue math => LengthValue.Of(math.PixelsOf(lengths.FontSize)),
        var length => length,
    };

    /// <summary>Gives a weight.</summary>
    /// <param name="value">The value of <c>font-weight</c>, whose units are resolved.</param>
    /// <param name="from">The parent's style; null where there is none.</param>
    /// <returns>The weight, a number.</returns>
    internal static StyleValue WeightOf(StyleValue value, ComputedStyle? from)
    {
        if (value is not KeywordValue { Keyword: var keyword })
        {
            return value;
        }

        var weight = from?.Font.FontWeight ?? 400;

        return new NumberValue(keyword switch
        {
            Keyword.Bold => 700,
            Keyword.Bolder => weight switch { < 350 => 400, < 550 => 700, < 900 => 900, _ => weight },
            Keyword.Lighter => weight switch { < 100 => weight, < 550 => 100, < 750 => 400, _ => 700 },
            _ => 400,
        });
    }

    /// <summary>Gives a width.</summary>
    /// <param name="value">The value of <c>font-width</c>, whose units are resolved.</param>
    /// <returns>The width, a number of hundredths of the normal one.</returns>
    internal static StyleValue WidthOf(StyleValue value) => value switch
    {
        KeywordValue { Keyword: var width } => new NumberValue(width switch
        {
            Keyword.UltraCondensed => 50,
            Keyword.ExtraCondensed => 62.5,
            Keyword.Condensed => 75,
            Keyword.SemiCondensed => 87.5,
            Keyword.SemiExpanded => 112.5,
            Keyword.Expanded => 125,
            Keyword.ExtraExpanded => 150,
            Keyword.UltraExpanded => 200,
            _ => 100,
        }),
        PercentageValue share => new NumberValue(share.Percent),
        _ => value,
    };

    /// <summary>Gives a line height.</summary>
    /// <param name="value">The value of <c>line-height</c>, whose units are resolved.</param>
    /// <param name="fontSize">The element's font size, which a share is of, in CSS pixels.</param>
    /// <returns>A length, a number of times the font size, or <c>normal</c>.</returns>
    internal static StyleValue LineHeightOf(StyleValue value, double fontSize) => value switch
    {
        PercentageValue share => LengthValue.Of(share.Percent * fontSize / 100),
        MathValue math => LengthValue.Of(math.PixelsOf(fontSize)),
        _ => value,
    };
}
