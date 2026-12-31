using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A PDF document opened for reading, and the edits recorded on it.
/// </summary>
/// <remarks>
/// Opening a document indexes it from its cross-reference sections, with the objects a cross-reference stream's
/// dictionary refers to for its data and its rows, and reads its catalog through the trailer's <c>/Root</c>, with what
/// its <c>/Type</c> and its <c>/Version</c> refer to. When
/// <c>/Root</c> leads to no catalog, opening loads the indexed objects one after another until one is a catalog, and
/// rebuilds the index when none is. A rebuild scans the whole file and loads every object written directly in it, to
/// take in those its object streams hold, then looks for the catalog the same way if <c>/Root</c> still leads to
/// none. It happens as the document opens when its sections cannot be read or lead to no catalog, and, as it opens or
/// later, when an object it reads is neither where its entry places it nor near it, or is missing from an index the
/// sections did not give whole, or when a validation starts and such a read could still happen: <see cref="WasRepaired"/>
/// can turn true after opening. Anything else is read when something asks for it. A document is not thread-safe: it
/// caches what it parses, so one document belongs to one thread at a time. Several documents can of course be processed
/// in parallel, and the reader holds no shared mutable state to make that unsafe.
/// <para>
/// A rebuild after opening changes what the document answers next, not what it handed out (#167). <see cref="WasRepaired"/>,
/// <see cref="ObjectCount"/> and the entries <see cref="Diagnostics"/> holds change at once; the next enumeration of
/// <see cref="ObjectNumbers"/> gives the rebuilt index's numbers, and the next <see cref="Trailer"/> the rebuilt trailer,
/// which <see cref="Catalog"/> and <see cref="IsEncrypted"/> read. An enumeration under way, of the object numbers or of
/// the diagnostics, goes on over what it began with, and never throws for the rebuild; a trailer taken before, and every
/// object read before, is left as it was, and a trailer taken after is never changed. Only a caller's own
/// <see cref="IO.PdfFileSource"/>, reading the document from inside the read that rebuilds, can take a trailer the rebuild
/// still changes, or step an enumeration of the diagnostics across what the rebuild withdraws and records again.
/// </para>
/// <para>
/// A rebuild a read sets off while that read is still under way is finished before the read returns or its exception
/// leaves, unless the source fails one of the rebuild's own reads. A rebuild the source so fails — in its scan of the file
/// or in its finish, set off by a read or by the start of a validation — is left unfinished, and the next read or
/// validation runs it again (#167). Until then, <see cref="Trailer"/>, <see cref="Catalog"/>, <see cref="IsEncrypted"/>,
/// <see cref="ObjectCount"/> and <see cref="ObjectNumbers"/> describe the unfinished rebuild: the index lacks the entries
/// the scan or the finish had not taken in, and the trailer lacks what the scan had not merged and a <c>/Root</c> the
/// finish would search for. Asking them finishes nothing, but for the <c>/Root</c> that trailer names — the file's own
/// <c>/Root</c>, not the catalog a search found as the document opened —, which <see cref="Catalog"/> reads, finishing the
/// rebuild first. <see cref="Catalog"/> so gives the object that <c>/Root</c> names, which need not be a catalog, and null
/// when it names a free number or the trailer names none, though opening found a catalog; the next call gives the
/// finished rebuild's.
/// </para>
/// <para>
/// A rebuild the token of a validation cancels is left unfinished the same way, its reports withdrawn, but is run again,
/// under no token, as soon as <see cref="Trailer"/>, <see cref="Catalog"/>, <see cref="ObjectCount"/> or
/// <see cref="ObjectNumbers"/> is asked, as by the next read or validation: they never describe a rebuild half done by a
/// cancellation (ADR 61). <see cref="Diagnostics"/> lacks the rebuild's reports until then. Run so, the rebuild scans the
/// whole file, and can throw what a rebuild a read sets off throws: a guard reached, the document opened to throw on one,
/// or what the source throws.
/// </para>
/// <para>
/// Once disposed, a document answers nothing but its <see cref="Diagnostics"/>, the record of its reading, and
/// <see cref="IDisposable.Dispose"/>: every other member throws <see cref="ObjectDisposedException"/>, and so does whatever reaches
/// back into it from an object taken before — a reference resolved, through <see cref="PdfReference.Resolve"/> or an
/// accessor that resolves, a stream's data asked for —, however it was opened and whether or not it was read before.
/// What was handed out stays the caller's: a dictionary's direct values, a stream's <see cref="PdfStream.RawLength"/>,
/// every object's <c>ToString</c>. Disposing lets go of what the document kept: the objects it read, its index, and the
/// file, closed when it was opened from a path, and held no longer when it was opened from memory or a stream. A stream's
/// raw bytes taken before from a document held in memory are a view of that memory rather than a copy
/// (<see cref="PdfStream.GetRawBytes"/>), and so is what decoding gives back when no filter changes the data
/// (<c>PdfStreamDecodingExtensions.Decode</c>): for as long as they are held, they keep it alive, and they change
/// as it does.
/// </para>
/// <para>
/// What the document reads from its file is read-only (ADR 59): a dictionary or an array it hands out, the trailer and a
/// stream's dictionary among them, refuses a change, since the reader's cache may let it go and read it again. An edit is
/// recorded instead in the document's change set, through <see cref="SetObject"/>, <see cref="AddObject"/>,
/// <see cref="RemoveObject"/>, <see cref="SetInfo"/> and <see cref="RemoveInfo"/>, from a writable copy a read object gives with
/// <see cref="PdfDictionary.Clone"/> or <see cref="PdfArray.Clone"/>, or from an object the caller builds. The change set
/// holds what it is given and nothing else: its memory follows the edits, not the document, and what it holds stays
/// whatever the cache lets go. <see cref="GetObject(PdfObjectId)"/>, every reference read from the document,
/// <see cref="Trailer"/>, <see cref="Catalog"/> and <see cref="Info"/> read the change set's version of what it holds;
/// the reader's own reads of the file's structure — a stream's data and its <c>/Length</c>, an object stream's members,
/// and whatever a load resolves on its way — and a validation read the file (<see cref="Validation.IPdfValidator.Validate"/>).
/// A number <see cref="AddObject"/> gives is not listed by <see cref="ObjectNumbers"/> nor counted by <see cref="ObjectCount"/>,
/// which describe the file's index.
/// </para>
/// </remarks>
public interface IPdfDocument : IDisposable
{
    /// <summary>
    /// Classifies the changes the revisions after a signature made — each object added, defined again or freed given a
    /// class — and judges them against the permissions in force, without any cryptography.
    /// </summary>
    /// <param name="signature">A signature of this document, as <see cref="GetSignatures"/> lists it.</param>
    /// <param name="progress">
    /// Where the classification reports how far it has gone, under <see cref="PdfProgressStage.Comparing"/> — the comparison of
    /// the signed revision with the newest, a unit an object number whose entry differs, then the classification, a unit a
    /// change —, and under <see cref="PdfProgressStage.Enumerating"/> while the history and the signatures are first read; or
    /// null. It is called on the classification's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">The token checked once an object compared, walked or classified.</param>
    /// <returns>The changes and their verdict, the same instance for every call on the same signature once one has completed.</returns>
    /// <remarks>
    /// <para>
    /// The revision the signature closes is set against the newest, as <see cref="IPdfRevisionHistory.Compare"/> sets two
    /// revisions — except that an object the signed revision does not define is added whatever bytes it points to —, and each
    /// change is given a class (<see cref="PdfChangeClass"/>) from the structure that reaches it in the newest revision: the
    /// field tree, the pages' annotations, the document security store, <c>/Perms</c>, <c>/Info</c>, the metadata stream. A
    /// dictionary or an array that leads to them — the catalog, a page, the form, a field, a list of fields or annotations — is
    /// compared key by key or item by item, and takes the class its changed keys have; an object the signed revision held in
    /// another use keeps none. The walk follows no page contents and no resources: a change there is
    /// <see cref="PdfChangeClass.Other"/>.
    /// </para>
    /// <para>
    /// The permissions in force are those the signed revision declares — the certification its <c>/Perms /DocMDP</c> names,
    /// and the locks of its signed fields —, read from it, never from the newest revision a later update may have rewritten. DocMDP 1 allows the security store and invisible
    /// document time stamps (ISO 32000-2, 12.8.2.2, whose permissions count neither as a change); 2 adds filling in forms and
    /// signing; 3 adds annotations. A metadata change is allowed beside another change made after the signature, the
    /// revisions after it judged together, and breaks DocMDP alone: a catalog's <c>/Version</c> or <c>/Extensions</c> raised
    /// does not count as that other change, and beside a forbidden change, the forbidden change is the one that breaks the
    /// permission. A metadata change left alone because a later revision took out what an earlier one made beside it is
    /// allowed still, as long as no revision wrote the metadata again once nothing else stood.
    /// A lock forbids filling in, or otherwise changing, the fields it names, named as the signed revision names them: renaming
    /// a locked field or a field above it, moving either under another, or taking either out of the form, breaks the lock
    /// too. A placeholder, a signature never made, declares nothing in force. A signature without a certification before it,
    /// nor a lock, allows every change, and each <see cref="PdfChangeClass.Other"/> is still listed: content a viewer shows
    /// and no signature covers, the shape of an incremental saving attack.
    /// </para>
    /// <para>
    /// No change is classified, the verdict <see cref="PdfChangeVerdict.NotAnalyzed"/>, where the document is encrypted, its
    /// history is not reliable, the signature's coverage is undecidable, or the signature closes no revision. A call that
    /// completes keeps its result, and the next call on the same signature returns it reading nothing; a call canceled keeps
    /// nothing (ADR 61), and so does one during which a guard cut a read of either revision, whose report the document's
    /// diagnostics hold.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="signature"/> is not a signature of this document.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The history or the signatures are not read yet, and a save, a validation, or a read of the document is under way: the
    /// call came from one of their callbacks, or before a save's task completed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading the history, the signatures or either revision reached one of the document's reader limits, and the document
    /// was opened to throw on one.
    /// </exception>
    PdfSignatureChanges ClassifyChanges(
        PdfSignatureInfo signature, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the document's pages, in the order the page tree lists them, each with what it inherits resolved
    /// (<see cref="PdfPage"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pages are those M02's validation counts, and qpdf: a kid that is null, names an object the file lacks, or is
    /// neither a page nor a node takes the place of a page with nothing on it (<see cref="PdfPage.IsStandIn"/>); a page or a
    /// node the tree lists again is listed again, up to a bound no valid tree reaches
    /// (<see cref="Diagnostics.PdfDiagnosticCode.PagesRepeatsCut"/>); a kid that loops back lists nothing.
    /// </para>
    /// <para>
    /// The tree is walked when the collection is first read, and again after the document changes, or its index is rebuilt: the
    /// collection keeps a few bytes a page, and each <see cref="PdfPage"/> is made when asked for. A damaged file's index may be
    /// rebuilt by any read, and is by a save, an edit, a copy of the pages, an assembly or a split, before they read them. It may
    /// find pages the tree seemed to lack: how many there are, and which page an index names, may change then.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IPdfPageCollection Pages { get; }

    /// <summary>
    /// Gets the files the document carries, at every level: its <c>/EmbeddedFiles</c> and <c>/AF</c>, each page's, each
    /// annotation's (M06). Attaching, replacing and removing a file waits in the change set until the next save.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IPdfAttachmentCollection Attachments { get; }

    /// <summary>Gets the document's layers, and what they show on a screen and on paper.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IPdfLayerCollection Layers { get; }

    /// <summary>
    /// Gets the annotations of the document's pages, read page after page as they are enumerated, never all at once. An <c>IPdfAnnotator</c>
    /// writes them.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    IPdfAnnotationCollection Annotations { get; }

    /// <summary>
    /// Gets a value indicating whether the document is a revision's read-only view (<see cref="IPdfRevision.Open"/>):
    /// <see cref="SetObject"/>, <see cref="AddObject"/>, <see cref="RemoveObject"/>, <see cref="SetInfo"/> and <see cref="RemoveInfo"/> then throw
    /// <see cref="InvalidOperationException"/>, since an update of an old revision would fork the history.
    /// </summary>
    bool IsReadOnly { get; }

    /// <summary>
    /// Gives the document's revisions — the original file and each incremental update appended to it —, oldest first, with
    /// where each ends and what lies past the newest.
    /// </summary>
    /// <param name="progress">
    /// Where the reading reports its progress, under <see cref="PdfProgressStage.Enumerating"/>, one unit a cross-reference
    /// section, their number unknown until the last; null for nowhere.
    /// </param>
    /// <param name="cancellationToken">Cancels the reading, checked before each revision.</param>
    /// <returns>The history, the same instance for every call once one has completed.</returns>
    /// <remarks>
    /// <para>
    /// The history comes from the cross-reference sections the document was opened through, recorded as it opened: reading
    /// it reads, for each revision, a window after its last-written section, where the <c>%%EOF</c> that ends it lies, and
    /// the tail of the file past the newest — no object, and no section again. A revision whose end is not found is reported
    /// (<see cref="PdfDiagnosticCode.RevisionEndNotFound"/>), and so are bytes past the newest revision's end
    /// (<see cref="PdfDiagnosticCode.RevisionTrailingBytes"/>), in <see cref="Diagnostics"/>, once, by the call that
    /// completes. Where the index was rebuilt as the document opened, the chain not followed, the history is reconstructed from the trailers the
    /// rebuild's scan found, and is not reliable (<see cref="IPdfRevisionHistory.IsReliable"/>): it holds the newest
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them, and where the scan found more, reports
    /// <see cref="PdfDiagnosticCode.LimitXRefSectionCount"/> at the newest it leaves out, once, by the call that completes.
    /// </para>
    /// <para>
    /// A canceled call keeps and reports nothing, and the next reads the history again. The edits recorded on the document
    /// are no revision: the history is the file's.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// No call has completed yet, and a save or a validation runs on the document, or it is reading an object or rebuilding its
    /// index: the call came before a <c>SaveAsync</c>'s task completed, or from a callback — a progress reporter, the output
    /// stream, the caller's source. A history a call has kept is given whenever it is asked for.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The history is reconstructed from a rebuilt index's trailers, the scan found more than
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, and the document was opened with
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/>: nothing is kept, and the next call throws again.
    /// </exception>
    IPdfRevisionHistory GetRevisions(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the document into <paramref name="output"/>.</summary>
    /// <remarks>
    /// <para>
    /// The output is written forward only, from where it stands, and left open. A full rewrite writes every object reachable
    /// from the trailer's <c>/Root</c> and <c>/Info</c>, numbered in the order it is met, its streams copied as they are
    /// encoded under the length the reader took for them, then a classic cross-reference table and a trailer whose
    /// <c>/ID</c> keeps the document's permanent identifier. The header names the version <see cref="PdfSaveOptions.Version"/>
    /// asks — the version the document declares, by default —, raised to the minimum the document needs, reported. Nothing
    /// the caller did not change is changed, but for a catalog <c>/Version</c> naming another version than the header
    /// written — a lower one, or one ISO 32000 does not define —, which is removed, and a reference to an object the document does not
    /// hold, left out of the dictionary that holds it and written <c>null</c> elsewhere; each is reported in the result's
    /// <see cref="PdfSaveResult.Diagnostics"/>, as are the objects nothing refers to, left out. The change set's version of
    /// each object it holds is written (<see cref="SetObject"/>). An object one of <see cref="PdfReaderOptions.Limits"/> cut
    /// is written as the reader read it, which the document's own <see cref="Diagnostics"/> report, not the result (#628).
    /// Saving the same document twice writes the same bytes.
    /// </para>
    /// <para>
    /// Whether the document is signed is read in the file, whatever the change set holds: a full rewrite invalidates what
    /// signs the file's bytes, and a value of the caller's signs none of them.
    /// </para>
    /// <para>
    /// <see cref="PdfSaveMode.Incremental"/> writes the file the document was read from byte for byte, then appends the change
    /// set as a revision: each object changed or added under its own number and generation, each one removed as a free entry
    /// whose generation is one above the later of the one named and the one the file gives the object in use, 65,535 at
    /// most, a stream an
    /// object or the trailer holds directly as an object of its own, and a cross-reference section
    /// of the kind the file's newest is — a classic table after a table or a hybrid file, a stream after a stream —, whose
    /// trailer keeps the previous one's entries, names that section in <c>/Prev</c>, counts <c>/Size</c> from the numbers the
    /// sections define, and keeps the permanent identifier. A file whose index the reader rebuilt has no section to name: the
    /// revision's section then lists every object where the reader found it. Nothing the file holds moves, so its signatures
    /// still cover the bytes they signed; an update is refused only where its changes break a permission a signature declares
    /// (<see cref="PdfSignatureInvalidationException"/>). An empty change set writes the file as it is,
    /// unless <see cref="PdfSaveOptions.Version"/> asks a later version than it declares, which an update raises through the
    /// catalog's <c>/Version</c>, the header being among the bytes it copies; either way it reports a declared version ISO
    /// 32000 does not define, or none declared (<see cref="PdfDiagnosticCode.WriteVersionUnknown"/>). The revision is built whole before a
    /// byte is written, so that a refusal leaves the output as it was; then the file's bytes are copied, a megabyte at a time, and the
    /// revision follows.
    /// </para>
    /// <para>
    /// The stream is given the bytes through its synchronous <c>Write</c>: a full rewrite in writes of up to 64 KB, an
    /// incremental update the file's bytes a megabyte at a time, then its revision whole — what a temporary file holds of it
    /// (<see cref="PdfSaveOptions.IncrementalMemoryLimit"/>) in writes of up to 64 KB, the rest in one —;
    /// <see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> gives them through its
    /// <c>WriteAsync</c> alone. A failure, or a cancellation, leaves what was written in <paramref name="output"/>, for the
    /// caller to discard; the document stays usable, its change set as it was, and the next save writes what an
    /// uninterrupted one would have.
    /// </para>
    /// </remarks>
    /// <param name="output">The stream to write to.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the save reports how far it has gone, or null: <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the
    /// index before it writes; for an incremental update with edits, the write guard's
    /// <see cref="PdfProgressStage.Enumerating"/> while it reads the history and the signatures not yet kept; then
    /// <see cref="PdfProgressStage.Writing"/>, one unit an object of the document — not the object streams and cross-reference
    /// stream the save adds, which <see cref="PdfSaveResult.ObjectsWritten"/> counts —, their number known once the last is
    /// written, and within it <see cref="PdfProgressStage.Copying"/> for each stream whose data runs past a megabyte, one unit a
    /// byte; for an incremental update of a signed document, once the revision is built, the guard's
    /// <see cref="PdfProgressStage.Indexing"/> as it reads the file with the revision, <see cref="PdfProgressStage.Rebuilding"/>
    /// where that file's index must be rebuilt, and <see cref="PdfProgressStage.Enumerating"/> and
    /// <see cref="PdfProgressStage.Comparing"/> as it classifies each signature's changes before the update and after it; an
    /// incremental update then reports the copy of the file as <see cref="PdfProgressStage.Copying"/>, one unit a byte. It is called in the middle of the work — on the save's thread; for <c>SaveAsync</c>, on whichever thread
    /// the save goes on after a write the stream completed later —, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the save, checked before each object written, each megabyte of a stream's data past the first, each
    /// megabyte of the file an incremental update copies, each megabyte of a rebuild's scan, and, for an incremental update
    /// with edits of a signed document, as the write guard reads the history, the signatures and the file with the revision
    /// built, and classifies each signature's changes.
    /// </param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; or <paramref name="options"/> ask for what the save cannot write, as
    /// <see cref="PdfSaveOptions.CrossReference"/> and <see cref="PdfSaveOptions.ObjectStreams"/> say.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The document was disposed; or the change set holds a stream taken from another document, whose data is copied from
    /// that document's source, and that document was disposed: one whose pages were inserted into this one
    /// (<see cref="IPdfPageCollection.Insert"/>) or drawn on it (<see cref="IPdfStamper.Stamp(IPdfDocument, PdfStamp)"/>), or into one of those.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data. Or an incremental update must number an object of its own and no number is left above the highest the
    /// file names, 2147483647 (<see cref="AddObject"/>).
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the save is a full rewrite, or an incremental update whose changes a signature's DocMDP
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.Signatures"/> does not allow it, or refuses any change of a signed document.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole in memory until it is written — with no
    /// temporary file to hold it past <see cref="PdfSaveOptions.IncrementalMemoryLimit"/> —, holds more bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place; or it writes marks, and what they have it read again is more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="IOException">
    /// The output failed, or the file of a font a mark is drawn with (<see cref="IPdfStamper"/>), or the file the document reads changed since it was read — shorter than it was, for an update; or
    /// the temporary file of an update's revision (<see cref="PdfSaveOptions.TemporaryDirectory"/>) could not be made, written
    /// or read back.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// <see cref="PdfSaveOptions.TemporaryDirectory"/> refuses the temporary file of an update's revision.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    PdfSaveResult Save(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the document into <paramref name="output"/> as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> does, giving the stream its
    /// bytes through its <c>WriteAsync</c> alone.
    /// </summary>
    /// <remarks>
    /// The stream's synchronous <c>Write</c> is never called — which an ASP.NET Core response body refuses by default —: the
    /// bytes of each object are serialized synchronously into the save's buffer, and given to the stream between objects,
    /// and between the pieces of a stream's data, once the buffer holds 64 KB; an update gives the original bytes a megabyte at
    /// a time, then its revision whole, what a temporary file holds of it 64 KB at a time. Reading the document stays synchronous, as
    /// every read of it is. The arguments, a disposed document and a save started while another operation runs on it are
    /// refused at the call, before the task is returned. Until the task completes, the document is neither changed nor read — <see cref="GetObject(Objects.PdfObjectId)"/>, <see cref="Trailer"/> and the other reads throw
    /// <see cref="InvalidOperationException"/>, the save's own reads and those of the callbacks it makes on its thread
    /// excepted —, and disposing it closes what the save reads, which then fails at its next read
    /// (<see cref="IDisposable.Dispose"/>): await the task first.
    /// </remarks>
    /// <param name="output">The stream to write to.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the save reports how far it has gone, or null, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the save, checked as <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// says, and given to the stream's writes.
    /// </param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> does not write; or <paramref name="options"/> ask for what the save cannot write, as
    /// <see cref="PdfSaveOptions.CrossReference"/> and <see cref="PdfSaveOptions.ObjectStreams"/> say.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The document was disposed, or another document a stream of the change set was taken from, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data. Or an incremental update must number an object of its own and no number is left above the highest the
    /// file names, 2147483647 (<see cref="AddObject"/>).
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the save is a full rewrite, or an incremental update whose changes a signature's DocMDP
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.Signatures"/> does not allow it, or refuses any change of a signed document.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="IOException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    ValueTask<PdfSaveResult> SaveAsync(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the document into the file at <paramref name="path"/>, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> does.
    /// </summary>
    /// <remarks>
    /// The file is written beside its place under a temporary name, and moved into place once whole, replacing a file there:
    /// a failure, or a cancellation, deletes the temporary file and leaves the place as it was — a temporary file the file system
    /// refuses to delete stays, and the save's own exception is thrown, not the deletion's. The file written is a new one,
    /// created as the process creates files: the permissions of a file it replaces are not carried over.
    /// </remarks>
    /// <param name="path">The file to write.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the save reports how far it has gone, or null, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the save, checked as <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// says.
    /// </param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty, or names the file the document reads, which it holds open, or one a document whose pages
    /// were inserted into it, or drawn on it, reads — spelled alike, or by case alone on a volume that ignores case, which the file system is
    /// asked, not guessed by OS; a link is not seen —, or a pipe, a device or a descriptor of the process, which a file moved into its
    /// place would replace: open it, and save to the stream;
    /// or <paramref name="options"/> ask for what the save cannot write, as <see cref="PdfSaveOptions.CrossReference"/> and
    /// <see cref="PdfSaveOptions.ObjectStreams"/> say.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The document was disposed, or another document a stream of the change set was taken from, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data. Or an incremental update must number an object of its own and no number is left above the highest the
    /// file names, 2147483647 (<see cref="AddObject"/>).
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the save is a full rewrite, or an incremental update whose changes a signature's DocMDP
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.Signatures"/> does not allow it, or refuses any change of a signed document.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole in memory until it is written, holds more
    /// bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place; or it writes marks, and what they have it read again is more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="IOException">
    /// The file could not be written, or the file the document reads changed since it was read; or the temporary file of an
    /// update's revision could not be made, written or read back.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not write the file, or create one in its directory or in <see cref="PdfSaveOptions.TemporaryDirectory"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    PdfSaveResult Save(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the document into the file at <paramref name="path"/>, as
    /// <see cref="Save(string, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> does, the file opened for
    /// asynchronous writes and written through <c>WriteAsync</c> alone.
    /// </summary>
    /// <remarks>
    /// The file is written beside its place under a temporary name, and moved into place once whole, replacing a file there:
    /// a failure, or a cancellation, deletes the temporary file and leaves the place as it was — a temporary file the file system
    /// refuses to delete stays, and the save's own exception is thrown, not the deletion's. The file written is a new one,
    /// created as the process creates files: the permissions of a file it replaces are not carried over. The arguments, a disposed document,
    /// a path that names the file the document reads and a save started while another operation runs on it are refused at the
    /// call, before the task is returned. Until the task completes, the document is neither changed
    /// nor read — <see cref="GetObject(Objects.PdfObjectId)"/>, <see cref="Trailer"/> and the other reads throw
    /// <see cref="InvalidOperationException"/>, the save's own reads and those of the callbacks it makes on its thread
    /// excepted —, and disposing it closes what the save reads, which then fails at its next read
    /// (<see cref="IDisposable.Dispose"/>): await the task first.
    /// </remarks>
    /// <param name="path">The file to write.</param>
    /// <param name="options">How to save, or null for <see cref="PdfSaveOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the save reports how far it has gone, or null, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the save, checked as <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>
    /// says, and given to the file's writes.
    /// </param>
    /// <returns>What the save wrote, and what it reports.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is empty, or names the file the document reads, which it holds open, or one a document whose pages
    /// were inserted into it, or drawn on it, reads — spelled alike, or by case alone on a volume that ignores case, which the file system is
    /// asked, not guessed by OS; a link is not seen —, or a pipe, a device or a descriptor of the process, which a file moved into its
    /// place would replace: open it, and save to the stream;
    /// or <paramref name="options"/> ask for what the save cannot write, as <see cref="PdfSaveOptions.CrossReference"/> and
    /// <see cref="PdfSaveOptions.ObjectStreams"/> say.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The document was disposed, or another document a stream of the change set was taken from, as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Another save or a validation runs on the document, or it is reading an object or rebuilding its index: the save was started while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data. Or an incremental update must number an object of its own and no number is left above the highest the
    /// file names, 2147483647 (<see cref="AddObject"/>).
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted, which the library cannot write back yet.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed and the save is a full rewrite, or an incremental update whose changes a signature's DocMDP
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.Signatures"/> does not allow it, or refuses any change of a signed document.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole in memory until it is written, holds more
    /// bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place; or it writes marks, and what they have it read again is more than
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> lets be read.
    /// </exception>
    /// <exception cref="IOException">
    /// The file could not be written, or the file the document reads changed since it was read; or the temporary file of an
    /// update's revision could not be made, written or read back.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The caller may not write the file, or create one in its directory or in <see cref="PdfSaveOptions.TemporaryDirectory"/>.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    ValueTask<PdfSaveResult> SaveAsync(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the signatures of the document's file — every signed or unsigned signature field's value, document time stamp
    /// and usage-rights signature — and says which bytes each covers, without any cryptography.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The signatures are found in the field tree the catalog's <c>/AcroForm</c> holds — every field whose <c>/FT</c>, its
    /// own or inherited, is <c>/Sig</c>, and whose <c>/V</c>, its own or inherited, is a dictionary —, then in the
    /// catalog's <c>/Perms</c>: <c>/DocMDP</c> names the certification, <c>/UR3</c> and <c>/UR</c> the usage rights. Each
    /// dictionary is listed once, however many fields or entries name it, in the order of the tree, then of <c>/Perms</c>.
    /// The tree is walked without recursion, each node entered three times at most, whatever cycles the file holds.
    /// </para>
    /// <para>
    /// Each signature's <see cref="PdfSignatureInfo.Coverage"/> is read from its <c>/ByteRange</c>, weighed against the file's
    /// length, its <c>/Contents</c>, located by lexing the dictionary's own bytes, and the revisions' ends: a description of
    /// what it covers, never a verdict on whether it is valid, which needs the cryptography of <c>AdCodicem.Pdf.Signing</c>.
    /// </para>
    /// <para>
    /// The file is read as it is, the change set aside: an edit signs nothing. A call that completes keeps what it found, and
    /// the next call returns it without reading anything, from anywhere — a callback of another operation included. A call
    /// canceled keeps nothing, and leaves the document as usable as before (ADR 61); so does one during which a guard cut a
    /// read (<see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>), whose list may lack the signatures the cut hid, and
    /// whose report the document's diagnostics hold.
    /// </para>
    /// </remarks>
    /// <param name="progress">
    /// Where the listing reports how far it has gone (<see cref="PdfProgressStage.Enumerating"/>, a unit a node of the field
    /// tree, and <see cref="PdfProgressStage.Rebuilding"/> when a rebuild of the index is still due), or null. It is called
    /// on the listing's thread, in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">The token checked once a node of the field tree, once a signature, once a lock another field adds to one, and once a cross-reference section, and every 65,536 rows, read to find where a revision placed a signature a later one wrote again.</param>
    /// <returns>The signatures, in the order found; empty when the document holds none.</returns>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// No listing has completed yet, and a save, a validation, another listing or a read of the document is under way: the
    /// call came from one of their callbacks, or before a save's task completed.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A guard was reached and the document was opened to throw on one (<see cref="PdfReaderOptions.ThrowOnLimit"/>).
    /// </exception>
    IReadOnlyList<PdfSignatureInfo> GetSignatures(
        IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Gets what the reader noticed while opening and reading the document.</summary>
    /// <remarks>
    /// <para>
    /// The record grows as the document is read, after opening too, and when a validation starts. An enumeration gives the
    /// entries recorded when it began, whatever a read or a validation it goes on through records meanwhile, which
    /// <see cref="PdfDiagnostics.Count"/> counts at once and the next enumeration gives (#167).
    /// </para>
    /// <para>
    /// It keeps answering once the document is disposed, as the final record of its reading: nothing adds to it then,
    /// since nothing can be read.
    /// </para>
    /// <para>
    /// It is the reader's record, and read-only to callers: <see cref="PdfDiagnostics.Add"/>, <see cref="PdfDiagnostics.Repair"/>
    /// and <see cref="PdfDiagnostics.Warn"/> throw <see cref="InvalidOperationException"/> on it (#310). A caller collects its
    /// own diagnostics in a <see cref="PdfDiagnostics"/> it creates.
    /// </para>
    /// </remarks>
    PdfDiagnostics Diagnostics { get; }

    /// <summary>Gets the document trailer: the trailers of the file's cross-reference sections, merged.</summary>
    /// <remarks>
    /// <para>
    /// A rebuild of the index after opening — which a read, or the start of a validation, can set off
    /// (<see cref="WasRepaired"/>) — merges the trailers it finds into a new dictionary, and may set its <c>/Root</c> to a
    /// catalog it finds: the next call gives that one. A trailer taken before the rebuild is left as it was, without them,
    /// and one taken after it is never changed (#167); one a caller's own <see cref="IO.PdfFileSource"/> takes from inside the
    /// rebuilding read is the new dictionary, and may still gain the trailers and the <c>/Root</c> the rebuild merges and
    /// sets after. Read it again after reading the document rather than keep it.
    /// </para>
    /// <para>
    /// When the source fails the rebuild, it gives the unfinished rebuild's trailer until the next read or validation runs
    /// the rebuild again: the trailers its scan had reached are merged, but a <c>/Root</c> the finish would search for is
    /// not set. The rebuild run again merges and sets into a new dictionary, leaving that one as it was.
    /// </para>
    /// <para>
    /// It is read-only (<see cref="PdfDictionary.IsReadOnly"/>). Once <see cref="SetInfo"/> has set or <see cref="RemoveInfo"/> removed
    /// <c>/Info</c>, it is a copy of the file's trailer holding the change set's <c>/Info</c>, in the place the file's held, or
    /// last, or none; a reference it holds reads the change set's version of its object, as every reference read from the
    /// document does.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// It ran again a rebuild a canceled validation or save left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfDictionary Trailer { get; }

    /// <summary>Gets the document catalog, the root of the object graph.</summary>
    /// <remarks>
    /// It is read through the <c>/Root</c> of the trailer <see cref="Trailer"/> gives now, which a rebuild of the index
    /// after opening — set off by a read, or by the start of a validation — replaces (#167). When the source fails the
    /// rebuild, that trailer is the unfinished rebuild's until the next read or validation runs the rebuild again, and its
    /// <c>/Root</c> the file's own, not the catalog a search found as the document opened: the catalog is null then when
    /// that trailer names no <c>/Root</c>, though opening found one. A <c>/Root</c> it names is read, which finishes the
    /// rebuild first: the catalog is then the object named, which need not be a catalog, or null for a free number;
    /// the next call gives the finished rebuild's.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// It ran again a rebuild a canceled validation or save left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfDictionary? Catalog { get; }

    /// <summary>
    /// Gets the document information dictionary, which the trailer's <c>/Info</c> refers to; null when it refers to none, or
    /// to an object that is no dictionary.
    /// </summary>
    /// <remarks>
    /// It is read through the <see cref="Trailer"/> given now: the change set's version once <see cref="SetInfo"/> set it,
    /// or <see cref="SetObject"/> changed the object it refers to; null once <see cref="RemoveInfo"/> removed it.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfDictionary? Info { get; }

    /// <summary>
    /// Gets how the document asks a viewer to present it and its print dialog to start: its catalog's
    /// <c>/ViewerPreferences</c>, typed; <see cref="PdfViewerPreferences.None"/> when it gives none.
    /// </summary>
    /// <remarks>Read from the <see cref="Catalog"/> given now, at each call.</remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfViewerPreferences ViewerPreferences { get; }

    /// <summary>
    /// Gets how the document asks a viewer to open it — the panel shown beside its pages, or full screen: its catalog's
    /// <c>/PageMode</c>; null when it gives none, or a value that is no name or that no <see cref="PdfPageMode"/> holds, a
    /// viewer then opening as <see cref="PdfPageMode.UseNone"/> asks.
    /// </summary>
    /// <remarks>Read from the <see cref="Catalog"/> given now, at each call.</remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfPageMode? PageMode { get; }

    /// <summary>
    /// Gets how the document asks a viewer to lay its pages out when it opens: its catalog's <c>/PageLayout</c>; null when it
    /// gives none, or a value that is no name or that no <see cref="PdfPageLayout"/> holds, a viewer then laying them out as
    /// <see cref="PdfPageLayout.SinglePage"/> asks.
    /// </summary>
    /// <remarks>Read from the <see cref="Catalog"/> given now, at each call.</remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfPageLayout? PageLayout { get; }

    /// <summary>
    /// Gets what the document does as it opens: its catalog's <c>/OpenAction</c>, a destination with its page found among the
    /// document's, or an action; null when it gives none, a destination that lands on no page the document lists, or a value
    /// that is neither, a viewer then opening at the first page.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from the <see cref="Catalog"/> given now, at each call. A destination is read as <see cref="PdfDestination"/> says:
    /// it names its page by a reference to the page object, or by its index, as a destination into another document does and
    /// some producers write. A named destination — a go-to action's <c>/D</c> may be one — is looked up as an assembly lands
    /// it, in the catalog's <c>/Dests</c> and its <c>/Dests</c> name tree: by its bytes among the keys of its kind (names in
    /// <c>/Dests</c>, strings in the tree), then of the other kind; then by the text it reads as, a string's key before a
    /// name's, and among keys of one kind the one whose bytes come first.
    /// </para>
    /// <para>
    /// A name tree walked to look a name up reports what it left out once, as
    /// <see cref="Diagnostics.PdfDiagnosticCode.NameTreeEntriesIgnored"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set.
    /// </exception>
    PdfOpenAction? OpenAction { get; }

    /// <summary>
    /// Gets the document's outline, the bookmarks a viewer lists: a tree of its items, each with its title, where it leads and
    /// how it is shown; <see cref="PdfOutline.Empty"/> where the document has none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from the catalog's <c>/Outlines</c> when first asked for, whole, and again after the document changes, or its index is
    /// rebuilt. The items are walked by <c>/First</c> and <c>/Next</c>, to any depth, each kept where it is met first: a loop ends, and what the
    /// walk leaves out is reported (<see cref="PdfDiagnosticCode.OutlineItemsIgnored"/>). An item leads where its <c>/Dest</c>
    /// says, or its <c>/A</c> where it has none (<see cref="PdfLinkTarget"/>); a destination is read as
    /// <see cref="OpenAction"/>'s is, its page an index as the outline is read, which a later edit of the pages does not
    /// change. A <c>/C</c> past 0 to 1 is brought into it, and one that is no color is none. An item's structure element, its
    /// <c>/SE</c>, is not given, nor, but for a <see cref="PdfOtherTarget"/>, what its action holds beside where it leads: the
    /// actions after it, a window of its own, the structure element it leads to.
    /// </para>
    /// <para>
    /// An encrypted document's titles, names and URIs are given as the file holds them, encrypted, which the library cannot
    /// decrypt yet, and items its encrypted object streams hold are not read.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading the outline reached one of the document's reader limits, <see cref="PdfReaderLimits.MaxOutlineLength"/> among
    /// them, and the document was opened to throw on one.
    /// </exception>
    PdfOutline Outline { get; }

    /// <summary>
    /// Gets the portfolio the document is: its members, the folders that hold them and the fields that describe them; null where
    /// its catalog has no <c>/Collection</c>, whatever files it embeds.
    /// </summary>
    /// <remarks>
    /// Read when first asked for, and again after the document changes, or its index is rebuilt. The members are the files its
    /// <c>/EmbeddedFiles</c> name tree lists, each an attachment of <see cref="Attachments"/>, whose bytes are read when asked for.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="InvalidOperationException">
    /// An asynchronous save runs on the document (<see cref="IPdfDocument.SaveAsync(System.IO.Stream, PdfSaveOptions?, System.IProgress{PdfProgress}?, System.Threading.CancellationToken)"/>).
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading the portfolio reached one of the document's reader limits, <see cref="PdfReaderLimits.MaxPortfolioLength"/> among
    /// them, and the document was opened to throw on one.
    /// </exception>
    PdfPortfolio? Portfolio { get; }

    /// <summary>
    /// Puts <paramref name="outline"/> in the document in place of its own, in the change set: a save writes it, whole or as an
    /// incremental update, and <see cref="Outline"/> reads it at once. An empty outline leaves the document with none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An item read from this document, or made from one, is written over the object it was read from, which keeps what an item
    /// does not say: its structure element, the actions that follow its own, the form its texts are written in. An item that did
    /// not change is not written again. What an edit makes the document lose is in the report of the save
    /// (<see cref="PdfSaveResult.Report"/>): <see cref="PdfOperationCode.OutlineActionShortened"/>,
    /// <see cref="PdfOperationCode.OutlineActionDropped"/>, <see cref="PdfOperationCode.OutlineStructureDropped"/> and
    /// <see cref="PdfOperationCode.OutlineCut"/>. An item that leads to a page, or to a named destination that names no structure
    /// element, names none: where one is written in a document that claims PDF/UA-2, which asks for one, the claim is removed
    /// (<see cref="PdfOperationCode.ConformanceClaimRemoved"/>), while an item that leads where it did keeps the element it named.
    /// Each call reports what it makes lose, an earlier one's entries kept.
    /// </para>
    /// <para>
    /// The first edit of a damaged file may have its index rebuilt, and an outline read before lack the items the file lost: to
    /// edit the outline of such a file, read it once the document was edited or saved.
    /// </para>
    /// <para>
    /// A page is one of the document as its pages stand now. A destination's name and an attachment's are written as given,
    /// whether the document has one or not. An item's <see cref="PdfOutlineItem.IsOpen"/> is written where items are below it.
    /// </para>
    /// </remarks>
    /// <param name="outline">The outline.</param>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// An item leads to a page the document does not have, or shows one in a <see cref="PdfDestinationFit.FitR"/> that lacks one
    /// of its four numbers. Nothing is changed.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// As <see cref="SetObject"/> says; or the document has no catalog to hold an outline, or no object number is left.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading the items again reached one of the document's reader limits: the document was opened to throw on one, or
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut an object the edit needs, or an item names a destination and
    /// what names the document's passes <see cref="PdfReaderLimits.MaxOutlineLength"/>. Nothing is changed.
    /// </exception>
    void SetOutline(PdfOutline outline);

    /// <summary>
    /// Gets the version of PDF the document declares, such as <c>1.7</c>: its header's, or its catalog's
    /// <c>/Version</c> when that is later, as ISO 32000-1 (7.5.2, 7.7.2) has it; null when its header names none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A header names a version when <c>%PDF-</c> is followed by one digit, a period and one digit, and then by white
    /// space, a comment or the end of the file, within the first 4,096 bytes, where the reader looks for the header:
    /// <c>%PDF-1.4.5.6</c>, <c>%PDF-1.7abc</c> and <c>%PDF-14</c> name none, nor does a version those bytes end before
    /// what follows it, nor a file without a header, whatever its catalog says. A version so written that ISO 32000 does
    /// not define, such as <c>1.8</c>, is given as written. The catalog's <c>/Version</c> counts when it is a name written
    /// the same way; written as a reference, it is read as the document opens.
    /// </para>
    /// <para>
    /// It is worked out as the document opens, from the catalog it opens with. What the header says is judged by the
    /// validator's <c>file.header-missing</c> and <c>file.header-version-invalid</c> rules.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfVersion? Version { get; }

    /// <summary>Gets a value indicating whether the cross-reference index had to be rebuilt.</summary>
    /// <remarks>
    /// The index is rebuilt as the document opens, or later, when something read asks for it: an object that is
    /// neither where the index places it nor near it, or one missing from an index the file's sections did not give
    /// whole. It can therefore turn true after the document has opened, as more of the document is read — or when a
    /// validation starts, which rebuilds the index before its first rule when a later read still could
    /// (<see cref="Validation.IPdfValidator.Validate"/>). It turns true as the rebuild begins, and stays so when the source
    /// fails the rebuild, which the next read or validation runs again.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    bool WasRepaired { get; }

    /// <summary>
    /// Gets the number of entries in the cross-reference index, one per object number: those in use, and those the
    /// file's sections mark free, object 0 — the head of the free list — among them, or give a row of a reserved type, which
    /// ISO 32000-1 reads as a reference to the null object. A rebuild empties the index, free entries included, and fills
    /// it with the objects its scan finds and those their object streams hold.
    /// </summary>
    /// <remarks>
    /// It can therefore change after opening, on a read or at the start of a validation that rebuilds the index
    /// (<see cref="WasRepaired"/>). When the source fails the rebuild, it counts the unfinished rebuild's entries, without
    /// those the scan or the finish had not taken in, until the next read or validation runs the rebuild again.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// It ran again a rebuild a canceled validation or save left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    int ObjectCount { get; }

    /// <summary>Gets a value indicating whether the document is encrypted.</summary>
    /// <remarks>
    /// It is decided once, as the document opens, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> applied then: the
    /// trailer's <c>/Encrypt</c> resolves to a dictionary, the trailer a rebuild of the index makes as the document opens
    /// included — a cross-reference stream's dictionary among the trailers it merges —, or names an object one of
    /// <see cref="PdfReaderOptions.Limits"/> kept the reader from reading. An <c>/Encrypt</c> that names an
    /// object the file lacks, or one that is null, or that is a value of another type, leaves the document unencrypted
    /// (<see cref="PdfDiagnosticCode.TrailerEncryptInvalid"/>). A rebuild after opening, set off by a read or by the start of
    /// a validation, that merges an <c>/Encrypt</c> the trailer the document opened with did not give, or that resolves the
    /// one it gave to a dictionary, or to an object one of <see cref="PdfReaderOptions.Limits"/> kept the reader from reading,
    /// changes nothing of it (<see cref="PdfDiagnosticCode.TrailerEncryptLate"/>, #154, #354).
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    bool IsEncrypted { get; }

    /// <summary>Returns the object with the given identifier, reading it if it is not already in memory.</summary>
    /// <remarks>
    /// The identifier is read as a reference reads it: an object is named by its number and its generation together, and one
    /// whose generation is not the one the object carries — its header's, or 0 for an object an object stream holds — names an
    /// object the file does not define, and reads as null, which
    /// <see cref="PdfDiagnosticCode.ObjectGenerationMismatch"/> reports. To read the object a number holds, whatever its
    /// generation, as <see cref="ObjectNumbers"/> lists them, use <see cref="GetObject(int)"/>.
    /// <para>
    /// Every reference read from the document resolves through this method (#191): <see cref="PdfReference.Resolve"/>, and
    /// the accessors that resolve, read what it reads and throw what it throws, after <see cref="IDisposable.Dispose"/> too.
    /// </para>
    /// <para>
    /// A number the change set holds reads the change set's version (ADR 59), whatever the file holds under it: the value
    /// <see cref="SetObject"/> or <see cref="AddObject"/> gave, when <paramref name="id"/> names the generation it was given
    /// under, and null otherwise, or once <see cref="RemoveObject"/> removed it. Nothing is reported of either. While a repair
    /// runs (<see cref="Repair.IPdfRepairer"/>), a page it attaches again to the page tree, an array of content streams such a
    /// page names, and the root it attaches it under, read as its save writes them, a new copy at each read: a change made to the copy is kept only through
    /// <see cref="SetObject"/>.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading it reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfObject GetObject(PdfObjectId id);

    /// <summary>
    /// Returns the object the index holds under <paramref name="number"/>, whatever generation it carries, reading it if it is
    /// not already in memory: the object <see cref="ObjectNumbers"/> lists, read by its number alone rather than as a
    /// reference names it.
    /// </summary>
    /// <remarks>
    /// Nothing is compared and nothing reported of a generation: a number the index holds no object under reads as null, as a
    /// reference to an object the file does not define does. A reference is read through <see cref="GetObject(PdfObjectId)"/>,
    /// which compares its generation with the object's. A number the change set holds reads the change set's version, null
    /// once removed.
    /// </remarks>
    /// <param name="number">The object number.</param>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading it reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    PdfObject GetObject(int number);

    /// <summary>
    /// Records <paramref name="value"/> as the object <paramref name="id"/> names, in the document's change set (ADR 59): from
    /// then on, the document and every reference to it read <paramref name="value"/>, and a save writes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The value is kept as given, not copied: a writable container the caller changes after is changed in the change set
    /// too. A value read from the file is read-only; to change one, record a writable copy of it
    /// (<see cref="PdfDictionary.Clone"/>, <see cref="PdfArray.Clone"/>). A value may be a container read from the document,
    /// kept then whatever the cache lets go.
    /// </para>
    /// <para>
    /// <paramref name="id"/> may name an object the file defines, or one it does not: the number then holds the value under
    /// the generation <paramref name="id"/> names, and reads as null under any other, as in an incremental update that
    /// raises an object's generation. A new object is better added with <see cref="AddObject"/>, which numbers it. Recording
    /// a number again replaces what was recorded, a removal included.
    /// </para>
    /// <para>
    /// The first edit of any kind — this, <see cref="AddObject"/>, <see cref="RemoveObject"/>, <see cref="SetInfo"/> or <see cref="RemoveInfo"/> —
    /// brings the index to where no later read rebuilds it, reading the file alone, as a validation does before its first
    /// rule (<see cref="Validation.IPdfValidator.Validate"/>): a rebuild never reads an edit, and so never takes the change
    /// set's version of the catalog or of <c>/Encrypt</c> for the file's. That first edit may rebuild the index.
    /// </para>
    /// </remarks>
    /// <param name="id">The object's number and generation.</param>
    /// <param name="value">The object's new value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is a <see cref="PdfReference"/>, which an indirect object cannot be (ISO 32000-1, 7.3.10).
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="id"/>'s number is not positive, or its generation is not between 0 and 65,535.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="IPdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again.
    /// </exception>
    void SetObject(PdfObjectId id, PdfObject value);

    /// <summary>
    /// Adds <paramref name="value"/> to the document as a new object, in its change set (ADR 59), and gives the reference to
    /// it: numbered one above the highest number the file names or the change set holds, under generation 0.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The file names a number by defining it — its sections' entries, free ones included —, by a trailer — a reference it
    /// holds, or its <c>/Size</c>, one above the numbers it claims —, or by a reference inside an object it defines, so that
    /// no reference the file holds to an object it lacks, which reads as null, comes to read the new object (#654). The first
    /// number given reads every object the file defines once to know them, as a validation reads them, under the reader's
    /// guards, keeping no more of each than its cache keeps — under no token: the edits take none (ADR 61), the cost bounded
    /// by the reader's limits —; the numbers after it read nothing. The numbers between the
    /// highest the file defines and the first given stay undefined: a save's <c>/Size</c> is one above the highest number it
    /// defines. A number the file names far above the numbers it defines — a damaged or hostile file's — does not raise the
    /// first: it is reported (<see cref="PdfDiagnosticCode.ObjectNumberPastIndex"/>), and skipped when the numbers given reach
    /// it, the numbers around it given (#662, #667).
    /// </para>
    /// <para>
    /// A reference inside a value of the caller's — this one, or one <see cref="SetObject"/> recorded — is the caller's: one
    /// to a number nothing defines may come to read an object added after it.
    /// </para>
    /// <para>
    /// The value is kept as given, as <see cref="SetObject"/> keeps one. The reference resolves through the document, as
    /// every reference read from it does. The index is settled by the first edit (<see cref="SetObject"/>), so that no
    /// object a rebuild finds later takes a number given before. A number given is never given again, though
    /// <see cref="RemoveObject"/> removes its object.
    /// </para>
    /// </remarks>
    /// <param name="value">The new object's value.</param>
    /// <returns>A reference to the new object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is a <see cref="PdfReference"/>, which an indirect object cannot be (ISO 32000-1, 7.3.10).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, or the first number given read the file's objects, and reached one of
    /// <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and
    /// the next call settles the index, or reads the objects, again. Or that read decoded again the object streams the reader
    /// let go up to <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, whatever
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> says: what an object read as null for it names could not be seen, and a
    /// number it names could be given (#667): nothing is recorded, and the next call reads the objects again.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="IPdfRevision.Open"/> opened. No number is
    /// left above the highest the document names or holds; or a save or a validation runs on the document, or a read of
    /// it is under way: the object was added while a <c>SaveAsync</c> had not completed, or from a callback — a progress
    /// reporter, the output stream, the caller's source.
    /// </exception>
    PdfReference AddObject(PdfObject value);

    /// <summary>
    /// Removes the object <paramref name="id"/> names, in the document's change set (ADR 59): from then on, the document and
    /// every reference to its number read null, and a save writes none.
    /// </summary>
    /// <remarks>
    /// A reference to it that something still holds is left as it is: it reads null, as a reference to an object the file
    /// lacks does, and a full rewrite leaves it out of the dictionary that holds it, writes it elsewhere as a reference to an
    /// object whose value is null and reports it; an incremental update writes the number as a free entry. <see cref="SetObject"/> recording the number
    /// again undoes the removal.
    /// </remarks>
    /// <param name="id">The object's number, and the generation a save frees.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="id"/>'s number is not positive, or its generation is not between 0 and 65,535.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="IPdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again.
    /// </exception>
    void RemoveObject(PdfObjectId id);

    /// <summary>
    /// Sets the document information dictionary, the trailer's <c>/Info</c>, in the document's change set (ADR 59);
    /// <see cref="RemoveInfo"/> removes it.
    /// </summary>
    /// <remarks>
    /// When the trailer <see cref="Trailer"/> gives refers to a dictionary through its <c>/Info</c> that is not the catalog
    /// <c>/Root</c> refers to and does not have the shape of another object — a <c>/Type</c> that is a name, a <c>/Parent</c>
    /// that is a dictionary, or <c>/Kids</c> that are an array, as a page, a page tree node, an annotation or a font gives and
    /// ISO 32000-1, Table 317, defines for no information dictionary; a text <c>/Type</c>, the custom property Acrobat
    /// writes, does not count —, it takes <paramref name="info"/>, as <see cref="SetObject"/> would record it, and the
    /// trailer is left as it is; otherwise — no <c>/Info</c>, a direct one, or one that refers to no dictionary, or to the
    /// catalog or another object's shape, as only a damaged file does — <paramref name="info"/> is added as
    /// <see cref="AddObject"/> adds one, the trailer refers to it, and the object the trailer named is left as it is (#667).
    /// </remarks>
    /// <param name="info">The new information dictionary, kept as given.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> is null.</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="IPdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again. Or
    /// <paramref name="info"/> is added as a new object, which <see cref="AddObject"/> refused for one of the reader's limits;
    /// or, under <see cref="PdfReaderOptions.ThrowOnLimit"/>, reading the object <c>/Info</c> refers to, or the <c>/Type</c>,
    /// <c>/Parent</c> or <c>/Kids</c> it gives, reached one of the limits.
    /// </exception>
    void SetInfo(PdfDictionary info);

    /// <summary>
    /// Removes <c>/Info</c> from the trailer, in the document's change set (ADR 59). The object it referred to is left as it is:
    /// a full rewrite then drops it, where nothing else reachable refers to it.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="IPdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again.
    /// </exception>
    void RemoveInfo();

    /// <summary>
    /// Gets the object numbers of the entries <see cref="ObjectCount"/> counts, those the file's sections mark free, or
    /// give a row of a reserved type, included — object 0, the head of the free list, among them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An enumeration gives the numbers the index held when it began, at its first step, in the order the index recorded
    /// them, whatever a read or a validation it goes on through does to the index meanwhile: a rebuild changes what the
    /// next enumeration gives, not this one, which never throws for it (#167). Nothing is copied; a rebuild during an
    /// enumeration records the rebuilt index's numbers in a new array, 4 bytes for each entry the index has room for.
    /// When the source fails the rebuild, an enumeration whose first step comes before the next read or validation runs the
    /// rebuild again gives the unfinished rebuild's numbers, without those of the entries the scan or the finish had not
    /// taken in.
    /// </para>
    /// <para>An enumeration begun before the document is disposed is refused at its next step after.</para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// It ran again a rebuild a canceled validation or save left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    IEnumerable<int> ObjectNumbers { get; }

}
