using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A pair of open scissors, as a path: they cut rightward along the horizontal axis, from the origin, in millimeters.</summary>
internal static class SwissQrScissors
{
    /// <summary>How long they are, in millimeters.</summary>
    public const double Length = 3;

    // How far the handle of a circle's curve is, as a part of its radius.
    private const double Curve = 0.5523;

    /// <summary>Draws them in the color set.</summary>
    /// <param name="content">What they are drawn on, a unit of it a millimeter.</param>
    public static void Draw(PdfContentWriter content)
    {
        Half(content, 1);
        Half(content, -1);
    }

    /// <summary>Draws a blade, from its ring on one side of the axis to its point on the other.</summary>
    private static void Half(PdfContentWriter content, int side)
    {
        content.MoveTo(0.85, 0.28 * side).LineTo(2.7, -0.62 * side).CurveTo(2.95, -0.6 * side, 3, -0.45 * side, 2.8, -0.35 * side).LineTo(1.05, 0.58 * side).ClosePath().Fill();
        Circle(content, 0.55, 0.62 * side, 0.5);
        Circle(content, 0.55, 0.62 * side, 0.3);
        content.FillEvenOdd();
    }

    private static void Circle(PdfContentWriter content, double x, double y, double radius)
    {
        var handle = Curve * radius;
        content.MoveTo(x + radius, y)
            .CurveTo(x + radius, y + handle, x + handle, y + radius, x, y + radius)
            .CurveTo(x - handle, y + radius, x - radius, y + handle, x - radius, y)
            .CurveTo(x - radius, y - handle, x - handle, y - radius, x, y - radius)
            .CurveTo(x + handle, y - radius, x + radius, y - handle, x + radius, y)
            .ClosePath();
    }
}
