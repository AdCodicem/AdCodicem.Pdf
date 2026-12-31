using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The part of a module the bars of a code are narrowed by, half on each side, to make up for the ink a printer spreads: from 0 to 0.5.</summary>
/// <remarks>
/// It converts to <see cref="double"/> where one is expected, and from one with a cast, <c>(BarcodeNarrowing)0.1</c>, which refuses a number out of range
/// as <see cref="Create"/> does. The default is <see cref="None"/>.
/// </remarks>
[ValueObject<double>(
    AllowDefault = true,
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "The part of a module the bars of a code are narrowed by, from 0 to 0.5.")]
public readonly partial struct BarcodeNarrowing : IValueObjectMinimum<double>, IValueObjectMaximum<double>
{
    /// <summary>0: the bars are as wide as their modules.</summary>
    [KnownValue]
    public static readonly BarcodeNarrowing None = Known(0);

    /// <summary>Gets the least, 0: nothing is narrowed.</summary>
    public static double Minimum => 0;

    /// <summary>Gets the most, 0.5: half a module is left of the narrowest bar.</summary>
    public static double Maximum => 0.5;
}
