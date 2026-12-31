using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A closed line through several points, as the file has it.</summary>
public sealed record PdfPolygonAnnotation : PdfShapeAnnotation
{
    internal PdfPolygonAnnotation()
    {
    }

    /// <summary>Gets the points the line goes through, its <c>/Vertices</c>; empty where the file gives none.</summary>
    public IReadOnlyList<PdfPoint> Points { get; internal init; } = ValueList<PdfPoint>.Empty;

    /// <summary>Gets the color inside the shape, its <c>/IC</c>, each amount brought within 0 and 1; null for none.</summary>
    public PdfColor? Fill { get; internal init; }
}
