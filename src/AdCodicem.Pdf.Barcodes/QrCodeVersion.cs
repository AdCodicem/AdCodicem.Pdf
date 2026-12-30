using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The size of a <see cref="QrCode"/>, from 1, 21 modules a side, to 40, 177: each has four more than the one before.</summary>
/// <remarks>
/// It converts to <see cref="int"/> where one is expected, and from one with a cast, <c>(QrCodeVersion)10</c>, which refuses a number
/// out of range as <see cref="Create"/> does.
/// </remarks>
[ValueObject<int>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "The version of a QR Code, from 1, the smallest, to 40.")]
public readonly partial struct QrCodeVersion : IValueObjectMinimum<int>, IValueObjectMaximum<int>
{
    /// <summary>Gets the smallest version, 1.</summary>
    public static int Minimum => 1;

    /// <summary>Gets the largest version, 40.</summary>
    public static int Maximum => 40;
}
