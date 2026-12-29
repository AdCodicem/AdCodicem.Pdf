namespace AdCodicem.Pdf.Documents;

/// <summary>The rule of a margin given in points.</summary>
internal static class PageMargin
{
    /// <summary>Gives <paramref name="value"/>, a margin.</summary>
    /// <param name="value">The margin, in points.</param>
    /// <param name="name">What the caller names it.</param>
    /// <exception cref="ArgumentOutOfRangeException">The margin is negative or no finite number.</exception>
    public static double Checked(double value, string name) =>
        value >= 0 && double.IsFinite(value) ? value : throw new ArgumentOutOfRangeException(name, value, "A margin is 0 points or more.");
}
