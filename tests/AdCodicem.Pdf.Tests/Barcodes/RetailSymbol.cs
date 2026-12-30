using System.Text;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>
/// Reads the bars of the EAN and UPC codes, from the tables written as modules, 1 for a dark one, where the encoder has widths: what one table has
/// wrong, the other does not.
/// </summary>
internal static class RetailSymbol
{
    /// <summary>The digits of set A, or L; set C is each with its modules turned over, and set B that of C from its last module to its first.</summary>
    private static readonly string[] SetA =
        ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];

    /// <summary>The sets of the left digits of an EAN-13, by its first.</summary>
    private static readonly string[] FirstDigits =
        ["AAAAAA", "AABABB", "AABBAB", "AABBBA", "ABAABB", "ABBAAB", "ABBBAA", "ABABAB", "ABABBA", "ABBABA"];

    /// <summary>The sets of the digits of a UPC-E of number system 0, by its check digit.</summary>
    private static readonly string[] CheckDigits =
        ["BBBAAA", "BBABAA", "BBAABA", "BBAAAB", "BABBAA", "BAABBA", "BAAABB", "BABABA", "BABAAB", "BAABAB"];

    /// <summary>Gives the modules of a pattern, 1 for a dark one.</summary>
    public static string Modules(LinearPattern pattern)
    {
        var modules = new StringBuilder();

        for (var index = 0; index < pattern.Elements.Length; index++)
        {
            modules.Append(index % 2 == 0 ? '1' : '0', pattern.Elements[index]);
        }

        return modules.ToString();
    }

    /// <summary>Gives the thirteen digits of an EAN-13, or a zero and those of a UPC-A.</summary>
    public static string Thirteen(LinearPattern pattern)
    {
        var (left, sets, right) = Halves(Modules(pattern), 6);
        return $"{Array.IndexOf(FirstDigits, sets)}{left}{right}";
    }

    /// <summary>Gives the eight digits of an EAN-8.</summary>
    public static string Eight(LinearPattern pattern)
    {
        var (left, sets, right) = Halves(Modules(pattern), 4);
        sets.Should().Be("AAAA");
        return left + right;
    }

    /// <summary>Gives the eight digits of a UPC-E.</summary>
    public static string Compressed(LinearPattern pattern)
    {
        var modules = Modules(pattern);
        modules.Should().HaveLength(51).And.StartWith("101").And.EndWith("010101");
        var (digits, sets) = Left(modules[3..45]);
        var check = Array.IndexOf(CheckDigits, sets);
        return check >= 0
            ? $"0{digits}{check}"
            : $"1{digits}{Array.IndexOf(CheckDigits, string.Concat(sets.Select(set => set == 'A' ? 'B' : 'A')))}";
    }

    private static (string Left, string Sets, string Right) Halves(string modules, int digits)
    {
        modules.Should().HaveLength((digits * 14) + 11).And.StartWith("101").And.EndWith("101");
        modules.Substring(3 + (digits * 7), 5).Should().Be("01010");
        var (left, sets) = Left(modules[3..(3 + (digits * 7))]);
        return (left, sets, string.Concat(modules[(8 + (digits * 7))..^3].Chunk(7).Select(digit => Array.IndexOf(SetA, Inverted(digit)))));
    }

    private static (string Digits, string Sets) Left(string modules)
    {
        var digits = new StringBuilder();
        var sets = new StringBuilder();

        foreach (var digit in modules.Chunk(7))
        {
            var value = Array.IndexOf(SetA, new string(digit));
            sets.Append(value >= 0 ? 'A' : 'B');
            digits.Append(value >= 0 ? value : Array.IndexOf(SetA, Inverted([.. digit.Reverse()])));
        }

        return (digits.ToString(), sets.ToString());
    }

    private static string Inverted(char[] modules) => string.Concat(modules.Select(module => module == '1' ? '0' : '1'));
}
