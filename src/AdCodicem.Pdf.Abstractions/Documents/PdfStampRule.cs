using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>A line across a stamp, as wide as the widest of what it holds, with three points of room above it and under it.</summary>
public sealed record PdfStampRule : PdfStampElement
{
    /// <summary>Initializes a rule.</summary>
    /// <param name="thickness">How thick it is, in points.</param>
    /// <param name="color">Its color; black where none is given.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thickness"/> is not above 0, or no finite number a reader holds.</exception>
    public PdfStampRule(double thickness = 1, PdfColor? color = null)
    {
        Thickness = thickness;
        Color = color ?? PdfColor.Black;
    }

    /// <summary>Gets how thick it is, in points.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, or no finite number a reader holds.</exception>
    public double Thickness
    {
        get;
        init
        {
            PdfContentWriter.CheckNumber(value, nameof(Thickness));
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(Thickness));
            field = value;
        }
    }

    /// <summary>Gets its color.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Color));
            field = value;
        }
    }
}
