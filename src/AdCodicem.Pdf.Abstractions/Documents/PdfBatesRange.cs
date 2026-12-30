using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The Bates numbers one document of a set was given (<see cref="IPdfStamper.Number"/>): from <see cref="First"/> on, one a page, and how
/// they are written. Immutable, and compared by what it holds.
/// </summary>
/// <remarks>
/// <see cref="Next"/> is where the following document starts. A document of which no page was numbered has a range of none, which
/// starts and goes on at the same number.
/// </remarks>
public sealed record PdfBatesRange
{
    /// <summary>Initializes a range.</summary>
    /// <param name="first">The first number, or the one a range of none would start at.</param>
    /// <param name="count">How many numbers it has, 0 or more.</param>
    /// <param name="prefix">The text before each number; empty for none.</param>
    /// <param name="digits">How many digits a number is written with at least, zeros before it: 1 to 19.</param>
    /// <param name="suffix">The text after each number; empty for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> or <paramref name="suffix"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="first"/> is its type's default, which is no number; or <paramref name="prefix"/> or <paramref name="suffix"/> holds a control character, or a lone surrogate.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="count"/> is negative, or leaves no number for <see cref="Next"/>; or <paramref name="digits"/> is under 1, or over 19.
    /// </exception>
    public PdfBatesRange(PdfBatesNumber first, int count, string prefix, int digits, string suffix)
    {
        if (first.Value < 1)
        {
            throw new ArgumentException("The value is no Bates number.", nameof(first));
        }

        if (count < 0 || first.Value > long.MaxValue - count)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "A range has 0 numbers or more, and a number after them.");
        }

        (First, Count) = (first, count);
        Prefix = BatesText.CheckedAffix(prefix, nameof(prefix));
        Digits = BatesText.CheckedDigits(digits, nameof(digits));
        Suffix = BatesText.CheckedAffix(suffix, nameof(suffix));
    }

    /// <summary>Gets the first number, or the one a range of none would start at.</summary>
    public PdfBatesNumber First { get; }

    /// <summary>Gets how many numbers the range has, one for each page numbered.</summary>
    public int Count { get; }

    /// <summary>Gets the last number; null where the range has none.</summary>
    public PdfBatesNumber? Last => Count == 0 ? null : PdfBatesNumber.Create(First.Value + Count - 1);

    /// <summary>Gets the number that follows the range, which the next document of the set starts at.</summary>
    public PdfBatesNumber Next => PdfBatesNumber.Create(First.Value + Count);

    /// <summary>Gets the text before each number, empty for none.</summary>
    public string Prefix { get; }

    /// <summary>Gets how many digits a number is written with at least, zeros before it.</summary>
    public int Digits { get; }

    /// <summary>Gets the text after each number, empty for none.</summary>
    public string Suffix { get; }

    /// <summary>Gives <paramref name="number"/> as the pages show it, <c>ABC000123</c>, whether the range has it or not.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The prefix, the number with its zeros, and the suffix.</returns>
    /// <exception cref="ArgumentException"><paramref name="number"/> is its type's default, which is no number.</exception>
    public string TextOf(PdfBatesNumber number) => number.Value < 1
        ? throw new ArgumentException("The value is no Bates number.", nameof(number))
        : BatesText.Write(number.Value, Prefix, Digits, Suffix);

    /// <summary>Gives the range as a person reads it: <c>ABC000001-ABC000084</c>, or <c>none, next ABC000085</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Last is { } last
        ? string.Create(CultureInfo.InvariantCulture, $"{TextOf(First)}-{TextOf(last)}")
        : string.Create(CultureInfo.InvariantCulture, $"none, next {TextOf(First)}");
}
