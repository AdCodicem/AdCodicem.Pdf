namespace AdCodicem.Pdf.Documents;

/// <summary>A color in the <c>DeviceGray</c> color space (ISO 32000-1, 8.6.4.2): an amount of light, from 0, black, to 1, white.</summary>
public sealed record PdfGrayColor : PdfColor
{
    /// <summary>Initializes a gray.</summary>
    /// <param name="level">The amount of light, from 0, black, to 1, white.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not from 0 to 1.</exception>
    public PdfGrayColor(double level) => Level = Amount(level, nameof(level));

    /// <summary>Gets the amount of light, from 0, black, to 1, white.</summary>
    public double Level { get; }
}
