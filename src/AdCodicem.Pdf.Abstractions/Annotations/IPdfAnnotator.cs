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
/// In a tagged document the annotation is given its place in the logical structure (<see cref="PdfOperationCode.AnnotateTagAppended"/>), and a text that
/// describes it where <see cref="PdfAnnotationSpec.Contents"/> says nothing. It has none in a certified document
/// (<see cref="PdfOperationCode.AnnotateTagOmitted"/>), nor in one of PDF 2.0 where it is only printed.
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
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened; or a link leads to a page the document lacks,
    /// or runs an action it does not hold (<see cref="PdfOtherTarget"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> names no page of the document, or the annotation reaches farther than a file writes.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it has an annotation of the same
    /// name (<see cref="PdfAnnotationSpec.Name"/>); or the document is a revision's view, or is being read or saved; or a layer is named, and the
    /// document's trailer names no catalog to list it; or the document's structure takes no element more, an object of it being the page's too or its
    /// parent tree full.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// A guard cut what the page lists its annotations in, which those left out would be lost from: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfConformanceException">
    /// The annotation breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    PdfAnnotation Add(IPdfDocument document, PdfPageIndex page, PdfAnnotationSpec annotation);
}
