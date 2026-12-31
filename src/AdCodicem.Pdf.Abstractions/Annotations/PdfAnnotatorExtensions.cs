using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Changes the annotations a filter built in place takes, by the methods of <see cref="IPdfAnnotator"/> that take one.</summary>
public static class PdfAnnotatorExtensions
{
    /// <summary>Takes out of a document the annotations of a filter, as <see cref="IPdfAnnotator.Remove(IPdfDocument, PdfAnnotationFilter)"/> does.</summary>
    /// <param name="annotator">The annotator.</param>
    /// <param name="document">The document.</param>
    /// <param name="configure">Sets which annotations are taken, from <see cref="PdfAnnotationFilter.Default"/>.</param>
    /// <returns>How many annotations are taken out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="annotator"/>, <paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static int Remove(this IPdfAnnotator annotator, IPdfDocument document, Action<PdfAnnotationFilterBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.Remove(document, PdfAnnotationFilterBuilder.Apply(PdfAnnotationFilter.Default, configure));
    }

    /// <summary>
    /// Draws the annotations of a filter that have no appearance, as
    /// <see cref="IPdfAnnotator.DrawMissingAppearances(IPdfDocument, PdfAnnotationFilter)"/> does.
    /// </summary>
    /// <param name="annotator">The annotator.</param>
    /// <param name="document">The document.</param>
    /// <param name="configure">Sets which annotations are drawn, from <see cref="PdfAnnotationFilter.Default"/>.</param>
    /// <returns>How many annotations are given an appearance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="annotator"/>, <paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static int DrawMissingAppearances(this IPdfAnnotator annotator, IPdfDocument document, Action<PdfAnnotationFilterBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.DrawMissingAppearances(document, PdfAnnotationFilterBuilder.Apply(PdfAnnotationFilter.Default, configure));
    }

    /// <summary>Draws annotations into the pages of a document, as <see cref="IPdfAnnotator.Flatten"/> does.</summary>
    /// <param name="annotator">The annotator.</param>
    /// <param name="document">The document.</param>
    /// <param name="configure">Sets what is drawn, from <see cref="PdfFlattenOptions.Default"/>.</param>
    /// <returns>How many annotations are drawn into the pages.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="annotator"/>, <paramref name="document"/> or <paramref name="configure"/> is null.</exception>
    public static int Flatten(this IPdfAnnotator annotator, IPdfDocument document, Action<PdfFlattenOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.Flatten(document, PdfFlattenOptionsBuilder.Apply(PdfFlattenOptions.Default, configure));
    }
}
