namespace AdCodicem.Pdf.Html.Style;

/// <summary>Computes the values of a font (CSS Fonts 4, section 2; CSS Inline 3, section 5.1).</summary>
internal static class FontValues
{
    /// <summary>The size <c>medium</c> is, in CSS pixels, as in every browser.</summary>
    internal const double MediumSize = 16;

    /// <summary>What <c>larger</c> multiplies by, and <c>smaller</c> divides by.</summary>
    private const double Step = 1.2;

    /// <summary>Gives a size.</summary>
    /// <param name="value">The value of <c>font-size</c>.</param>
    /// <param name="lengths">What its units are worth, the font size being the parent's.</param>
    /// <returns>The size, a length.</returns>
    internal static StyleValue SizeOf(StyleValue value, LengthContext lengths) => value.Compute(lengths) switch
    {
        KeywordValue { Keyword: var size } => LengthValue.Of(size switch
        {
            Keyword.XxSmall => 9,
            Keyword.XSmall => 10,
            Keyword.Small => 13,
            Keyword.Large => 18,
            Keyword.XLarge => 24,
            Keyword.XxLarge => 32,
            Keyword.XxxLarge => 48,
            Keyword.Larger => lengths.FontSize * Step,
            Keyword.Smaller => lengths.FontSize / Step,
            _ => MediumSize,
        }),
        PercentageValue share => LengthValue.Of(share.Percent * lengths.FontSize / 100),
        MathValue math => LengthValue.Of(math.PixelsOf(lengths.FontSize)),
        var length => length,
    };

    /// <summary>Gives a weight.</summary>
    /// <param name="value">The value of <c>font-weight</c>.</param>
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
    /// <param name="value">The value of <c>font-width</c>.</param>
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
