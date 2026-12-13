using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages of a document (<see cref="IPdfDocument.Pages"/>), in the order its page tree lists them.
/// </summary>
/// <remarks>
/// The page tree is walked when the collection is first read, and again once the document has changed since: the list
/// keeps a few bytes a page, and the page itself (<see cref="PdfPage"/>) is read when asked for, what it inherits taken
/// from the nodes its path from the root went through.
/// </remarks>
public interface IPdfPageCollection : IReadOnlyCollection<PdfPage>
{
    /// <summary>Gets the page at <paramref name="index"/>.</summary>
    /// <param name="index">The page's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not less than <see cref="IReadOnlyCollection{T}.Count"/>.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfPage this[PdfPageIndex index] { get; }

    /// <summary>
    /// Turns page <paramref name="index"/> by <paramref name="turn"/> clockwise, writing the page's own <c>/Rotate</c>, so
    /// that an inherited rotation is never changed for the page's siblings. The edit waits in the document's change set for
    /// the save.
    /// </summary>
    /// <param name="index">The page's index.</param>
    /// <param name="turn">The turn: <see cref="PdfPageRotation.Clockwise270"/>, or <c>PdfPageRotation.Create(-90)</c>, turns it
    /// a quarter counterclockwise.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is past the last page.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page is no object of its own — it stands for a kid that is no page, or is written in its node's array — or the
    /// document cannot change (<see cref="IPdfDocument.IsReadOnly"/>, or busy with a save or a validation).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void Rotate(PdfPageIndex index, PdfPageRotation turn);

    /// <summary>
    /// Removes the pages at <paramref name="indexes"/>, each index counted before any is removed, from the page tree and from
    /// the document's objects. Every
    /// owner of a reference to a page removed drops it — a link on a page that stays, an outline item's destination, a named
    /// destination, the open action, the content of structure elements, a field's widgets, an article's beads —, and the
    /// save's <see cref="PdfSaveResult.Report"/> lists each (<see cref="PdfOperationCodes"/>). The edit waits in the
    /// document's change set for the save.
    /// </summary>
    /// <param name="indexes">The pages' indexes, each once.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is past the last page.</exception>
    /// <exception cref="ArgumentException">An index is given twice.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page tree is not one an edit can change in place — a node or a page listed twice, a kid that is no page, a node
    /// written inside another object; repair it first (<see cref="Repair.IPdfRepairer"/>) — or the document cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void RemoveAt(params ReadOnlySpan<PdfPageIndex> indexes);

    /// <summary>
    /// Moves page <paramref name="from"/> to <paramref name="to"/>, its index once moved. A page that lands under another node
    /// takes the attributes it inherited as its own entries, so that it keeps its boxes, its rotation and its resources. The
    /// edit waits in the document's change set for the save.
    /// </summary>
    /// <param name="from">The page's index.</param>
    /// <param name="to">The index the page has once moved.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="from"/> or <paramref name="to"/> is past the last page.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page tree is not one an edit can change in place (<see cref="RemoveAt"/>), or the document cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "from and to say which page goes where, as the page collection has named them since M06; a Visual Basic caller passes them by position.")]
    void Move(PdfPageIndex from, PdfPageIndex to);

    /// <summary>
    /// Inserts a blank page of <paramref name="size"/> at <paramref name="index"/>, with no content and empty resources. The
    /// edit waits in the document's change set for the save.
    /// </summary>
    /// <param name="index">The index the new page has: up to <see cref="IReadOnlyCollection{T}.Count"/>.</param>
    /// <param name="size">The page's media box.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is past <see cref="IReadOnlyCollection{T}.Count"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document has no page tree, or one an edit cannot change in place (<see cref="RemoveAt"/>), or cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void InsertBlank(PdfPageIndex index, PdfRectangle size);

    /// <summary>Adds a blank page of <paramref name="size"/> after the last (<see cref="InsertBlank"/>).</summary>
    /// <param name="size">The page's media box.</param>
    /// <exception cref="InvalidOperationException">
    /// The document has no page tree, or one an edit cannot change in place (<see cref="RemoveAt"/>), or cannot change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void AddBlank(PdfRectangle size);
}
