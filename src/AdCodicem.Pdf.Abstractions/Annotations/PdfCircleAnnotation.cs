using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An ellipse, as the file has it.</summary>
public sealed record PdfCircleAnnotation : PdfShapeAnnotation
{
    internal PdfCircleAnnotation()
    {
    }

    /// <summary>Gets the color inside the shape, its <c>/IC</c>, each amount brought within 0 and 1; null for none.</summary>
    public PdfColor? Fill { get; internal init; }
}
