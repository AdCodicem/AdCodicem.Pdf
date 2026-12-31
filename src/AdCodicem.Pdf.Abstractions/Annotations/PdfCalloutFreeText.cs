using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A free text with a line from its box to what it is about, in the annotation's color (<see cref="PdfMarkupAnnotationSpec.Color"/>).</summary>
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
}
