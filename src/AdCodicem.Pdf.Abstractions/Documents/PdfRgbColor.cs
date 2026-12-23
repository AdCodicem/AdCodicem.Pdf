namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A color in the <c>DeviceRGB</c> color space (ISO 32000-1, 8.6.4.3): the amounts of red, green and blue, each from 0, none,
/// to 1, all of it. The default is black.
/// </summary>
public readonly record struct PdfRgbColor
{
    /// <summary>Initializes a color.</summary>
    /// <param name="red">The amount of red, from 0 to 1.</param>
    /// <param name="green">The amount of green, from 0 to 1.</param>
    /// <param name="blue">The amount of blue, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">An amount is not from 0 to 1.</exception>
    public PdfRgbColor(double red, double green, double blue)
    {
        Red = Amount(red, nameof(red));
        Green = Amount(green, nameof(green));
        Blue = Amount(blue, nameof(blue));
    }

    /// <summary>Gets the amount of red, from 0 to 1.</summary>
    public double Red { get; }

    /// <summary>Gets the amount of green, from 0 to 1.</summary>
    public double Green { get; }

    /// <summary>Gets the amount of blue, from 0 to 1.</summary>
    public double Blue { get; }

    private static double Amount(double value, string name) =>
        value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(name, value, "A color's amount is from 0 to 1.");
}
