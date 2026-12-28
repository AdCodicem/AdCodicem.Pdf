using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Fonts;

/// <summary>One of the 14 fonts every PDF reader has, by its PostScript name (ISO 32000-1, 9.6.2.2).</summary>
/// <remarks>
/// A document names such a font and does not embed it: its glyphs are the reader's, and PDF/A and PDF/UA forbid it. The twelve that
/// are not symbols draw the characters of Windows code page 1252, Western European text, and no other.
/// </remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Unicode = false, Description = "The PostScript name of one of the 14 standard PDF fonts, such as Helvetica-Bold.")]
public readonly partial struct PdfStandardFont : IValueObjectValidator<string>
{
    /// <summary>Helvetica, upright.</summary>
    [KnownValue]
    public static readonly PdfStandardFont Helvetica = Known("Helvetica");

    /// <summary>Helvetica, bold.</summary>
    [KnownValue]
    public static readonly PdfStandardFont HelveticaBold = Known("Helvetica-Bold");

    /// <summary>Helvetica, leaning.</summary>
    [KnownValue]
    public static readonly PdfStandardFont HelveticaOblique = Known("Helvetica-Oblique");

    /// <summary>Helvetica, bold and leaning.</summary>
    [KnownValue]
    public static readonly PdfStandardFont HelveticaBoldOblique = Known("Helvetica-BoldOblique");

    /// <summary>Times, upright.</summary>
    [KnownValue]
    public static readonly PdfStandardFont TimesRoman = Known("Times-Roman");

    /// <summary>Times, bold.</summary>
    [KnownValue]
    public static readonly PdfStandardFont TimesBold = Known("Times-Bold");

    /// <summary>Times, italic.</summary>
    [KnownValue]
    public static readonly PdfStandardFont TimesItalic = Known("Times-Italic");

    /// <summary>Times, bold and italic.</summary>
    [KnownValue]
    public static readonly PdfStandardFont TimesBoldItalic = Known("Times-BoldItalic");

    /// <summary>Courier, upright, whose glyphs all have one width.</summary>
    [KnownValue]
    public static readonly PdfStandardFont Courier = Known("Courier");

    /// <summary>Courier, bold.</summary>
    [KnownValue]
    public static readonly PdfStandardFont CourierBold = Known("Courier-Bold");

    /// <summary>Courier, leaning.</summary>
    [KnownValue]
    public static readonly PdfStandardFont CourierOblique = Known("Courier-Oblique");

    /// <summary>Courier, bold and leaning.</summary>
    [KnownValue]
    public static readonly PdfStandardFont CourierBoldOblique = Known("Courier-BoldOblique");

    /// <summary>Symbol: Greek letters and mathematical signs.</summary>
    [KnownValue]
    public static readonly PdfStandardFont Symbol = Known("Symbol");

    /// <summary>ZapfDingbats: ornaments, check marks and arrows.</summary>
    [KnownValue]
    public static readonly PdfStandardFont ZapfDingbats = Known("ZapfDingbats");

    /// <summary>Accepts the name of one of the 14 fonts, written as PDF writes it.</summary>
    /// <param name="value">The name.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        value is "Helvetica"
            or "Helvetica-Bold"
            or "Helvetica-Oblique"
            or "Helvetica-BoldOblique"
            or "Times-Roman"
            or "Times-Bold"
            or "Times-Italic"
            or "Times-BoldItalic"
            or "Courier"
            or "Courier-Bold"
            or "Courier-Oblique"
            or "Courier-BoldOblique"
            or "Symbol"
            or "ZapfDingbats"
                ? ValidationResult.Success
                : ValidationResult.InvalidFormat("The name is not one of the 14 standard fonts'.");
}
