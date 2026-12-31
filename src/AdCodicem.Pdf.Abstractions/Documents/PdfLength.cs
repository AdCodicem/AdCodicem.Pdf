using AdCodicem.Pdf.IO;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>How long, wide or high something drawn is, in points of 1/72 inch: above 0 once written with four decimals, and a billion at most.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfLength)1.5</c>, which refuses what <see cref="Create"/> does.
/// </remarks>
[ValueObject<double>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A length in points of 1/72 inch: above 0, and a billion at most.")]
public readonly partial struct PdfLength : IValueObjectValidator<double>
{
    /// <summary>
    /// The longest, some 350 km, which is also the farthest an annotation is placed: past it, a double and the single many viewers hold a coordinate in lose
    /// what is drawn beside it.
    /// </summary>
    internal const double Longest = 1e9;

    /// <summary>Gives this length back, which <c>default</c>, made without <see cref="Create"/>, is not.</summary>
    /// <exception cref="ArgumentException">It is <c>default</c>.</exception>
    internal PdfLength Made(string name) => Value > 0 ? this : throw new ArgumentException("A length is made from a number above 0: the default one has none.", name);

    /// <summary>Accepts a number a line or a drawing of that length is written with.</summary>
    /// <param name="value">The length.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in double value) =>
        value <= Longest && !ContentNumber.IsWrittenZero(value)
            ? ValidationResult.Success
            : ValidationResult.OutOfRange("A length is above 0 as it is written, with four decimals, and a billion points at most.");
}
