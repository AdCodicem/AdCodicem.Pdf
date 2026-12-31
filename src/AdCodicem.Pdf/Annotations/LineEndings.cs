using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Draws what a line is ended with (ISO 32000-2, 12.5.6.7, table 179): the ending of a line, of a polyline or of a free text's callout, from the
/// segment it ends. Its size follows the line's width, a line thinner than a point having the ending of one of a point.
/// </summary>
/// <remarks>
/// A square, a circle and a diamond are centered on the end, an arrow has its tip there, and a reversed one too, open away from the line. A name the
/// standard does not list draws nothing.
/// </remarks>
internal static class LineEndings
{
    /// <summary>Half the side of a square, and the radius of a circle, in widths of the line.</summary>
    private const double Half = 3;

    /// <summary>How long an arrow is along the line, in widths of the line: with half its opening of 30 degrees, a closed one has three equal sides.</summary>
    private const double ArrowLength = 8;

    /// <summary>The control points of a quarter of a circle, which leave it by less than three ten-thousandths of its radius.</summary>
    private const double Quarter = 0.5522847498;

    /// <summary>
    /// Gives how far before its end the line is to stop, so that it does not show inside an ending nothing fills; 0 where it goes to its end.
    /// </summary>
    /// <param name="ending">The ending.</param>
    /// <param name="width">The line's width.</param>
    public static double SetbackOf(PdfLineEnding ending, double width) => UnitOf(width) * ending.Value switch
    {
        "Square" or "Circle" or "Diamond" => Half,
        "ClosedArrow" => ArrowLength,
        _ => 0,
    };

    /// <summary>Holds all that an ending draws.</summary>
    /// <param name="bounds">What holds it.</param>
    /// <param name="ending">The ending.</param>
    /// <param name="tip">The end of the line.</param>
    /// <param name="from">The other end of its last segment.</param>
    /// <param name="width">The line's width.</param>
    public static void Include(ref DrawnBounds bounds, PdfLineEnding ending, PdfPoint tip, PdfPoint from, double width)
    {
        if (ending == PdfLineEnding.Circle)
        {
            bounds.Include(tip, (Half * UnitOf(width)) + (width / 2));
        }
        else if (OutlineOf(ending, tip, from, width) is { Length: > 0 } outline)
        {
            bounds.Include(outline, IsClosed(ending), width);
        }
    }

    /// <summary>Gives how far from the middle of a line of <paramref name="width"/> it and its two endings go, on either side.</summary>
    public static double RiseOf(PdfLineEnding start, PdfLineEnding end, double width)
    {
        var bounds = new DrawnBounds();
        bounds.Include(default(PdfPoint), width / 2);
        Include(ref bounds, start, default, new PdfPoint(-1, 0), width);
        Include(ref bounds, end, default, new PdfPoint(-1, 0), width);
        return bounds.ToRectangle().Top;
    }

    /// <summary>
    /// Draws an ending, in the line's width and colors, which <paramref name="content"/> has set, without dashes.
    /// </summary>
    /// <param name="content">What it is drawn on.</param>
    /// <param name="ending">The ending.</param>
    /// <param name="tip">The end of the line.</param>
    /// <param name="from">The other end of its last segment.</param>
    /// <param name="width">The line's width, above 0.</param>
    /// <param name="fills">Whether the inside of a closed ending is painted, in the fill color.</param>
    public static void Draw(PdfContentWriter content, PdfLineEnding ending, PdfPoint tip, PdfPoint from, double width, bool fills)
    {
        if (ending == PdfLineEnding.Circle)
        {
            var radius = Half * UnitOf(width);
            Ellipse(content, tip, radius, radius);
        }
        else if (OutlineOf(ending, tip, from, width) is { Length: > 0 } outline)
        {
            Trace(content, outline, IsClosed(ending));
        }
        else
        {
            return;
        }

        _ = fills && IsClosed(ending) ? content.FillAndStroke() : content.Stroke();
    }

    /// <summary>Traces an upright ellipse, of four curves.</summary>
    internal static void Ellipse(PdfContentWriter content, PdfPoint center, double horizontal, double vertical)
    {
        var (x, y) = (center.X, center.Y);
        var (controlX, controlY) = (horizontal * Quarter, vertical * Quarter);
        _ = content
            .MoveTo(x + horizontal, y)
            .CurveTo(x + horizontal, y + controlY, x + controlX, y + vertical, x, y + vertical)
            .CurveTo(x - controlX, y + vertical, x - horizontal, y + controlY, x - horizontal, y)
            .CurveTo(x - horizontal, y - controlY, x - controlX, y - vertical, x, y - vertical)
            .CurveTo(x + controlX, y - vertical, x + horizontal, y - controlY, x + horizontal, y)
            .ClosePath();
    }

    /// <summary>Traces a line through <paramref name="points"/>, one at least: a line of one point goes back to it, which round caps show as a dot.</summary>
    internal static void Trace(PdfContentWriter content, IReadOnlyList<PdfPoint> points, bool isClosed)
    {
        _ = content.MoveTo(points[0].X, points[0].Y);

        for (var i = Math.Min(1, points.Count - 1); i < points.Count; i++)
        {
            _ = content.LineTo(points[i].X, points[i].Y);
        }

        if (isClosed)
        {
            _ = content.ClosePath();
        }
    }

    private static bool IsClosed(PdfLineEnding ending) => ending.Value is "Square" or "Circle" or "Diamond" or "ClosedArrow" or "RClosedArrow";

    private static double UnitOf(double width) => Math.Max(width, 1);

    /// <summary>Gives the points an ending goes through, one after another; none for a circle, for no ending, and for one the standard does not list.</summary>
    private static PdfPoint[] OutlineOf(PdfLineEnding ending, PdfPoint tip, PdfPoint from, double width)
    {
        var (alongX, alongY) = DrawnBounds.Direction(from, tip);
        var unit = UnitOf(width);
        const double Tangent = 0.5773502692; // Of 30 degrees.
        const double Wing = ArrowLength * Tangent;

        return ending.Value switch
        {
            "Square" => [At(-Half, -Half), At(Half, -Half), At(Half, Half), At(-Half, Half)],
            "Diamond" => [At(-Half, 0), At(0, -Half), At(Half, 0), At(0, Half)],
            "OpenArrow" or "ClosedArrow" => [At(-ArrowLength, Wing), tip, At(-ArrowLength, -Wing)],
            "ROpenArrow" or "RClosedArrow" => [At(ArrowLength, Wing), tip, At(ArrowLength, -Wing)],
            "Butt" => [At(0, Half), At(0, -Half)],

            // 30 degrees clockwise from the perpendicular, whichever end it is at.
            "Slash" => [At(Half * Tangent, Half), At(-Half * Tangent, -Half)],
            _ => [],
        };

        // So many units past the end of the line, and so many to its left.
        PdfPoint At(double past, double left) =>
            new(tip.X + (unit * ((past * alongX) - (left * alongY))), tip.Y + (unit * ((past * alongY) + (left * alongX))));
    }
}
