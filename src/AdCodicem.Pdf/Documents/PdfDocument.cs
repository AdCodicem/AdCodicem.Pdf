using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A PDF document opened for reading.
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
/// </remarks>
public sealed class PdfDocument : IDisposable
{
    private readonly PdfFileReader _reader;
    private bool _disposed;

    /// <summary>
    /// Builds the document over a reader that has not read anything yet, whose references resolve through the document from
    /// the first one parsed (#191): <see cref="PdfFileReader.Open"/> then reads the file.
    /// </summary>
    private PdfDocument(PdfFileSource source, PdfDiagnostics diagnostics, PdfLimitGuard guard, int cacheCapacity, bool ownsSource)
    {
        Diagnostics = diagnostics;
        _reader = new PdfFileReader(source, diagnostics, guard, cacheCapacity, ownsSource, new DocumentObjectSource(this));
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
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// It ran again a rebuild a canceled validation left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    public PdfDictionary Trailer
    {
        get
        {
            ThrowIfDisposed();
            _reader.FinishCanceledRebuild();
            return _reader.Trailer;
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
    /// It ran again a rebuild a canceled validation left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    public PdfDictionary? Catalog => Trailer.GetDictionary(PdfName.Root);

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
    /// It ran again a rebuild a canceled validation left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    public int ObjectCount
    {
        get
        {
            ThrowIfDisposed();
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
    internal static PdfDocument Open(PdfFileSource source, PdfReaderOptions? options, bool ownsSource, OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= PdfReaderOptions.Default;

        var diagnostics = new PdfDiagnostics { Capacity = options.DiagnosticCapacity };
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
            document = new PdfDocument(source, diagnostics, guard, options.ObjectCacheCapacity, ownsSource);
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
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading it reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    public PdfObject GetObject(PdfObjectId id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _reader.GetObject(id);
    }

    /// <summary>
    /// Returns the object the index holds under <paramref name="number"/>, whatever generation it carries, reading it if it is
    /// not already in memory: the object <see cref="ObjectNumbers"/> lists, read by its number alone rather than as a
    /// reference names it.
    /// </summary>
    /// <remarks>
    /// Nothing is compared and nothing reported of a generation: a number the index holds no object under reads as null, as a
    /// reference to an object the file does not define does. A reference is read through <see cref="GetObject(PdfObjectId)"/>,
    /// which compares its generation with the object's.
    /// </remarks>
    /// <param name="number">The object number.</param>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// Reading it reached one of <see cref="PdfReaderOptions.Limits"/>, and <see cref="PdfReaderOptions.ThrowOnLimit"/> is set.
    /// </exception>
    public PdfObject GetObject(int number)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _reader.GetIndexedObject(number);
    }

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
    /// It ran again a rebuild a canceled validation left, which reached one of <see cref="PdfReaderOptions.Limits"/>, and
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/> is set; the index is then whole.
    /// </exception>
    public IEnumerable<int> ObjectNumbers
    {
        get
        {
            ThrowIfDisposed();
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

    /// <summary>Throws if the document was disposed, for an operation that would otherwise fail later.</summary>
    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <inheritdoc/>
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
