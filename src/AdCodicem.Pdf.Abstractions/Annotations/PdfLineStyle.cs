using AdCodicem.Pdf.Documents;
using AdCodicem.ValueObjects;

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
    /// <exception cref="ValueObjectException">One of them is no length (<see cref="PdfLength"/>).</exception>
    public static PdfLineStyle Dashed(double on, double off) => new PdfDashedLine((PdfLength)on, (PdfLength)off);
}
