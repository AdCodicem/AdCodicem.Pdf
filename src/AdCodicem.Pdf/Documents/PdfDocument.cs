using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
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
/// <see cref="PdfFileSource"/>, reading the document from inside the read that rebuilds, can take a trailer the rebuild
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
/// <see cref="Dispose"/>: every other member throws <see cref="ObjectDisposedException"/>, and so does whatever reaches
/// back into it from an object taken before — a reference resolved, through <see cref="PdfReference.Resolve"/> or an
/// accessor that resolves, a stream's data asked for —, however it was opened and whether or not it was read before.
/// What was handed out stays the caller's: a dictionary's direct values, a stream's <see cref="PdfStream.RawLength"/>,
/// every object's <c>ToString</c>. Disposing lets go of what the document kept: the objects it read, its index, and the
/// file, closed when it was opened from a path, and held no longer when it was opened from memory or a stream. A stream's
/// raw bytes taken before from a document held in memory are a view of that memory rather than a copy
/// (<see cref="PdfStream.GetRawBytes"/>), and so is what decoding gives back when no filter changes the data
/// (<see cref="PdfStreamDecodingExtensions.Decode"/>): for as long as they are held, they keep it alive, and they change
/// as it does.
/// </para>
/// <para>
/// What the document reads from its file is read-only (ADR 59): a dictionary or an array it hands out, the trailer and a
/// stream's dictionary among them, refuses a change, since the reader's cache may let it go and read it again. An edit is
/// recorded instead in the document's change set, through <see cref="SetObject"/>, <see cref="AddObject"/>,
/// <see cref="RemoveObject"/> and <see cref="SetInfo"/>, from a writable copy a read object gives with
/// <see cref="PdfDictionary.Clone"/> or <see cref="PdfArray.Clone"/>, or from an object the caller builds. The change set
/// holds what it is given and nothing else: its memory follows the edits, not the document, and what it holds stays
/// whatever the cache lets go. <see cref="GetObject(PdfObjectId)"/>, every reference read from the document,
/// <see cref="Trailer"/>, <see cref="Catalog"/> and <see cref="Info"/> read the change set's version of what it holds;
/// the reader's own reads of the file's structure — a stream's data and its <c>/Length</c>, an object stream's members,
/// and whatever a load resolves on its way — and a validation read the file (<see cref="Validation.PdfValidator.Validate"/>).
/// A number <see cref="AddObject"/> gives is not listed by <see cref="ObjectNumbers"/> nor counted by <see cref="ObjectCount"/>,
/// which describe the file's index.
/// </para>
/// </remarks>
public sealed partial class PdfDocument : IDisposable
{
    private readonly PdfFileReader _reader;

    /// <summary>What every reference read from the document, or given by <see cref="AddObject"/>, resolves through.</summary>
    private readonly DocumentObjectSource _objectSource;

    private bool _disposed;

    /// <summary>The options the document was opened with, which a revision of it is opened with too.</summary>
    private PdfReaderOptions _options = PdfReaderOptions.Default;

    /// <summary>The edits recorded on the document; null until the first.</summary>
    private PdfChangeSet? _changes;

    /// <summary>
    /// How many reads of the file alone are under way — a validation's —, during which the change set is not read: the
    /// document answers as its file holds it.
    /// </summary>
    private int _fileReads;

    /// <summary>The operation running on the document — <see cref="SaveOperation"/> or <see cref="ValidationOperation"/> —, or null.</summary>
    private string? _operation;

    /// <summary>
    /// Whether an asynchronous save waits on its output stream, a write it gave not completed: the caller runs then, its
    /// <c>SaveAsync</c> task pending, and a read it makes is refused (<see cref="ThrowIfSavePending"/>).
    /// </summary>
    private volatile bool _saveWaiting;

    /// <summary>
    /// The managed thread the save under way runs on: the one that started it, then the one each wait on its output stream
    /// resumes it on. A read from any other while it runs is refused (<see cref="ThrowIfSavePending"/>), unless the execution
    /// context it runs in is the save's: the save's frames above the wait may resume on yet another thread.
    /// </summary>
    private volatile int _saveThread;

    /// <summary>
    /// The save under way, as <see cref="EnterSave"/> named it in the execution context it runs in: a continuation of the
    /// save that resumes on another thread than <see cref="_saveThread"/>, where the context flows, is the save's.
    /// </summary>
    private readonly AsyncLocal<object?> _saveContext = new();

    /// <summary>The identity of the save under way, which <see cref="_saveContext"/> holds where the save runs.</summary>
    private volatile object? _save;

    /// <summary>
    /// The number <see cref="AddObject"/> gives next; 0 until it is first called, and past <see cref="int.MaxValue"/> once
    /// every number is taken.
    /// </summary>
    private long _nextNumber;

    /// <summary>
    /// The object numbers the file names — defined, named by a trailer or by a reference inside an object it defines
    /// (<see cref="ReferencedNumbers"/>) —; null until <see cref="GetNamedNumbers"/> has scanned them.
    /// </summary>
    private NamedNumbers? _named;

    /// <summary>
    /// The trailer <see cref="Trailer"/> gives while the change set sets or removes <c>/Info</c>: the reader's trailer
    /// <see cref="_editedTrailerBase"/> with the change set's <c>/Info</c>; null until asked, and after each change of it.
    /// </summary>
    private PdfDictionary? _editedTrailer;

    /// <summary>The reader's trailer <see cref="_editedTrailer"/> was made from, which a rebuild replaces.</summary>
    private PdfDictionary? _editedTrailerBase;

    /// <summary>
    /// Builds the document over a reader that has not read anything yet, whose references resolve through the document from
    /// the first one parsed (#191): <see cref="PdfFileReader.Open"/> then reads the file.
    /// </summary>
    private PdfDocument(PdfFileSource source, PdfDiagnostics diagnostics, PdfLimitGuard guard, int cacheCapacity, bool ownsSource)
    {
        Diagnostics = diagnostics;
        _objectSource = new DocumentObjectSource(this);
        _reader = new PdfFileReader(source, diagnostics, guard, cacheCapacity, ownsSource, _objectSource);
    }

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
    public PdfDiagnostics Diagnostics { get; }

    /// <summary>Gets the document trailer: the trailers of the file's cross-reference sections, merged.</summary>
    /// <remarks>
    /// <para>
    /// A rebuild of the index after opening — which a read, or the start of a validation, can set off
    /// (<see cref="WasRepaired"/>) — merges the trailers it finds into a new dictionary, and may set its <c>/Root</c> to a
    /// catalog it finds: the next call gives that one. A trailer taken before the rebuild is left as it was, without them,
    /// and one taken after it is never changed (#167); one a caller's own <see cref="PdfFileSource"/> takes from inside the
    /// rebuilding read is the new dictionary, and may still gain the trailers and the <c>/Root</c> the rebuild merges and
    /// sets after. Read it again after reading the document rather than keep it.
    /// </para>
    /// <para>
    /// When the source fails the rebuild, it gives the unfinished rebuild's trailer until the next read or validation runs
    /// the rebuild again: the trailers its scan had reached are merged, but a <c>/Root</c> the finish would search for is
    /// not set. The rebuild run again merges and sets into a new dictionary, leaving that one as it was.
    /// </para>
    /// <para>
    /// It is read-only (<see cref="PdfDictionary.IsReadOnly"/>). Once <see cref="SetInfo"/> has set or removed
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
    public PdfDictionary Trailer
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();
            _reader.FinishCanceledRebuild();
            var trailer = _reader.Trailer;

            if (_changes is not { InfoChanged: true } changes || _fileReads > 0)
            {
                return trailer;
            }

            // Only a rebuild replaces the reader's trailer, and none runs once a change set exists — the first change settles
            // the index, and no change is made while a rebuild runs (#634) —: the base is compared all the same, so that a
            // trailer a later rebuild made is never served without the change set's /Info.
            if (_editedTrailer is null || !ReferenceEquals(_editedTrailerBase, trailer))
            {
                _editedTrailer = WithInfo(trailer, changes.Info);
                _editedTrailerBase = trailer;
            }

            return _editedTrailer;
        }
    }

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
    public PdfDictionary? Catalog => Trailer.GetDictionary(PdfName.Root);

    /// <summary>
    /// Gets the document information dictionary, which the trailer's <c>/Info</c> refers to; null when it refers to none, or
    /// to an object that is no dictionary.
    /// </summary>
    /// <remarks>
    /// It is read through the <see cref="Trailer"/> given now: the change set's version once <see cref="SetInfo"/> set it,
    /// or <see cref="SetObject"/> changed the object it refers to; null once <see cref="SetInfo"/> removed it.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// A save is under way, and the read came before its <c>SaveAsync</c>'s task completed (<see cref="SaveAsync(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/>).
    /// </exception>
    public PdfDictionary? Info => Trailer.GetDictionary(PdfName.Info);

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
    public string? Version
    {
        get
        {
            ThrowIfDisposed();
            return _reader.Version;
        }
    }

    /// <summary>Gets a value indicating whether the cross-reference index had to be rebuilt.</summary>
    /// <remarks>
    /// The index is rebuilt as the document opens, or later, when something read asks for it: an object that is
    /// neither where the index places it nor near it, or one missing from an index the file's sections did not give
    /// whole. It can therefore turn true after the document has opened, as more of the document is read — or when a
    /// validation starts, which rebuilds the index before its first rule when a later read still could
    /// (<see cref="Validation.PdfValidator.Validate"/>). It turns true as the rebuild begins, and stays so when the source
    /// fails the rebuild, which the next read or validation runs again.
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public bool WasRepaired
    {
        get
        {
            ThrowIfDisposed();
            return _reader.WasRepaired;
        }
    }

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
    public int ObjectCount
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();
            _reader.FinishCanceledRebuild();
            return _reader.ObjectCount;
        }
    }

    /// <summary>Gets a value indicating whether the document is encrypted.</summary>
    /// <remarks>
    /// It is decided once, as the document opens, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> applied then: the
    /// trailer's <c>/Encrypt</c> resolves to a dictionary, the trailer a rebuild of the index makes as the document opens
    /// included — a cross-reference stream's dictionary among the trailers it merges —, or names an object one of
    /// <see cref="PdfReaderOptions.Limits"/> kept the reader from reading. An <c>/Encrypt</c> that names an
    /// object the file lacks, or one that is null, or that is a value of another type, leaves the document unencrypted
    /// (<see cref="PdfDiagnosticCodes.TrailerEncryptInvalid"/>). A rebuild after opening, set off by a read or by the start of
    /// a validation, that merges an <c>/Encrypt</c> the trailer the document opened with did not give, or that resolves the
    /// one it gave to a dictionary, or to an object one of <see cref="PdfReaderOptions.Limits"/> kept the reader from reading,
    /// changes nothing of it (<see cref="PdfDiagnosticCodes.TrailerEncryptLate"/>, #154, #354).
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public bool IsEncrypted
    {
        get
        {
            ThrowIfDisposed();
            return _reader.IsEncrypted;
        }
    }

    /// <summary>Opens a document from a file, reading its contents on demand.</summary>
    /// <param name="path">
    /// The path of the file, which stays open until the document is disposed. A file another process cuts meanwhile is
    /// read as <see cref="PdfFileSource.FromFile"/> says.
    /// </param>
    /// <param name="options">How to open the document, or null for <see cref="PdfReaderOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <exception cref="PdfFormatException">The file is empty, or no object could be found in it.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns, or a file it opened, is released.
    /// </exception>
    public static PdfDocument Open(
        string path, PdfReaderOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        cancellationToken.ThrowIfCancellationRequested();
        return Open(PdfFileSource.FromFile(path), options, ownsSource: true, progress, cancellationToken);
    }

    /// <summary>Opens a document from bytes already in memory.</summary>
    /// <param name="bytes">The bytes of the file, which the document reads where they are, not copied.</param>
    /// <param name="options">How to open the document, or null for <see cref="PdfReaderOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <exception cref="PdfFormatException">The bytes are empty, or no object could be found in them.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns, or a file it opened, is released.
    /// </exception>
    public static PdfDocument Open(
        ReadOnlyMemory<byte> bytes,
        PdfReaderOptions? options = null,
        IProgress<PdfProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Open(PdfFileSource.FromMemory(bytes), options, ownsSource: true, progress, cancellationToken);

    /// <summary>
    /// Opens a document from a stream: from its start when it can seek, whatever its position, and from where it stands
    /// when it cannot.
    /// </summary>
    /// <remarks>
    /// A <see cref="MemoryStream"/> itself that exposes its buffer — one written to after <c>new MemoryStream()</c> or
    /// <c>new MemoryStream(capacity)</c>, or built with <c>publiclyVisible: true</c> — is read in that buffer, without a
    /// copy. Any other stream, a seekable one or a type derived from <see cref="MemoryStream"/> included, is copied into
    /// memory as the document opens, into an array of its length when it can seek: to read a file without holding it,
    /// open it from its path.
    /// </remarks>
    /// <param name="stream">
    /// The stream that holds the file. It is the document's until the document is disposed: neither write to it, move
    /// it, nor dispose of it meanwhile. The document does not dispose of it, and leaves its position unspecified.
    /// </param>
    /// <param name="options">How to open the document, or null for <see cref="PdfReaderOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before the stream is copied, and before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <exception cref="PdfFormatException">
    /// What was read from the stream is empty, or no object could be found in it.
    /// </exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns, or a file it opened, is released.
    /// </exception>
    public static PdfDocument Open(
        Stream stream, PdfReaderOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        cancellationToken.ThrowIfCancellationRequested();
        return Open(PdfFileSource.FromStream(stream), options, ownsSource: true, progress, cancellationToken);
    }

    /// <summary>
    /// Opens a document from a stream, reading the stream asynchronously: from its start when it can seek, whatever its
    /// position, and from where it stands when it cannot.
    /// </summary>
    /// <remarks>
    /// The stream is read as <see cref="Open(Stream, PdfReaderOptions?, IProgress{PdfProgress}?, CancellationToken)"/> reads
    /// it — a <see cref="MemoryStream"/> that exposes its buffer read in that buffer, any other stream copied into memory —,
    /// but through <see cref="Stream.ReadAsync(Memory{byte}, CancellationToken)"/> alone, never <see cref="Stream.Read(byte[], int, int)"/>,
    /// which a stream such as an ASP.NET Core request body refuses by default. The document is then read from memory,
    /// synchronously. To read a file without holding it, open it from its path.
    /// </remarks>
    /// <param name="stream">
    /// The stream that holds the file. The document does not dispose of it, and leaves its position unspecified.
    /// </param>
    /// <param name="options">How to open the document, or null for <see cref="PdfReaderOptions.Default"/>.</param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening: the stream's reads, then the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <returns>The document, open.</returns>
    /// <exception cref="PdfFormatException">
    /// What was read from the stream is empty, or no object could be found in it.
    /// </exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns, or a file it opened, is released.
    /// </exception>
    public static ValueTask<PdfDocument> OpenAsync(
        Stream stream, PdfReaderOptions? options = null, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Refused at the call, not when the task is awaited.
        ArgumentNullException.ThrowIfNull(stream);
        return OpenBufferedAsync(stream, options, progress, cancellationToken);

        static async ValueTask<PdfDocument> OpenBufferedAsync(
            Stream stream, PdfReaderOptions? options, IProgress<PdfProgress>? progress, CancellationToken cancellationToken)
        {
            var source = await PdfFileSource.FromStreamAsync(stream, cancellationToken).ConfigureAwait(false);
            return Open(source, options, ownsSource: true, progress, cancellationToken);
        }
    }

    /// <summary>
    /// Opens a document from a source, which the document takes over or leaves to the caller as
    /// <paramref name="ownsSource"/> says.
    /// </summary>
    /// <param name="source">The bytes of the file.</param>
    /// <param name="options">How to open the document, or null for <see cref="PdfReaderOptions.Default"/>.</param>
    /// <param name="ownsSource">
    /// Whether the document takes <paramref name="source"/> over: when true, disposing of the document disposes of the
    /// source, and so does an opening that fails, or is canceled; when false, the source stays the caller's to dispose of.
    /// </param>
    /// <param name="progress">
    /// Where the opening reports how far it has gone (<see cref="PdfProgressStage.Indexing"/>, and
    /// <see cref="PdfProgressStage.Rebuilding"/> when it rebuilds the index), or null. It is called on the opening's thread,
    /// in the middle of the work, and must not touch the document.
    /// </param>
    /// <param name="cancellationToken">
    /// Cancels the opening, checked before each cross-reference section and each megabyte of a rebuild's scan.
    /// </param>
    /// <exception cref="PdfFormatException">The source is empty, or no object could be found in it.</exception>
    /// <exception cref="PdfEncryptedException">
    /// The document is encrypted, and <see cref="PdfReaderOptions.ThrowOnEncrypted"/> is set, as it is by default.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// Opening reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// A read of <paramref name="source"/> returned a count below 0 or above what it was asked for, which
    /// <see cref="PdfFileSource.Read"/> forbids.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// <paramref name="cancellationToken"/> was canceled; a source the document owns, or a file it opened, is released.
    /// </exception>
    public static PdfDocument Open(
        PdfFileSource source,
        PdfReaderOptions? options,
        bool ownsSource,
        IProgress<PdfProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        Open(source, options, ownsSource, new OperationMonitor(progress, cancellationToken));

    /// <summary>
    /// Opens a document from a source as <see cref="Open(PdfFileSource, PdfReaderOptions?, bool, IProgress{PdfProgress}?, CancellationToken)"/>
    /// does, under a monitor already made: the tests cancel at each of its checks in turn.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="options">How to open the document.</param>
    /// <param name="ownsSource">Whether the document disposes of the source.</param>
    /// <param name="monitor">The opening's monitor.</param>
    /// <param name="startXRef">The offset the chain is read from in place of <c>startxref</c>'s; <see cref="PdfFileReader.RebuildIndex"/> to rebuild the index; −1 for <c>startxref</c>'s.</param>
    /// <param name="parent">The document a revision's view is opened from, read-only; null for a document of its own.</param>
    internal static PdfDocument Open(
        PdfFileSource source, PdfReaderOptions? options, bool ownsSource, OperationMonitor monitor, long startXRef = -1, PdfDocument? parent = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= PdfReaderOptions.Default;

        var diagnostics = new PdfDiagnostics { Capacity = options.DiagnosticCapacity, IsReaderRecord = true };
        var guard = new PdfLimitGuard(options.Limits, options.ThrowOnLimit, diagnostics);
        PdfDocument document;

        try
        {
            if (source.Length == 0)
            {
                throw new PdfFormatException("The input is empty.");
            }

            // The opening is one operation under the caller's token and reporter, from the chain's first section to the
            // decision on encryption; what the caller reads after checks and reports nothing (ADR 61).
            document = new PdfDocument(source, diagnostics, guard, options.ObjectCacheCapacity, ownsSource) { _options = options };
            document._reader.StartXRefOverride = startXRef;
            document._reader.BeginOperation(monitor);
            document._reader.Open();
        }
        catch
        {
            // Opening failed before the reader finished opening — an empty input, a guard reached by a document opened to
            // throw on one, a source that failed, or the caller's token canceled —: the document built over it is dropped
            // unopened, and the source is released here.
            if (ownsSource)
            {
                source.Dispose();
            }

            throw;
        }

        if (document._reader.ObjectCount == 0)
        {
            document.Dispose();
            throw new PdfFormatException("No PDF object could be found in the input.");
        }

        try
        {
            document._reader.DecideEncryption();
        }
        catch
        {
            document.Dispose();
            throw;
        }
        finally
        {
            document._reader.EndOperation();
        }

        document._parent = parent;

        if (document.IsEncrypted && options.ThrowOnEncrypted)
        {
            document.Dispose();
            throw new PdfEncryptedException("The document is encrypted; decryption is not supported yet.");
        }

        return document;
    }

    /// <summary>Returns the object with the given identifier, reading it if it is not already in memory.</summary>
    /// <remarks>
    /// The identifier is read as a reference reads it: an object is named by its number and its generation together, and one
    /// whose generation is not the one the object carries — its header's, or 0 for an object an object stream holds — names an
    /// object the file does not define, and reads as null, which
    /// <see cref="PdfDiagnosticCodes.ObjectGenerationMismatch"/> reports. To read the object a number holds, whatever its
    /// generation, as <see cref="ObjectNumbers"/> lists them, use <see cref="GetObject(int)"/>.
    /// <para>
    /// Every reference read from the document resolves through this method (#191): <see cref="PdfReference.Resolve"/>, and
    /// the accessors that resolve, read what it reads and throw what it throws, after <see cref="Dispose"/> too.
    /// </para>
    /// <para>
    /// A number the change set holds reads the change set's version (ADR 59), whatever the file holds under it: the value
    /// <see cref="SetObject"/> or <see cref="AddObject"/> gave, when <paramref name="id"/> names the generation it was given
    /// under, and null otherwise, or once <see cref="RemoveObject"/> removed it. Nothing is reported of either. While a repair
    /// runs (<see cref="Repair.PdfRepairer"/>), a page it attaches again to the page tree, an array of content streams such a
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
    public PdfObject GetObject(PdfObjectId id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSavePending();

        var value = GetRecorded(id);

        // The pages a repair attaches again, and their root, read as the save writes them (#849).
        return _changes?.Reattachment is { } reattachment && _fileReads == 0 && !_reader.IsLoading ? AsWritten(reattachment, id.Number, value) : value;
    }

    /// <summary>
    /// Reads object <paramref name="id"/> as <see cref="GetObject(PdfObjectId)"/> does, but for the pages the change set
    /// attaches again (<see cref="PdfChangeSet.Reattachment"/>): a page as the file holds it, and the root as recorded, its
    /// <c>/Kids</c> without them — what a writer writes them from, as it comes to them, without a copy of each.
    /// </summary>
    internal PdfObject GetRecorded(PdfObjectId id)
    {
        if (_changes is not null && _fileReads == 0 && !_reader.IsLoading && _changes.TryGet(id.Number, out var change))
        {
            return change.Id.Generation == id.Generation ? _changes.Reattachment?.Shared(id.Number) ?? change.Value ?? PdfNull.Instance : PdfNull.Instance;
        }

        return _reader.GetObject(id);
    }

    /// <summary>
    /// <paramref name="value"/>, which object <paramref name="number"/> reads as recorded, as the save writes it: a page
    /// <paramref name="reattachment"/> attaches written under its new parent, an array of content streams one names without
    /// its references to nothing, the root with a reference to each of the pages.
    /// </summary>
    private PdfObject AsWritten(PageReattachment reattachment, int number, PdfObject value)
    {
        if (ReferenceEquals(value, reattachment.Root))
        {
            return reattachment.ExpandedRoot();
        }

        return value is PdfDictionary or PdfArray && !_changes!.TryGet(number, out _) && reattachment.Rewrites(number) ? reattachment.Copy(number, value) : value;
    }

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
    public PdfObject GetObject(int number)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSavePending();

        var served = _changes is not null && _fileReads == 0 && !_reader.IsLoading;
        var value = served && _changes!.TryGet(number, out var change)
            ? _changes.Reattachment?.Shared(number) ?? change.Value ?? PdfNull.Instance
            : _reader.GetIndexedObject(number);

        // The pages a repair attaches again, and their root, read as the save writes them (#849).
        return served && _changes!.Reattachment is { } reattachment ? AsWritten(reattachment, number, value) : value;
    }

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
    /// The first edit of any kind — this, <see cref="AddObject"/>, <see cref="RemoveObject"/> or <see cref="SetInfo"/> —
    /// brings the index to where no later read rebuilds it, reading the file alone, as a validation does before its first
    /// rule (<see cref="Validation.PdfValidator.Validate"/>): a rebuild never reads an edit, and so never takes the change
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
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="PdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again.
    /// </exception>
    public void SetObject(PdfObjectId id, PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfInvalidValue(value);
        ThrowIfInvalidId(id);
        var changes = StartEdit();
        var added = changes.TryGet(id.Number, out var held) && held.Kind == PdfChangeKind.Added && held.Id == id;
        Record(changes, new PdfChange(id, added ? PdfChangeKind.Added : PdfChangeKind.Changed, value));
    }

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
    /// first: it is reported (<see cref="PdfDiagnosticCodes.ObjectNumberPastIndex"/>), and skipped when the numbers given reach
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
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="PdfRevision.Open"/> opened. No number is
    /// left above the highest the document names or holds; or a save or a validation runs on the document, or a read of
    /// it is under way: the object was added while a <c>SaveAsync</c> had not completed, or from a callback — a progress
    /// reporter, the output stream, the caller's source.
    /// </exception>
    public PdfReference AddObject(PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfInvalidValue(value);
        var changes = StartEdit();

        var named = GetNamedNumbers();
        var candidate = _nextNumber == 0 ? Math.Max(changes.HighestNumber, named.Highest) + 1L : _nextNumber;

        // A number the file names past the window the scan counts in is skipped when it comes, never given (#662, #667). Kept
        // only once given: a scan the walks' guard cut refuses here, and the next call numbers from what it scans.
        _nextNumber = named.Next(candidate);

        if (_nextNumber > int.MaxValue)
        {
            throw new InvalidOperationException(
                "No object number is left above the highest the document names or holds, 2147483647: a new object cannot be numbered.");
        }

        var id = new PdfObjectId((int)_nextNumber, 0);
        Record(changes, new PdfChange(id, PdfChangeKind.Added, value));
        return new PdfReference(id, _objectSource);
    }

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
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="PdfRevision.Open"/> opened. Or a save or a
    /// validation runs on the document, or it is reading an object or rebuilding its index: the change was made while a
    /// <c>SaveAsync</c> had not completed, or from a callback — a progress reporter, the output stream, the caller's source or
    /// stream data.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The first edit settled the index, rebuilding it, and reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set: nothing is recorded, and the next edit settles the index again.
    /// </exception>
    public void RemoveObject(PdfObjectId id)
    {
        ThrowIfInvalidId(id);
        Record(StartEdit(), new PdfChange(id, PdfChangeKind.Removed, null));
    }

    /// <summary>
    /// Sets the document information dictionary, the trailer's <c>/Info</c>, in the document's change set (ADR 59), or
    /// removes it for null.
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
    /// Null
    /// removes <c>/Info</c> from the trailer, and leaves the object it referred to, which a full rewrite then drops, nothing
    /// reachable referring to it.
    /// </remarks>
    /// <param name="info">The new information dictionary, kept as given; null to remove it.</param>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// The document is read-only (<see cref="IsReadOnly"/>), a revision <see cref="PdfRevision.Open"/> opened. Or a save or a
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
    public void SetInfo(PdfDictionary? info)
    {
        _ = StartEdit();
        var trailer = Trailer;

        if (info is null)
        {
            SetTrailerInfo(null);
        }
        else if (trailer[PdfName.Info] is PdfReference reference
            && GetObject(reference.Id) is PdfDictionary named
            && !(trailer[PdfName.Root] is PdfReference root && root.Id.Number == reference.Id.Number)
            && !IsOtherObject(named))
        {
            SetObject(reference.Id, info);
        }
        else
        {
            SetTrailerInfo(AddObject(info));
        }
    }

    /// <summary>
    /// Whether <paramref name="dictionary"/>, which the trailer's <c>/Info</c> names, has the shape of another object of the
    /// document, which <see cref="SetInfo"/> leaves as it is: a <c>/Type</c> that is a name, a <c>/Parent</c> that is a
    /// dictionary, or <c>/Kids</c> that are an array — a page, a page tree node, an annotation, a font. Each value is read
    /// through its reference: an information dictionary's entries are text strings and dates, and a custom property may be
    /// called <c>/Type</c> (Acrobat PDFMaker writes one), which a name alone tells apart.
    /// </summary>
    private static bool IsOtherObject(PdfDictionary dictionary) =>
        dictionary.GetName(PdfName.Type) is not null || dictionary.GetDictionary(PdfName.Parent) is not null || dictionary.GetArray(PdfName.Kids) is not null;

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
    public IEnumerable<int> ObjectNumbers
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();
            _reader.FinishCanceledRebuild();
            return Numbers();

            IEnumerable<int> Numbers()
            {
                // At the first step: an enumeration taken before a validation canceled in its rebuild gives the index the
                // rebuild run again leaves.
                _reader.FinishCanceledRebuild();
                using var numbers = _reader.ObjectNumbers.GetEnumerator();

                while (true)
                {
                    ThrowIfDisposed();
                    ThrowIfSavePending();

                    if (!numbers.MoveNext())
                    {
                        yield break;
                    }

                    yield return numbers.Current;
                }
            }
        }
    }

    /// <summary>Gets the bytes the document is read from, for the validation rules that look at the file itself.</summary>
    internal PdfFileSource Source
    {
        get
        {
            ThrowIfDisposed();
            return _reader.Source;
        }
    }

    /// <summary>
    /// Gets the reader behind the document, for the validation rules that judge the file's own structure — its
    /// sections, its index as the file wrote it — rather than its objects.
    /// </summary>
    internal PdfFileReader Reader
    {
        get
        {
            ThrowIfDisposed();
            return _reader;
        }
    }

    /// <summary>
    /// Gets the edits recorded on the document, for the writer: null when none was ever recorded. A save reads the objects it
    /// writes through <see cref="GetObject(PdfObjectId)"/>, which serves the change set, and the edits themselves here.
    /// </summary>
    internal PdfChangeSet? Changes => _changes;

    /// <summary>
    /// The count of edits recorded in the change set: moved by every <see cref="SetObject"/>, <see cref="AddObject"/>,
    /// <see cref="RemoveObject"/> and <see cref="SetInfo"/>, and put back with the change set by
    /// <see cref="RestoreChanges"/>. A repair plan keeps it to tell a document changed since it was made (ADR 62).
    /// </summary>
    internal int ChangeVersion { get; private set; }

    /// <summary>
    /// Records the pages <paramref name="reattachment"/> attaches again at the page tree root's end (#849), which a save writes
    /// as it comes to each — as an edit, refused as <see cref="SetObject"/> refuses one. A repair's own, the root recorded
    /// before it with <see cref="SetObject"/>.
    /// </summary>
    internal void ReattachPages(PageReattachment reattachment)
    {
        StartEdit().Reattach(reattachment);
        ChangeVersion++;
    }

    /// <summary>
    /// Records the objects <paramref name="numbers"/> names — ordered, distinct, each in use under generation 0 — as written
    /// again by an incremental save as the file holds them, read as it comes to each (<see cref="PdfChangeSet.Restated"/>): a
    /// repair's own, which holds no copy of their values, a value that is a reference included, which a full rewrite writes as
    /// it is and only <see cref="SetObject"/> refuses (#856).
    /// </summary>
    internal void RestateObjects(int[] numbers)
    {
        StartEdit().Restate(numbers);
        ChangeVersion++;
    }

    /// <summary>
    /// Records the objects <paramref name="leftOut"/> holds as written by a full rewrite without the references to nothing of
    /// their array of content streams, read as it comes to each (<see cref="PdfChangeSet.ContentsLeftOut"/>): a repair's own,
    /// which holds no copy of them (#859).
    /// </summary>
    internal void LeaveOutOfContents(IContentsLeftOut leftOut)
    {
        StartEdit().LeaveOutOfContents(leftOut);
        ChangeVersion++;
    }

    /// <summary>
    /// Takes what the change set holds, so that <see cref="RestoreChanges"/> can put it back after edits made for the time of
    /// one operation — a repair's remedies, recorded for its save and taken back after it (ADR 62).
    /// </summary>
    internal ChangesMark MarkChanges() => new(_changes?.Clone(), ChangeVersion, _nextNumber);

    /// <summary>Puts the change set back as <paramref name="mark"/> took it, every edit made since forgotten.</summary>
    internal void RestoreChanges(ChangesMark mark)
    {
        _changes = mark.Changes?.Clone();
        ChangeVersion = mark.Version;
        _nextNumber = mark.NextNumber;
        _editedTrailer = null;
        _editedTrailerBase = null;
    }

    /// <summary>What <see cref="MarkChanges"/> took: a copy of the change set, the count of edits, the next number to give.</summary>
    internal readonly record struct ChangesMark(PdfChangeSet? Changes, int Version, long NextNumber);

    /// <summary>Gets the options the document was opened with.</summary>
    internal PdfReaderOptions Options => _options;

    /// <summary>The source every reference read from the document, or given by <see cref="AddObject"/>, resolves through.</summary>
    internal IPdfObjectSource ObjectSource => _objectSource;

    /// <summary>
    /// Starts a read of the file alone, which a validation makes: until <see cref="EndFileRead"/>, the document answers as its
    /// file holds it — <see cref="GetObject(PdfObjectId)"/>, every reference read from it, <see cref="Trailer"/> and what
    /// reads through them leave the change set aside.
    /// </summary>
    internal void BeginFileRead() => _fileReads++;

    /// <summary>Ends a read <see cref="BeginFileRead"/> started.</summary>
    internal void EndFileRead() => _fileReads--;

    /// <summary>The name of a save, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string SaveOperation = "save";

    /// <summary>The name of a validation, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string ValidationOperation = "validation";

    /// <summary>
    /// Starts <paramref name="operation"/> — a save or a validation —, refused while another runs on the document or a read of
    /// it is under way, as <see cref="ThrowIfBusy"/> says; <see cref="EndOperation"/> ends it.
    /// </summary>
    /// <exception cref="InvalidOperationException">An operation or a read of the document is under way.</exception>
    internal void BeginOperation(string operation)
    {
        ThrowIfBusy(operation);
        _saveThread = Environment.CurrentManagedThreadId;
        _operation = operation;
    }

    /// <summary>Ends the operation <see cref="BeginOperation"/> started.</summary>
    internal void EndOperation() => _operation = null;

    /// <summary>
    /// Refuses <paramref name="operation"/> while another runs on the document, or it is reading an object or rebuilding its index: started from one
    /// of their callbacks — a reporter, the output stream, the caller's source —, it would read the document as the running one
    /// left it, the change set aside, and take the reader's token and reporter from it.
    /// </summary>
    /// <exception cref="InvalidOperationException">An operation or a read of the document is under way.</exception>
    internal void ThrowIfBusy(string operation)
    {
        if (IsBusy)
        {
            throw new InvalidOperationException(
                $"A {operation} cannot start while {BusyWith}: start it once that has returned.");
        }
    }

    /// <summary>
    /// Gets a value indicating whether an operation runs on the document, or it is reading an object or rebuilding its index — a read of the file
    /// alone, a load, a rebuild —, during which it neither starts another nor changes.
    /// </summary>
    private bool IsBusy => _operation is not null || _fileReads > 0 || _reader.IsLoading || _reader.IsFinishingRebuild;

    /// <summary>Gets what keeps the document busy, named for a refusal.</summary>
    private string BusyWith => _operation switch
    {
        SaveOperation => "a save is under way — the call came before its task completed, or from its progress reporter, its output stream or the caller's source —",
        ValidationOperation => "a validation is under way — the call came from its progress reporter or the caller's source —",
        SignaturesOperation => "a listing of the signatures is under way — the call came from its progress reporter or the caller's source —",
        RevisionsOperation => "the revision history is being read — the call came from its progress reporter or the caller's source —",
        _ => "a read of the document is under way — the call came from the caller's source —",
    };

    /// <summary>
    /// Names the save under way, <paramref name="save"/> — one object for each save —, in the execution context it runs in,
    /// from inside its asynchronous method: the context it flows into is the save's, and the caller's, which the method gives
    /// back on its first wait, never is.
    /// </summary>
    internal void EnterSave(object save)
    {
        _save = save;
        _saveContext.Value = save;
    }

    /// <summary>Records that the save waits on its output stream, until <see cref="EndSaveWait"/>.</summary>
    internal void BeginSaveWait() => _saveWaiting = true;

    /// <summary>Records that the save no longer waits: it reads on, on the thread the wait resumed it on.</summary>
    internal void EndSaveWait()
    {
        _saveThread = Environment.CurrentManagedThreadId;
        _saveWaiting = false;
    }

    /// <summary>
    /// Refuses a read made while a save is under way and not by it — by the caller, its <c>SaveAsync</c> task pending, whether
    /// the save waits on its output stream or runs on another thread once a wait resumed it —, which would run under the save's
    /// token, reporter and walk, or beside it. The save's own reads go on, and those of the callbacks it makes: on its thread, or
    /// on any thread in the execution context the save runs in.
    /// </summary>
    /// <exception cref="InvalidOperationException">A save is under way, and the read is not the save's.</exception>
    private void ThrowIfSavePending()
    {
        if (_saveWaiting
            || (ReferenceEquals(_operation, SaveOperation) && _saveThread != Environment.CurrentManagedThreadId
                && !ReferenceEquals(_saveContext.Value, _save)))
        {
            throw new InvalidOperationException(
                "The document cannot be read while a save is under way — the read came before its task completed —: read it once the task has completed.");
        }
    }

    /// <summary>Throws if the document was disposed, for an operation that would otherwise fail later.</summary>
    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <summary>Refuses a value no indirect object can hold.</summary>
    private static void ThrowIfInvalidValue(PdfObject value)
    {
        if (value is PdfReference)
        {
            throw new ArgumentException(
                "An indirect object's value cannot be a reference (ISO 32000-1, 7.3.10): give the value the reference leads to.",
                nameof(value));
        }
    }

    /// <summary>Refuses an identifier no object can have.</summary>
    private static void ThrowIfInvalidId(PdfObjectId id)
    {
        if (id.Number <= 0 || (uint)id.Generation > 65_535)
        {
            throw new ArgumentOutOfRangeException(
                nameof(id),
                id,
                "An object's number is positive, and its generation between 0 and 65,535 (ISO 32000-1, 7.3.10).");
        }
    }

    /// <summary>Gives <paramref name="trailer"/>'s copy, read-only, with <paramref name="info"/> as its <c>/Info</c>, or none.</summary>
    private static PdfDictionary WithInfo(PdfDictionary trailer, PdfReference? info)
    {
        var edited = PdfDictionary.CreateReadOnlyTrailer(trailer.Count + 1);

        foreach (var (key, value) in trailer)
        {
            if (!key.Equals(PdfName.Info))
            {
                edited.SetEntry(key, value);
            }
            else if (info is not null)
            {
                edited.SetEntry(key, info);
            }
        }

        if (info is not null)
        {
            _ = edited.TryAdd(PdfName.Info, info);
        }

        return edited;
    }

    /// <summary>
    /// Readies the change set for an edit: refuses one once the document is disposed, or while an operation or a read of it is
    /// under way; and before the first, settles the index reading the file alone, so that no rebuild after it reads an edit
    /// (<see cref="SetObject"/>).
    /// </summary>
    private PdfChangeSet StartEdit()
    {
        ThrowIfDisposed();

        // An update of an old revision would fork the history: a revision's view takes no change (M04).
        if (IsReadOnly)
        {
            throw new InvalidOperationException(
                "A revision opened with PdfRevision.Open is read-only: open the document itself to change it.");
        }

        // An operation or a read under way reads the document as it was when it began — a save writes it, a validation and a
        // read take the file alone, a rebuild's index is not whole —: a change made then would be read in part, or not at all,
        // or read what it numbers from the file half indexed.
        if (IsBusy)
        {
            throw new InvalidOperationException(
                $"The document cannot change while {BusyWith}: the change would be read in part or not at all. Change it once that has returned.");
        }

        if (_changes is { } changes)
        {
            return changes;
        }

        BeginFileRead();

        try
        {
            _reader.SettleIndex();
        }
        finally
        {
            EndFileRead();
        }

        return _changes = new PdfChangeSet();
    }

    /// <summary>
    /// Gives the object numbers the file names — defined, named by a trailer or by a reference inside an object it defines
    /// (<see cref="ReferencedNumbers"/>) —, scanned once, after settling the index, which no rebuild changes after (#654):
    /// what <see cref="AddObject"/> and an incremental update's own objects are numbered above, and the numbers past the
    /// scan's window they skip (#662).
    /// </summary>
    /// <remarks>
    /// The scan is a read of the file alone, refusing a change made from a callback meanwhile. Canceled, thrown out of by a
    /// guard, or cut by the walks' guard (<see cref="NamedNumbers.CutBy"/>), it keeps nothing, and the next call scans again.
    /// </remarks>
    /// <exception cref="OperationCanceledException">The operation the scan runs in — a save — was canceled.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Settling the index, or a read, reached one of the reader's guards, and the document was opened to throw on one.
    /// </exception>
    internal NamedNumbers GetNamedNumbers()
    {
        if (_named is { } named)
        {
            return named;
        }

        BeginFileRead();

        try
        {
            _reader.SettleIndex();
            named = ReferencedNumbers.Scan(_reader, Diagnostics);

            // A scan the walks' guard cut keeps nothing, as one it threw out of: the next scans again (#667).
            if (named.CutBy is null)
            {
                _named = named;
            }

            return named;
        }
        finally
        {
            EndFileRead();
        }
    }

    /// <summary>Records <paramref name="change"/>, and keeps <see cref="AddObject"/> from giving its number or one below.</summary>
    private void Record(PdfChangeSet changes, PdfChange change)
    {
        changes.Record(change);
        ChangeVersion++;

        if (_nextNumber != 0 && change.Id.Number >= _nextNumber)
        {
            _nextNumber = change.Id.Number + 1L;
        }
    }

    /// <summary>Records the trailer's new <c>/Info</c>, or its removal, and lets go of the trailer made with the old one.</summary>
    private void SetTrailerInfo(PdfReference? info)
    {
        _changes!.SetInfo(info);
        ChangeVersion++;
        _editedTrailer = null;
        _editedTrailerBase = null;
    }

    /// <summary>Closes the file or the stream the document reads, and lets go of what it holds.</summary>
    /// <remarks>
    /// It never throws, and a second call does nothing. Disposing a document whose <c>SaveAsync</c> has not completed closes
    /// what the save reads from under it, and the save then fails with the <see cref="ObjectDisposedException"/> its next read
    /// throws: await the save before disposing the document, which is the caller's to do.
    /// </remarks>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _reader.Close();
    }
}
