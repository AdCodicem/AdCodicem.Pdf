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
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened; a link leads to a page the document lacks, or runs
    /// an action it does not hold (<see cref="PdfOtherTarget"/>); or a text of <paramref name="annotation"/> reaches farther than a number of a PDF file does.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> names no page of the document.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it has an annotation of the same
    /// name (<see cref="PdfAnnotationSpec.Name"/>); or the document is a revision's view, or is being read or saved; or a layer is named, and the
    /// document's trailer names no catalog to list it; or the document's structure takes no element more, an object of it being the page's too or its
    /// parent tree full.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The annotation breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    PdfAnnotation Add(IPdfDocument document, PdfPageIndex page, PdfAnnotationSpec annotation);

    /// <summary>
    /// Puts a stamp on the pages it names as an annotation on each, which a viewer can move and remove, and which a certification may allow where it
    /// forbids changing the pages. It looks as <see cref="IPdfStamper.Stamp(IPdfDocument, PdfStamp)"/> draws it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The fields of its texts are filled, and its place on each page is taken, when it is put, where a stamp drawn on the page waits for the save: an
    /// edit made after it does not change the numbers it shows, nor lays it out again. It follows the page's content where that is moved or scaled.
    /// A stamp larger than its room is scaled down, which is reported where it holds a drawing (<see cref="PdfOperationCode.MarkScaledDown"/>).
    /// </para>
    /// <para>
    /// The document's annotations have it (<see cref="IPdfDocument.Annotations"/>), and <see cref="IPdfStamper.Find"/> does not: a page may have
    /// several of one stamp, and its identifier (<see cref="PdfMark.Id"/>) is not written.
    /// </para>
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="stamp">The stamp, over the pages.</param>
    /// <param name="options">What the annotation says beside; <see cref="PdfStampAnnotationOptions.Default"/> when null.</param>
    /// <returns>The annotations, as the document now reads them, one for each page, in the pages' order; empty where the stamp's selection takes none, as <c>:even</c> does of a document of one page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="stamp"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or <paramref name="stamp"/> is asked under the pages, where no annotation is, or
    /// draws a page of <paramref name="document"/> itself, or of a document the library's reader did not open; or its pages name a label or a bookmark the
    /// document does not have.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The stamp names a page past the last, or draws a page its document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or it has an annotation of the same
    /// name (<see cref="PdfStampAnnotationOptions.Name"/>); or marks or annotations were put on the document of a page the stamp draws, or its pages were
    /// edited; or the document is a revision's view, or is being read or saved.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet; or that of a page the stamp draws is.</exception>
    /// <exception cref="PdfConformanceException">
    /// The stamp breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed. What a
    /// caller's drawing breaks is known, and refused, when the save draws it.
    /// </exception>
    /// <exception cref="PdfImageException">An image the stamp draws is of no format the library takes, or its headers are damaged.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// What the texts of the pages repeat, or the annotations pages share, passed <see cref="PdfReaderLimits.MaxContentCheckLength"/>; or a page or an image the stamp draws passes a guard,
    /// and would be drawn cut.
    /// </exception>
    /// <exception cref="PdfWriteException">A value a page the stamp draws brings nests deeper than the document's <see cref="PdfReaderLimits.MaxNestingDepth"/>.</exception>
    /// <exception cref="IOException">The file of an image cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path of an image is a directory, or a file the caller may not read.</exception>
    /// <exception cref="ObjectDisposedException">The document is closed, or that of a page the stamp draws.</exception>
    IReadOnlyList<PdfStampAnnotation> Stamp(IPdfDocument document, PdfStamp stamp, PdfStampAnnotationOptions? options = null);
}
