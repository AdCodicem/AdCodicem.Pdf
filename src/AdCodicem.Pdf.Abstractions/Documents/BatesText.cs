using System.Globalization;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Documents;

/// <summary>How a Bates number is written: what a numbering and the range it gives have in common.</summary>
internal static class BatesText
{
    /// <summary>The most digits a number is padded to: what the highest one has.</summary>
    public const int MaxDigits = 19;

    /// <summary>Gives <paramref name="digits"/>, refusing a count no number is padded to.</summary>
    public static int CheckedDigits(int digits, string name) => digits is >= 1 and <= MaxDigits
        ? digits
        : throw new ArgumentOutOfRangeException(name, digits, "A Bates number is padded to 1 digit at least, and 19 at most.");

    /// <summary>Gives <paramref name="text"/>, refusing what a page cannot show or a page label cannot hold.</summary>
    public static string CheckedAffix(string text, string name)
    {
        ArgumentNullException.ThrowIfNull(text, name);

        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The text holds the control character U+{(int)character:X4}, which a page does not show."), name);
            }
        }

        return Utf16.IsValid(text) ? text : throw new ArgumentException("The text holds a lone surrogate, which UTF-16 does not encode.", name);
    }

    /// <summary>Writes <paramref name="number"/>.</summary>
    public static string Write(long number, string prefix, int digits, string suffix) =>
        string.Concat(prefix, number.ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0'), suffix);
}
