using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>How large a viewer shows a page: a finite number above 0, 1 for 100 %.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfMagnification)1.5</c>, which refuses what
/// <see cref="Create"/> does. A place that keeps the viewer's own magnification gives none, where a file writes 0.
/// </remarks>
[ValueObject<double>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "How large a viewer shows a page: a number above 0, 1 for 100 %.")]
public readonly partial struct PdfMagnification : IValueObjectValidator<double>
{
    /// <summary>Accepts a finite number above 0.</summary>
    /// <param name="value">The magnification.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in double value) =>
        double.IsFinite(value) && value > 0 ? ValidationResult.Success : ValidationResult.OutOfRange("A magnification is a finite number above 0, 1 for 100 %.");
}
