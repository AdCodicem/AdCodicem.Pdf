using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A free text with a line from its box to what it is about.</summary>
/// <remarks>The line leaves the middle of the side of the box the tip is farthest past, squarely, and bends once toward it.</remarks>
public sealed record PdfCalloutFreeText : PdfFreeTextKind
{
    /// <summary>Initializes a line to a point.</summary>
    /// <param name="tip">The point, in default user space units.</param>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="tip"/> is no number a reader holds.</exception>
    public PdfCalloutFreeText(PdfPoint tip) => Tip = ContentNumber.IsWritable(tip.X) && ContentNumber.IsWritable(tip.Y)
        ? tip
        : throw new ArgumentOutOfRangeException(nameof(tip), tip, "A coordinate is no number a reader holds.");

    /// <summary>Gets the point the line leads to, in default user space units.</summary>
    public PdfPoint Tip { get; }

    /// <summary>Gets what the line is ended with at its tip; <see cref="PdfLineEnding.OpenArrow"/> by default. A name the standard does not list draws nothing.</summary>
    /// <exception cref="ArgumentException">The value is its type's default, which names nothing.</exception>
    public PdfLineEnding Ending
    {
        get;
        init => field = string.IsNullOrEmpty(value.Value) ? throw new ArgumentException("The value names no ending.", nameof(Ending)) : value;
    } = PdfLineEnding.OpenArrow;

    /// <summary>Gets the color of the line and of its ending: red by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfColor Color
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Color));
            field = value;
        }
    } = new PdfRgbColor(1, 0, 0);

    /// <summary>Starts a line to a point.</summary>
    /// <param name="tip">The point, in default user space units.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of <paramref name="tip"/> is no number a reader holds.</exception>
    public static PdfCalloutFreeTextBuilder CreateBuilder(PdfPoint tip) => new(new PdfCalloutFreeText(tip));

    /// <summary>Starts a line from this one.</summary>
    /// <returns>A builder that holds what this one holds.</returns>
    public PdfCalloutFreeTextBuilder ToBuilder() => new(this);
}
