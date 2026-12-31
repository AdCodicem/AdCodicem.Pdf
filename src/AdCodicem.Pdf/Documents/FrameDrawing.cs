using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>Draws the frame of a stamp, or of a free text.</summary>
internal static class FrameDrawing
{
    /// <summary>How thick a line of a frame is.</summary>
    public const double Line = 1;

    /// <summary>The room between the two lines of a frame.</summary>
    private const double Gap = 1.5;

    /// <summary>The radius of a frame's rounded corners, on its outer line.</summary>
    private const double Radius = 8;

    /// <summary>How far the points that bend a curve into a quarter of a circle are, for a radius of 1.</summary>
    private const double Bend = 0.5522847498;

    /// <summary>Gives the room <paramref name="frame"/> takes on each side, its lines and its padding.</summary>
    public static double BorderOf(PdfStampFrame frame) => frame switch
    {
        PdfNoFrame => 0,
        PdfLineFrame lines => lines.Padding + (lines.Lines == PdfFrameLines.Two ? (2 * Line) + Gap : Line),
    };

    /// <summary>Draws a frame around the origin.</summary>
    /// <param name="content">What it is drawn on.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="right">How far its outer edge is on each side.</param>
    /// <param name="top">How far its outer edge is above and under.</param>
    public static void Draw(PdfContentWriter content, PdfLineFrame frame, double right, double top)
    {
        _ = content.Save();

        if (frame.Fill is { } fill)
        {
            _ = content.SetFillColor(fill);

            // To the middle of the line, which covers its edge: under all of it, the fill would show through the smoothed outer edge.
            Outline(content, frame.Corners, right - (Line / 2), top - (Line / 2), Radius);
            _ = content.Fill();
        }

        _ = content.SetStrokeColor(frame.Color).SetLineWidth(Line);
        Outline(content, frame.Corners, right - (Line / 2), top - (Line / 2), Radius);

        if (frame.Lines == PdfFrameLines.Two)
        {
            const double Within = Line + Gap;
            Outline(content, frame.Corners, right - (Line / 2) - Within, top - (Line / 2) - Within, Radius - Within);
        }

        _ = content.Stroke().Restore();
    }

    /// <summary>Adds to the path a rectangle around the origin, as far as <paramref name="right"/> and <paramref name="top"/>.</summary>
    private static void Outline(PdfContentWriter content, PdfFrameCorners corners, double right, double top, double radius)
    {
        if (corners == PdfFrameCorners.Squared)
        {
            _ = content.Rectangle(-right, -top, 2 * right, 2 * top);
            return;
        }

        radius = Math.Min(radius, Math.Min(right, top));
        var bend = radius * (1 - Bend);
        _ = content
            .MoveTo(-right + radius, -top)
            .LineTo(right - radius, -top).CurveTo(right - bend, -top, right, -top + bend, right, -top + radius)
            .LineTo(right, top - radius).CurveTo(right, top - bend, right - bend, top, right - radius, top)
            .LineTo(-right + radius, top).CurveTo(-right + bend, top, -right, top - bend, -right, top - radius)
            .LineTo(-right, -top + radius).CurveTo(-right, -top + bend, -right + bend, -top, -right + radius, -top)
            .ClosePath();
    }
}
