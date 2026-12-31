using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts the annotations drawn over text.</summary>
internal static class TextMarkupDrafts
{
    private static readonly PdfName QuadPoints = PdfName.Get("QuadPoints");

    /// <summary>Drafts a highlight: its quads filled at once, multiplied with what is behind them, so that the text shows and no overlap is darker.</summary>
    public static AnnotationDraft Of(PdfHighlight highlight, ClaimJudge judge)
    {
        var quads = Named(highlight);
        var area = BoundsOf(quads);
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

    /// <summary>Gives the quads with their corners named as a reader names them, so that what is drawn is what is read.</summary>
    private static PdfQuad[] Named(PdfTextMarkup markup)
    {
        var quads = new PdfQuad[markup.Quads.Count];

        for (var i = 0; i < quads.Length; i++)
        {
            var quad = markup.Quads[i];
            quads[i] = PdfQuad.Of(quad.UpperLeft, quad.UpperRight, quad.LowerLeft, quad.LowerRight);
        }

        return quads;
    }

    private static PdfRectangle BoundsOf(PdfQuad[] quads)
    {
        var bounds = quads[0].Bounds;

        foreach (var quad in quads)
        {
            var other = quad.Bounds;
            bounds = new PdfRectangle(
                Math.Min(bounds.Left, other.Left), Math.Min(bounds.Bottom, other.Bottom), Math.Max(bounds.Right, other.Right), Math.Max(bounds.Top, other.Top));
        }

        return bounds;
    }

    /// <summary>Gives the entries of the annotation: its quads row by row, the upper one first, as viewers read them, not around as ISO 32000 says.</summary>
    private static PdfDictionary EntriesOf(PdfQuad[] quads)
    {
        var points = new PdfArray(quads.Length * 8);

        foreach (var quad in quads)
        {
            foreach (var corner in (ReadOnlySpan<PdfPoint>)[quad.UpperLeft, quad.UpperRight, quad.LowerLeft, quad.LowerRight])
            {
                points.Add(PdfPageCollection.Number(corner.X));
                points.Add(PdfPageCollection.Number(corner.Y));
            }
        }

        var entries = new PdfDictionary(1);
        entries.Set(QuadPoints, points);
        return entries;
    }
}
