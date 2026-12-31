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
    /// Takes an annotation out of its page, with its popup, and with what answers it or is grouped with it, whoever wrote those
    /// (<see cref="PdfOperationCode.AnnotationRepliesRemoved"/>).
    /// </summary>
    /// <remarks>
    /// A file it pinned goes with it, unless the document lists the file elsewhere (<see cref="PdfOperationCode.AnnotationAttachmentRemoved"/>), and so
    /// does its place in the document's logical structure, with an element that held nothing else. What stays on the page names it no more
    /// (<see cref="PdfOperationCode.AnnotationReferenceDropped"/>), but for a script, which is not read. An incremental update leaves it in the bytes
    /// of the revisions before it, as it does anything taken out; a full rewrite does not write it, unless another page lists it too. What names it from
    /// another page, or from the document, names nothing from then on.
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="annotation">The annotation, as <see cref="IPdfDocument.Annotations"/> or <see cref="Add"/> gave it.</param>
    /// <returns>How many annotations are taken out, those that go with it included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="annotation"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or the annotation is another document's, is no longer in the document, or is
    /// the face of a form field (<see cref="PdfWidgetAnnotation"/>), which the field cannot do without.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the document is a revision's view,
    /// or is being read or saved.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The document claims PDF/A-3, and would still embed a file the annotation alone associated with it: nothing changed.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Elements of the logical structure share the same lists, for more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again: nothing changed.
    /// </exception>
    int Remove(IPdfDocument document, PdfAnnotation annotation);

    /// <summary>Takes the annotations of a filter out of their pages, each as <see cref="Remove(IPdfDocument, PdfAnnotation)"/> does.</summary>
    /// <remarks>
    /// With <see cref="PdfAnnotationFilter.Default"/>, every annotation of the document is taken out but links and the faces of form fields. What answers an
    /// annotation taken out goes with it even where the filter does not take it; an answer the filter takes goes alone.
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="filter">Which annotations are taken out.</param>
    /// <returns>How many annotations are taken out, those that go with one of the filter included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or the filter names <see cref="PdfAnnotationSubtype.Widget"/>, the faces of form
    /// fields; or its pages name a label or a bookmark the document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The filter's pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page with an annotation to take out is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the
    /// document is a revision's view, or is being read or saved, or was changed by the filter's condition.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The document claims PDF/A-3, and would still embed a file an annotation taken out alone associated with it: nothing changed.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Pages share arrays of annotations, or elements of the logical structure the same lists, for more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again: nothing changed.
    /// </exception>
    int Remove(IPdfDocument document, PdfAnnotationFilter filter);

    /// <summary>
    /// Draws the annotations of a filter that have no appearance (<see cref="PdfAnnotation.HasAppearance"/>), so that every viewer draws them the same.
    /// </summary>
    /// <remarks>
    /// Each is drawn as <see cref="Add"/> draws one of its kind, from what the file says of it, and is otherwise left as it was, but for its area, which
    /// becomes what the drawing covers. One of a kind the library does not draw, or that the file says too little of, is left without
    /// (<see cref="PdfOperationCode.AnnotationNotDrawn"/>); a link and a popup have none to draw, and are passed over.
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="filter">Which annotations are drawn.</param>
    /// <returns>How many annotations are given an appearance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="filter"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or the filter names <see cref="PdfAnnotationSubtype.Widget"/>, the faces of form
    /// fields; or its pages name a label or a bookmark the document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The filter's pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page with an annotation to draw is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the
    /// document is a revision's view, or is being read or saved, or was changed by the filter's condition.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The drawing breaks the PDF/A or PDF/UA claim of the document, and <see cref="PdfAnnotatorOptions.Conformance"/> refuses it: nothing changed.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Pages share arrays of annotations, for more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again: nothing changed.
    /// </exception>
    int DrawMissingAppearances(IPdfDocument document, PdfAnnotationFilter filter);

    /// <summary>Draws annotations into the pages they are on, where a viewer shows them, and takes them out: what is seen stays seen, and is no longer an annotation.</summary>
    /// <remarks>
    /// <para>
    /// Each is drawn over the page's content as its appearance shows it, in the layer it is in, whose state goes on deciding. A note, or another icon that
    /// keeps its size and stays upright in a viewer, is drawn as it is seen at 100 %. Links and the faces of form fields stay as they are.
    /// </para>
    /// <para>
    /// Its popup goes with it, and so does what answers it or is grouped with it, whoever wrote that, even where the filter leaves it: drawn as well where
    /// it is seen. An answer that is not is taken out alone; another part of a group stays, and is no longer part of it. What they said that no drawing shows is reported (<see cref="PdfOperationCode.FlattenContentsLost"/>).
    /// A popup is never drawn, and a filter that names popups alone draws nothing. A file it pinned leaves as <see cref="Remove(IPdfDocument, PdfAnnotation)"/> says. One that is
    /// not seen where <see cref="PdfFlattenOptions.Mode"/> asks stays (<see cref="PdfOperationCode.FlattenHiddenSkipped"/>), and so does one without an
    /// appearance the library draws none for (<see cref="PdfOperationCode.FlattenNoAppearance"/>).
    /// </para>
    /// <para>On a signed document, this changes the pages, as a stamp does: a certification forbids it, where it may allow annotations.</para>
    /// </remarks>
    /// <param name="document">The document, opened by the library's own reader.</param>
    /// <param name="options">What is drawn; <see cref="PdfFlattenOptions.Default"/> when null.</param>
    /// <returns>How many annotations are drawn into the pages; one that shows nothing, as an answer to a note, is taken out and not counted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is not one the library's reader opened; or the filter names <see cref="PdfAnnotationSubtype.Widget"/>, the faces of form
    /// fields, or <see cref="PdfAnnotationSubtype.Link"/>; or its pages name a label or a bookmark the document lacks.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The filter's pages name one the document does not have.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page with an annotation to draw is no object of its own, which a repair of the document's page tree makes it (<c>IPdfRepairer</c>); or the
    /// document is a revision's view, or is being read or saved, or was changed by the filter's condition.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted: no save writes it yet.</exception>
    /// <exception cref="PdfConformanceException">
    /// The drawing of an annotation without an appearance breaks the PDF/A or PDF/UA claim of the document, and
    /// <see cref="PdfAnnotatorOptions.Conformance"/> refuses it; or the document claims PDF/A-3, and would still embed a file an annotation taken out alone
    /// associated with it: nothing changed.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Pages share arrays of annotations, or elements of the logical structure the same lists, for more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again: nothing changed.
    /// </exception>
    int Flatten(IPdfDocument document, PdfFlattenOptions? options = null);
}
