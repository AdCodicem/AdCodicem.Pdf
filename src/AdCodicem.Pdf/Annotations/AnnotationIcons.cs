using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Our own drawings of the icons and the marks an annotation is shown as, each within a square of 20 from the origin: filled with its color, outlined in black.</summary>
internal static class AnnotationIcons
{
    /// <summary>How wide the mark of a paragraph is for each unit of its height, the space before it included.</summary>
    public const double PilcrowWidth = 0.75;

    /// <summary>How far the points that bend a curve into a quarter of a circle lie from its ends, for a radius of 1.</summary>
    private const double Quarter = 0.5523;

    private static readonly PdfColor Ink = new PdfGrayColor(0);

    /// <summary>Draws the icon of a note; the sheet for one the standard does not name.</summary>
    public static void Draw(PdfContentWriter content, PdfNoteIcon icon, PdfColor color)
    {
        Start(content, color);

        switch (icon.Value)
        {
            case "Comment":
                Comment(content);
                break;
            case "Key":
                Key(content);
                break;
            case "Help":
                Help(content);
                break;
            case "NewParagraph":
                Pilcrow(content, 0.5, 5, 14);
                Plus(content);
                _ = content.FillAndStroke();
                break;
            case "Paragraph":
                Pilcrow(content, 2, 1.5, 17);
                _ = content.FillAndStroke();
                break;
            case "Insert":
                Caret(content, 2, 2, 16);
                _ = content.FillAndStroke();
                break;
            default:
                Sheet(content);
                break;
        }
    }

    /// <summary>Draws the icon of a file pinned on a page; the push pin for one the standard does not name.</summary>
    public static void Draw(PdfContentWriter content, PdfAttachmentIcon icon, PdfColor color)
    {
        Start(content, color);

        switch (icon.Value)
        {
            case "Paperclip":
                Paperclip(content, color);
                break;
            case "Graph":
                Graph(content);
                break;
            case "Tag":
                Tag(content);
                break;
            default:
                PushPin(content);
                break;
        }
    }

    /// <summary>Gives the path of a caret as high as it is wide, its lower left corner at a point.</summary>
    public static void Caret(PdfContentWriter content, double x, double y, double size) => _ = content
        .MoveTo(x + (0.5 * size), y + size)
        .CurveTo(x + (0.44 * size), y + (0.5 * size), x + (0.25 * size), y + (0.12 * size), x, y)
        .LineTo(x + size, y)
        .CurveTo(x + (0.75 * size), y + (0.12 * size), x + (0.56 * size), y + (0.5 * size), x + (0.5 * size), y + size)
        .ClosePath();

    /// <summary>Gives the path of the mark of a paragraph, as high as <paramref name="height"/>, a little right of a point: a bowl and two stems.</summary>
    public static void Pilcrow(PdfContentWriter content, double x, double y, double height)
    {
        var unit = height / 16;
        var left = x + (2 * unit);

        _ = content
            .MoveTo(X(10), Y(16))
            .LineTo(X(4.5), Y(16))
            .CurveTo(X(2), Y(16), X(0), Y(14.1), X(0), Y(11.75))
            .CurveTo(X(0), Y(9.4), X(2), Y(7.5), X(4.5), Y(7.5))
            .LineTo(X(4.8), Y(7.5))
            .LineTo(X(4.8), Y(0))
            .LineTo(X(6.3), Y(0))
            .LineTo(X(6.3), Y(14.5))
            .LineTo(X(7.9), Y(14.5))
            .LineTo(X(7.9), Y(0))
            .LineTo(X(9.4), Y(0))
            .LineTo(X(9.4), Y(14.5))
            .LineTo(X(10), Y(14.5))
            .ClosePath();

        double X(double at) => left + (at * unit);
        double Y(double at) => y + (at * unit);
    }

    private static void Start(PdfContentWriter content, PdfColor color) => _ = content
        .SetFillColor(color)
        .SetStrokeColor(Ink)
        .SetLineWidth(0.8)
        .SetLineCap(PdfLineCap.Round)
        .SetLineJoin(PdfLineJoin.Round);

    /// <summary>Draws a sheet with a corner folded, and lines of writing.</summary>
    private static void Sheet(PdfContentWriter content)
    {
        _ = content.MoveTo(3, 1).LineTo(17, 1).LineTo(17, 14).LineTo(12, 19).LineTo(3, 19).ClosePath().FillAndStroke();
        _ = content.MoveTo(12, 19).LineTo(12, 14).LineTo(17, 14);
        Line(content, 5.5, 15, 9.5);
        Line(content, 5.5, 11, 14.5);
        Line(content, 5.5, 8, 14.5);
        Line(content, 5.5, 5, 14.5);
        _ = content.Stroke();
    }

    /// <summary>Draws a speech bubble with two lines in it.</summary>
    private static void Comment(PdfContentWriter content)
    {
        _ = content
            .MoveTo(4.5, 18.5).LineTo(15.5, 18.5).CurveTo(17.2, 18.5, 18.5, 17.2, 18.5, 15.5)
            .LineTo(18.5, 9.5).CurveTo(18.5, 7.8, 17.2, 6.5, 15.5, 6.5)
            .LineTo(9.5, 6.5).LineTo(5, 1.5).LineTo(5.5, 6.5)
            .LineTo(4.5, 6.5).CurveTo(2.8, 6.5, 1.5, 7.8, 1.5, 9.5)
            .LineTo(1.5, 15.5).CurveTo(1.5, 17.2, 2.8, 18.5, 4.5, 18.5)
            .ClosePath().FillAndStroke();
        Line(content, 5, 14.3, 15);
        Line(content, 5, 10.7, 12);
        _ = content.Stroke();
    }

    /// <summary>Draws a key lying down: a ring, and a shaft with two teeth.</summary>
    private static void Key(PdfContentWriter content)
    {
        Circle(content, 5.5, 11, 4.5);
        Circle(content, 4.5, 11, 1.5);
        _ = content.FillEvenOddAndStroke();
        _ = content
            .MoveTo(10, 12.2).LineTo(19, 12.2).LineTo(19, 6.5).LineTo(17.2, 6.5).LineTo(17.2, 9.8).LineTo(15.6, 9.8).LineTo(15.6, 7.5)
            .LineTo(13.8, 7.5).LineTo(13.8, 9.8).LineTo(10, 9.8).ClosePath().FillAndStroke();
    }

    /// <summary>Draws a question mark in a disc.</summary>
    private static void Help(PdfContentWriter content)
    {
        Circle(content, 10, 10, 9);
        _ = content.FillAndStroke();
        _ = content
            .SetLineWidth(1.8)
            .MoveTo(7, 12.6).CurveTo(7, 16, 13, 16, 13, 12.6).CurveTo(13, 10.4, 10, 10.4, 10, 7.6)
            .MoveTo(10, 4.8).LineTo(10, 4.7)
            .Stroke();
    }

    /// <summary>Gives the path of a plus sign in the lower right corner.</summary>
    private static void Plus(PdfContentWriter content) => _ = content
        .MoveTo(14.3, 9).LineTo(16.1, 9).LineTo(16.1, 6.1).LineTo(19, 6.1).LineTo(19, 4.3).LineTo(16.1, 4.3).LineTo(16.1, 1.4)
        .LineTo(14.3, 1.4).LineTo(14.3, 4.3).LineTo(11.4, 4.3).LineTo(11.4, 6.1).LineTo(14.3, 6.1).ClosePath();

    /// <summary>Draws a pin stuck upright: a head, a collar and a needle.</summary>
    private static void PushPin(PdfContentWriter content)
    {
        _ = content.MoveTo(10, 7.5).LineTo(10, 1).Stroke();
        _ = content
            .MoveTo(6, 19).LineTo(14, 19).LineTo(14, 17).LineTo(12.7, 16.2).LineTo(12.7, 11.8).CurveTo(14.6, 11, 15.5, 9.4, 15.5, 7.5)
            .LineTo(4.5, 7.5).CurveTo(4.5, 9.4, 5.4, 11, 7.3, 11.8).LineTo(7.3, 16.2).LineTo(6, 17).ClosePath().FillAndStroke();
    }

    /// <summary>Draws a wire bent three times, black around the annotation's color.</summary>
    private static void Paperclip(PdfContentWriter content, PdfColor color)
    {
        _ = content.SetLineWidth(2.6);
        Wire(content);
        _ = content.SetStrokeColor(color).SetLineWidth(1.2);
        Wire(content);
    }

    /// <summary>Draws three bars on two axes.</summary>
    private static void Graph(PdfContentWriter content)
    {
        _ = content.Rectangle(4.5, 2, 3.5, 6).Rectangle(9.5, 2, 3.5, 10).Rectangle(14.5, 2, 3.5, 15).FillAndStroke();
        _ = content.MoveTo(2, 19).LineTo(2, 2).LineTo(19, 2).Stroke();
    }

    /// <summary>Draws a label, with the hole its string goes through.</summary>
    private static void Tag(PdfContentWriter content)
    {
        _ = content.MoveTo(1, 10).LineTo(6, 16).LineTo(19, 16).LineTo(19, 4).LineTo(6, 4).ClosePath();
        Circle(content, 6, 10, 1.5);
        _ = content.FillEvenOddAndStroke();
        Line(content, 10, 12, 16.5);
        Line(content, 10, 8, 16.5);
        _ = content.Stroke();
    }

    private static void Wire(PdfContentWriter content) => _ = content
        .MoveTo(13, 13.5).LineTo(13, 5.5).CurveTo(13, 1.5, 7, 1.5, 7, 5.5).LineTo(7, 14.5).CurveTo(7, 19.4, 15.5, 19.4, 15.5, 14.5).LineTo(15.5, 6)
        .Stroke();

    private static void Line(PdfContentWriter content, double left, double y, double right) => _ = content.MoveTo(left, y).LineTo(right, y);

    private static void Circle(PdfContentWriter content, double x, double y, double radius)
    {
        var bend = Quarter * radius;
        _ = content
            .MoveTo(x + radius, y)
            .CurveTo(x + radius, y + bend, x + bend, y + radius, x, y + radius)
            .CurveTo(x - bend, y + radius, x - radius, y + bend, x - radius, y)
            .CurveTo(x - radius, y - bend, x - bend, y - radius, x, y - radius)
            .CurveTo(x + bend, y - radius, x + radius, y - bend, x + radius, y)
            .ClosePath();
    }
}
