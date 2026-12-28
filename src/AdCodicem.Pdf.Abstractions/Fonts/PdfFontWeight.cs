using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Fonts;

/// <summary>How heavy a face is, from 1 to 1,000, on the scale CSS and OpenType share: 400 is regular, 700 bold.</summary>
/// <remarks>
/// It converts to <see cref="int"/> where one is expected, and from one with a cast, <c>(PdfFontWeight)450</c>, which refuses a
/// number out of range as <see cref="Create"/> does.
/// </remarks>
[ValueObject<int>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A font's weight, from 1 to 1000: 400 is regular, 700 bold.")]
public readonly partial struct PdfFontWeight : IValueObjectMinimum<int>, IValueObjectMaximum<int>
{
    /// <summary>100.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Thin = Known(100);

    /// <summary>200.</summary>
    [KnownValue]
    public static readonly PdfFontWeight ExtraLight = Known(200);

    /// <summary>300.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Light = Known(300);

    /// <summary>400, what CSS names <c>normal</c>.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Regular = Known(400);

    /// <summary>500.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Medium = Known(500);

    /// <summary>600.</summary>
    [KnownValue]
    public static readonly PdfFontWeight SemiBold = Known(600);

    /// <summary>700, what CSS names <c>bold</c>.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Bold = Known(700);

    /// <summary>800.</summary>
    [KnownValue]
    public static readonly PdfFontWeight ExtraBold = Known(800);

    /// <summary>900.</summary>
    [KnownValue]
    public static readonly PdfFontWeight Black = Known(900);

    /// <summary>Gets the lightest weight, 1.</summary>
    public static int Minimum => 1;

    /// <summary>Gets the heaviest weight, 1,000.</summary>
    public static int Maximum => 1000;
}
