namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A color in the <c>DeviceCMYK</c> color space (ISO 32000-1, 8.6.4.4): the amounts of cyan, magenta, yellow and black ink, each
/// from 0, none, to 1, all of it.
/// </summary>
public sealed record PdfCmykColor : PdfColor
{
    /// <summary>Initializes a color.</summary>
    /// <param name="cyan">The amount of cyan, from 0 to 1.</param>
    /// <param name="magenta">The amount of magenta, from 0 to 1.</param>
    /// <param name="yellow">The amount of yellow, from 0 to 1.</param>
    /// <param name="black">The amount of black, from 0 to 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">An amount is not from 0 to 1.</exception>
    public PdfCmykColor(double cyan, double magenta, double yellow, double black)
    {
        Cyan = Amount(cyan, nameof(cyan));
        Magenta = Amount(magenta, nameof(magenta));
        Yellow = Amount(yellow, nameof(yellow));
        Black = Amount(black, nameof(black));
    }

    /// <summary>Gets the amount of cyan, from 0 to 1.</summary>
    public double Cyan { get; }

    /// <summary>Gets the amount of magenta, from 0 to 1.</summary>
    public double Magenta { get; }

    /// <summary>Gets the amount of yellow, from 0 to 1.</summary>
    public double Yellow { get; }

    /// <summary>Gets the amount of black, from 0 to 1.</summary>
    public new double Black { get; }
}
