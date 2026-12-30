using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A UPC-A (ISO/IEC 15420): the number of an article in North America, a GTIN-12.</summary>
/// <remarks>
/// <para>Its bars are those of the EAN-13 of the same number after a 0, as which many scanners give it.</para>
/// <para>Its standard fixes its size: <see cref="BarcodeCanvasExtensions"/> refuses a width that gives a module under 0.264 mm or over 0.66 mm, 80 % and 200 % of the
/// nominal 0.33 mm, but for half a percent.</para>
/// </remarks>
public sealed record UpcA : LinearBarcode
{
    /// <summary>The size of the digits in the quiet zones: four modules wide at most, where the others are about five and a half.</summary>
    internal const double Outer = 0.72;

    private static readonly DigitLayout Digits = new(
        [new(..1, 0, 9, Side: 0, Scale: Outer), new(1..6, 19, 54), new(6..11, 59, 94), new(11.., 104, 113, Side: 1, Scale: Outer)],
        FirstGuard: 7, Center: 27..32, LastGuard: 7);

    private UpcA(string digits)
        : base(digits, RetailEncoder.Twelve(digits))
    {
    }

    internal override int LeftQuietZone => 9;

    internal override int RightQuietZone => 9;

    internal override DigitLayout Layout => Digits;

    /// <summary>Encodes a whole number.</summary>
    /// <param name="digits">Its 12 digits, the check digit included.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, hold anything else than 0 to 9, or end with a wrong check digit.</exception>
    public static UpcA Create(string digits) => Of(Whole(digits), nameof(digits));

    /// <summary>Encodes a whole number that a person may have mistyped.</summary>
    /// <param name="digits">The digits <see cref="Create"/> takes.</param>
    /// <param name="code">The code; null where <see cref="Create"/> refuses the digits.</param>
    /// <returns>Whether there is a code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    public static bool TryCreate(string digits, [NotNullWhen(true)] out UpcA? code)
    {
        code = Whole(digits) is CheckedRetailNumber number ? new(number.Digits) : null;
        return code is not null;
    }

    /// <summary>Encodes a number that lacks its check digit, which is computed.</summary>
    /// <remarks>Nothing tells whether such a number is right: with a digit left out or mistyped, it gives the code of another article.</remarks>
    /// <param name="digits">The first 11 digits, without the check digit.</param>
    /// <returns>The code, whose <see cref="LinearBarcode.Text"/> has the check digit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, the whole number included, or hold anything else than 0 to 9.</exception>
    public static UpcA Complete(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return Of(RetailNumber.Completed(digits, 12, "A UPC-A"), nameof(digits));
    }

    private static RetailNumber Whole(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return RetailNumber.Whole(digits, 12, "A UPC-A");
    }

    private static UpcA Of(RetailNumber number, string name) =>
        number switch
        {
            CheckedRetailNumber whole => new(whole.Digits),
            RefusedRetailNumber refused => throw new ArgumentException(refused.Reason, name),
        };
}
