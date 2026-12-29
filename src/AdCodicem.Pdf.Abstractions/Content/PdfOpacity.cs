using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Content;

/// <summary>How much of what is behind a drawing it hides, from 0, invisible, to 1, opaque.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(PdfOpacity)0.3</c>, which refuses a
/// number outside 0 to 1 as <see cref="Create"/> does. PDF/A-1 forbids any other than <see cref="Opaque"/>.
/// </remarks>
[ValueObject<double>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "An opacity, from 0, invisible, to 1, opaque.")]
public readonly partial struct PdfOpacity : IValueObjectMinimum<double>, IValueObjectMaximum<double>
{
    /// <summary>1: nothing behind shows through.</summary>
    [KnownValue]
    public static readonly PdfOpacity Opaque = Known(1);

    /// <summary>Gets the lowest opacity, 0: invisible.</summary>
    public static double Minimum => 0;

    /// <summary>Gets the highest opacity, 1: opaque.</summary>
    public static double Maximum => 1;
}
