namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Changes the boxes, the size and the coordinates of pages: every page of a document (<see cref="IPdfDocument.Pages"/>), or those
/// <see cref="IPdfPageCollection.Only"/> names.
/// </summary>
/// <remarks>
/// <para>
/// Each call goes into the document's change set, and the save writes the pages, incremental or not. A page's own content is never written
/// again: the save places a stream before it, and reads it to know what it leaves open, which the report says
/// (<see cref="PdfOperationCode.ContentBalanced"/> and its like). A change is written on the page itself, never on a node other pages
/// inherit from, and a page that a change leaves as it is, is not written.
/// </para>
/// <para>
/// The transformation applies to the content the page has when it is saved, and shows nowhere in its dictionary until then: content set
/// between the change and the save is moved too.
/// </para>
/// <para>
/// What lies on a page moves with it: annotations, the destinations that name the page — of links, actions, bookmarks, the open action and
/// named destinations —, articles, and the bounding boxes of the logical structure and of the property lists in the page's resources. What
/// the library does not move is reported
/// (<see cref="PdfOperationCode.AnnotationNotTransformed"/>). The border of an annotation is scaled with its page, but for one left to its
/// default, which stays so: 1 point by ISO 32000-1, none in Acrobat. A page's thumbnail (<c>/Thumb</c>) stays as it is, and an annotation that a crop
/// box hid shows where the page grows, which is reported too (<see cref="PdfOperationCode.AnnotationRevealed"/>). Any of them throws a <see cref="Diagnostics.PdfLimitExceededException"/>,
/// nothing changed, past <see cref="PdfReaderLimits.MaxGeometryCopies"/>.
/// </para>
/// <para>
/// A crop hides what is outside it, and removes nothing: the content is still in the file, for a text search or another viewer to find.
/// </para>
/// </remarks>
public interface IPdfPageGeometry
{
    /// <summary>
    /// Fits what is visible of each page to a size, turned to follow the page as its reader sees it: a landscape page goes on the size in
    /// landscape. The page is scaled alike in both directions; its media box and its crop box become the size, at the origin, its other
    /// boxes follow the page, and its user unit becomes 1.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <param name="options">The margin, the scale and the alignment; none, or null: <see cref="PdfPageFitOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="size"/> is null.</exception>
    /// <exception cref="ArgumentException">The margin leaves nothing of the size. Nothing has changed then.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, is too large or too small to be scaled, or the document cannot change
    /// (<see cref="IPdfDocument.IsReadOnly"/>, or busy with a save or a validation). Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void FitTo(PdfPageSize size, PdfPageFitOptions? options = null);

    /// <summary>
    /// Crops each page: writes the crop box, which viewers show and print. A rectangle that passes the media box is clipped to it, and
    /// reported (<see cref="PdfOperationCode.BoxClipped"/>).
    /// </summary>
    /// <param name="area">What is kept.</param>
    /// <exception cref="ArgumentNullException"><paramref name="area"/> is null.</exception>
    /// <exception cref="ArgumentException">The area leaves nothing of a page. Nothing has changed then.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, or the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void Crop(PdfCropArea area);

    /// <summary>
    /// Gives, removes or keeps each box of each page. A box that passes the media box is clipped to it, and one kept that has nothing in
    /// common with a media box given is removed: both are reported (<see cref="PdfOperationCode.BoxClipped"/>).
    /// </summary>
    /// <param name="boxes">What becomes of each box.</param>
    /// <exception cref="ArgumentNullException"><paramref name="boxes"/> is null.</exception>
    /// <exception cref="ArgumentException">A box given has nothing in common with a page's media box. Nothing has changed then.</exception>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, or the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void SetBoxes(PdfPageBoxChanges boxes);

    /// <summary>
    /// Moves each page so that the lower left corner of its media box is at the origin, every box and what lies on the page with it: the
    /// page looks the same. A box whose corners the file gives in another order is written from its lower left to its upper right.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, is too large to be moved, or the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void MoveOriginToZero();

    /// <summary>
    /// Writes each page whose user unit (<see cref="PdfPage.UserUnit"/>) is not 1 in points of 1/72 inch, its boxes and what lies on it scaled:
    /// the page keeps its size on paper, for software that ignores the unit.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, would pass 14,400 points, the most a page without a user unit has (ISO 32000-1, Annex C), or the
    /// document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void FoldUserUnit();

    /// <summary>
    /// Writes each page that is shown turned (<see cref="PdfPage.Rotate"/>) as its reader sees it, its boxes and what lies on it turned
    /// alike, and its <c>/Rotate</c> 0: the page looks the same, for software that ignores the rotation.
    /// </summary>
    /// <remarks>
    /// The appearance of an annotation turns with it, in a copy that annotations turned alike share; one that stays upright, a note
    /// (<c>/Text</c>) or one whose <c>NoRotate</c> flag asks for it, keeps its appearance, and its upper left corner alone moves. A link turns with
    /// the text it covers whatever its flags, as most viewers show it. A viewer that
    /// follows the flag alone, as Chrome does, turned a note without it with the page, and then shows it upright beside where it was. A field's <c>/MK</c> says how it is
    /// turned, so that a viewer that draws it again draws it so.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    /// A page is no object of its own, is too large to be moved, or the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void FlattenRotation();
}
