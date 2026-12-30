namespace AdCodicem.Pdf.Barcodes;

/// <summary>What the digits a caller gave for a retail code are: a number with its check digit, or refused.</summary>
internal closed record RetailNumber
{
    /// <summary>Checks a whole number, its check digit included.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="length">How many the code has, its check digit included.</param>
    /// <param name="symbology">What the code is called.</param>
    public static RetailNumber Whole(string digits, int length, string symbology) =>
        digits.Length != length
            ? new RefusedRetailNumber(FormattableString.Invariant(
                $"{symbology} has {length} digits, and {digits.Length} characters were given.{(digits.Length == length - 1 ? CompleteInstead : "")}"))
            : NotDigits(digits, symbology) ?? Verified(digits, CheckDigit(digits.AsSpan(0, length - 1)), symbology);

    /// <summary>Adds the check digit to the digits before it.</summary>
    /// <param name="digits">The digits.</param>
    /// <param name="length">How many the code has, its check digit included.</param>
    /// <param name="symbology">What the code is called.</param>
    public static RetailNumber Completed(string digits, int length, string symbology) =>
        digits.Length != length - 1
            ? new RefusedRetailNumber(FormattableString.Invariant(
                $"{symbology} is completed from its first {length - 1} digits, and {digits.Length} characters were given."))
            : NotDigits(digits, symbology) ?? new CheckedRetailNumber(digits + CheckDigit(digits));

    /// <summary>What a number refused for its missing check digit is told.</summary>
    public const string CompleteInstead = " Complete computes the check digit of a number that lacks it.";

    /// <summary>Refuses what is not made of digits alone; null where it is.</summary>
    public static RetailNumber? NotDigits(string digits, string symbology) =>
        digits.AsSpan().IndexOfAnyExceptInRange('0', '9') is >= 0 and var place
            ? new RefusedRetailNumber(FormattableString.Invariant($"{symbology} holds digits alone, and U+{(int)digits[place]:X4} is at {place}."))
            : null;

    /// <summary>Holds the last digit of a number to the check digit it must be.</summary>
    public static RetailNumber Verified(string digits, char check, string symbology) =>
        digits[^1] == check
            ? new CheckedRetailNumber(digits)
            : new RefusedRetailNumber($"{symbology} of these digits ends with the check digit {check}, and {digits[^1]} was given: a digit is wrong.");

    /// <summary>
    /// Gives the check digit of the digits before it: what their sum, each digit weighing 3 or 1 in turn from 3 for the last, lacks of a multiple
    /// of ten.
    /// </summary>
    public static char CheckDigit(ReadOnlySpan<char> digits)
    {
        var sum = 0;

        for (var index = 0; index < digits.Length; index++)
        {
            sum += (digits[index] - '0') * ((digits.Length - index) % 2 == 1 ? 3 : 1);
        }

        return (char)('0' + ((10 - (sum % 10)) % 10));
    }
}

/// <summary>A whole number, whose check digit is right.</summary>
/// <param name="Digits">Its digits, the check digit last.</param>
internal sealed record CheckedRetailNumber(string Digits) : RetailNumber;

/// <summary>Digits that are no number of the code.</summary>
/// <param name="Reason">Why, as the caller reads it.</param>
internal sealed record RefusedRetailNumber(string Reason) : RetailNumber;
