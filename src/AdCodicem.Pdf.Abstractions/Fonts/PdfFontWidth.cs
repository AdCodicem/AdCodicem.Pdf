using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Fonts;

/// <summary>How wide a face is, as a percentage of its family's normal width: 100 is normal, less is condensed, more expanded.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfFontWidth)90</c>, which refuses a
/// number that is no finite percentage above 0 as <see cref="Create"/> does.
/// </remarks>
[ValueObject<double>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A font's width, as a percentage of its family's normal width.")]
public readonly partial struct PdfFontWidth : IValueObjectValidator<double>
{
    /// <summary>50 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth UltraCondensed = Known(50);

    /// <summary>62.5 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth ExtraCondensed = Known(62.5);

    /// <summary>75 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth Condensed = Known(75);

    /// <summary>87.5 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth SemiCondensed = Known(87.5);

    /// <summary>100 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth Normal = Known(100);

    /// <summary>112.5 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth SemiExpanded = Known(112.5);

    /// <summary>125 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth Expanded = Known(125);

    /// <summary>150 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth ExtraExpanded = Known(150);

    /// <summary>200 %.</summary>
    [KnownValue]
    public static readonly PdfFontWidth UltraExpanded = Known(200);

    /// <summary>Accepts a finite percentage above 0.</summary>
    /// <param name="value">The percentage.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in double value) =>
        double.IsFinite(value) && value > 0
            ? ValidationResult.Success
            : ValidationResult.OutOfRange("A font's width is a percentage above 0.");
}
