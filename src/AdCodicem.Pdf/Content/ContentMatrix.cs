using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// A matrix that takes coordinates to others (ISO 32000-1, 8.3.3), in the order content writes one: <c>x' = ax + cy + e</c> and
/// <c>y' = bx + dy + f</c>.
/// </summary>
internal readonly record struct ContentMatrix(double A, double B, double C, double D, double E, double F)
{
    /// <summary>The matrix that leaves coordinates as they are.</summary>
    public static readonly ContentMatrix Identity = new(1, 0, 0, 1, 0, 0);

    /// <summary>
    /// Gives the matrix that takes a page's default user space to the page as its reader sees it: turned as <c>/Rotate</c> asks, in
    /// points whatever its <c>/UserUnit</c>, the lower-left corner of its crop box at the origin.
    /// </summary>
    public static ContentMatrix OfPage(PdfPage page)
    {
        var box = page.CropBox;
        var unit = page.UserUnit;

        return page.Rotate.Value switch
        {
            90 => new(0, -unit, unit, 0, -unit * box.Bottom, unit * box.Right),
            180 => new(-unit, 0, 0, -unit, unit * box.Right, unit * box.Top),
            270 => new(0, unit, -unit, 0, unit * box.Top, -unit * box.Left),
            _ => new(unit, 0, 0, unit, -unit * box.Left, -unit * box.Bottom),
        };
    }

    /// <summary>Gives the matrix that applies this one, then <paramref name="next"/>.</summary>
    public ContentMatrix Then(in ContentMatrix next) => new(
        (A * next.A) + (B * next.C),
        (A * next.B) + (B * next.D),
        (C * next.A) + (D * next.C),
        (C * next.B) + (D * next.D),
        (E * next.A) + (F * next.C) + next.E,
        (E * next.B) + (F * next.D) + next.F);

    /// <summary>Gives where the point lands.</summary>
    public (double X, double Y) Apply(double x, double y) => ((A * x) + (C * y) + E, (B * x) + (D * y) + F);

    /// <summary>Gives the smallest upright rectangle that holds <paramref name="rectangle"/> once it is taken by this matrix.</summary>
    public PdfRectangle Apply(PdfRectangle rectangle)
    {
        var (x1, y1) = Apply(rectangle.Left, rectangle.Bottom);
        var (x2, y2) = Apply(rectangle.Right, rectangle.Top);
        var (x3, y3) = Apply(rectangle.Left, rectangle.Top);
        var (x4, y4) = Apply(rectangle.Right, rectangle.Bottom);
        return new PdfRectangle(
            Finite(Math.Min(Math.Min(x1, x2), Math.Min(x3, x4))),
            Finite(Math.Min(Math.Min(y1, y2), Math.Min(y3, y4))),
            Finite(Math.Max(Math.Max(x1, x2), Math.Max(x3, x4))),
            Finite(Math.Max(Math.Max(y1, y2), Math.Max(y3, y4))));
    }

    /// <summary>Gives the matrix as a dictionary holds it: ten decimals for what multiplies coordinates, four for the rest.</summary>
    public PdfArray ToArray() => new([Number(A, 10), Number(B, 10), Number(C, 10), Number(D, 10), Number(E, 4), Number(F, 4)]);

    /// <summary>Gives <paramref name="rectangle"/>, which the library computed, as a dictionary holds it: with four decimals.</summary>
    public static PdfArray ToArray(PdfRectangle rectangle) =>
        new([Number(rectangle.Left, 4), Number(rectangle.Bottom, 4), Number(rectangle.Right, 4), Number(rectangle.Top, 4)]);

    /// <summary>Gives <paramref name="value"/>, which the library computed, with <paramref name="decimals"/> decimals at most.</summary>
    public static PdfObject Number(double value, int decimals)
    {
        // Adding zero makes the negative zero a rounding may leave a plain one.
        var rounded = Math.Round(Finite(value), decimals) + 0d;
        return double.IsInteger(rounded) && Math.Abs(rounded) < int.MaxValue ? PdfInteger.Create((long)rounded) : new PdfReal(rounded);
    }

    /// <summary>
    /// Gives <paramref name="value"/> within what readers hold (ISO 32000-1, Annex C): a file's numbers may be so large that what is
    /// computed of them is infinite, or no number.
    /// </summary>
    private static double Finite(double value) => double.IsNaN(value) ? 0 : Math.Clamp(value, -float.MaxValue, float.MaxValue);
}
