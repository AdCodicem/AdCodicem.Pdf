namespace AdCodicem.Pdf.Barcodes;

/// <summary>Encodes the digits of the retail codes as bars (ISO/IEC 15420).</summary>
/// <remarks>
/// A digit is two spaces and two bars, seven modules in all, in one of three sets: A; B, whose widths are A's from the last to the first; and C,
/// A's widths with bars for spaces. Which of the left digits are of set B says one digit more, that no bar holds: the first of an EAN-13, the
/// check digit of a UPC-E.
/// </remarks>
internal static class RetailEncoder
{
    /// <summary>The widths of the digits in set A, four a digit.</summary>
    private static ReadOnlySpan<byte> Widths => "3211222121221411113212311114131212133112"u8;

    /// <summary>The left digits of set B in an EAN-13, by its first digit: the highest of six bits for the first.</summary>
    private static ReadOnlySpan<byte> FirstDigits => [0b000000, 0b001011, 0b001101, 0b001110, 0b010011, 0b011001, 0b011100, 0b010101, 0b010110, 0b011010];

    /// <summary>The digits of set B in a UPC-E of number system 0, by its check digit; those of A, in number system 1.</summary>
    private static ReadOnlySpan<byte> CheckDigits => [0b111000, 0b110100, 0b110010, 0b110001, 0b101100, 0b100110, 0b100011, 0b101010, 0b101001, 0b100101];

    /// <summary>Encodes the twelve digits of a UPC-A: the bars of the EAN-13 with a 0 before them, whose left digits are all of set A.</summary>
    public static LinearPattern Twelve(ReadOnlySpan<char> digits) => Halves(digits[..6], 0, digits[6..]);

    /// <summary>Encodes the thirteen digits of an EAN-13.</summary>
    public static LinearPattern Thirteen(ReadOnlySpan<char> digits) => Halves(digits[1..7], FirstDigits[digits[0] - '0'], digits[7..]);

    /// <summary>Encodes the eight digits of an EAN-8.</summary>
    public static LinearPattern Eight(ReadOnlySpan<char> digits) => Halves(digits[..4], 0, digits[4..]);

    /// <summary>Encodes the eight digits of a UPC-E: its number system, six digits and its check digit.</summary>
    public static LinearPattern Compressed(ReadOnlySpan<char> digits)
    {
        var sets = CheckDigits[digits[7] - '0'];
        var elements = new byte[3 + (6 * 4) + 6];
        elements.AsSpan().Fill(1);
        Digits(digits[1..7], digits[0] == '0' ? sets : ~sets, elements.AsSpan(3));
        return new(elements);
    }

    /// <summary>Writes a guard, the left digits, the center, the right digits and a guard, whose bars and spaces are each a module.</summary>
    private static LinearPattern Halves(ReadOnlySpan<char> left, int sets, ReadOnlySpan<char> right)
    {
        var elements = new byte[3 + (left.Length * 4) + 5 + (right.Length * 4) + 3];
        elements.AsSpan().Fill(1);
        Digits(left, sets, elements.AsSpan(3));
        Digits(right, 0, elements.AsSpan(3 + (left.Length * 4) + 5));
        return new(elements);
    }

    /// <summary>Writes digits. Bars and spaces being in turn, those of set C, which start with a bar, are written as those of set A.</summary>
    private static void Digits(ReadOnlySpan<char> digits, int sets, Span<byte> elements)
    {
        for (var index = 0; index < digits.Length; index++)
        {
            var isSetB = ((sets >> (digits.Length - 1 - index)) & 1) != 0;

            for (var element = 0; element < 4; element++)
            {
                elements[(index * 4) + element] = (byte)(Widths[((digits[index] - '0') * 4) + (isSetB ? 3 - element : element)] - '0');
            }
        }
    }
}
