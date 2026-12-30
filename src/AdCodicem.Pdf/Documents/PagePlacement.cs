using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Where a page drawn on another lies there: what its links and the destinations that lead to it follow.</summary>
/// <param name="Matrix">What takes the page's default user space to the other's.</param>
/// <param name="Bounds">Where its visible area lies.</param>
internal readonly record struct PagePlacement(ContentMatrix Matrix, PdfRectangle Bounds)
{
    private static readonly PdfName BorderKey = PdfName.Get("Border");
    private static readonly PdfName BorderStyle = PdfName.Get("BS");
    private static readonly PdfName D = PdfName.Get("D");
    private static readonly PdfName Fit = PdfName.Get("Fit");
    private static readonly PdfName FitB = PdfName.Get("FitB");
    private static readonly PdfName FitBH = PdfName.Get("FitBH");
    private static readonly PdfName FitBV = PdfName.Get("FitBV");
    private static readonly PdfName FitH = PdfName.Get("FitH");
    private static readonly PdfName FitR = PdfName.Get("FitR");
    private static readonly PdfName FitV = PdfName.Get("FitV");
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");
    private static readonly PdfName Rect = PdfName.Get("Rect");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName W = PdfName.Get("W");
    private static readonly PdfName Xyz = PdfName.Get("XYZ");

    /// <summary>The most numbers a link's <c>/QuadPoints</c> may hold and be carried: eight for each line it covers, of ten thousand.</summary>
    /// <remarks>A valid link may hold more: it is carried without its areas, and <see cref="SheetWriter"/> reports it.</remarks>
    public const int MaxQuadPoints = 80_000;

    /// <summary>How much longer a length of the page is where it lies.</summary>
    private double Scale => Math.Sqrt(Math.Abs((Matrix.A * Matrix.D) - (Matrix.B * Matrix.C)));

    /// <summary>Gets whether the page changes size where it lies, and the borders of its links with it.</summary>
    public bool ScalesBorders => Math.Abs(Scale - 1) > 1e-9;

    /// <summary>Whether the page is turned a quarter: across it is up and down where it lies.</summary>
    private bool IsTurned => Math.Abs(Matrix.A) < Math.Abs(Matrix.B);

    /// <summary>
    /// Gives explicit destination <paramref name="source"/> (ISO 32000-1, Table 151), which leads to the page, as one that shows the same
    /// place on page <paramref name="target"/> of the output, where the page lies.
    /// </summary>
    /// <remarks>
    /// What fits the page fits where it lies. A position left out, which a viewer takes for the one it shows, is the page's edge: the one
    /// shown may be another page's. The magnification is kept.
    /// </remarks>
    public PdfArray Destination(PdfObjectId target, PdfArray source)
    {
        var page = PdfObjectCopier.Own(target);
        var fit = source.Count > 1 ? source[1].Resolve() as PdfName : null;

        if (fit == Fit || fit == FitB)
        {
            return Rectangle(page, Bounds);
        }

        if (fit == FitR)
        {
            return Number(source, 2) is { } left && Number(source, 3) is { } bottom && Number(source, 4) is { } right && Number(source, 5) is { } top
                ? Rectangle(page, Matrix.Apply(new PdfRectangle(left, bottom, right, top)))
                : Rectangle(page, Bounds);
        }

        if (fit == FitH || fit == FitBH)
        {
            return Edge(page, IsTurned ? fit == FitH ? FitV : FitBV : fit, Place(null, Number(source, 2)), isAcross: IsTurned);
        }

        if (fit == FitV || fit == FitBV)
        {
            return Edge(page, IsTurned ? fit == FitV ? FitH : FitBH : fit, Place(Number(source, 2), null), isAcross: !IsTurned);
        }

        var (x, y) = fit == Xyz ? Place(Number(source, 2), Number(source, 3)) : (Bounds.Left, Bounds.Top);
        var zoom = fit == Xyz ? Number(source, 4) : null;
        return new PdfArray([page, Xyz, ContentMatrix.Number(x, 4), ContentMatrix.Number(y, 4), zoom is { } factor ? new PdfReal(factor) : PdfNull.Instance]);
    }

    /// <summary>
    /// Gives where link <paramref name="link"/> lies, no further than the page's visible area, past which another page may lie: its rectangle, and the areas it covers where it says them, null where it does not or
    /// where they cannot be read, which leaves the whole rectangle to click.
    /// </summary>
    /// <returns>False where its rectangle cannot be read, or lies outside the visible area.</returns>
    public bool TryPlace(PdfDictionary link, out PdfArray rectangle, out PdfArray? quadPoints)
    {
        rectangle = [];
        quadPoints = null;

        if (link.Get(Rect) is not PdfArray { Count: 4 } sides
            || Number(sides, 0) is not { } left || Number(sides, 1) is not { } bottom || Number(sides, 2) is not { } right || Number(sides, 3) is not { } top)
        {
            return false;
        }

        var area = Matrix.Apply(new PdfRectangle(left, bottom, right, top));

        if (IsHidden(area.Left, area.Bottom, area.Right, area.Top))
        {
            return false;
        }

        var (from, to) = (Shown(area.Left, area.Bottom), Shown(area.Right, area.Top));
        rectangle = ContentMatrix.ToArray(new PdfRectangle(from.X, from.Y, to.X, to.Y));

        if (link.Get(QuadPoints) is not PdfArray { Count: > 0 and <= MaxQuadPoints } points)
        {
            return true;
        }

        // Eight numbers an area: one cut short lacks some, and none of them can be told from another.
        var placed = new PdfArray(points.Count);

        Span<(double X, double Y)> corners = stackalloc (double, double)[4];

        for (var i = 0; i < points.Count; i += 8)
        {
            for (var corner = 0; corner < corners.Length; corner++)
            {
                if (Number(points, i + (2 * corner)) is not { } x || Number(points, i + (2 * corner) + 1) is not { } y)
                {
                    return true;
                }

                corners[corner] = Matrix.Apply(x, y);
            }

            var (a, b, c, d) = (corners[0], corners[1], corners[2], corners[3]);

            if (IsHidden(
                Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)),
                Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)),
                Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)),
                Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y))))
            {
                continue;
            }

            foreach (var (x, y) in corners)
            {
                var shown = Shown(x, y);
                placed.Add(ContentMatrix.Number(shown.X, 4));
                placed.Add(ContentMatrix.Number(shown.Y, 4));
            }
        }

        quadPoints = placed.Count > 0 ? placed : null;
        return true;
    }

    /// <summary>
    /// Gives the entries that say how wide the border of link <paramref name="link"/> is, and how it is dashed, as they are where its page
    /// lies: those it has, and that can be read. None where the page keeps its size.
    /// </summary>
    /// <remarks>
    /// A border left to its default stays so: 1 point by ISO 32000-1, none in Acrobat and pdf.js, where one written would show.
    /// </remarks>
    public IEnumerable<KeyValuePair<PdfName, PdfObject>> Borders(PdfDictionary link)
    {
        if (!ScalesBorders)
        {
            yield break;
        }

        if (link.Get(BorderKey) is PdfArray border && Scaled(border, dashesAt: 3) is { } lengths)
        {
            yield return new(BorderKey, lengths);
        }

        if (link.Get(BorderStyle) is PdfDictionary style)
        {
            // What a style says, and nothing else: another entry may name an object of the source.
            var written = new PdfDictionary(3);
            written.Set(W, ContentMatrix.Number((style.Get(W).AsNumber() ?? 1) * Scale, 4));

            if (style.Get(S) is PdfName kind)
            {
                written.Set(S, kind);
            }

            if (style.Get(D) is PdfArray dashes && Scaled(dashes, dashesAt: int.MaxValue) is { } pattern)
            {
                written.Set(D, pattern);
            }

            yield return new(BorderStyle, written);
        }
    }

    /// <summary>
    /// Gives lengths where the page lies, the one at <paramref name="dashesAt"/> being a list of them; null where one of them cannot be read.
    /// </summary>
    private PdfArray? Scaled(PdfArray lengths, int dashesAt)
    {
        var scaled = new PdfArray(lengths.Count);

        for (var at = 0; at < lengths.Count; at++)
        {
            if (Number(lengths, at) is { } length)
            {
                scaled.Add(ContentMatrix.Number(length * Scale, 4));
            }
            else if (at == dashesAt && lengths[at].AsArray() is { } dashes && Scaled(dashes, int.MaxValue) is { } pattern)
            {
                scaled.Add(pattern);
            }
            else
            {
                return null;
            }
        }

        return scaled;
    }

    /// <summary>Whether nothing of an area is in the visible one.</summary>
    private bool IsHidden(double left, double bottom, double right, double top) =>
        right <= Bounds.Left || left >= Bounds.Right || top <= Bounds.Bottom || bottom >= Bounds.Top;

    /// <summary>Gives the point of the visible area nearest to one.</summary>
    private (double X, double Y) Shown(double x, double y) =>
        (Math.Clamp(x, Bounds.Left, Bounds.Right), Math.Clamp(y, Bounds.Bottom, Bounds.Top));

    private static PdfArray Edge(PdfObject page, PdfName fit, (double X, double Y) place, bool isAcross) =>
        new([page, fit, ContentMatrix.Number(isAcross ? place.X : place.Y, 4)]);

    private static PdfArray Rectangle(PdfObject page, PdfRectangle area)
    {
        var destination = new PdfArray(6) { page, FitR };

        foreach (var side in ContentMatrix.ToArray(area))
        {
            destination.Add(side);
        }

        return destination;
    }

    /// <summary>Gives a number of the file that is finite; null for anything else.</summary>
    private static double? Number(PdfArray array, int at) =>
        at < array.Count && array[at].AsNumber() is { } number && double.IsFinite(number) ? number : null;

    /// <summary>Gives where a point of the page lies, a coordinate it lacks being the page's left edge, or its top one, as it lies.</summary>
    private (double X, double Y) Place(double? x, double? y)
    {
        var (across, up) = Matrix.Apply(x ?? 0, y ?? 0);
        return IsTurned
            ? (y is null ? Bounds.Left : across, x is null ? Bounds.Top : up)
            : (x is null ? Bounds.Left : across, y is null ? Bounds.Top : up);
    }
}
