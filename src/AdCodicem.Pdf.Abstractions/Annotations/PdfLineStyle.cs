using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>How the line of a shape runs: without a break (<see cref="PdfSolidLine"/>), or in dashes (<see cref="PdfDashedLine"/>). Immutable, and safe to share.</summary>
public closed record PdfLineStyle
{
    private protected PdfLineStyle()
    {
    }

    /// <summary>Gets a line without a break, which is the default.</summary>
    public static PdfLineStyle Solid { get; } = new PdfSolidLine();

    /// <summary>Gives a line of dashes.</summary>
    /// <param name="on">How long each dash is, in points.</param>
    /// <param name="off">How long the gap between two is, in points.</param>
    /// <returns>The style.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A length is not above 0, once written with four decimals, or is no finite number a reader holds.</exception>
    public static PdfLineStyle Dashed(double on, double off) => new PdfDashedLine(Length(on, nameof(on)), Length(off, nameof(off)));

    private static double Length(double value, string name) => ContentNumber.IsWritable(value) && !ContentNumber.IsWrittenZero(value)
        ? value
        : throw new ArgumentOutOfRangeException(name, value, "The length of a dash or of a gap is above 0.");
}
