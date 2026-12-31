using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What an <see cref="IPdfAnnotator"/> does with options said a call at a time.</summary>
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
}
