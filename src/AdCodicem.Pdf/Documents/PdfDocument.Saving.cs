using System.Diagnostics;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

/// <summary>Saving a document — written anew, its objects renumbered, or as an update of its file — into a stream or a file.</summary>
public sealed partial class PdfDocument
{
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
    /// 32000 does not define, or none declared (<see cref="PdfDiagnosticCodes.WriteVersionUnknown"/>). The revision is built whole before a
    /// byte is written, so that a refusal leaves the output as it was; then the file's bytes are copied, a megabyte at a time, and the
    /// revision follows.
    /// </para>
    /// <para>
    /// The stream is given the bytes through its synchronous <c>Write</c>: a full rewrite in writes of up to 64 KB, an
    /// incremental update the file's bytes a megabyte at a time, then its revision whole;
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
    /// that document's source, and that document was disposed. Importing from another document is M06's.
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
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole until it is written, holds more
    /// bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place.
    /// </exception>
    /// <exception cref="IOException">
    /// The output failed, or the file the document reads changed since it was read — shorter than it was, for an update.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfSaveResult Save(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnder(output, options, new OperationMonitor(progress, cancellationToken));

    /// <summary>
    /// Writes the document into <paramref name="output"/> as
    /// <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> does, giving the stream its
    /// bytes through its <c>WriteAsync</c> alone.
    /// </summary>
    /// <remarks>
    /// The stream's synchronous <c>Write</c> is never called — which an ASP.NET Core response body refuses by default —: the
    /// bytes of each object are serialized synchronously into the save's buffer, and given to the stream between objects,
    /// and between the pieces of a stream's data, once the buffer holds 64 KB; an update gives the original bytes a megabyte at
    /// a time, then its revision whole. Reading the document stays synchronous, as
    /// every read of it is. The arguments, a disposed document and a save started while another operation runs on it are
    /// refused at the call, before the task is returned. Until the task completes, the document is neither changed nor read — <see cref="GetObject(Objects.PdfObjectId)"/>, <see cref="Trailer"/> and the other reads throw
    /// <see cref="InvalidOperationException"/>, the save's own reads and those of the callbacks it makes on its thread
    /// excepted —, and disposing it closes what the save reads, which then fails at its next read
    /// (<see cref="Dispose"/>): await the task first.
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
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// As <see cref="Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> says.
    /// </exception>
    /// <exception cref="IOException">
    /// The output failed, or the file the document reads changed since it was read — shorter than it was, for an update.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public ValueTask<PdfSaveResult> SaveAsync(
        Stream output, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnderAsync(output, options, new OperationMonitor(progress, cancellationToken), cancellationToken);

    /// <summary>
    /// Writes the document into <paramref name="output"/> synchronously, under a monitor already made: the tests cancel at
    /// each of its checks in turn.
    /// </summary>
    internal PdfSaveResult SaveUnder(Stream output, PdfSaveOptions? options, OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();

        // Refused before the index is settled, which may rebuild it, and before the catalog is read.
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }
        var task = DocumentRewriter.Rewrite(this, output, options ?? PdfSaveOptions.Default, monitor, async: false, default);

        // A synchronous save awaits nothing: its task is complete, its result or its exception there to take.
        Debug.Assert(task.IsCompleted, "A synchronous save completes before it returns.");
        return task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Writes the document into <paramref name="output"/> through its <c>WriteAsync</c> alone, under a monitor already made.
    /// </summary>
    internal ValueTask<PdfSaveResult> SaveUnderAsync(Stream output, PdfSaveOptions? options, OperationMonitor monitor, CancellationToken cancellationToken)
    {
        // Refused at the call, not when the task is awaited.
        ArgumentNullException.ThrowIfNull(output);
        ThrowIfDisposed();

        // Refused before the index is settled, which may rebuild it, and before the catalog is read.
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream does not write.", nameof(output));
        }
        return DocumentRewriter.Rewrite(this, output, options ?? PdfSaveOptions.Default, monitor, async: true, cancellationToken);
    }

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
    /// <paramref name="path"/> is empty, or names the file the document reads, which it holds open — spelled alike, or by case alone
    /// on a volume that ignores case, which the file system is asked, not guessed by OS; a link is not seen —;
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
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole until it is written, holds more
    /// bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place.
    /// </exception>
    /// <exception cref="IOException">The file could not be written, or the file the document reads changed since it was read.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller may not write the file, or create one in its directory.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public PdfSaveResult Save(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        SaveUnder(path, options, new OperationMonitor(progress, cancellationToken));

    /// <summary>Writes the document into the file at <paramref name="path"/>, under a monitor already made.</summary>
    internal PdfSaveResult SaveUnder(string path, PdfSaveOptions? options, OperationMonitor monitor)
    {
        var temporary = TemporaryBeside(path, out var target);
        var task = SaveToFile(temporary, target, options, monitor, async: false, default);
        Debug.Assert(task.IsCompleted, "A synchronous save completes before it returns.");
        return task.GetAwaiter().GetResult();
    }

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
    /// (<see cref="Dispose"/>): await the task first.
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
    /// <paramref name="path"/> is empty, or names the file the document reads, which it holds open — spelled alike, or by case alone
    /// on a volume that ignores case, which the file system is asked, not guessed by OS; a link is not seen —;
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
    /// permission or field lock forbids, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// A full rewrite of a document that has no catalog, as <see cref="Catalog"/> says; an update whose version must be
    /// raised, and whose trailer names no catalog object to carry it, or of a file whose rebuilt index places an object
    /// before its header; or an object holds a value no file holds — a reference that resolves through another document, or
    /// data of the caller's whose bytes and length disagree, among those <see cref="PdfWriteException"/> lists —, or starts
    /// past the ten digits of a classic table's offsets; or an update's revision, held whole until it is written, holds more
    /// bytes than an array can, <see cref="Array.MaxLength"/> — about 2 GB of stream data the caller set —, which a full
    /// rewrite, written forward, does not hold.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading an object reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/>
    /// is set; or, whatever it is, the save decoded again the object streams the reader let go past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which an object reads as null, which the file written
    /// cannot hold in its place.
    /// </exception>
    /// <exception cref="IOException">The file could not be written, or the file the document reads changed since it was read.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller may not write the file, or create one in its directory.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public ValueTask<PdfSaveResult> SaveAsync(
        string path, PdfSaveOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        var temporary = TemporaryBeside(path, out var target);
        return SaveToFile(temporary, target, options, new OperationMonitor(progress, cancellationToken), async: true, cancellationToken);
    }

    /// <summary>
    /// Refuses a path a save cannot write — empty, or the file the document reads —, and a save that cannot start, before any
    /// file is made; names the temporary file beside the target that the save writes first.
    /// </summary>
    private string TemporaryBeside(string path, out string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();
        ThrowIfBusy(SaveOperation);

        target = Path.GetFullPath(path);

        if (Source.FilePath is { } source && NamesSameFile(source, target))
        {
            throw new ArgumentException("The path names the file the document reads, which it holds open until it is disposed: Windows refuses to replace a file open for reading, once the whole save is written, and elsewhere the document would read on from a file that no longer has a name. Save to another file, and move it into place once the document is disposed.", nameof(path));
        }

        // A name of its own length, whatever the target's: a target whose name nears the file system's bound still saves.
        return Path.Combine(Path.GetDirectoryName(target) ?? ".", $".{Guid.NewGuid():N}.tmp");
    }

    /// <summary>
    /// Writes the document into <paramref name="temporary"/>, then moves it to <paramref name="target"/>; deletes it on a
    /// failure or a cancellation.
    /// </summary>
    private async ValueTask<PdfSaveResult> SaveToFile(
        string temporary, string target, PdfSaveOptions? options, OperationMonitor monitor, bool async, CancellationToken cancellationToken)
    {
        try
        {
            PdfSaveResult result;

            // The file is not buffered: the save gives it 64 KB at a time.
            var fileOptions = async ? FileOptions.SequentialScan | FileOptions.Asynchronous : FileOptions.SequentialScan;
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, fileOptions);

            try
            {
                result = async
                    ? await SaveUnderAsync(output, options, monitor, cancellationToken).ConfigureAwait(false)
                    : SaveUnder(output, options, monitor);
            }
            finally
            {
                // Synchronous, the file is closed so, so that the save awaits nothing.
                if (async)
                {
                    await output.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    output.Dispose();
                }
            }

            File.Move(temporary, target, overwrite: true);
            return result;
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                // A file another process holds — an indexer, an antivirus — stays, under its temporary name: what the
                // caller must see is why the save failed, or that it was canceled, not why the cleanup did.
            }

            throw;
        }
    }

    /// <summary>
    /// Gets a value indicating whether <paramref name="target"/> names the file at <paramref name="source"/>, both full paths:
    /// spelled alike, or, both there, by case alone otherwise — unless a directory lists both spellings of a name where they
    /// first differ, as two entries, which a volume that tells case apart does: asked of the file system, not guessed by OS.
    /// A link, a short name, another normalization of a name or another prefix of a path is not seen.
    /// </summary>
    internal static bool NamesSameFile(string source, string target)
    {
        if (string.Equals(source, target, StringComparison.Ordinal))
        {
            return true;
        }

        // A file only one spelling finds — the target not there, or the source gone since it was opened — is not the source.
        if (!string.Equals(source, target, StringComparison.OrdinalIgnoreCase) || !File.Exists(source) || !File.Exists(target))
        {
            return false;
        }

        try
        {
            // The root is passed over: no volume or server name tells case apart. Each name that differs by case is looked for
            // in the directory the names before it lead to, spelled as the target spells them, which is there.
            var start = Path.GetPathRoot(target.AsSpan()).Length;

            while (start < target.Length)
            {
                var length = target.AsSpan(start).IndexOf(Path.DirectorySeparatorChar);
                length = length < 0 ? target.Length - start : length;

                if (!target.AsSpan(start, length).SequenceEqual(source.AsSpan(start, length))
                    && ListsBoth(target[..start], target.Substring(start, length), source.Substring(start, length)))
                {
                    return false;
                }

                start += length + 1;
            }
        }
        catch (Exception unlisted) when (unlisted is IOException or UnauthorizedAccessException)
        {
            // A directory that cannot be listed, or changed meanwhile: not shown to hold two files, the path is refused, which
            // costs the caller another name at worst.
        }

        return true;
    }

    /// <summary>
    /// Gets a value indicating whether <paramref name="directory"/> lists an entry spelled as <paramref name="one"/> and another
    /// spelled as <paramref name="other"/>.
    /// </summary>
    /// <remarks>
    /// Every entry is listed and compared here, not matched by a pattern, whose syntax a name may hold. It runs only for two
    /// paths that differ by case alone, each there, which a save rarely meets.
    /// </remarks>
    private static bool ListsBoth(string directory, string one, string other)
    {
        var foundOne = false;
        var foundOther = false;

        foreach (var entry in Directory.EnumerateFileSystemEntries(directory, "*", EveryEntry))
        {
            var name = Path.GetFileName(entry.AsSpan());
            foundOne |= name.SequenceEqual(one);
            foundOther |= name.SequenceEqual(other);
        }

        return foundOne && foundOther;
    }

    /// <summary>Lists every entry of a directory, hidden and system ones included, and throws where it cannot be listed.</summary>
    private static readonly EnumerationOptions EveryEntry = new()
    {
        AttributesToSkip = 0,
        IgnoreInaccessible = false,
    };
}
