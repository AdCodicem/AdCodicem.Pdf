using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts the annotations drawn over text.</summary>
internal static class TextMarkupDrafts
{
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");

    /// <summary>How many times the width of a line goes into the height of the text it marks.</summary>
    private const double HeightsPerWidth = 14;

    /// <summary>How many times one stroke of a zigzag, up or down, goes along the foot of the text for its height.</summary>
    private const double StrokesPerHeight = 8;

    /// <summary>How many strokes a zigzag has at most: a quad may be a point high and a million long.</summary>
    private const int MostStrokes = 4096;

    /// <summary>Drafts a highlight: its quads filled at once, multiplied with what is behind them, so that the text shows and no overlap is darker.</summary>
    public static AnnotationDraft Of(PdfHighlight highlight, ClaimJudge judge)
    {
        var quads = Named(highlight.Quads);
        var area = Around(PdfTextMarkup.BoundsOf(quads));
        var form = new PdfFormWriter(area) { Judge = judge };
        _ = form.Content
            .UseGraphicsState(new PdfGraphicsState { BlendMode = PdfBlendMode.Multiply, FillOpacity = highlight.Opacity })
            .SetFillColor(highlight.Color);

        foreach (var quad in quads)
        {
            // All the same way round, which Named sees to: where two overlap, neither takes the other out.
            _ = form.Content
                .MoveTo(quad.UpperLeft.X, quad.UpperLeft.Y)
                .LineTo(quad.UpperRight.X, quad.UpperRight.Y)
                .LineTo(quad.LowerRight.X, quad.LowerRight.Y)
                .LineTo(quad.LowerLeft.X, quad.LowerLeft.Y)
                .ClosePath();
        }

        _ = form.Content.Fill();
        return new AnnotationDraft(PdfAnnotationSubtype.Highlight, area, new AnnotationAppearance.Drawn(form.Finish()))
        {
            Entries = EntriesOf(quads),
            Need = (14, "a highlight annotation"),
        };
    }

    /// <summary>Drafts an underline: a line along the lower edge of each quad.</summary>
    public static AnnotationDraft Of(PdfUnderline underline, ClaimJudge judge) =>
        Lined(underline, judge, PdfAnnotationSubtype.Underline, overhang: 0.5, (13, "an underline annotation"), static (content, quad, _) => content
            .MoveTo(quad.LowerLeft.X, quad.LowerLeft.Y)
            .LineTo(quad.LowerRight.X, quad.LowerRight.Y));

    /// <summary>Drafts a strike-out: a line through the middle of each quad.</summary>
    public static AnnotationDraft Of(PdfStrikeOut strikeOut, ClaimJudge judge) =>
        Lined(strikeOut, judge, PdfAnnotationSubtype.StrikeOut, overhang: 0.5, (13, "a strike-out annotation"), static (content, quad, _) => content
            .MoveTo((quad.LowerLeft.X + quad.UpperLeft.X) / 2, (quad.LowerLeft.Y + quad.UpperLeft.Y) / 2)
            .LineTo((quad.LowerRight.X + quad.UpperRight.X) / 2, (quad.LowerRight.Y + quad.UpperRight.Y) / 2));

    /// <summary>Drafts a zigzag along the lower edge of each quad, a line's width to each side of it.</summary>
    public static AnnotationDraft Of(PdfSquiggly squiggly, ClaimJudge judge) =>
        Lined(squiggly, judge, PdfAnnotationSubtype.Squiggly, overhang: 1.5, (14, "a zigzag underline annotation"), static (content, quad, width) =>
        {
            var (x, y) = (quad.LowerRight.X - quad.LowerLeft.X, quad.LowerRight.Y - quad.LowerLeft.Y);
            var length = double.Hypot(x, y);
            var strokes = StrokesOf(quad);

            // What takes a point of the edge a width away from it, above the text's foot and then below.
            var (acrossX, acrossY) = length > 0 ? (-y / length * width, x / length * width) : (0, 0);

            for (var i = 0; i <= strokes; i++)
            {
                var side = i % 2 == 0 ? -1 : 1;
                var (toX, toY) = (quad.LowerLeft.X + (x * i / strokes) + (side * acrossX), quad.LowerLeft.Y + (y * i / strokes) + (side * acrossY));
                _ = i == 0 ? content.MoveTo(toX, toY) : content.LineTo(toX, toY);
            }

            return content;
        });

    /// <summary>Gives how many strokes the zigzag along a quad has, its corners named as <see cref="Named"/> does.</summary>
    internal static int StrokesOf(PdfQuad quad) => (int)Math.Clamp(
        Math.Ceiling(double.Hypot(quad.LowerRight.X - quad.LowerLeft.X, quad.LowerRight.Y - quad.LowerLeft.Y) / (WidthOf(quad) * HeightsPerWidth) * StrokesPerHeight), 1, MostStrokes);

    /// <summary>Drafts an annotation drawn as a line for each quad, whose width follows the quad's height.</summary>
    /// <param name="markup">The annotation.</param>
    /// <param name="judge">What judges what is drawn by what the document claims.</param>
    /// <param name="subtype">Its subtype.</param>
    /// <param name="overhang">How far from the line what is drawn reaches, in widths of it.</param>
    /// <param name="need">The version it needs, and what needs it.</param>
    /// <param name="draw">Draws the path of a quad, given the width of its line.</param>
    private static AnnotationDraft Lined(
        PdfTextMarkup markup, ClaimJudge judge, PdfAnnotationSubtype subtype, double overhang, (int Version, string Cause) need, Func<PdfContentWriter, PdfQuad, double, PdfContentWriter> draw)
    {
        var quads = Named(markup.Quads);
        var widest = quads.Max(WidthOf);
        var bounds = PdfTextMarkup.BoundsOf(quads);
        var reach = widest * overhang;
        var area = Around(new PdfRectangle(bounds.Left - reach, bounds.Bottom - reach, bounds.Right + reach, bounds.Top + reach));
        var form = new PdfFormWriter(area) { Judge = judge };

        if (markup.Opacity != PdfOpacity.Opaque)
        {
            _ = form.Content.UseGraphicsState(new PdfGraphicsState { StrokeOpacity = markup.Opacity });
            need = (Math.Max(need.Version, 14), "an annotation's opacity");
        }

        _ = form.Content.SetStrokeColor(markup.Color).SetLineJoin(PdfLineJoin.Round);

        foreach (var quad in quads)
        {
            var width = WidthOf(quad);
            _ = draw(form.Content.SetLineWidth(width), quad, width).Stroke();
        }

        return new AnnotationDraft(subtype, area, new AnnotationAppearance.Drawn(form.Finish())) { Entries = EntriesOf(quads), Need = need };
    }

    /// <summary>Gives the width of the line that marks a quad, by the height of its text: how long its two sides are on average.</summary>
    private static double WidthOf(PdfQuad quad) =>
        (double.Hypot(quad.UpperLeft.X - quad.LowerLeft.X, quad.UpperLeft.Y - quad.LowerLeft.Y) +
            double.Hypot(quad.UpperRight.X - quad.LowerRight.X, quad.UpperRight.Y - quad.LowerRight.Y)) / 2 / HeightsPerWidth;

    /// <summary>Gives the quads with their corners named as a reader names them, so that what is drawn is what is read.</summary>
    internal static PdfQuad[] Named(IReadOnlyList<PdfQuad> given)
    {
        var quads = new PdfQuad[given.Count];

        for (var i = 0; i < quads.Length; i++)
        {
            quads[i] = given[i].LeftToRight();
        }

        return quads;
    }

    /// <summary>
    /// Gives <paramref name="area"/> out to the ten-thousandth, which its quads are written to and may be read finer than:
    /// where one goes past the rectangle of its annotation, however little, pdf.js reads none of them.
    /// </summary>
    internal static PdfRectangle Around(PdfRectangle area)
    {
        return new PdfRectangle(Under(area.Left), Under(area.Bottom), -Under(-area.Right), -Under(-area.Top));

        static double Under(double value)
        {
            var near = Math.Round(value, 4);
            return near <= value ? near : Math.Round(near - 0.0001, 4);
        }
    }

    /// <summary>Gives the entries of the annotation: its quads row by row, the upper one first, as viewers read them, not around as ISO 32000 says.</summary>
    internal static PdfDictionary EntriesOf(PdfQuad[] quads)
    {
        var points = new PdfArray(quads.Length * 8);

        foreach (var quad in quads)
        {
            foreach (var corner in (ReadOnlySpan<PdfPoint>)[quad.UpperLeft, quad.UpperRight, quad.LowerLeft, quad.LowerRight])
            {
                // To the ten-thousandth, as what is drawn: a tiny number would be written with all its zeros.
                points.Add(PdfPageCollection.Number(Math.Round(corner.X, 4)));
                points.Add(PdfPageCollection.Number(Math.Round(corner.Y, 4)));
            }
        }

        var entries = new PdfDictionary(1);
        entries.Set(QuadPoints, points);
        return entries;
    }
}
