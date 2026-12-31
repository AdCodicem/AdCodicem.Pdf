namespace AdCodicem.Pdf.Annotations;

/// <summary>Freehand strokes, as the file has them.</summary>
public sealed record PdfInkAnnotation : PdfShapeAnnotation
{
    internal PdfInkAnnotation()
    {
    }

    /// <summary>Gets the points of each stroke, its <c>/InkList</c>; empty where the file gives none.</summary>
    public IReadOnlyList<IReadOnlyList<PdfPoint>> Strokes { get; internal init; } = ValueList<IReadOnlyList<PdfPoint>>.Empty;
}
