using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Content;

/// <summary>A language, by its IETF BCP 47 tag, such as <c>en</c> or <c>fr-FR</c>, which a screen reader reads a text aloud in.</summary>
/// <remarks>
/// Written <c>(PdfLanguage)"fr-FR"</c>. Two languages are equal whatever the case they are written in, as BCP 47 has it; the case is
/// written as it was given. The tag is checked for its form, groups of one to eight ASCII letters and digits separated by hyphens, not for the
/// language it names.
/// </remarks>
[ValueObject<string>(
    Comparison = StringComparison.OrdinalIgnoreCase,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "The IETF BCP 47 tag of a language, such as en or fr-FR.")]
public readonly partial struct PdfLanguage : IValueObjectValidator<string>
{
    /// <summary>Accepts groups of one to eight ASCII letters and digits, separated by hyphens.</summary>
    /// <param name="value">The tag.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        var length = 0;

        foreach (var character in value)
        {
            length = char.IsAsciiLetterOrDigit(character) ? length + 1 : character == '-' && length > 0 ? 0 : int.MaxValue;

            if (length > 8)
            {
                break;
            }
        }

        return length is > 0 and <= 8 ? ValidationResult.Success : ValidationResult.InvalidFormat("A language is a BCP 47 tag, such as en or fr-FR.");
    }
}
