using AdCodicem.Pdf.Annotations;
namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The files a document carries, at every level (M06, *Attachments and associated files*): the document's
/// <c>/EmbeddedFiles</c> name tree and its <c>/AF</c>, each page's <c>/AF</c> and <c>FileAttachment</c> annotations, and each
/// annotation's <c>/AF</c>, in that order — the tree's in its keys' order, then the catalog's <c>/AF</c> not in the tree, then
/// page by page.
/// </summary>
/// <remarks>
/// <para>
/// The attachments are listed when first asked for, and again once the document has changed, or its index was rebuilt. An edit waits in the document's
/// change set, as every edit does, and is written by the next save, as a full rewrite or an incremental update; it gives the
/// attachment as the document now lists it. The bytes of an attachment added are read only by a save
/// (<see cref="PdfAttachmentSpec.Content"/>).
/// </para>
/// <para>
/// An edit at the document's level writes the <c>/EmbeddedFiles</c> name tree anew, balanced, its keys sorted by their bytes:
/// a pair the file's tree held twice, or under a key that is no string, is not carried. An attachment removed leaves the
/// document only once nothing else names its file specification; a full rewrite then leaves its bytes out.
/// </para>
/// <para>
/// A document whose metadata claims PDF/A keeps its claim true: an edit that would write a file the claim does not admit
/// throws <see cref="Diagnostics.PdfConformanceException"/> before anything changes. PDF/A-1 admits no embedded file. PDF/A-2
/// admits one that is itself PDF/A-1 or PDF/A-2, as <see cref="PdfAttachmentSpec.IsPdfA"/> vouches. PDF/A-3 asks each file for
/// its media type (<see cref="PdfAttachmentSpec.MimeType"/>) and its relationship (<see cref="PdfAttachmentSpec.Relationship"/>),
/// and to be associated with the document or a part of it through an <c>/AF</c> array, which a file the name tree alone holds,
/// or a <c>FileAttachment</c> annotation alone, is not. PDF/A-4 asks the same media type and relationship, and, but at its
/// levels e and f, a file that is itself PDF/A-1, PDF/A-2 or PDF/A-4. The claim is read from the metadata packet; where the
/// packet does not decode whole or parse, its part alone is known, and PDF/A-4 is held to its base level, as under a level it
/// does not define. Only the file an edit writes is judged, one the document held already is not; an edit that takes a file
/// out — a removal, a <see cref="Replace"/> — is refused only where it breaks the claim itself, as <see cref="Remove"/> says.
/// </para>
/// </remarks>
public interface IPdfAttachmentCollection : IReadOnlyCollection<PdfAttachment>
{
    /// <summary>Gets the attachment the document's <c>/EmbeddedFiles</c> name tree holds under <paramref name="key"/>; null for none.</summary>
    /// <param name="key">The key, as text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment? Find(string key);

    /// <summary>
    /// Attaches a file to the document: in its <c>/EmbeddedFiles</c> name tree under <see cref="PdfAttachmentSpec.Key"/>, and
    /// in its catalog's <c>/AF</c> when <see cref="PdfAttachmentSpec.Relationship"/> is set.
    /// </summary>
    /// <param name="spec">The file.</param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The key names an attachment already, and <see cref="PdfAttachmentSpec.Collision"/> refuses it, or no PDF text string can
    /// hold the description: nothing changed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only, or its trailer holds its catalog directly, where no edit can reach it: repair it first.
    /// </exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and the file breaks the claim, as the remarks of <see cref="IPdfAttachmentCollection"/> say: a
    /// file without <see cref="PdfAttachmentSpec.Relationship"/> is held in the name tree alone.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment Add(PdfAttachmentSpec spec);

    /// <summary>
    /// Attaches files to the document in one edit, each as <see cref="Add(PdfAttachmentSpec)"/> attaches one: all of them, or
    /// none where one is refused.
    /// </summary>
    /// <remarks>
    /// An edit costs what the document already holds, so that files added one at a time cost the square of their number;
    /// added together, they cost one edit. The files are read in their order, which decides the names
    /// <see cref="PdfAttachmentCollision.Rename"/> gives: a key a file before it took is held already.
    /// </remarks>
    /// <param name="specs">The files, read once; none changes nothing.</param>
    /// <returns>The attachments, in the order of <paramref name="specs"/>, as the document now lists them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="specs"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// A specification is null, or its key names an attachment already, one of a file before it included, and its
    /// <see cref="PdfAttachmentSpec.Collision"/> refuses it, or no PDF text string can hold a description: nothing changed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only, or its trailer holds its catalog directly, where no edit can reach it: repair it first.
    /// </exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and a file breaks the claim, as <see cref="Add(PdfAttachmentSpec)"/> says: nothing changed.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IReadOnlyList<PdfAttachment> AddRange(IEnumerable<PdfAttachmentSpec> specs);

    /// <summary>Associates a file with a page: in the page's <c>/AF</c>.</summary>
    /// <param name="page">The page.</param>
    /// <param name="spec">The file; its <see cref="PdfAttachmentSpec.Key"/> is not read.</param>
    /// <returns>
    /// The attachment, as the document now lists it: at the first holder that names the page's <c>/AF</c>, for an array of
    /// its own several name.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is not a page of the document.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only, or the page is no page object of its own: repair the page tree first. Also, the edit
    /// undone, when the page's <c>/AF</c> is an array a page names as its annotations, where no listing reads the file.
    /// </exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and the file breaks the claim, as the remarks of <see cref="IPdfAttachmentCollection"/> say.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment Add(PdfPageIndex page, PdfAttachmentSpec spec);

    /// <summary>
    /// Pins a file on a page: a <c>FileAttachment</c> annotation made over <paramref name="area"/>, its file the one
    /// <paramref name="spec"/> gives, its <c>/Contents</c> the file's description, or its name where it has none or an empty one, listed in the page's own
    /// <c>/Annots</c>. Its icon is drawn as large as the area holds it, in its middle, so that every viewer shows the same. In a tagged document it has its
    /// place in the logical structure, as an annotation the annotator adds (<see cref="PdfOperationCode.AnnotateTagAppended"/>), which keeps a PDF/UA claim.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="area">Where the annotation lies on the page, in default user space units.</param>
    /// <param name="spec">
    /// The file; its <see cref="PdfAttachmentSpec.Key"/> is not read. A file pinned so is not an associated file: a
    /// <see cref="PdfAttachmentSpec.Relationship"/> is written in its file specification alone, but on a document that claims PDF/A-3, which asks for the
    /// association: the annotation's <c>/AF</c> then names the file too, and the document lists it at both levels.
    /// </param>
    /// <param name="icon">The icon the file is shown as; <see cref="PdfAttachmentIcon.PushPin"/> when null. One viewers do not name is written, and drawn as that one.</param>
    /// <returns>The attachment, as the document now lists it: at the page's level.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="icon"/> is its type's default, which names no icon.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="page"/> is not a page of the document, or <paramref name="area"/> is too large to draw an icon in.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only, or the page is no page object of its own: repair the page tree first; or the document's
    /// structure takes no element more, an object of it being the page's too or its parent tree full.
    /// </exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document's metadata claims PDF/UA, and it has no structure, or one its certification keeps as it is, or its catalog states no language; or
    /// PDF/A-4 at another level than F, which has no such annotation; or PDF/A, and the file is one it does not admit, as the remarks say, or the document
    /// has no output intent that says how to show the icon: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment Add(PdfPageIndex page, PdfRectangle area, PdfAttachmentSpec spec, PdfAttachmentIcon? icon = null);

    /// <summary>Associates a file with an annotation: in the annotation's <c>/AF</c>.</summary>
    /// <param name="annotation">The annotation's object, which a page's <c>/Annots</c> lists.</param>
    /// <param name="spec">The file; its <see cref="PdfAttachmentSpec.Key"/> is not read.</param>
    /// <returns>
    /// The attachment, as the document now lists it: at the first holder that names the annotation's <c>/AF</c>, for an
    /// array of its own several name.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentException">No page's <c>/Annots</c> lists <paramref name="annotation"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only. Also, the edit undone, when the annotation's <c>/AF</c> is an array a page names as its
    /// annotations, where no listing reads the file.
    /// </exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and the file breaks the claim, as the remarks of <see cref="IPdfAttachmentCollection"/> say.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment Add(Objects.PdfObjectId annotation, PdfAttachmentSpec spec);

    /// <summary>
    /// Puts another file in an attachment's place: under its key, at its place in an <c>/AF</c> array, or as its
    /// <c>FileAttachment</c> annotation's file. That annotation's <c>/Contents</c> becomes the new file's description, or
    /// its name, where it was the old file's, or missing, or where <paramref name="spec"/> gives a description, which then
    /// takes the place of its rich text (<c>/RC</c>) too; text an author wrote stays otherwise. The key stays the
    /// attachment's; <see cref="PdfAttachmentSpec.Key"/> and <see cref="PdfAttachmentSpec.Collision"/> are not read.
    /// </summary>
    /// <param name="attachment">
    /// The attachment, as this collection listed it: one of a listing made before an edit is found again by its level, its
    /// owner, its key and its file specification — the same object, or, for one written directly, the same name and embedded
    /// file in the same holder —, the one at the same index preferred where two are alike.
    /// </param>
    /// <param name="spec">The file put in its place.</param>
    /// <returns>The attachment, as the document now lists it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="attachment"/> or <paramref name="spec"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="attachment"/> was listed by another document, or the document no longer lists it.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is read-only.</exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and the file breaks the claim, as the remarks of <see cref="IPdfAttachmentCollection"/> say:
    /// the file takes the place of the attachment's, associated where it was, with its relationship unless
    /// <paramref name="spec"/> gives one; or the file it takes out stays listed unassociated in a document that claims
    /// PDF/A-3, as <see cref="Remove"/> says.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfAttachment Replace(PdfAttachment attachment, PdfAttachmentSpec spec);

    /// <summary>
    /// Removes an attachment from where it is held: its key from the name tree and its file from the catalog's <c>/AF</c>, its
    /// file from a page's or an annotation's <c>/AF</c>, or its <c>FileAttachment</c> annotation from its page, with its
    /// pop-ups there and its place in the logical structure, where no other page lists it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The objects an <c>Add</c> or a <see cref="Replace"/> of the same session made for the file — its specification, its
    /// embedded file and its parameters, its annotation — are taken out of the document with it, unless an object the session
    /// added or changed still refers to them, or the document still lists the file: an incremental update, which writes every
    /// object the session added, then writes none of the file's bytes, as a full rewrite does, and no later save reads its
    /// content. <see cref="Replace"/> takes the file it replaces out alike. An object the caller added is never taken out. An
    /// annotation the session did not make, the file's or one the caller added, whose change is still the one an edit of this
    /// collection made — its file replaced, a file associated with it —, and the array of associated files it names, keep
    /// their number, that change and every edit made in it, the caller's among them: only the files taken out leave them, unless the document still lists
    /// the annotation or another holder of the array — the files leave the arrays, and a file a <see cref="Replace"/> gave a
    /// <c>FileAttachment</c> annotation gives its place back to the one it replaced, with the text the replacement wrote. An
    /// object of the file that still refers to the annotation — an answer given to it —
    /// finds it so, and one that shares the array finds it without those files. One the caller recorded again since is the
    /// caller's: what it names stays.
    /// The nodes of the name tree the collection writes are its own: each edit of the tree writes it anew and takes out the
    /// nodes it wrote before, which a reference another object was given to one of them then reads as null.
    /// </para>
    /// <para>
    /// A removal that would break the document's PDF/A claim is refused before anything changes: that of the last file of the
    /// name tree of a document that claims PDF/A-4f, which asks for embedded files — where the packet gives no level, it is
    /// not held to f —, and, in a document that claims PDF/A-3, which asks every embedded file to be associated, one that
    /// leaves a file still listed — in the name tree, or as a <c>FileAttachment</c> annotation's — associated nowhere the
    /// listing walks: the <c>/AF</c> of the catalog, the pages and their annotations, not that of a structure element or an
    /// XObject. <see cref="Replace"/> is refused alike where the file it takes out stays listed so.
    /// </para>
    /// </remarks>
    /// <param name="attachment">
    /// The attachment, as this collection listed it: one of a listing made before an edit is found again by its level, its
    /// owner, its key and its file specification — the same object, or, for one written directly, the same name and embedded
    /// file in the same holder —, the one at the same index preferred where two are alike.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="attachment"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="attachment"/> was listed by another document, or the document no longer lists it.
    /// </exception>
    /// <exception cref="InvalidOperationException">The document is read-only.</exception>
    /// <exception cref="Diagnostics.PdfConformanceException">
    /// The document claims PDF/A, and the removal breaks the claim, as the remarks say: nothing changed.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the document's metadata for its PDF/A claim reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; or the elements of the document's
    /// structure share lists, for more than may be read again: nothing changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    void Remove(PdfAttachment attachment);
}
