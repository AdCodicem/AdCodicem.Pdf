using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>An annotation drawn with a line, red by default: a rectangle, an ellipse, a line, a polygon, a polyline or freehand strokes.</summary>
public closed record PdfShape : PdfColoredAnnotationSpec
{
    private static readonly PdfColor Red = new PdfRgbColor(1, 0, 0);

    private protected PdfShape()
        : base(Red)
    {
    }

    /// <summary>Gets how thick the line is, in points; 1 by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not above 0, once written with four decimals, or is no finite number a reader holds.</exception>
    public double LineWidth
    {
        get;
        init => field = ContentNumber.IsWritable(value) && !ContentNumber.IsWrittenZero(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(LineWidth), value, "A line's width is above 0.");
    } = 1;

    /// <summary>Gives back an ending the standard lists.</summary>
    private protected static PdfLineEnding Checked(PdfLineEnding ending, string name) => PdfLineEnding.KnownValues.Contains(ending)
        ? ending
        : throw new ArgumentException($"No line is ended with '{ending.Value}': the endings are those {nameof(PdfLineEnding)} names.", name);

    /// <summary>Gives back a point a reader holds.</summary>
    private protected static PdfPoint Checked(PdfPoint point, string name) => ContentNumber.IsWritable(point.X) && ContentNumber.IsWritable(point.Y)
        ? point
        : throw new ArgumentException($"The point {point} is farther than a number a reader holds.", name);

    /// <summary>Gives back an area a shape is drawn in.</summary>
    private protected static PdfRectangle Checked(PdfRectangle area)
    {
        _ = Checked(new PdfPoint(area.Left, area.Bottom), nameof(area));
        _ = Checked(new PdfPoint(area.Right, area.Top), nameof(area));
        return ContentNumber.IsWrittenEmpty(area) ? throw new ArgumentException("The area is empty.", nameof(area)) : area;
    }

    /// <summary>Copies the points a line goes through, which lie at two places at least, once written.</summary>
    private protected static ValueList<PdfPoint> Copied(IReadOnlyList<PdfPoint> points, int least, string message)
    {
        ArgumentNullException.ThrowIfNull(points);
        var copy = points.ToArray();
        Array.ForEach(copy, static point => Checked(point, nameof(points)));
        return copy.Length >= least && Array.Exists(copy, point => ContentNumber.Written(point) != ContentNumber.Written(copy[0]))
            ? new ValueList<PdfPoint>(copy)
            : throw new ArgumentException(message, nameof(points));
    }
}
