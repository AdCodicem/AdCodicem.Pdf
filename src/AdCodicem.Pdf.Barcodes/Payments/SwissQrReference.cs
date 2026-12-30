using System.Globalization;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A QR reference, by which who is paid in Switzerland finds the invoice a payment is for, such as <c>210000000003139471430009017</c>.</summary>
/// <remarks>
/// Written <c>(SwissQrReference)"21 00000 00003 13947 14300 09017"</c>: 26 digits, not all of them zero, then their check digit. The spaces it is printed with
/// are no part of it; its leading zeros are.
/// </remarks>
[ValueObject<string>(
    MinLength = 27,
    MaxLength = 27,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "A QR reference of the Swiss QR-bill, without spaces.")]
public readonly partial struct SwissQrReference : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    // What the carry becomes with a digit, in the modulo 10 recursive: the place of their sum.
    private const string Carries = "0946827135";

    /// <summary>Makes the reference of 26 digits that lack their check digit, which is computed.</summary>
    /// <remarks>Nothing tells whether such digits are right: with one mistyped, they give the reference of another invoice.</remarks>
    /// <param name="digits">The first 26 digits, their spaces left out. A shorter number is not padded: its zeros are the caller's to add, on the left.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, a whole reference included, have anything else than 0 to 9, or are all zero.</exception>
    public static SwissQrReference Complete(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        var first = NormalizeValue(digits);

        return first.Length == 26 && AreDigits(first)
            ? Create(string.Create(CultureInfo.InvariantCulture, $"{first}{CheckDigit(first)}"))
            : throw new ArgumentException("A QR reference is completed from its first 26 digits, not all of them zero, without the check digit.", nameof(digits));
    }

    /// <summary>Leaves out the spaces.</summary>
    /// <param name="value">The reference as written.</param>
    /// <returns>The reference.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts 27 digits, not all zero, the last of which checks the others by the modulo 10 recursive.</summary>
    /// <param name="value">The reference, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value)
    {
        if (!AreDigits(value))
        {
            return ValidationResult.InvalidFormat("A QR reference has digits alone, and not zeros only.");
        }

        return CheckDigit(value.AsSpan(0, value.Length - 1)) == value[^1] - '0'
            ? ValidationResult.Success
            : ValidationResult.InvalidFormat("The check digit of the QR reference, its last one, is wrong: one of its digits is not as it should be.");
    }

    /// <summary>Tells whether there are digits alone, one of them not zero.</summary>
    private static bool AreDigits(ReadOnlySpan<char> value) => !value.ContainsAnyExceptInRange('0', '9') && value.ContainsAnyExcept('0');

    private static int CheckDigit(ReadOnlySpan<char> digits)
    {
        var carry = 0;

        foreach (var digit in digits)
        {
            carry = Carries[(carry + digit - '0') % 10] - '0';
        }

        return (10 - carry) % 10;
    }
}
