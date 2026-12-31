using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A transformation of a page's coordinates, as PDF writes one (ISO 32000-1, 8.3.3): x' = a·x + c·y + e, y' = b·x + d·y + f. Those the
/// library makes for a page scale alike in both directions and turn by quarters, so that an upright rectangle stays one.
/// </summary>
internal readonly record struct PageMatrix(double A, double B, double C, double D, double E, double F)
{
    /// <summary>Gets the transformation that changes nothing.</summary>
    public static PageMatrix Identity { get; } = new(1, 0, 0, 1, 0, 0);

    /// <summary>Gets a value indicating whether the axes are exchanged: a turn by one quarter or three.</summary>
    public bool ExchangesAxes => A == 0 && D == 0;

    /// <summary>Gets how many quarters, clockwise, the axes are turned by: 0 to 3.</summary>
    public int Quarters => this switch
    {
        { A: > 0 } => 0,
        { B: < 0 } => 1,
        { A: < 0 } => 2,
        _ => 3,
    };

    /// <summary>Gets how much longer a length becomes.</summary>
    public double Scale => Math.Sqrt(Math.Abs((A * D) - (B * C)));

    /// <summary>Gives the turn by <paramref name="quarters"/>, 0 to 3, clockwise about the origin.</summary>
    public static PageMatrix Turn(int quarters) => quarters switch
    {
        0 => Identity,
        1 => new(0, -1, 1, 0, 0, 0),
        2 => new(-1, 0, 0, -1, 0, 0),
        _ => new(0, 1, -1, 0, 0, 0),
    };

    /// <summary>Gives the transformation that moves by <paramref name="x"/> and <paramref name="y"/>.</summary>
    public static PageMatrix Translation(double x, double y) => new(1, 0, 0, 1, x, y);

    /// <summary>Gives the transformation that scales by <paramref name="factor"/> from the origin.</summary>
    public static PageMatrix Scaling(double factor) => new(factor, 0, 0, factor, 0, 0);

    /// <summary>
    /// Gives the transformation from a page's own units to the page as its reader sees it: in points, turned, the lower left corner of
    /// <paramref name="visible"/> once turned at the origin.
    /// </summary>
    /// <param name="visible">The part of the page shown, in its own units.</param>
    /// <param name="rotation">The page's rotation.</param>
    /// <param name="userUnit">The size of the page's unit, in points.</param>
    public static PageMatrix ToDisplay(PdfRectangle visible, PdfPageRotation rotation, double userUnit)
    {
        var turned = rotation.Value switch
        {
            90 => new PageMatrix(0, -1, 1, 0, -visible.Bottom, visible.Right),
            180 => new PageMatrix(-1, 0, 0, -1, visible.Right, visible.Top),
            270 => new PageMatrix(0, 1, -1, 0, visible.Top, -visible.Left),
            _ => Translation(-visible.Left, -visible.Bottom),
        };
        return turned.Then(Scaling(userUnit));
    }

    /// <summary>
    /// Gives the transformation that undoes <see cref="ToDisplay"/>: what draws under it draws upright, in points, from the lower left
    /// corner of <paramref name="visible"/> as shown.
    /// </summary>
    /// <remarks>
    /// Written as it is, not as <see cref="Inverse"/> gives it, which divides by the square of the unit: a file's may be such that the square
    /// is infinite, or 0.
    /// </remarks>
    /// <param name="visible">The part of the page shown, in its own units.</param>
    /// <param name="rotation">The page's rotation.</param>
    /// <param name="userUnit">The size of the page's unit, in points.</param>
    public static PageMatrix FromDisplay(PdfRectangle visible, PdfPageRotation rotation, double userUnit)
    {
        var units = 1 / userUnit;
        return rotation.Value switch
        {
            90 => new(0, units, -units, 0, visible.Right, visible.Bottom),
            180 => new(-units, 0, 0, -units, visible.Right, visible.Top),
            270 => new(0, -units, units, 0, visible.Left, visible.Top),
            _ => new(units, 0, 0, units, visible.Left, visible.Bottom),
        };
    }

    /// <summary>Gives this transformation followed by <paramref name="next"/>.</summary>
    public PageMatrix Then(PageMatrix next) => new(
        (A * next.A) + (B * next.C),
        (A * next.B) + (B * next.D),
        (C * next.A) + (D * next.C),
        (C * next.B) + (D * next.D),
        (E * next.A) + (F * next.C) + next.E,
        (E * next.B) + (F * next.D) + next.F);

    /// <summary>Gives the transformation that undoes this one, whose scale is not 0.</summary>
    public PageMatrix Inverse()
    {
        var determinant = (A * D) - (B * C);
        return new(
            D / determinant,
            -B / determinant,
            -C / determinant,
            A / determinant,
            ((C * F) - (D * E)) / determinant,
            ((B * E) - (A * F)) / determinant);
    }

    /// <summary>Gives where a point goes.</summary>
    public (double X, double Y) Apply(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    /// <summary>Gives where an upright rectangle goes, upright still, its corners no farther than a reader holds.</summary>
    public PdfRectangle Apply(PdfRectangle box)
    {
        var (x1, y1) = Apply(box.Left, box.Bottom);
        var (x2, y2) = Apply(box.Right, box.Top);
        return new PdfRectangle(Held(x1), Held(y1), Held(x2), Held(y2));
    }

    /// <summary>Gives the smallest upright rectangle that holds <paramref name="box"/> once it went through this transformation, which may turn it by any angle.</summary>
    public PdfRectangle BoundsOf(PdfRectangle box)
    {
        ReadOnlySpan<(double X, double Y)> corners = [Apply(box.Left, box.Bottom), Apply(box.Right, box.Bottom), Apply(box.Left, box.Top), Apply(box.Right, box.Top)];
        var (left, bottom, right, top) = (double.MaxValue, double.MaxValue, double.MinValue, double.MinValue);

        foreach (var (x, y) in corners)
        {
            (left, bottom, right, top) = (Math.Min(left, x), Math.Min(bottom, y), Math.Max(right, x), Math.Max(top, y));
        }

        return new PdfRectangle(Held(left), Held(bottom), Held(right), Held(top));
    }

    /// <summary>Gives a coordinate no farther than a reader holds.</summary>
    public static double Held(double value) => Math.Clamp(value, -ContentNumber.Largest, ContentNumber.Largest);

    /// <summary>Has what <paramref name="content"/> draws next go through this transformation, 0 where it holds what is no number.</summary>
    public void ApplyTo(PdfContentWriter content)
    {
        _ = content.Transform(Written(A), Written(B), Written(C), Written(D), Written(E), Written(F));

        static double Written(double value) => double.IsNaN(value) ? 0 : Held(value);
    }

    /// <summary>Gives the first coordinate of where a point goes, null where the one it comes from is.</summary>
    public double? X(double? x = null, double? y = null) => ExchangesAxes ? (C * y) + E : (A * x) + E;

    /// <summary>Gives the second coordinate of where a point goes, null where the one it comes from is.</summary>
    public double? Y(double? x = null, double? y = null) => ExchangesAxes ? (B * x) + F : (D * y) + F;
}
