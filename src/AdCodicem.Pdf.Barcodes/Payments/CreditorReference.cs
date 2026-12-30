using System.Globalization;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A creditor reference (ISO 11649), by which who is paid finds the invoice a payment is for, such as <c>RF18539007547034</c>.</summary>
/// <remarks>
/// Written <c>(CreditorReference)"RF18 5390 0754 7034"</c>: <c>RF</c>, two check digits, then 1 to 21 letters or digits. The spaces it is printed with are no
/// part of it, and its letters are in upper case.
/// </remarks>
[ValueObject<string>(
    MinLength = 5,
    MaxLength = 25,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "A creditor reference (ISO 11649), without spaces.")]
public readonly partial struct CreditorReference : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>Makes the reference of a number that lacks its check digits, an invoice's most often: <c>RF</c>, the check digits, computed, and the number.</summary>
    /// <remarks>Nothing tells whether such a number is right: mistyped, it gives the reference of another invoice.</remarks>
    /// <param name="number">The number, of 1 to 21 letters or digits, its spaces left out and its letters put in upper case.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="number"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="number"/> is empty, longer, or has anything else, a hyphen or a slash included; or it is a whole reference already, its check
    /// digits right.
    /// </exception>
    public static CreditorReference Complete(string number)
    {
        ArgumentNullException.ThrowIfNull(number);
        var characters = NormalizeValue(number);

        if (characters.Length is 0 or > 21 || !PaymentCharacters.AreLettersOrDigits(characters))
        {
            throw new ArgumentException("A creditor reference is completed from a number of 1 to 21 letters or digits, without RF and its check digits.", nameof(number));
        }

        if (TryCreate(characters, out _))
        {
            throw new ArgumentException("The number is a whole creditor reference already, RF and its check digits included.", nameof(number));
        }

        return Create(string.Create(CultureInfo.InvariantCulture, $"RF{PaymentCharacters.CheckDigits("RF00" + characters):00}{characters}"));
    }

    /// <summary>Leaves out the spaces, and writes the letters in upper case.</summary>
    /// <param name="value">The reference as written.</param>
    /// <returns>The reference.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts <c>RF</c> and letters and digits, whose check digits are right.</summary>
    /// <param name="value">The reference, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        if (!value.StartsWith("RF", StringComparison.Ordinal) || !PaymentCharacters.AreLettersOrDigits(value))
        {
            return ValidationResult.InvalidFormat("A creditor reference starts with RF, and has letters and digits alone.");
        }

        return PaymentCharacters.HasCheckDigits(value)
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("The check digits of the creditor reference, its third and fourth characters, are wrong: one of its characters is not as it should be.");
    }
}
