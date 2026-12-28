using System.Globalization;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The name of a font family, such as <c>Inter</c>, or one of CSS's generic families.</summary>
/// <remarks>
/// Written <c>(PdfFontFamily)"Inter"</c>. Two families are equal whatever the case they are written in, as in CSS. A family is not
/// blank and holds no control character; the white space around it is no part of it.
/// </remarks>
[ValueObject<string>(
    Comparison = StringComparison.OrdinalIgnoreCase,
    ExplicitConversionFromValue = true,
    Description = "The name of a font family, such as Inter, or a generic family: serif, sans-serif or monospace.")]
public readonly partial struct PdfFontFamily : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>The generic family of faces with serifs.</summary>
    [KnownValue]
    public static readonly PdfFontFamily Serif = Known("serif");

    /// <summary>The generic family of faces without serifs.</summary>
    [KnownValue]
    public static readonly PdfFontFamily SansSerif = Known("sans-serif");

    /// <summary>The generic family of faces whose glyphs all have one width.</summary>
    [KnownValue]
    public static readonly PdfFontFamily Monospace = Known("monospace");

    /// <summary>Leaves out the white space around the name.</summary>
    /// <param name="value">The name as written.</param>
    /// <returns>The name.</returns>
    public static string NormalizeValue(string value) => value.Trim();

    /// <summary>Accepts a name that holds no control character.</summary>
    /// <param name="value">The name, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        foreach (var character in value)
        {
            if (char.GetUnicodeCategory(character) == UnicodeCategory.Control)
            {
                return ValidationResult.InvalidFormat("A font family's name holds no control character.");
            }
        }

        return ValidationResult.Success;
    }
}
