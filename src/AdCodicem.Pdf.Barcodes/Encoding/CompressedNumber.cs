namespace AdCodicem.Pdf.Barcodes;

/// <summary>The rules by which a UPC-E leaves out the zeros of a UPC-A (ISO/IEC 15420).</summary>
internal static class CompressedNumber
{
    private const string Symbology = "A UPC-E";
    private const string Source = "The UPC-A of a UPC-E";

    /// <summary>Checks the whole number of a UPC-E, or that of the UPC-A it is made of, and gives the eight digits of the UPC-E.</summary>
    public static RetailNumber Whole(string digits) =>
        digits.Length switch
        {
            8 => NotCompressed(digits) ?? RetailNumber.Verified(digits, RetailNumber.CheckDigit(Expand(digits)), Symbology),
            12 => Compressed(RetailNumber.Whole(digits, 12, Source)),
            _ => new RefusedRetailNumber(FormattableString.Invariant(
                $"A UPC-E has 8 digits, and the UPC-A it is made of 12, and {digits.Length} characters were given.{(digits.Length is 7 or 11 ? RetailNumber.CompleteInstead : "")}")),
        };

    /// <summary>Adds the check digit to those before it, of a UPC-E or of the UPC-A it is made of, and gives the eight digits of the UPC-E.</summary>
    public static RetailNumber Completed(string digits) =>
        digits.Length switch
        {
            7 => NotCompressed(digits) ?? new CheckedRetailNumber(digits + RetailNumber.CheckDigit(Expand(digits))),
            11 => Compressed(RetailNumber.Completed(digits, 12, Source)),
            _ => new RefusedRetailNumber(FormattableString.Invariant(
                $"A UPC-E is completed from its first 7 digits, or from the first 11 of the UPC-A it is made of, and {digits.Length} characters were given.")),
        };

    private static RetailNumber? NotCompressed(string digits) =>
        RetailNumber.NotDigits(digits, Symbology) ?? (digits[0] > '1' ? OtherSystem(digits) : null);

    private static RetailNumber Compressed(RetailNumber source) =>
        source switch
        {
            CheckedRetailNumber number => Compress(number.Digits) is { } compressed ? new CheckedRetailNumber(compressed) : Uncompressed(number.Digits),
            RefusedRetailNumber refused => refused,
        };

    private static RefusedRetailNumber Uncompressed(string digits) =>
        digits[0] > '1' ? OtherSystem(digits) : new("This UPC-A has too few zeros, or none where they must be, to be written as a UPC-E.");

    private static RefusedRetailNumber OtherSystem(string digits) => new($"A UPC-E starts with 0 or 1, its number system, and {digits[0]} was given.");

    /// <summary>Gives the eleven digits of the UPC-A, its check digit left out, that a UPC-E stands for.</summary>
    public static string Expand(ReadOnlySpan<char> digits) =>
        digits[6] switch
        {
            '0' or '1' or '2' => $"{digits[..3]}{digits[6]}0000{digits[3..6]}",
            '3' => $"{digits[..4]}00000{digits[4..6]}",
            '4' => $"{digits[..5]}00000{digits[5]}",
            _ => $"{digits[..6]}0000{digits[6]}",
        };

    /// <summary>Gives the eight digits of the UPC-E a UPC-A is written as, or null where its zeros allow none.</summary>
    private static string? Compress(ReadOnlySpan<char> digits)
    {
        var check = digits[11];

        return digits[0] > '1' ? null
            : digits[3] <= '2' && digits[4..8] is "0000" ? $"{digits[..3]}{digits[8..11]}{digits[3]}{check}"
            : digits[4..9] is "00000" ? $"{digits[..4]}{digits[9..11]}3{check}"
            : digits[5..10] is "00000" ? $"{digits[..5]}{digits[10]}4{check}"
            : digits[6..10] is "0000" && digits[10] >= '5' ? $"{digits[..6]}{digits[10]}{check}"
            : null;
    }
}
