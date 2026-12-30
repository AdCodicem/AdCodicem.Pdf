using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>An EAN-13 (ISO/IEC 15420): the number of an article, a GTIN-13.</summary>
/// <remarks>
/// <para>The number of a <see cref="UpcA"/> is that of an EAN-13 with a 0 before it. Its 12 digits given to <see cref="Complete"/> would be another article's.</para>
/// <para>Its standard fixes its size: <see cref="BarcodeCanvasExtensions"/> refuses a width that gives a module under 0.264 mm or over 0.66 mm, 80 % and 200 % of the
/// nominal 0.33 mm, but for half a percent.</para>
/// </remarks>
public sealed record Ean13 : LinearBarcode
{
    private static readonly DigitLayout Digits = new(
        [new(..1, 0, 11, Side: 0), new(1..7, 14, 56), new(7.., 61, 103)],
        FirstGuard: 3, Center: 27..32, LastGuard: 3);

    private Ean13(string digits)
        : base(digits, RetailEncoder.Thirteen(digits))
    {
    }

    internal override int LeftQuietZone => 11;

    internal override int RightQuietZone => 7;

    internal override DigitLayout Layout => Digits;

    /// <summary>Encodes a whole number.</summary>
    /// <param name="digits">Its 13 digits, the check digit included.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, hold anything else than 0 to 9, or end with a wrong check digit.</exception>
    public static Ean13 Create(string digits) => Of(Whole(digits), nameof(digits));

    /// <summary>Encodes a whole number that a person may have mistyped.</summary>
    /// <param name="digits">The digits <see cref="Create"/> takes.</param>
    /// <param name="code">The code; null where <see cref="Create"/> refuses the digits.</param>
    /// <returns>Whether there is a code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    public static bool TryCreate(string digits, [NotNullWhen(true)] out Ean13? code)
    {
        code = Whole(digits) is CheckedRetailNumber number ? new(number.Digits) : null;
        return code is not null;
    }

    /// <summary>Encodes a number that lacks its check digit, which is computed.</summary>
    /// <remarks>Nothing tells whether such a number is right: with a digit left out or mistyped, it gives the code of another article.</remarks>
    /// <param name="digits">The first 12 digits, without the check digit.</param>
    /// <returns>The code, whose <see cref="LinearBarcode.Text"/> has the check digit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, the whole number included, or hold anything else than 0 to 9.</exception>
    public static Ean13 Complete(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return Of(RetailNumber.Completed(digits, 13, "An EAN-13"), nameof(digits));
    }

    private static RetailNumber Whole(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return RetailNumber.Whole(digits, 13, "An EAN-13");
    }

    private static Ean13 Of(RetailNumber number, string name) =>
        number switch
        {
            CheckedRetailNumber whole => new(whole.Digits),
            RefusedRetailNumber refused => throw new ArgumentException(refused.Reason, name),
        };
}
