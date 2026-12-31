using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>The calls of an <see cref="IPdfAnnotator"/> that take a callback over a builder.</summary>
public static class PdfAnnotatorExtensions
{
    /// <summary>Puts a stamp on the pages it names as an annotation on each, which says what <paramref name="configure"/> tells.</summary>
    /// <inheritdoc cref="IPdfAnnotator.Stamp(IPdfDocument, PdfStamp, PdfStampAnnotationOptions?)" path="/*[not(self::summary or self::param)]"/>
    /// <param name="annotator">What puts it.</param>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="stamp">The stamp, over the pages.</param>
    /// <param name="configure">Says what the annotation says beside, from <see cref="PdfStampAnnotationOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static IReadOnlyList<PdfStampAnnotation> Stamp(
        this IPdfAnnotator annotator, IPdfDocument document, PdfStamp stamp, Action<PdfStampAnnotationOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.Stamp(document, stamp, PdfStampAnnotationOptionsBuilder.Apply(configure));
    }

    /// <summary>Answers an annotation (<see cref="IPdfAnnotator.Reply"/>).</summary>
    /// <param name="annotator">The annotator.</param>
    /// <param name="document">The document.</param>
    /// <param name="annotation">The annotation answered, as the document gave it.</param>
    /// <param name="configure">Says what the answer says.</param>
    /// <returns>The answer, as the document now reads it.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The answer says nothing, or <see cref="IPdfAnnotator.Reply"/> refuses <paramref name="annotation"/> or <paramref name="document"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, or has an annotation of the same name; or the document is a revision's view, or is being read or saved; or the
    /// document's structure takes no element more, an object of it being the page's too or its parent tree full.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// A guard cut what the page lists its annotations in, which those left out would be lost from: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfConformanceException">
    /// The answer breaks the PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    public static PdfAnnotation Reply(this IPdfAnnotator annotator, IPdfDocument document, PdfAnnotation annotation, Action<PdfReplyBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.Reply(document, annotation, PdfReplyBuilder.Apply(configure));
    }

    /// <summary>Says what comes of an annotation (<see cref="IPdfAnnotator.Review"/>).</summary>
    /// <param name="annotator">The annotator.</param>
    /// <param name="document">The document.</param>
    /// <param name="annotation">The annotation reviewed, as the document gave it.</param>
    /// <param name="state">What is said of it.</param>
    /// <param name="configure">Says who says it, and what more.</param>
    /// <returns>The review state, as the document now reads it.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="state"/> is none the standard names, or <see cref="IPdfAnnotator.Review"/> refuses <paramref name="annotation"/> or <paramref name="document"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, or has an annotation of the same name; or the document is a revision's view, or is being read or saved; or the
    /// document's structure takes no element more, an object of it being the page's too or its parent tree full.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// A guard cut what the page lists its annotations in, which those left out would be lost from: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfConformanceException">
    /// The answer breaks the PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    public static PdfAnnotation Review(this IPdfAnnotator annotator, IPdfDocument document, PdfAnnotation annotation, PdfReviewState state, Action<PdfReplyBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(annotator);
        return annotator.Review(document, annotation, state, PdfReplyBuilder.Apply(configure));
    }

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
