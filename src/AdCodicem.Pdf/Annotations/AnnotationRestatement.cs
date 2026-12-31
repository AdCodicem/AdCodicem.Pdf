using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Restates an annotation a file has as one we write, for what it looks like alone: where it lies, its colors and its lines.</summary>
internal static class AnnotationRestatement
{
    /// <summary>How many quads are looked through once for all the annotations that name them.</summary>
    private const int Long = 128;

    /// <summary>
    /// Restates <paramref name="annotation"/>: the one place that knows every kind drawn for a file's own, to which a new one adds its arm.
    /// </summary>
    /// <returns>The annotation; null for one of a kind the library does not draw, or that says too little of itself to be drawn.</returns>
    public static PdfAnnotationSpec? Of(PdfAnnotation annotation) => annotation switch
    {
        PdfHighlightAnnotation highlight when QuadsOf(highlight) is { Count: > 0 } quads => Colored(PdfHighlight.Over(quads), highlight),
        _ => null,
    };

    /// <summary>Tells whether <see cref="Of"/> gives anything of <paramref name="annotation"/>, without making it.</summary>
    /// <param name="annotation">The annotation.</param>
    /// <param name="known">The answers for the long lists of quads met, which any number of annotations may name.</param>
    public static bool IsDrawn(PdfAnnotation annotation, Dictionary<ValueList<PdfQuad>, bool> known)
    {
        if (annotation is not PdfHighlightAnnotation { Quads: var quads })
        {
            return false;
        }

        if (quads is not ValueList<PdfQuad> { Count: >= Long } shared)
        {
            return quads.Any(Shows);
        }

        if (!known.TryGetValue(shared, out var shows))
        {
            known.Add(shared, shows = quads.Any(Shows));
        }

        return shows;
    }

    /// <summary>Gives the quads that show, which alone are drawn.</summary>
    private static List<PdfQuad> QuadsOf(PdfTextMarkupAnnotation annotation) => [.. annotation.Quads.Where(Shows)];

    /// <summary>Tells whether <paramref name="quad"/> covers some area, of points a page can write.</summary>
    private static bool Shows(PdfQuad quad) => !quad.IsEmpty && IsWritten(quad.UpperLeft) && IsWritten(quad.UpperRight) && IsWritten(quad.LowerLeft) && IsWritten(quad.LowerRight);

    private static bool IsWritten(PdfPoint point) => ContentNumber.IsWritable(point.X) && ContentNumber.IsWritable(point.Y);

    /// <summary>Gives <paramref name="spec"/> the color and the opacity of <paramref name="read"/>, or its own color where that has none.</summary>
    private static T Colored<T>(T spec, PdfMarkupAnnotation read)
        where T : PdfMarkupAnnotationSpec => (T)(spec with { Color = read.Color ?? spec.Color, Opacity = read.Opacity });
}
