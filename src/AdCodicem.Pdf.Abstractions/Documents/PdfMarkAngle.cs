using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>How far a mark is turned, in degrees counterclockwise as the reader sees the page: 0 or more, less than 360.</summary>
/// <remarks>
/// <see cref="Create"/> takes any finite number of degrees and brings it into 0 to 360, so that -45 is 315. It converts to
/// <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfMarkAngle)45</c>. The default is <see cref="None"/>.
/// A page's own rotation is a <see cref="PdfPageRotation"/>, which counts clockwise.
/// </remarks>
[ValueObject<double>(
    AllowDefault = true,
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "How far a mark is turned, in degrees counterclockwise: 0 or more, less than 360.")]
public readonly partial struct PdfMarkAngle : IValueObjectNormalizer<double>, IValueObjectValidator<double>
{
    /// <summary>Upright: not turned.</summary>
    [KnownValue]
    public static readonly PdfMarkAngle None = Known(0);

    /// <summary>Brings a number of degrees into 0, included, to 360, excluded: the same turn.</summary>
    /// <param name="value">The degrees, counterclockwise, negative clockwise.</param>
    /// <returns>The degrees modulo 360, never negative; no number where <paramref name="value"/> is not finite.</returns>
    public static double NormalizeValue(double value)
    {
        var degrees = value % 360;

        if (degrees < 0)
        {
            degrees += 360;
        }

        // The sum of 360 and a negative number too small to change it is 360, and a negative zero is written -0.
        return degrees is 360 or 0 ? 0 : degrees;
    }

    /// <summary>Accepts a finite number of degrees.</summary>
    /// <param name="value">The degrees, once normalized.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in double value) =>
        double.IsFinite(value) ? ValidationResult.Success : ValidationResult.OutOfRange("A mark's angle is a finite number of degrees.");
}
