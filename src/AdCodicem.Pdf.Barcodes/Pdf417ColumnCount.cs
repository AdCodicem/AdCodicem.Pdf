using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>How many columns of codewords a <see cref="Pdf417"/> has, 1 to 30, without those at its two ends.</summary>
/// <remarks>
/// It converts to <see cref="int"/> where one is expected, and from one with a cast, <c>(Pdf417ColumnCount)4</c>, which refuses a number out of range as
/// <see cref="Create"/> does.
/// </remarks>
[ValueObject<int>(
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "How many columns of codewords a PDF417 has, from 1 to 30.")]
public readonly partial struct Pdf417ColumnCount : IValueObjectMinimum<int>, IValueObjectMaximum<int>
{
    /// <summary>Gets the fewest columns, 1.</summary>
    public static int Minimum => 1;

    /// <summary>Gets the most columns, 30 (ISO/IEC 15438, 5.2.2).</summary>
    public static int Maximum => 30;
}
