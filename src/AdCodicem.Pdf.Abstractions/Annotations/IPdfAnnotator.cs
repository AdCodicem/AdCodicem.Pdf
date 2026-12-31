using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Writes annotations on the pages of an existing document, each with its appearance, so that every viewer draws the same (ADR 76).</summary>
/// <remarks>
/// <para>
/// A call puts the annotation among the document's edits; the document's next save, full or incremental, writes it.
/// <see cref="IPdfDocument.Annotations"/> shows it at once. On a signed document, the save refuses an annotation the signature forbids
/// (<see cref="PdfSignatureInvalidationException"/>), as it does any edit.
/// </para>
/// <para>
/// An annotation that breaks the PDF/A or PDF/UA claim of the document is refused, or put and the claim taken out, as
/// <see cref="PdfAnnotatorOptions.Conformance"/> says. What is judged is the annotation, not whether the document held to its claim before.
/// </para>
/// <para>
/// <c>PdfAnnotator</c> implements it; a caller depends on the interface, which a test substitutes, and registers the implementation as a singleton: it
/// holds its options and its fonts, which do not change, and serves any number of threads.
/// </para>
/// </remarks>
public interface IPdfAnnotator
{
    /// <summary>Gets how this annotator writes annotations.</summary>
    PdfAnnotatorOptions Options { get; }

    /// <summary>Puts an annotation on a page, over what is there.</summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="page">The page.</param>
    /// <param name="annotation">The annotation.</param>
    /// <returns>The annotation, as the document now reads it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="annotation"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> names no page of the document.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it has an annotation of the same
    /// name (<see cref="PdfAnnotationSpec.Name"/>); or the document is a revision's view, or is being read or saved; or a layer is named, and the
    /// document's trailer names no catalog to list it.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The annotation breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    PdfAnnotation Add(IPdfDocument document, PdfPageIndex page, PdfAnnotationSpec annotation);

    /// <summary>
    /// Answers an annotation: a note in its thread, which viewers list under it and which draws nothing on the page. It is in the layer of what it answers. An
    /// answer has a text, and is refused without one: to accept or tick an annotation with no word, give it a <see cref="Review"/>.
    /// </summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="annotation">
    /// The annotation answered, one the document's <see cref="IPdfDocument.Annotations"/> or this annotator gave: a <see cref="PdfMarkupAnnotation"/>, an
    /// answer included. One written inside its page is made an object of its own.
    /// </param>
    /// <param name="reply">The answer, which says something.</param>
    /// <returns>The answer, as the document now reads it.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="reply"/> says nothing; or <paramref name="annotation"/> is of a kind that is not answered, was given by another document, or is one
    /// the document no longer has; or <paramref name="document"/> is not one the library's reader opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, or has an annotation of the same name; or the document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The answer breaks the PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    PdfAnnotation Reply(IPdfDocument document, PdfAnnotation annotation, PdfReply reply);

    /// <summary>
    /// Says what comes of an annotation, that it is accepted for one: an answer that is only that, which draws nothing on the page. An author
    /// who changes their mind reviews the state they gave last (ISO 32000-2, 12.5.6.3). The state says it all: no text is asked, and one given is shown with it.
    /// </summary>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="annotation">The annotation reviewed, as <see cref="Reply"/> takes one.</param>
    /// <param name="state">What is said of it, one of <see cref="PdfReviewState"/>'s named values.</param>
    /// <param name="reply">Who says it, and what more; nothing when null.</param>
    /// <returns>The review state, as the document now reads it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="annotation"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="state"/> is none the standard names, whose model is not known; or <paramref name="annotation"/> is of a kind that is not answered,
    /// was given by another document, or is one the document no longer has; or <paramref name="document"/> is not one the library's reader opened.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, or has an annotation of the same name; or the document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The answer breaks the PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    PdfAnnotation Review(IPdfDocument document, PdfAnnotation annotation, PdfReviewState state, PdfReply? reply = null);
}
