using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>A resolution, in points per inch: how many dots of a device, or pixels of an image, an inch of paper holds. Above 0, and a million at most.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfResolution)300</c>, which refuses what <see cref="Create"/> does.
/// What takes one may ask for a narrower range, and says so (<see cref="PdfImagePageOptions.FallbackResolution"/>).
/// </remarks>
[ValueObject<double>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A resolution in points per inch: above 0, and a million at most.")]
public readonly partial struct PdfResolution : IValueObjectMaximum<double>, IValueObjectValidator<double>
{
    /// <summary>
    /// Gets the finest, a million points per inch: dots 25 nanometers wide, twenty times finer than the wavelength of green light, where an imagesetter
    /// writes some 5,000 and a drum scanner reads some 12,000.
    /// </summary>
    public static double Maximum => 1_000_000;

    /// <summary>Accepts a number above 0.</summary>
    /// <param name="value">The resolution.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in double value) =>
        value > 0 ? ValidationResult.Success : ValidationResult.OutOfRange("A resolution is a number of points per inch above 0, and a million at most.");
}
