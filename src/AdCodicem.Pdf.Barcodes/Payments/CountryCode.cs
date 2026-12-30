using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A country, by the two letters ISO 3166-1 gives it, such as <c>CH</c>.</summary>
/// <remarks>
/// Written <c>(CountryCode)"FR"</c>, its letters in upper case whatever they were written in. It is checked for its form, not looked up in the standard's list,
/// which changes.
/// </remarks>
[ValueObject<string>(
    MinLength = 2,
    MaxLength = 2,
    ExplicitConversionFromValue = true,
    Unicode = false,
    Description = "A country, by its two letters of ISO 3166-1.")]
public readonly partial struct CountryCode : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>Switzerland, <c>CH</c>.</summary>
    [KnownValue]
    public static readonly CountryCode Switzerland = Known("CH");

    /// <summary>Liechtenstein, <c>LI</c>.</summary>
    [KnownValue]
    public static readonly CountryCode Liechtenstein = Known("LI");

    /// <summary>Leaves out the spaces, and writes the letters in upper case.</summary>
    /// <param name="value">The code as written.</param>
    /// <returns>The code.</returns>
    public static string NormalizeValue(string value) => PaymentCharacters.Compact(value);

    /// <summary>Accepts two letters.</summary>
    /// <param name="value">The code, once normalized.</param>
    /// <returns>Success, or an invalid-format failure.</returns>
    public static ValidationResult ValidateValue(in string value) =>
        value.AsSpan().ContainsAnyExceptInRange('A', 'Z') ? ValidationResult.InvalidFormat("A country is two letters, such as CH.") : ValidationResult.Success;
}
