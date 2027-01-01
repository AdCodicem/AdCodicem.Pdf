using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// What is written along a line, in its middle or above it as the page is shown; under it where the lines that lead to it would strike it above.
/// </summary>
/// <param name="Text">The text, on one line.</param>
/// <param name="Style">How it looks.</param>
/// <param name="Width">How wide it is so.</param>
/// <param name="IsInline">Whether the line leaves it room, rather than going under it.</param>
/// <param name="Rotation">How far the page is shown turned, which says what is upright and what is above.</param>
internal sealed record LineCaption(string Text, PdfTextStyle Style, double Width, bool IsInline, PdfPageRotation Rotation)
{
    private static readonly PdfLength Size = (PdfLength)9;

    /// <summary>How far above the baseline the middle of the capitals is, in sizes of the text.</summary>
    private const double Middle = 0.35;

    /// <summary>How far below its baseline and above it a text goes, in sizes of the text.</summary>
    private const double Depth = 0.35;
    private const double Height = 1.05;

    /// <summary>The least of a line that shows on each side of its caption, in points.</summary>
    private const double Stub = 6;

    /// <summary>Gets the room left on each side of the text.</summary>
    private double Margin => Style.Size / 3;

    /// <summary>Gets how much of the line gives way to the text; 0 where the text is beside it.</summary>
    public double Gap => IsInline ? Width + (2 * Margin) : 0;

    /// <summary>Gives how a caption is written, in <paramref name="color"/>.</summary>
    public static PdfTextStyle StyleOf(PdfColor color) => PdfTextStyle.Default with { Size = Size, Color = color };

    /// <summary>Gives the caption of a line that has <paramref name="room"/> between its endings: in it where it leaves some of the line on both sides, unless it is asked for beside it.</summary>
    public static LineCaption In(string text, PdfTextStyle style, double width, double room, PdfPageRotation rotation, bool isBeside)
    {
        var caption = new LineCaption(text, style, width, IsInline: true, rotation);
        return !isBeside && caption.Gap + (2 * Stub) <= room ? caption : caption with { IsInline = false };
    }

    /// <summary>Holds the text, in the middle of what <paramref name="line"/>, of width <paramref name="lineWidth"/>, shows.</summary>
    public void Include(ref DrawnBounds bounds, ShapeFigure.Line line, double lineWidth)
    {
        var (middle, along) = ShapeDrawing.MiddleOf(line, lineWidth);
        var (x, y) = Upright(along);
        var baseline = BaselineOf(line, lineWidth);

        foreach (var side in (ReadOnlySpan<double>)[-Width / 2, Width / 2])
        {
            foreach (var up in (ReadOnlySpan<double>)[baseline - (Depth * Style.Size), baseline + (Height * Style.Size)])
            {
                bounds.Include(new PdfPoint(middle.X + (side * x) - (up * y), middle.Y + (side * y) + (up * x)), 0);
            }
        }
    }

    /// <summary>Draws the text where <see cref="Include"/> holds it.</summary>
    public void Draw(IPdfCanvas canvas, ShapeFigure.Line line, double lineWidth)
    {
        var (middle, along) = ShapeDrawing.MiddleOf(line, lineWidth);
        var (x, y) = Upright(along);
        _ = canvas.Content.Save().Transform(x, y, -y, x, middle.X, middle.Y);
        canvas.DrawText(Text, -Width / 2, BaselineOf(line, lineWidth), Style);
        _ = canvas.Content.Restore();
    }

    /// <summary>Gives how far from the line the text stands: past its endings too, which a line too short for it leaves beside it.</summary>
    private double BaselineOf(ShapeFigure.Line line, double lineWidth)
    {
        if (IsInline)
        {
            return -Middle * Style.Size;
        }

        var rise = LineEndings.RiseOf(line.StartEnding, line.EndEnding, lineWidth);
        var (beside, past) = ShapeDrawing.LeadersOf(line, lineWidth);

        if (Width / 2 <= beside)
        {
            return rise + (Depth * Style.Size);
        }

        // Wider than what it measures: on the side the lines do not come from, past what they go beyond this one.
        var along = DrawnBounds.Direction(line.Start, line.End);
        rise = Math.Max(rise, past);
        return line.LeaderLength > 0 == (Upright(along) == along) ? rise + (Depth * Style.Size) : -rise - (Height * Style.Size);
    }

    /// <summary>Gives the way the text reads on the page: along the line, or against it where it would be shown upside down.</summary>
    private (double X, double Y) Upright((double X, double Y) along)
    {
        var shown = PageMatrix.Turn(Rotation.Value / 90).Apply(along.X, along.Y);
        return shown.X < 0 || (shown.X == 0 && shown.Y < 0) ? (-along.X, -along.Y) : along;
    }
}
