namespace AdCodicem.Pdf.Annotations;

/// <summary>A line of dashes (<see cref="PdfLineStyle.Dashed"/>), the first of which starts where the line does.</summary>
public sealed record PdfDashedLine : PdfLineStyle
{
    internal PdfDashedLine(double on, double off) => (On, Off) = (on, off);

    /// <summary>Gets how long each dash is, in points.</summary>
    public double On { get; }

    /// <summary>Gets how long the gap between two is, in points.</summary>
    public double Off { get; }
}
