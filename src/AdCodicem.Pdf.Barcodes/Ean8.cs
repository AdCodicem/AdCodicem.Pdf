using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>An EAN-8 (ISO/IEC 15420): the short number of a small article, a GTIN-8.</summary>
/// <remarks>
/// <para>It is no EAN-13 cut short: its number is one given for it.</para>
/// <para>Its standard fixes its size: <see cref="BarcodeCanvasExtensions"/> refuses a width that gives a module under 0.264 mm or over 0.66 mm, 80 % and 200 % of the
/// nominal 0.33 mm, but for half a percent.</para>
/// </remarks>
public sealed record Ean8 : LinearBarcode
{
    private static readonly DigitLayout Digits = new(
        [new(..4, 10, 38), new(4.., 43, 71)],
        FirstGuard: 3, Center: 19..24, LastGuard: 3);

    private Ean8(string digits)
        : base(digits, RetailEncoder.Eight(digits))
    {
    }

    internal override int LeftQuietZone => 7;

    internal override int RightQuietZone => 7;

    internal override DigitLayout Layout => Digits;

    /// <summary>Encodes a whole number.</summary>
    /// <param name="digits">Its 8 digits, the check digit included.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, hold anything else than 0 to 9, or end with a wrong check digit.</exception>
    public static Ean8 Create(string digits) => Of(Whole(digits), nameof(digits));

    /// <summary>Encodes a whole number that a person may have mistyped.</summary>
    /// <param name="digits">The digits <see cref="Create"/> takes.</param>
    /// <param name="code">The code; null where <see cref="Create"/> refuses the digits.</param>
    /// <returns>Whether there is a code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    public static bool TryCreate(string digits, [NotNullWhen(true)] out Ean8? code)
    {
        code = Whole(digits) is CheckedRetailNumber number ? new(number.Digits) : null;
        return code is not null;
    }

    /// <summary>Encodes a number that lacks its check digit, which is computed.</summary>
    /// <remarks>Nothing tells whether such a number is right: with a digit left out or mistyped, it gives the code of another article.</remarks>
    /// <param name="digits">The first 7 digits, without the check digit.</param>
    /// <returns>The code, whose <see cref="LinearBarcode.Text"/> has the check digit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, the whole number included, or hold anything else than 0 to 9.</exception>
    public static Ean8 Complete(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return Of(RetailNumber.Completed(digits, 8, "An EAN-8"), nameof(digits));
    }

    private static RetailNumber Whole(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return RetailNumber.Whole(digits, 8, "An EAN-8");
    }

    private static Ean8 Of(RetailNumber number, string name) =>
        number switch
        {
            CheckedRetailNumber whole => new(whole.Digits),
            RefusedRetailNumber refused => throw new ArgumentException(refused.Reason, name),
        };
}
