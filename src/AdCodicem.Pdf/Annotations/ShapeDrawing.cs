using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Draws shapes, in the page's coordinates, from their geometry and a pen alone, whether a caller or a file gave them.</summary>
internal static class ShapeDrawing
{
    /// <summary>How long the line that stands for a dot is: enough to be one as it is written, too little to be seen.</summary>
    private const double DotLength = 0.01;

    /// <summary>Gives the rectangle that holds all a figure draws with a line of <paramref name="width"/>: endings, joins, leaders and caption included.</summary>
    public static PdfRectangle BoundsOf(ShapeFigure figure, double width)
    {
        var bounds = new DrawnBounds();

        switch (figure)
        {
            case ShapeFigure.Square { Path: var path }:
                Corners(path);
                break;
            case ShapeFigure.Circle { Path: var path }:
                Corners(path);
                break;
            case ShapeFigure.Line line:
                var laid = new LaidLine(line, width);
                bounds.Include(laid.Start, width / 2);
                bounds.Include(laid.End, width / 2);
                LineEndings.Include(ref bounds, line.StartEnding, laid.Start, laid.End, width);
                LineEndings.Include(ref bounds, line.EndEnding, laid.End, laid.Start, width);

                foreach (var (from, to) in laid.Leaders)
                {
                    bounds.Include(from, width / 2);
                    bounds.Include(to, width / 2);
                }

                line.Caption?.Include(ref bounds, line, width);
                break;
            case ShapeFigure.Polygon { Points: var points }:
                bounds.Include(points, isClosed: true, width);
                break;
            case ShapeFigure.Polyline { Points: var points } polyline:
                bounds.Include(points, isClosed: false, width);
                LineEndings.Include(ref bounds, polyline.StartEnding, points[0], points[AfterStart(points)], width);
                LineEndings.Include(ref bounds, polyline.EndEnding, points[^1], points[BeforeEnd(points)], width);
                break;
            case ShapeFigure.Ink { Strokes: var strokes }:
                foreach (var stroke in strokes)
                {
                    foreach (var point in stroke)
                    {
                        bounds.Include(point, width / 2);
                    }
                }

                break;
        }

        return bounds.ToRectangle();

        void Corners(PdfRectangle path)
        {
            bounds.Include(new PdfPoint(path.Left, path.Bottom), width / 2);
            bounds.Include(new PdfPoint(path.Right, path.Top), width / 2);
        }
    }

    /// <summary>Draws a figure, but for what is written along a line (<see cref="LineCaption.Draw"/>).</summary>
    public static void Draw(PdfContentWriter content, ShapeFigure figure, ShapePen pen)
    {
        pen.Take(content);

        switch (figure)
        {
            case ShapeFigure.Square { Path: var path }:
                _ = content.Rectangle(path.Left, path.Bottom, path.Width, path.Height);
                pen.PaintClosed(content);
                break;
            case ShapeFigure.Circle { Path: var path }:
                LineEndings.Ellipse(content, new PdfPoint((path.Left + path.Right) / 2, (path.Bottom + path.Top) / 2), path.Width / 2, path.Height / 2);
                pen.PaintClosed(content);
                break;
            case ShapeFigure.Polygon { Points: var points }:
                LineEndings.Trace(content, points, isClosed: true);
                pen.PaintClosed(content);
                break;

            // The others are lines alone: with none, nothing of them shows.
            case ShapeFigure.Line line when pen.Strokes:
                Draw(content, line, pen);
                break;
            case ShapeFigure.Polyline polyline when pen.Strokes:
                Draw(content, polyline, pen);
                break;
            case ShapeFigure.Ink { Strokes: var strokes } when pen.Strokes:
                _ = content.SetLineCap(PdfLineCap.Round).SetLineJoin(PdfLineJoin.Round);

                foreach (var stroke in strokes)
                {
                    if (IsDot(stroke))
                    {
                        // Its round ends show it, but not in pdf.js where the line has no length at all.
                        var (x, y) = (stroke[0].X, stroke[0].Y);
                        _ = content.MoveTo(x - (DotLength / 2), y).LineTo(x + (DotLength / 2), y);
                    }
                    else
                    {
                        LineEndings.Trace(content, stroke, isClosed: false);
                    }
                }

                _ = content.Stroke();
                break;
            case ShapeFigure.Line or ShapeFigure.Polyline or ShapeFigure.Ink:
                break;
        }
    }

    /// <summary>Tells whether the points of a stroke are one place as they are written.</summary>
    private static bool IsDot(IReadOnlyList<PdfPoint> stroke)
    {
        var place = ContentNumber.Written(stroke[0]);

        foreach (var point in stroke)
        {
            if (ContentNumber.Written(point) != place)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gives where the caption of <paramref name="line"/> is centered, and the way the line goes there.</summary>
    public static (PdfPoint Middle, (double X, double Y) Along) MiddleOf(ShapeFigure.Line line, double width)
    {
        var laid = new LaidLine(line, width);
        return (laid.Middle, laid.Along);
    }

    /// <summary>
    /// Gives how far the caption of <paramref name="line"/> may go from its middle, either way, before it meets a line that leads to it, and how far those go
    /// past it; without end, and 0, where there is none.
    /// </summary>
    public static (double Beside, double Past) LeadersOf(ShapeFigure.Line line, double width)
    {
        var laid = new LaidLine(line, width);
        return laid.Leaders.Length == 0
            ? (double.PositiveInfinity, 0)
            : (Math.Min(Distance(laid.Middle, laid.Start), Distance(laid.Middle, laid.End)) - (width / 2), Distance(laid.End, laid.Leaders[1].To));
    }

    /// <summary>Gives how much of a line shows between its endings, which its caption takes some of.</summary>
    public static double RoomOf(ShapeFigure.Line line, double width)
    {
        var laid = new LaidLine(line, width);
        return laid.To - laid.From;
    }

    private static void Draw(PdfContentWriter content, ShapeFigure.Line line, ShapePen pen)
    {
        var laid = new LaidLine(line, pen.Width);
        var gap = line.Caption?.Gap ?? 0;
        var any = laid.Leaders.Length > 0;

        foreach (var (from, to) in laid.Leaders)
        {
            _ = content.MoveTo(from.X, from.Y).LineTo(to.X, to.Y);
        }

        if (gap > 0)
        {
            var half = (laid.From + laid.To) / 2;
            Piece(laid.From, half - (gap / 2));
            Piece(half + (gap / 2), laid.To);
        }
        else
        {
            Piece(laid.From, laid.To);
        }

        if (any)
        {
            _ = content.Stroke();
        }

        End(content, pen, (line.StartEnding, laid.Start, laid.End), (line.EndEnding, laid.End, laid.Start));

        void Piece(double from, double to)
        {
            // Nothing is left of a line shorter than its two endings.
            if (from < to)
            {
                var (start, end) = (laid.At(from), laid.At(to));
                _ = content.MoveTo(start.X, start.Y).LineTo(end.X, end.Y);
                any = true;
            }
        }
    }

    private static void Draw(PdfContentWriter content, ShapeFigure.Polyline polyline, ShapePen pen)
    {
        var points = polyline.Points;
        var (first, last) = (AfterStart(points), BeforeEnd(points));
        var (setStart, setEnd) = (LineEndings.SetbackOf(polyline.StartEnding, pen.Width), LineEndings.SetbackOf(polyline.EndEnding, pen.Width));

        // One segment alone gives way at both ends, and shows nothing where they meet.
        if (first <= last || setStart + setEnd < Distance(points[0], points[^1]))
        {
            var path = new List<PdfPoint>(points.Count) { Toward(points[0], points[first], setStart) };

            for (var i = first; i <= last; i++)
            {
                path.Add(points[i]);
            }

            path.Add(Toward(points[^1], points[last], setEnd));
            LineEndings.Trace(content, path, isClosed: false);
            _ = content.Stroke();
        }

        End(content, pen, (polyline.StartEnding, points[0], points[first]), (polyline.EndEnding, points[^1], points[last]));
    }

    /// <summary>Draws what a line is ended with, each from the point its last segment comes from.</summary>
    private static void End(
        PdfContentWriter content, ShapePen pen, (PdfLineEnding Ending, PdfPoint Tip, PdfPoint From) start, (PdfLineEnding Ending, PdfPoint Tip, PdfPoint From) end)
    {
        if (pen.Dashes.Count > 0 && (start.Ending != PdfLineEnding.None || end.Ending != PdfLineEnding.None))
        {
            _ = content.SetDash([]);
        }

        LineEndings.Draw(content, start.Ending, start.Tip, start.From, pen.Width, pen.Fill is not null);
        LineEndings.Draw(content, end.Ending, end.Tip, end.From, pen.Width, pen.Fill is not null);
    }

    /// <summary>Gives the first point of a line that is not where it starts: points given twice give it no direction.</summary>
    private static int AfterStart(IReadOnlyList<PdfPoint> points)
    {
        var at = 1;

        while (points[at] == points[0])
        {
            at++;
        }

        return at;
    }

    private static int BeforeEnd(IReadOnlyList<PdfPoint> points)
    {
        var at = points.Count - 2;

        while (points[at] == points[^1])
        {
            at--;
        }

        return at;
    }

    private static double Distance(PdfPoint from, PdfPoint to) => double.Hypot(to.X - from.X, to.Y - from.Y);

    /// <summary>Gives the point <paramref name="length"/> from <paramref name="from"/> on the way to <paramref name="to"/>, and no further than it.</summary>
    private static PdfPoint Toward(PdfPoint from, PdfPoint to, double length)
    {
        var (x, y) = DrawnBounds.Direction(from, to);
        return length < Distance(from, to) ? new PdfPoint(from.X + (x * length), from.Y + (y * length)) : to;
    }

    /// <summary>A line where it is drawn: moved from the points it measures by the lines that lead to it, less what its endings take.</summary>
    private readonly struct LaidLine
    {
        public LaidLine(ShapeFigure.Line line, double width)
        {
            Along = DrawnBounds.Direction(line.Start, line.End);
            var (x, y) = Along;

            if (line.LeaderLength == 0)
            {
                (Start, End, Leaders) = (line.Start, line.End, []);
            }
            else
            {
                var side = Math.Sign(line.LeaderLength);
                var (near, far) = (side * line.LeaderOffset, (side * line.LeaderOffset) + line.LeaderLength);

                // To the outer edge of the line at least, for a corner without a notch.
                var past = far + (side * Math.Max(line.LeaderExtension, width / 2));
                (Start, End) = (Left(line.Start, far), Left(line.End, far));
                Leaders = [(Left(line.Start, near), Left(line.Start, past)), (Left(line.End, near), Left(line.End, past))];
            }

            From = LineEndings.SetbackOf(line.StartEnding, width);
            To = Distance(Start, End) - LineEndings.SetbackOf(line.EndEnding, width);

            PdfPoint Left(PdfPoint point, double by) => new(point.X - (y * by), point.Y + (x * by));
        }

        /// <summary>Gets the way the line goes, one unit long.</summary>
        public (double X, double Y) Along { get; }

        public PdfPoint Start { get; }

        public PdfPoint End { get; }

        /// <summary>Gets the two lines that lead to it; none where it is between its points.</summary>
        public (PdfPoint From, PdfPoint To)[] Leaders { get; }

        /// <summary>Gets how far from <see cref="Start"/> the line starts to show, and stops to.</summary>
        public double From { get; }

        public double To { get; }

        /// <summary>Gets the middle of what shows.</summary>
        public PdfPoint Middle => At((From + To) / 2);

        /// <summary>Gives the point of the line so far from its start.</summary>
        public PdfPoint At(double length) => new(Start.X + (Along.X * length), Start.Y + (Along.Y * length));
    }
}
