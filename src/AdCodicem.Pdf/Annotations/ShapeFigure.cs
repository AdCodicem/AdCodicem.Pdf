using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The geometry of a shape, in the page's coordinates, whether a caller gave it or a file: what <see cref="ShapeDrawing"/> draws with a
/// <see cref="ShapePen"/>.
/// </summary>
internal closed record ShapeFigure
{
    private ShapeFigure()
    {
    }

    /// <summary>A rectangle.</summary>
    /// <param name="Path">What the middle of its line follows.</param>
    internal sealed record Square(PdfRectangle Path) : ShapeFigure;

    /// <summary>An ellipse.</summary>
    /// <param name="Path">The rectangle the middle of its line is inscribed in.</param>
    internal sealed record Circle(PdfRectangle Path) : ShapeFigure;

    /// <summary>A line between two places, and what leads to it from the two points it measures.</summary>
    /// <param name="Start">The first point.</param>
    /// <param name="End">The last point, which is another place.</param>
    /// <param name="StartEnding">What it is ended with at the first.</param>
    /// <param name="EndEnding">What it is ended with at the last.</param>
    internal sealed record Line(PdfPoint Start, PdfPoint End, PdfLineEnding StartEnding, PdfLineEnding EndEnding) : ShapeFigure
    {
        /// <summary>Gets how long the lines that lead to it are, to its left where positive, to its right where negative; 0 for none.</summary>
        public double LeaderLength { get; init; }

        /// <summary>Gets how far those lines go past it.</summary>
        public double LeaderExtension { get; init; }

        /// <summary>Gets how far from the two points those lines start.</summary>
        public double LeaderOffset { get; init; }

        /// <summary>Gets what is written along it; null for nothing.</summary>
        public LineCaption? Caption { get; init; }
    }

    /// <summary>A line through points and back to the first.</summary>
    /// <param name="Points">The points, two places at least.</param>
    internal sealed record Polygon(IReadOnlyList<PdfPoint> Points) : ShapeFigure;

    /// <summary>A line through points.</summary>
    /// <param name="Points">The points, two places at least.</param>
    /// <param name="StartEnding">What it is ended with at the first.</param>
    /// <param name="EndEnding">What it is ended with at the last.</param>
    internal sealed record Polyline(IReadOnlyList<PdfPoint> Points, PdfLineEnding StartEnding, PdfLineEnding EndEnding) : ShapeFigure;

    /// <summary>Freehand strokes.</summary>
    /// <param name="Strokes">The points of each, one at least.</param>
    internal sealed record Ink(IReadOnlyList<IReadOnlyList<PdfPoint>> Strokes) : ShapeFigure;

    /// <summary>
    /// Gives <paramref name="points"/> as they are written: what a viewer joins, and turns an ending by, is what it reads, where two points a computation
    /// leaves a hair apart are one.
    /// </summary>
    public static IReadOnlyList<PdfPoint> Written(IReadOnlyList<PdfPoint> points)
    {
        var written = new PdfPoint[points.Count];

        for (var i = 0; i < written.Length; i++)
        {
            written[i] = ContentNumber.Written(points[i]);
        }

        return written;
    }

    /// <summary>
    /// Gives <paramref name="area"/> less half the width of a line drawn within it. A line that takes a side whole leaves a hundredth of it: a path of no
    /// size at all is one some viewers draw nothing for.
    /// </summary>
    public static PdfRectangle Within(PdfRectangle area, double width)
    {
        const double Most = 0.99;
        var (across, up) = (Math.Min(width, area.Width * Most) / 2, Math.Min(width, area.Height * Most) / 2);
        return new PdfRectangle(area.Left + across, area.Bottom + up, area.Right - across, area.Top - up);
    }
}
