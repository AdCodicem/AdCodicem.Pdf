using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>What the units that depend on a font or on the page are worth for an element, while its style is computed.</summary>
/// <param name="measures">Gives the measures of fonts.</param>
/// <param name="steps">The steps that are left, which measuring a font takes.</param>
/// <param name="pageWidth">The width of the first page's area, in CSS pixels.</param>
/// <param name="pageHeight">Its height, in CSS pixels.</param>
internal sealed class LengthContext(IFontMeasures measures, CssSteps steps, double pageWidth, double pageHeight)
{
    private static readonly string[] Names = [.. Enum.GetNames<LengthUnit>().Select(name => name.ToLowerInvariant())];

    private FontRatios? _ratios;
    private FontRatios? _rootRatios;
    private double? _lineHeight;
    private double? _rootLineHeight;

    /// <summary>Gets or sets the style of the root element; null while it is the root's own that is computed.</summary>
    internal ComputedStyle? Root
    {
        get;
        set
        {
            if (field != value)
            {
                (field, _rootRatios, _rootLineHeight) = (value, null, null);
            }
        }
    }

    /// <summary>Gets or sets the font size of the element, its parent's while its own is computed.</summary>
    internal double FontSize { get; set; }

    /// <summary>Gets or sets the font whose line height is the element's, its parent's while its own is computed.</summary>
    internal StyleGroup? LineFont
    {
        get;
        set
        {
            if (field != value)
            {
                (field, _lineHeight) = (value, null);
            }
        }
    }

    /// <summary>Gets or sets the font of the element, its parent's while its own is computed.</summary>
    internal StyleGroup? Font
    {
        get;
        set
        {
            if (field != value)
            {
                (field, _ratios) = (value, null);
            }
        }
    }

    private FontRatios Ratios => _ratios ??= Font is null ? FontRatios.Assumed : measures.RatiosOf(new FontGroup(Font), steps);

    private FontRatios RootRatios => Root is null ? Ratios : _rootRatios ??= measures.RatiosOf(Root.Font, steps);

    /// <summary>Gives the name of a unit.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>Its name.</returns>
    internal static string NameOf(LengthUnit unit) => Names[(int)unit];

    /// <summary>Gives the line height of a font.</summary>
    /// <param name="font">The font, its line height computed.</param>
    /// <returns>The height, in CSS pixels.</returns>
    internal double LineHeightOf(FontGroup font) => font.LineHeight switch
    {
        LengthValue length => length.Pixels,
        NumberValue number => number.Number * font.FontSize,
        _ => measures.RatiosOf(font, steps).LineHeight * font.FontSize,
    };

    /// <summary>Gives what a unit is worth.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>Its length, in CSS pixels.</returns>
    internal double PixelsOf(LengthUnit unit) => unit switch
    {
        LengthUnit.Em => FontSize,
        LengthUnit.Rem => RootFontSize,
        LengthUnit.Ex => Ratios.XHeight * FontSize,
        LengthUnit.Rex => RootRatios.XHeight * RootFontSize,
        LengthUnit.Ch => Ratios.ZeroWidth * FontSize,
        LengthUnit.Rch => RootRatios.ZeroWidth * RootFontSize,
        LengthUnit.Cap => Ratios.CapHeight * FontSize,
        LengthUnit.Rcap => RootRatios.CapHeight * RootFontSize,
        LengthUnit.Ic => Ratios.IdeographWidth * FontSize,
        LengthUnit.Ric => RootRatios.IdeographWidth * RootFontSize,
        LengthUnit.Lh => LineHeight,
        LengthUnit.Rlh => Root is null ? LineHeight : _rootLineHeight ??= LineHeightOf(Root.Font),
        LengthUnit.Vw => pageWidth / 100,
        LengthUnit.Vh => pageHeight / 100,
        LengthUnit.Vmin => Math.Min(pageWidth, pageHeight) / 100,
        _ => Math.Max(pageWidth, pageHeight) / 100,
    };

    private double LineHeight => _lineHeight ??= LineFont is null ? 0 : LineHeightOf(new FontGroup(LineFont));

    private double RootFontSize => Root is null ? FontSize : Root.Font.FontSize;
}
