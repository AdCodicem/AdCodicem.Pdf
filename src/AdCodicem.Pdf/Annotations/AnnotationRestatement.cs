using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Restates an annotation a file has as one we write, for what it looks like alone: where it lies, its colors and its lines.</summary>
internal static class AnnotationRestatement
{
    /// <summary>
    /// Restates <paramref name="annotation"/>: the one place that knows every kind drawn for a file's own, to which a new one adds its arm.
    /// </summary>
    /// <returns>The annotation; null for one of a kind the library does not draw, or that says too little of itself to be drawn.</returns>
    public static PdfAnnotationSpec? Of(PdfAnnotation annotation) => annotation switch
    {
        PdfHighlightAnnotation highlight when QuadsOf(highlight) is { Count: > 0 } quads => Colored(PdfHighlight.Over(quads), highlight),
        _ => null,
    };

    /// <summary>Gives the quads that cover some area, which alone show.</summary>
    private static List<PdfQuad> QuadsOf(PdfTextMarkupAnnotation annotation) => [.. annotation.Quads.Where(static quad => !quad.IsEmpty)];

    /// <summary>Gives <paramref name="spec"/> the color and the opacity of <paramref name="read"/>, or its own color where that has none.</summary>
    private static T Colored<T>(T spec, PdfMarkupAnnotation read)
        where T : PdfMarkupAnnotationSpec => (T)(spec with { Color = read.Color ?? spec.Color, Opacity = read.Opacity });
}
