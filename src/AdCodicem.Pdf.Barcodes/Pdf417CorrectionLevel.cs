using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A level of correction of a <see cref="Pdf417"/>, 0 to 8: at level <c>n</c>, 2ⁿ⁺¹ of its codewords correct the others, 2 at level 0 and 512 at level 8.</summary>
/// <remarks>
/// It converts to <see cref="int"/> where one is expected, and from one with a cast, <c>(Pdf417CorrectionLevel)5</c>, which refuses a number out of range
/// as <see cref="Create"/> does. The default is level 0.
/// </remarks>
[ValueObject<int>(
    AllowDefault = true,
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "A PDF417's level of correction, from 0 to 8.")]
public readonly partial struct Pdf417CorrectionLevel : IValueObjectMinimum<int>, IValueObjectMaximum<int>
{
    /// <summary>Gets the lowest level, 0, which finds errors and corrects next to none.</summary>
    public static int Minimum => 0;

    /// <summary>Gets the highest level, 8 (ISO/IEC 15438, 5.7).</summary>
    public static int Maximum => 8;

    /// <summary>Gets how many codewords correct the others.</summary>
    internal int Codewords => 2 << Value;
}
