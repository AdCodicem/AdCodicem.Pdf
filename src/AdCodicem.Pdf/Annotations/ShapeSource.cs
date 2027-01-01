using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The geometry and the pen of a shape a file has, to draw the appearance it lacks: what <see cref="ShapeDrawing"/> draws.
/// </summary>
/// <param name="Figure">The geometry.</param>
/// <param name="Pen">What it is drawn with.</param>
/// <param name="Area">
/// The annotation's <c>/Rect</c>; null where that has no width or no height, as a level line's may, which a rectangle's and an ellipse's always have. The others
/// may be drawn past it (<see cref="ShapeDrawing.BoundsOf"/>), and are then to be given one that holds them.
/// </param>
/// <param name="Caption">What is written along a line; null for nothing.</param>
/// <param name="IsCaptionBeside">Whether the file asks for the caption beside the line (<c>/CP /Top</c>), not in it.</param>
/// <param name="IsApproximated">Whether the file asks for what is not drawn: a cloudy, beveled, inset or underlined border, or a caption moved.</param>
internal sealed record ShapeSource(ShapeFigure Figure, ShapePen Pen, PdfRectangle? Area, string? Caption, bool IsCaptionBeside, bool IsApproximated)
{
    /// <summary>
    /// The farthest a coordinate, a width or a length read is drawn: past it no page reaches, whose sides are of a few thousand units, and what is
    /// computed from it stays a number a reader holds. It is no guard a caller lifts: a page that showed such a shape would be a thousand times wider than any.
    /// </summary>
    private const double Farthest = 1e12;

    /// <summary>Reads the shape <paramref name="source"/> is; null where it is none, or does not say where it lies.</summary>
    /// <param name="source">The annotation's dictionary.</param>
    /// <param name="values">What reads the values annotations of its page may share.</param>
    public static ShapeSource? Read(PdfDictionary source, AnnotationValues values)
    {
        if (AnnotationReader.AreaOf(source.GetArray(AnnotationKeys.Rect)) is not { } area || !IsNear([new(area.Left, area.Bottom), new(area.Right, area.Top)]))
        {
            return null;
        }

        var width = AnnotationReader.WidthOf(source);

        if (width > Farthest || FigureOf(source, values, area, width) is not { } figure)
        {
            return null;
        }

        // A color not given is black, as pdf.js draws it; one of no component is none.
        var color = source.GetArray(AnnotationKeys.C) is null ? PdfColor.Black : AnnotationReader.ColorOf(source.GetArray(AnnotationKeys.C));
        var border = source.GetDictionary(ShapeKeys.BS);
        var style = border.GetName(ShapeKeys.S)?.Value ?? "S";
        var fill = figure is ShapeFigure.Ink ? null : AnnotationReader.ColorOf(source.GetArray(ShapeKeys.IC));
        var caption = figure is ShapeFigure.Line && source.GetBoolean(ShapeKeys.Cap, false) && values.Text(source, AnnotationKeys.Contents) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;

        return new ShapeSource(figure, new ShapePen(width, color, fill, DashesOf(source, values)), ContentNumber.IsWrittenEmpty(area) ? null : area, caption, source.GetName(ShapeKeys.CP) == ShapeKeys.Top, IsApproximated:
            source.GetDictionary(ShapeKeys.BE).GetName(ShapeKeys.S)?.Value == "C"
            || style is not ("S" or "D")
            || (caption is not null && source.GetArray(ShapeKeys.CO) is not null));
    }

    private static ShapeFigure? FigureOf(PdfDictionary source, AnnotationValues values, PdfRectangle area, double width)
    {
        switch (source.GetName(PdfName.Subtype)?.Value)
        {
            case "Square" when !ContentNumber.IsWrittenEmpty(area):
                return new ShapeFigure.Square(PathOf(source, area, width));
            case "Circle" when !ContentNumber.IsWrittenEmpty(area):
                return new ShapeFigure.Circle(PathOf(source, area, width));
            case "Line":
                return AnnotationReader.PointsOf(source.GetRaw(ShapeKeys.L), values) is { Count: 2 } two && ShapeFigure.Written(two) is var ends && ends[0] != ends[1] && IsNear(ends)
                    ? new ShapeFigure.Line(ends[0], ends[1], Ending(0), Ending(1))
                    {
                        LeaderLength = Length(ShapeKeys.LL, -Farthest),
                        LeaderExtension = Length(ShapeKeys.LLE, 0),
                        LeaderOffset = Length(ShapeKeys.LLO, 0),
                    }
                    : null;
            case "Polygon":
                return Vertices(source, values) is { } corners ? new ShapeFigure.Polygon(corners) : null;
            case "PolyLine":
                return Vertices(source, values) is { } points ? new ShapeFigure.Polyline(points, Ending(0), Ending(1)) : null;
            case "Ink":
                return Strokes(source, values) is { Count: > 0 } strokes ? new ShapeFigure.Ink(strokes) : null;
            default:
                return null;
        }

        PdfLineEnding Ending(int at) => AnnotationReader.EndingOf(source.GetArray(ShapeKeys.LE), at);

        double Length(PdfName key, double least) => source.GetNumber(key) is { } length && length >= least && length <= Farthest ? length : 0;
    }

    /// <summary>Gives the strokes that are drawn, read once for the annotations that name one list.</summary>
    private static List<IReadOnlyList<PdfPoint>> Strokes(PdfDictionary source, AnnotationValues values) => values.Once(source.GetRaw(ShapeKeys.InkList), "strokes drawn", list =>
    {
        var strokes = new List<IReadOnlyList<PdfPoint>>();
        var named = new HashSet<PdfObjectId>();

        foreach (var stroke in list.AsArray() ?? [])
        {
            // A stroke the list names twice is one: a few bytes would each draw all its points again.
            if (stroke is PdfReference reference && !named.Add(reference.Target()))
            {
                continue;
            }

            if (AnnotationReader.PointsOf(stroke, values) is { Count: > 0 } points && IsNear(points))
            {
                strokes.Add(points);
            }
        }

        return strokes;
    })!;

    private static IReadOnlyList<PdfPoint>? Vertices(PdfDictionary source, AnnotationValues values) => values.Once(source.GetRaw(ShapeKeys.Vertices), "vertices drawn", list =>
    {
        var points = ShapeFigure.Written(AnnotationReader.PointsOf(list, values));
        return points.Any(point => point != points[0]) && IsNear(points) ? points : null;
    });

    /// <summary>
    /// Gives what the middle of the border follows: within <paramref name="area"/> by half the border's width, or by what <c>/RD</c> says where that is
    /// more. Acrobat's says that half, and a cloudy border's how far its puffs go as well.
    /// </summary>
    private static PdfRectangle PathOf(PdfDictionary source, PdfRectangle area, double width)
    {
        var path = ShapeFigure.Within(area, width);

        if (source.GetArray(ShapeKeys.RD) is not { Count: 4 } given || AnnotationReader.PointsOf(given) is not { Count: 2 } sides || !IsNear(sides))
        {
            return path;
        }

        var (left, bottom) = (Math.Max(path.Left, area.Left + sides[0].X), Math.Max(path.Bottom, area.Bottom + sides[0].Y));
        var (right, top) = (Math.Min(path.Right, area.Right - sides[1].X), Math.Min(path.Top, area.Top - sides[1].Y));
        return left < right && bottom < top ? new PdfRectangle(left, bottom, right, top) : path;
    }

    /// <summary>
    /// Gives the dashes a file asks for: those of its border's style, or of its older form; none where they would draw nothing. Each is read once for the
    /// annotations that share it.
    /// </summary>
    private static double[] DashesOf(PdfDictionary source, AnnotationValues values)
    {
        if (source.GetDictionary(ShapeKeys.BS) is null)
        {
            return values.Once(source.GetRaw(ShapeKeys.Border), "dashes", older => older.AsArray() is { Count: > 3 } border ? Lengths(border[3]) : [])!;
        }

        return values.Once(source.GetRaw(ShapeKeys.BS), "dashes", style => style.AsDictionary() is var border && border.GetName(ShapeKeys.S)?.Value == "D"
            ? border.GetRaw(ShapeKeys.D) is { } dashes ? Lengths(dashes) : [3]
            : [])!;

        double[] Lengths(PdfObject given) => values.Once(given, "lengths", static given =>
        {
            var dashes = given.AsArray();
            var lengths = new double[dashes?.Count ?? 0];

            for (var i = 0; i < lengths.Length; i++)
            {
                if (dashes![i].AsNumber() is not (>= 0 and <= Farthest and var length))
                {
                    return [];
                }

                lengths[i] = length;
            }

            return Array.Exists(lengths, static length => !ContentNumber.IsWrittenZero(length)) ? lengths : [];
        })!;
    }

    private static bool IsNear(IReadOnlyList<PdfPoint> points)
    {
        foreach (var point in points)
        {
            if (Math.Abs(point.X) > Farthest || Math.Abs(point.Y) > Farthest)
            {
                return false;
            }
        }

        return true;
    }
}
