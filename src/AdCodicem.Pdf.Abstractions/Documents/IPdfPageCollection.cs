using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The pages of a document (<see cref="IPdfDocument.Pages"/>), in the order its page tree lists them.
/// </summary>
/// <remarks>
/// The page tree is walked when the collection is first read, and again once the document has changed since: the list
/// keeps a few bytes a page, and the page itself (<see cref="PdfPage"/>) is read when asked for, what it inherits taken
/// from the nodes its path from the root went through. The operations of <see cref="IPdfPageGeometry"/> change every page;
/// <see cref="Only"/> gives the same ones for some.
/// </remarks>
public interface IPdfPageCollection : IReadOnlyCollection<PdfPage>, IPdfPageGeometry
{
    /// <summary>Gets the page at <paramref name="index"/>.</summary>
    /// <param name="index">The page's index.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not less than <see cref="IReadOnlyCollection{T}.Count"/>.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfPage this[PdfPageIndex index] { get; }

    /// <summary>
    /// Gets the pages' labels, as the document's <c>/PageLabels</c> number tree gives them, read when first asked for and
    /// again once the document has changed, or its index was rebuilt, since: <see cref="PdfPageLabels.None"/> where the document has no tree, or one
    /// that gives no page a label.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The tree is walked from its root, each node and each array of kids entered once, so that one whose kids loop ends and
    /// one that shares its kids among many nodes is read once; a prefix many keys name is decoded once. Its keys past the
    /// last page are ignored, and a key given twice keeps the value met last, each node's entries read before its kids, left
    /// to right; <c>/Limits</c> is not read. A value that is no dictionary reads as an empty label, an unknown <c>/S</c> as none, a <c>/St</c> less than 1 or
    /// missing as 1, a <c>/P</c> that is no string as no prefix; the validator reports each (M02).
    /// </para>
    /// <para>
    /// An edit that moves pages — <see cref="RemoveAt"/>, <see cref="Move"/>, <see cref="InsertBlank"/> — keeps each page's
    /// label with it: the labels are taken page by page, the edit applied, and the fewest ranges that give them written
    /// back in the document's change set, with a range at page 0. A page inserted continues the label of the page before it,
    /// the same style and prefix and the next number; inserted first, it has an empty label. A document with no labels keeps
    /// none, and its pages show their new numbers; a tree that labels no page, or no page left, is removed. An edit carries
    /// the ranges, not their text, so it does not weigh them against <see cref="PdfReaderLimits.MaxPageLabelLength"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A label passes <see cref="PdfReaderLimits.MaxPageLabelLength"/>, and the document was opened with
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/>.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfPageLabels Labels { get; }

    /// <summary>
    /// Gives the operations that change the boxes, the size and the coordinates of pages for the pages named alone:
    /// <c>document.Pages.Only(2, 3..5).Crop(PdfCropArea.Margins(20))</c>.
    /// </summary>
    /// <remarks>
    /// The pages are found when this is called, and it is those pages the operations change, wherever an edit moves them; once one
    /// was removed, they are refused.
    /// </remarks>
    /// <param name="pages">The pages, one named twice counted once.</param>
    /// <returns>The operations.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An item names a page the document does not have.</exception>
    /// <exception cref="ArgumentException">An item names a label no page shows, or a bookmark the outline lacks or that leads to no page.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IPdfPageGeometry Only(params PdfPageSelection pages);

    /// <summary>
    /// Turns page <paramref name="index"/> by <paramref name="turn"/> clockwise, writing the page's own <c>/Rotate</c>, so
    /// that an inherited rotation is never changed for the page's siblings. The edit waits in the document's change set for
    /// the save.
    /// </summary>
    /// <param name="index">The page's index.</param>
    /// <param name="turn">The turn: <see cref="PdfPageRotation.Clockwise270"/>, or <c>PdfPageRotation.Create(-90)</c>, turns it
    /// a quarter counterclockwise; <see cref="PdfPageRotation.None"/> changes nothing.</param>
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
    /// save's <see cref="PdfSaveResult.Report"/> lists each (<see cref="PdfOperationCode"/>). The edit waits in the
    /// document's change set for the save. The marks put on the pages go with them, as <see cref="IPdfStamper"/> says.
    /// </summary>
    /// <param name="indexes">The pages' indexes, each once.</param>
    /// <exception cref="ArgumentOutOfRangeException">An index is past the last page.</exception>
    /// <exception cref="ArgumentException">An index is given twice.</exception>
    /// <exception cref="InvalidOperationException">
    /// The page tree is not one an edit can change in place — a node or a page listed twice, a kid that is no page, a node
    /// written inside another object; repair it first (<see cref="Repair.IPdfRepairer"/>) —, the catalog holds page labels
    /// but the trailer's <c>/Root</c> leads to no catalog dictionary the edit could write them back in, no object number is
    /// left for the objects the labels written back need — nodes past 64 ranges, a long prefix several ranges share —, or
    /// the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, or the labels written
    /// back need an object of their own and <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut the scan for the
    /// object numbers the file names, whatever <see cref="PdfReaderOptions.ThrowOnLimit"/> says, as
    /// <see cref="IPdfDocument.AddObject"/> refuses. Nothing has changed then where the scan was cut or the guard reached before
    /// the edit's first change. A guard reached while the owners of references to the pages drop them leaves the pages
    /// removed and their labels written back, and the owners not reached yet keep what they named; one reached while the pages
    /// that stay are looked through for the layers the marks removed had brought leaves those layers listed.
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
    /// The page tree is not one an edit can change in place, the catalog holds page labels the edit could not write back
    /// (<see cref="RemoveAt"/>), or the document cannot change. Nothing has changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, or the scan for the
    /// object numbers the file names was cut, as <see cref="RemoveAt"/> says. Nothing has changed then where the scan was cut or
    /// the guard reached before the edit's first change.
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
    /// The document has no page tree, or one an edit cannot change in place, its catalog holds page labels the edit could not
    /// write back (<see cref="RemoveAt"/>), no object number is left for the page, or it cannot change. Nothing has changed
    /// then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, or the scan for the
    /// object numbers the file names was cut, as <see cref="RemoveAt"/> says. Nothing has changed then where the scan was cut or
    /// the guard reached before the edit's first change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void InsertBlank(PdfPageIndex index, PdfRectangle size);

    /// <summary>
    /// Inserts pages of <paramref name="source"/> at <paramref name="index"/>, as an assembly of two parts — this document,
    /// kept in place, and the pages inserted — writes them: the pages copied with everything they use, what two pages share
    /// written once, and every policy an assembler applies carried with them (<paramref name="options"/>). The edit waits in
    /// the document's change set for the save, in either mode, its report carried by the save's result
    /// (<see cref="PdfSaveResult.Report"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// This document is the base: its objects stay where they are, its catalog keeps what it holds — the pages its viewer
    /// preferences print following its pages —, and the merges add what the pages bring — their outline, under <see cref="PdfAssemblyPartOptions.Title"/> where <paramref name="part"/> gives one,
    /// after the document's; their named destinations, attachments, layers, output intents and name trees, a name that
    /// collides renamed; their labels, as <see cref="PdfPageInsertOptions.PageLabels"/> says; their form fields, into the
    /// document's form, as <see cref="PdfPageInsertOptions.FieldCollisions"/> says, the document's own fields keeping their
    /// names and their numbers — but a field merged with its widget that a join parts from it: the widget keeps the number,
    /// the field is written apart —. Where a field of the pages is kept, the document's form is written again, and an XFA form
    /// it holds is removed and reported (<see cref="PdfOperationCode.XfaRemoved"/>): a dynamic one leaves its placeholder pages
    /// as they are. Their logical structure goes into the document's, as <see cref="PdfPageInsertOptions.Structure"/> says:
    /// the document's elements, its pages' keys into its parent tree and its identifiers stay, its structure root — and the
    /// grouping element that holds the content around them, where one does — written again with the pages' elements among
    /// its kids, between the elements that hold the content of the pages around them, a type, class or identifier of the pages that
    /// the document means otherwise renamed and reported. The conformance the document claims stays claimed only while the
    /// pages keep it, and a claim lost is reported. A page that lands under a node giving a crop box or a rotation keeps its
    /// own.
    /// </para>
    /// <para>
    /// Where some pages of <paramref name="source"/> are inserted, the resources their content does not use are left behind,
    /// unreported, unless <see cref="PdfPageInsertOptions.PruneResources"/> is false: their content is decoded for it.
    /// </para>
    /// <para>
    /// The content of the pages is not kept: the change set holds their streams as <paramref name="source"/> holds them, and
    /// the save, as any read of the pages inserted, reads them from it. Keep <paramref name="source"/> open, and its file
    /// unchanged, for as long as this document is used; a save refuses once it is disposed.
    /// </para>
    /// </remarks>
    /// <param name="index">The index the first page inserted has: up to <see cref="IReadOnlyCollection{T}.Count"/>.</param>
    /// <param name="source">The document the pages come from: another document than this one, opened by the same library.</param>
    /// <param name="part">
    /// Which pages of <paramref name="source"/> are inserted — all by default —, the title their outline goes under, and the
    /// name of the field their fields go under (<see cref="PdfPageInsertOptions.FieldCollisions"/>);
    /// <see cref="PdfAssemblyPartOptions.LabelPrefix"/> is not read.
    /// </param>
    /// <param name="options">The policies; <see cref="PdfPageInsertOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="index"/> is past <see cref="IReadOnlyCollection{T}.Count"/>, or <paramref name="part"/> names a page
    /// <paramref name="source"/> lacks.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="source"/> is this document, or one another library opened, or has no page, or <paramref name="part"/>
    /// names a page twice.
    /// </exception>
    /// <exception cref="Diagnostics.PdfEncryptedException">Either document is encrypted.</exception>
    /// <exception cref="Diagnostics.PdfSignatureInvalidationException">
    /// The policy for signed or certified parts refuses the pages.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A field of the pages inserted collides with one of the document's and <see cref="PdfPageInsertOptions.FieldCollisions"/>
    /// refuses it, or cannot join it; marks were put on the source's pages (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), and such
    /// pages are copied from the file its save wrote; the document's structure holds keys into its parent tree up to the greatest a key can be,
    /// which leaves none for the pages' structure; the document has no page tree, or one an edit cannot change in place, its trailer names no
    /// catalog to write back, no
    /// object number is left, either document cannot change or be read now, or the document was edited while it was read,
    /// from a callback. Nothing has changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and a document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, or a walk of either was
    /// cut. Nothing has changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfWriteException">
    /// A value the pages bring nests deeper than this document's <see cref="PdfReaderLimits.MaxNestingDepth"/>, past which it
    /// would read as null, or a signed part's original to attach is larger than 2 GiB. Nothing has changed then.
    /// </exception>
    /// <exception cref="ObjectDisposedException">Either document was disposed.</exception>
    void Insert(PdfPageIndex index, IPdfDocument source, PdfAssemblyPartOptions? part = null, PdfPageInsertOptions? options = null);

    /// <summary>
    /// Inserts the pages made of an image file at <paramref name="index"/>, one for each of its frames, as an assembly makes
    /// them of a part (<see cref="PdfAssemblyPart.FromImage(string, PdfImagePageOptions?, PdfAssemblyPartOptions?)"/>): the
    /// image's data is the file's own wherever PDF can hold it (<see cref="PdfImagePageOptions.AllowLosslessRewrites"/>). The edit waits in the document's change set for the save, whose report
    /// says what a page could not take from the file, or took otherwise (<see cref="PdfSaveResult.Report"/>).
    /// </summary>
    /// <remarks>
    /// The change set holds the image's headers alone, and a few of its rows at most: the save, as any read of the pages inserted, reads its data from the file
    /// or the stream, which this document opens once and closes when it is disposed. Leave the file unchanged until then. The
    /// pages follow the policies <see cref="Insert"/> applies by default. The insertion itself reads the image once, to write
    /// one inserted twice a single time. An incremental save to a stream holds what it appends in memory, the image with it,
    /// unless <see cref="PdfSaveOptions.TemporaryDirectory"/> names a directory.
    /// </remarks>
    /// <param name="index">The index the first page inserted has: up to <see cref="IReadOnlyCollection{T}.Count"/>.</param>
    /// <param name="source">The image file.</param>
    /// <param name="options">How it becomes pages; <see cref="PdfImagePageOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is its type's default, which names no file.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is past <see cref="IReadOnlyCollection{T}.Count"/>.</exception>
    /// <exception cref="Diagnostics.PdfImageException">
    /// The file is of no format the library makes a page of, uses a feature PDF cannot hold, or has damaged headers. Nothing has
    /// changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="InvalidOperationException">
    /// The source's factory gave no stream, or one that does not read and seek; or the document cannot take the pages, as
    /// <see cref="Insert"/> says. Nothing has changed then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// The image would take more pieces of its file than <see cref="PdfReaderLimits.MaxImagePieces"/>, or its samples, encoded otherwise,
    /// or its color profile past <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>, or a read of the document
    /// was cut by a guard, as <see cref="Insert"/> says. Nothing has changed then.
    /// </exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path is a directory, or a file the caller may not read.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void InsertImage(PdfPageIndex index, PdfImageSource source, PdfImagePageOptions? options = null);

    /// <summary>Adds a blank page of <paramref name="size"/> after the last (<see cref="InsertBlank"/>).</summary>
    /// <param name="size">The page's media box.</param>
    /// <exception cref="InvalidOperationException">
    /// The document has no page tree, or one an edit cannot change in place, its catalog holds page labels the edit could not
    /// write back (<see cref="RemoveAt"/>), no object number is left for the page, or it cannot change. Nothing has changed
    /// then.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened with <see cref="PdfReaderOptions.ThrowOnLimit"/>, or the scan for the
    /// object numbers the file names was cut, as <see cref="RemoveAt"/> says. Nothing has changed then where the scan was cut or
    /// the guard reached before the edit's first change.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void AddBlank(PdfRectangle size);

    /// <summary>
    /// Writes the pages at <paramref name="indexes"/>, in that order, into <paramref name="output"/> as a new document: each
    /// page with what it inherited made its own, under a fresh balanced page tree, and every object it leads to copied with
    /// its streams as they are encoded, a resource equal to one written already written once. The document itself does not
    /// change; its pending edits are what is copied, but for marks (<see cref="IPdfStamper"/>), with which it is refused.
    /// </summary>
    /// <remarks>
    /// The document written carries the pages, the labels they had (<see cref="Labels"/>), the document information
    /// dictionary and what the merges of the catalog carry of it (M06's catalog table): the layers, output intents, viewer
    /// preferences, articles and metadata; the attachments; the logical structure, pruned of the elements whose content lies
    /// on pages not extracted; the name trees — the document's scripts among them, carried as written, never run, and
    /// reported (<see cref="PdfOperationCodes.ActiveContentCarried"/>), as the multimedia annotations of the pages extracted
    /// are —; each markup's popup, opening over it; the interactive form, its fields with a widget on a
    /// page extracted and those with no widget at all; and the outline items, named destinations and links whose page was
    /// extracted, each opening its page in the new document, and the open action, what goes to a page not extracted left out
    /// and reported (<see cref="PdfOperationCodes.LinkRemoved"/>, <see cref="PdfOperationCodes.OutlineItemDropped"/>,
    /// <see cref="PdfOperationCodes.NamedDestinationRemoved"/>, <see cref="PdfOperationCodes.OpenActionRemoved"/>). A key of
    /// the catalog no merge carries yet is left out and named in the result's
    /// <see cref="PdfSaveResult.Report"/> (<see cref="PdfOperationCodes.CatalogEntryDropped"/>), and a value that referred to a
    /// page not extracted is written as nothing (<see cref="PdfOperationCodes.PageReferenceDropped"/>).
    /// <para>
    /// A resource the pages were given and do not use is left behind, unreported, unless
    /// <see cref="PdfSaveOptions.PruneResources"/> is false.
    /// </para>
    /// <para>
    /// No signature survives into the document written, which is new bytes: each signature field is copied without its value
    /// and named in the report (<see cref="PdfOperationCode.SignatureNotCarried"/>), as <see cref="PdfSignedPartPolicy.CarryUnsigned"/>
    /// says. A certified document is refused, as <see cref="PdfCertifiedPartPolicy.Refuse"/> says, unless
    /// <see cref="PdfSaveOptions.Signatures"/> is <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>, which extracts it as
    /// <see cref="PdfCertifiedPartPolicy.Insist"/> says; <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/> refuses
    /// signed pages, as <see cref="PdfSignedPartPolicy.Refuse"/> says.
    /// </para>
    /// </remarks>
    /// <param name="output">The stream the new document is written to.</param>
    /// <param name="indexes">The pages to extract, each once.</param>
    /// <param name="options">The options of the file written — version, cross-reference format, identifier —; null for the defaults.</param>
    /// <param name="progress">What receives the progress, counted in pages under <see cref="PdfProgressStage.Writing"/>; null for none.</param>
    /// <param name="cancellationToken">The token that cancels the extraction.</param>
    /// <returns>What was written, and the report of what was left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; <paramref name="indexes"/> is empty or names a page twice; or
    /// <paramref name="options"/> ask for an incremental update, or for object streams with a classic table.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside the pages.</exception>
    /// <exception cref="Diagnostics.PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="Diagnostics.PdfSignatureInvalidationException">
    /// The document is certified and <see cref="PdfSaveOptions.Signatures"/> is not <see cref="PdfSignaturePolicy.AllowInvalidatingSignatures"/>, or it is
    /// signed and that policy is <see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>: nothing was written.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A read the extraction made — the copy of the pages, or a merge of the catalog — was cut by a guard.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another operation runs on the document; or marks were put on its pages (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), saved since or not:
    /// open the file saved, and extract from it.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfSaveResult Extract(
        Stream output, ReadOnlySpan<PdfPageIndex> indexes, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
