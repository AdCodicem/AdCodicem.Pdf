namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation drawn with a line, as the file has it: a rectangle, an ellipse, a line, a polygon, a polyline or freehand strokes.</summary>
public closed record PdfShapeAnnotation : PdfMarkupAnnotation
{
    private protected PdfShapeAnnotation()
    {
    }

    /// <summary>Gets how thick the line is, in points, its <c>/BS</c> or its <c>/Border</c>; 1 where the file does not say, 0 for no line.</summary>
    public double LineWidth { get; internal init; } = 1;
}
