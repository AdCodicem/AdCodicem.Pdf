namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A color in one of the device color spaces (ISO 32000-1, 8.6.4): what a page's text, lines and areas are painted in.
/// </summary>
/// <remarks>
/// One of <see cref="PdfGrayColor"/>, <see cref="PdfRgbColor"/> and <see cref="PdfCmykColor"/>. A color is written in the space
/// it is given in, never converted: black text is best given as <see cref="Black"/>, a gray, which a printer lays with its
/// black ink alone.
/// </remarks>
public closed record PdfColor
{
    /// <summary>Gets black, as a gray.</summary>
    public static PdfColor Black { get; } = new PdfGrayColor(0);

    /// <summary>Gets white, as a gray.</summary>
    public static PdfColor White { get; } = new PdfGrayColor(1);

    /// <summary>Gives an amount, refusing one out of its bounds.</summary>
    private protected static double Amount(double value, string name) =>
        value is >= 0 and <= 1 ? value : throw new ArgumentOutOfRangeException(name, value, "A color's amount is from 0 to 1.");
}
