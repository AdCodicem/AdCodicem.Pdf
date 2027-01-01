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
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one the library's reader opened; or a link leads to a page the document lacks, or runs
    /// an action it does not hold (<see cref="PdfOtherTarget"/>).</exception>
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
    /// several of one stamp, and its identifier (<see cref="PdfMark.Id"/>) is not written. It is in the stamp's layer (<see cref="PdfMark.Layer"/>), which stays when
    /// it is taken out, and is seen where the stamp is (<see cref="PdfMark.Visibility"/>).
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
    PdfAnnotation Review(IPdfDocument document, PdfAnnotation annotation, PdfReviewState state, PdfReply? reply = null);

    /// <summary>
    /// Takes an annotation out of its page, with its popup, and with what answers it or is grouped with it, whoever wrote those
    /// (<see cref="PdfOperationCode.AnnotateRepliesRemoved"/>).
    /// </summary>
    /// <remarks>
    /// A file it pinned, or that was associated with it, goes with it, unless the document lists the file elsewhere (<see cref="PdfOperationCode.AnnotateAttachmentRemoved"/>), and so
    /// does its place in the document's logical structure, with an element that held nothing else; the structure of a certified document stays as it is, its place then
    /// leading to nothing (<see cref="PdfOperationCode.AnnotateTagKept"/>). What stays on the page names it no more
    /// (<see cref="PdfOperationCode.AnnotateReferenceDropped"/>), but for a script, which is not read. An incremental update leaves it in the bytes
    /// of the revisions before it, as it does anything taken out; a full rewrite does not write it, unless another page lists it too. What names it from
    /// another page, or from the document, names nothing from then on. Each call reads the page's annotations again: to take out many of them, use
    /// <see cref="Remove(IPdfDocument, PdfAnnotationFilter)"/> and <see cref="PdfAnnotationFilterBuilder.Matching"/>.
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
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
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
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    int Remove(IPdfDocument document, PdfAnnotationFilter filter);

    /// <summary>
    /// Draws the annotations of a filter that have no appearance (<see cref="PdfAnnotation.HasAppearance"/>), so that every viewer draws them the same.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each is drawn as <see cref="Add"/> draws one of its kind, from what the file says of it, and is otherwise left as it was, but for its area. That of a note
    /// and of a mark over text becomes what the drawing covers. That of a line, a polygon, a polyline or ink grows to hold what is drawn past it, or becomes
    /// what the drawing covers where the two do not meet. A border or a line the library does not draw is drawn as near to it as it does
    /// (<see cref="PdfOperationCode.AnnotateAppearanceApproximated"/>). A free text is drawn in the annotator's fonts, whatever the font the file names, in the
    /// size and the family its default appearance says, or its default style where that says none, or a family those fonts lack, and in the weight, the slant and the
    /// color the default style says, or those of the default appearance where that says none, the name of a standard font telling its weight and its slant. It is
    /// drawn in one style, whatever its rich text gives its parts, which is reported as well; one that does not fit is cut (<see cref="PdfOperationCode.AnnotateTextCut"/>).
    /// </para>
    /// <para>
    /// A stamp, whose words the file does not hold, an annotation of a kind the library does not draw, and one the file says too little of are left without
    /// (<see cref="PdfOperationCode.AnnotateAppearanceNotDrawn"/>). A link, a popup and an answer have none to draw, and are passed over.
    /// </para>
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
    /// Pages share arrays of annotations, or annotations the points or the text they are drawn from, for more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again; or the zigzags drawn have as many strokes: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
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
    /// A popup is never drawn, and a filter that names popups alone draws nothing. A file it held leaves as <see cref="Remove(IPdfDocument, PdfAnnotation)"/> says. One that is
    /// not seen where <see cref="PdfFlattenOptions.Mode"/> asks stays (<see cref="PdfOperationCode.FlattenHiddenSkipped"/>), and so does one without an
    /// appearance the library draws none for (<see cref="PdfOperationCode.FlattenNoAppearance"/>).
    /// </para>
    /// <para>A mark that is an annotation (<see cref="PdfMark.Visibility"/>) is the page's from then on: <see cref="IPdfStamper.Find"/> does not give it, and <see cref="IPdfStamper.Remove"/> leaves it.</para>
    /// <para>
    /// In a tagged document, a drawing that holds words, a free text or a stamp, takes the place its annotation had in the logical structure, and is read there; any other
    /// drawing is out of the structure, as decoration is.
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
    /// Pages share arrays of annotations, elements of the logical structure the same lists, or annotations without an appearance the points or the text
    /// they are drawn from, for more than <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be gone through again; or the zigzags drawn have as many
    /// strokes: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    int Flatten(IPdfDocument document, PdfFlattenOptions? options = null);
}
