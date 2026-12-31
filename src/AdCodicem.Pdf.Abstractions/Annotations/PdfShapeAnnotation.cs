using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation drawn with a line, as the file has it: a rectangle, an ellipse, a line, a polygon, a polyline or freehand strokes.</summary>
public closed record PdfShapeAnnotation : PdfMarkupAnnotation
{
    private protected PdfShapeAnnotation()
    {
    }

    /// <summary>
    /// Gets how thick the line is, its <c>/BS</c> or its <c>/Border</c>; null where no line is drawn, the file giving a width of 0, or one that is 0 with four
    /// decimals. It is 1 where the file does not say, or says what no line has.
    /// </summary>
    public PdfLength? LineWidth { get; internal init; } = (PdfLength)1;
}
