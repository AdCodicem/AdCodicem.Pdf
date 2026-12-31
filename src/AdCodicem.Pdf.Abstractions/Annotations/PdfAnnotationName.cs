using System.Globalization;
using System.Text.Unicode;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What an annotation is known by among those of its page, its <c>/NM</c> (ISO 32000-2, 12.5.2).</summary>
/// <remarks>It is not empty and holds no control character and no lone surrogate, which no text of a file writes; its case counts.</remarks>
[ValueObject<string>(ExplicitConversionFromValue = true, Description = "What an annotation is known by among those of its page.")]
public readonly partial struct PdfAnnotationName : IValueObjectValidator<string>
{
    /// <summary>Accepts a name of one character at least that holds no control character and no lone surrogate.</summary>
    /// <param name="value">The name.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        foreach (var character in value)
        {
            if (char.GetUnicodeCategory(character) == UnicodeCategory.Control)
            {
                return ValidationResult.InvalidFormat("An annotation's name holds no control character.");
            }
        }

        return Utf16.IsValid(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("An annotation's name holds no lone surrogate, which UTF-16 does not encode.");
    }
}
