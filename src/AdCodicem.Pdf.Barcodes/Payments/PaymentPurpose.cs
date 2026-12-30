using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Why a payment is made, by a code of ISO 20022's external list, such as <c>GDDS</c> for goods or <c>SALA</c> for a salary.</summary>
/// <remarks>
/// Written <c>(PaymentPurpose)"GDDS"</c>: 1 to 4 letters or digits, the letters in upper case. It is checked for its form, not looked up in the list, which
/// changes every quarter.
/// </remarks>
[ValueObject<string>(
    MaxLength = 4,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "The purpose of a payment, a code of ISO 20022's external list such as GDDS.")]
public readonly partial struct PaymentPurpose : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>Leaves out the spaces, and writes the letters in upper case.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>The code.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts letters and digits.</summary>
    /// <param name="value">The code, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        PaymentCharacters.AreLettersOrDigits(value) ? ValidationResult.Success : ValidationResult.InvalidFormat("A purpose has 1 to 4 letters or digits, such as GDDS.");
}
