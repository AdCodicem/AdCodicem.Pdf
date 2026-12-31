using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A line of dashes (<see cref="PdfLineStyle.Dashed"/>), the first of which starts where the line does.</summary>
public sealed record PdfDashedLine : PdfLineStyle
{
    internal PdfDashedLine(PdfLength on, PdfLength off) => (On, Off) = (on, off);

    /// <summary>Gets how long each dash is.</summary>
    public PdfLength On { get; }

    /// <summary>Gets how long the gap between two is.</summary>
    public PdfLength Off { get; }
}
