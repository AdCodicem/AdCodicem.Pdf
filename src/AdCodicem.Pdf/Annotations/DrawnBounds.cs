using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The smallest upright rectangle that holds all that strokes and fills paint, gathered as they are laid.</summary>
internal struct DrawnBounds
{
    /// <summary>The miter limit of a content that sets none: a join sharper than this is cut (ISO 32000-2, 8.4.3.5).</summary>
    private const double MiterLimit = 10;

    private double _left = double.PositiveInfinity;
    private double _bottom = double.PositiveInfinity;
    private double _right = double.NegativeInfinity;
    private double _top = double.NegativeInfinity;

    /// <summary>Initializes bounds that hold nothing.</summary>
    public DrawnBounds()
    {
    }

    /// <summary>Holds a disc.</summary>
    /// <param name="center">Its center.</param>
    /// <param name="radius">Its radius: half a line's width, for a point a line goes through.</param>
    public void Include(PdfPoint center, double radius)
    {
        _left = Math.Min(_left, center.X - radius);
        _bottom = Math.Min(_bottom, center.Y - radius);
        _right = Math.Max(_right, center.X + radius);
        _top = Math.Max(_top, center.Y + radius);
    }

    /// <summary>Holds a line stroked through <paramref name="points"/>, with the points its mitered joins make.</summary>
    /// <param name="points">The points, one at least.</param>
    /// <param name="isClosed">Whether the last is joined to the first.</param>
    /// <param name="width">The line's width.</param>
    public void Include(IReadOnlyList<PdfPoint> points, bool isClosed, double width)
    {
        // A point given twice in a row is one corner.
        var corners = new List<PdfPoint>(points.Count);

        foreach (var point in points)
        {
            Include(point, width / 2);

            if (corners.Count == 0 || corners[^1] != point)
            {
                corners.Add(point);
            }
        }

        if (isClosed && corners.Count > 1 && corners[0] == corners[^1])
        {
            corners.RemoveAt(corners.Count - 1);
        }

        for (var i = isClosed ? 0 : 1; i < corners.Count - (isClosed ? 0 : 1); i++)
        {
            Join(corners[(i + corners.Count - 1) % corners.Count], corners[i], corners[(i + 1) % corners.Count], width / 2);
        }
    }

    /// <summary>Gives the rectangle.</summary>
    public readonly PdfRectangle ToRectangle() => new(_left, _bottom, _right, _top);

    /// <summary>Holds the tip of the join at <paramref name="corner"/>, where it is mitered.</summary>
    private void Join(PdfPoint before, PdfPoint corner, PdfPoint after, double half)
    {
        var (backX, backY) = Direction(corner, before);
        var (onX, onY) = Direction(corner, after);

        // The sum of the two ways out of the corner points inside it, and is twice the cosine of half its angle long.
        var (x, y) = (backX + onX, backY + onY);
        var cosine = Math.Min(double.Hypot(x, y) / 2, 1);
        var sine = Math.Sqrt(1 - (cosine * cosine));

        if (cosine > 0 && sine * MiterLimit >= 1)
        {
            var reach = half / sine / (2 * cosine);
            Include(new PdfPoint(corner.X - (x * reach), corner.Y - (y * reach)), 0);
        }
    }

    /// <summary>Gives the way from <paramref name="from"/> to <paramref name="to"/>, one unit long: rightward where they are one point.</summary>
    internal static (double X, double Y) Direction(PdfPoint from, PdfPoint to)
    {
        var (x, y) = (to.X - from.X, to.Y - from.Y);
        var length = double.Hypot(x, y);
        return length > 0 ? (x / length, y / length) : (1, 0);
    }
}
