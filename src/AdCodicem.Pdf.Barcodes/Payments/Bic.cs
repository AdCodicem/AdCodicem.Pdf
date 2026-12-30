using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A Business Identifier Code (ISO 9362), which names a bank, such as <c>BHBLDEHHXXX</c>.</summary>
/// <remarks>
/// Written <c>(Bic)"BHBLDEHH"</c>: four letters or digits, the two letters of a country, two letters or digits, then three more for a branch, or none.
/// The spaces around or within it are no part of it, and its letters are in upper case.
/// </remarks>
[ValueObject<string>(
    MinLength = 8,
    MaxLength = 11,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "A Business Identifier Code (ISO 9362), of 8 or 11 characters.")]
public readonly partial struct Bic : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>Leaves out the spaces, and writes the letters in upper case.</summary>
    /// <param name="value">The BIC as written.</param>
    /// <returns>The BIC.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts 8 or 11 letters and digits, the fifth and the sixth letters.</summary>
    /// <param name="value">The BIC, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        value.Length is 8 or 11 && PaymentCharacters.AreLettersOrDigits(value) && char.IsAsciiLetter(value[4]) && char.IsAsciiLetter(value[5])
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("A BIC has 8 or 11 letters and digits, the fifth and the sixth being the letters of a country, such as BHBLDEHH.");
}
