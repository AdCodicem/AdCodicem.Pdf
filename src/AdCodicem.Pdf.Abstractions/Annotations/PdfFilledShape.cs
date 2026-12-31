using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A shape whose line can be in dashes, and that has an inside to paint: every one but freehand strokes.</summary>
public closed record PdfFilledShape : PdfShape
{
    private protected PdfFilledShape()
    {
    }

    /// <summary>Gets how the line runs; <see cref="PdfLineStyle.Solid"/> by default. What a line is ended with is never in dashes.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfLineStyle LineStyle
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(LineStyle));
            field = value;
        }
    } = PdfLineStyle.Solid;

    /// <summary>
    /// Gets the color painted inside the shape, or, for a line or a polyline, inside what it is ended with; null, the default, to let the page show.
    /// </summary>
    public PdfColor? Fill { get; init; }
}
