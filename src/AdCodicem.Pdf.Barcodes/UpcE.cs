using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A UPC-E (ISO/IEC 15420): a UPC-A whose number has the zeros that let it be written in half the width.</summary>
/// <remarks>
/// <para>Its check digit is that of the UPC-A it stands for.</para>
/// <para>Some readers take number system 0 alone: try yours on a code that starts with 1.</para>
/// <para>Its standard fixes its size: <see cref="BarcodeCanvasExtensions"/> refuses a width that gives a module under 0.264 mm or over 0.66 mm, 80 % and 200 % of the
/// nominal 0.33 mm, but for half a percent.</para>
/// </remarks>
public sealed record UpcE : LinearBarcode
{
    private static readonly DigitLayout Digits = new(
        [new(..1, 0, 9, Side: 0, Scale: UpcA.Outer), new(1..7, 12, 54), new(7.., 60, 67, Side: 1, Scale: UpcA.Outer)],
        FirstGuard: 3, Center: 27..33, LastGuard: 0);

    private UpcE(string digits)
        : base(digits, RetailEncoder.Compressed(digits))
    {
    }

    internal override int LeftQuietZone => 9;

    internal override int RightQuietZone => 7;

    internal override DigitLayout Layout => Digits;

    /// <summary>Encodes a whole number.</summary>
    /// <param name="digits">Its 8 digits, or the 12 of the UPC-A it stands for, the check digit included.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, hold anything else than 0 to 9, end with a wrong check digit, start with another digit than 0 or 1, or are those of a UPC-A that no UPC-E stands for.</exception>
    public static UpcE Create(string digits) => Of(Whole(digits), nameof(digits));

    /// <summary>Encodes a whole number that a person may have mistyped.</summary>
    /// <param name="digits">The digits <see cref="Create"/> takes.</param>
    /// <param name="code">The code; null where <see cref="Create"/> refuses the digits.</param>
    /// <returns>Whether there is a code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    public static bool TryCreate(string digits, [NotNullWhen(true)] out UpcE? code)
    {
        code = Whole(digits) is CheckedRetailNumber number ? new(number.Digits) : null;
        return code is not null;
    }

    /// <summary>Encodes a number that lacks its check digit, which is computed.</summary>
    /// <remarks>Nothing tells whether such a number is right: with a digit left out or mistyped, it gives the code of another article.</remarks>
    /// <param name="digits">The first 7 digits, or the first 11 of the UPC-A it stands for, without the check digit.</param>
    /// <returns>The code, whose <see cref="LinearBarcode.Text"/> has the check digit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digits"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> are more or fewer, the whole number included, hold anything else than 0 to 9, start with another digit than 0 or 1, or are those of a UPC-A that no UPC-E stands for.</exception>
    public static UpcE Complete(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return Of(CompressedNumber.Completed(digits), nameof(digits));
    }

    private static RetailNumber Whole(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        return CompressedNumber.Whole(digits);
    }

    private static UpcE Of(RetailNumber number, string name) =>
        number switch
        {
            CheckedRetailNumber whole => new(whole.Digits),
            RefusedRetailNumber refused => throw new ArgumentException(refused.Reason, name),
        };
}
