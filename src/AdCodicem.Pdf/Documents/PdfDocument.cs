using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfDocument"/>
public sealed partial class PdfDocument : IPdfDocument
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

    /// <summary>The last state an edit gave (<see cref="ChangeState"/>): it only rises, a restored mark leaving it as it is.</summary>
    private long _states;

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

    /// <inheritdoc/>
    public PdfDiagnostics Diagnostics { get; }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public PdfDictionary? Catalog => Trailer.GetDictionary(PdfName.Root);

    /// <inheritdoc/>
    public PdfDictionary? Info => Trailer.GetDictionary(PdfName.Info);

    /// <inheritdoc/>
    public PdfViewerPreferences ViewerPreferences => ViewerPreferencesEntries.Read(Catalog.GetDictionary(ViewerPreferencesEntries.Key));

    /// <inheritdoc/>
    public PdfPageMode? PageMode =>
        Catalog.GetName(ViewerPreferencesEntries.PageModeKey) is { } name && PdfPageMode.TryCreate(name.Value, out var mode) ? mode : null;

    /// <inheritdoc/>
    public PdfPageLayout? PageLayout =>
        Catalog.GetName(ViewerPreferencesEntries.PageLayoutKey) is { } name && PdfPageLayout.TryCreate(name.Value, out var layout) ? layout : null;

    /// <inheritdoc/>
    public PdfOpenAction? OpenAction => OpenActionReader.Read(this);

    /// <inheritdoc/>
    public PdfVersion? Version
    {
        get
        {
            ThrowIfDisposed();
            return _reader.Version is { } declared ? PdfVersion.Create(declared) : null;
        }
    }

    /// <inheritdoc/>
    public bool WasRepaired
    {
        get
        {
            ThrowIfDisposed();
            return _reader.WasRepaired;
        }
    }

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public bool IsEncrypted
    {
        get
        {
            ThrowIfDisposed();
            return _reader.IsEncrypted;
        }
    }

    /// <summary>
    /// Opens a document from a source as <see cref="PdfReader.Open(PdfFileSource, bool, IProgress{PdfProgress}?, CancellationToken)"/>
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

    /// <inheritdoc/>
    public PdfObject GetObject(PdfObjectId id)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ThrowIfSavePending();

        var value = GetRecorded(id);
        SplitReads?.CountObject(id.Number, value);

        // The pages a repair attaches again, and their root, read as the save writes them (#849).
        return _changes?.Reattachment is { } reattachment && _fileReads == 0 && !_reader.IsLoading ? AsWritten(reattachment, id.Number, value) : value;
    }

    /// <summary>Gets or sets what counts the objects a split reads for a part; null out of a split.</summary>
    internal DocumentReads? SplitReads { get; set; }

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

    /// <inheritdoc/>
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

    /// <inheritdoc/>
    public void SetObject(PdfObjectId id, PdfObject value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ThrowIfInvalidValue(value);
        ThrowIfInvalidId(id);
        var changes = StartEdit();
        var added = changes.TryGet(id.Number, out var held) && held.Kind == PdfChangeKind.Added && held.Id == id;
        NoteLetGo(changes, id);
        Record(changes, new PdfChange(id, added ? PdfChangeKind.Added : PdfChangeKind.Changed, value));
    }

    /// <inheritdoc/>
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
    /// Numbers <paramref name="count"/> new objects at once, all or none, as <see cref="AddObject"/> numbers one: each is
    /// recorded as an added object that reads as null until <see cref="SetObject"/> gives it its value. An edit takes them
    /// before its first change, so that a refusal — no number left, or a scan of the numbers the file names that the walks'
    /// guard cut — leaves the document as it was (#935).
    /// </summary>
    /// <exception cref="InvalidOperationException">No number is left for one of them.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut a read of the scan for the numbers the file names.
    /// </exception>
    internal PdfObjectId[] NumberObjects(int count)
    {
        if (count == 0)
        {
            return [];
        }

        var changes = StartEdit();
        var named = GetNamedNumbers();
        var ids = new PdfObjectId[count];
        var candidate = _nextNumber == 0 ? Math.Max(changes.HighestNumber, named.Highest) + 1L : _nextNumber;

        // Every number is found before the first is recorded: a refusal records none.
        for (var at = 0; at < count; at++)
        {
            var number = named.Next(candidate);

            if (number > int.MaxValue)
            {
                throw new InvalidOperationException(
                    "No object number is left above the highest the document names or holds, 2147483647: a new object cannot be numbered.");
            }

            ids[at] = new PdfObjectId((int)number, 0);
            candidate = number + 1L;
        }

        foreach (var id in ids)
        {
            _nextNumber = id.Number;
            Record(changes, new PdfChange(id, PdfChangeKind.Added, PdfNull.Instance));
        }

        return ids;
    }

    /// <summary>
    /// Refuses an edit that adds up to <paramref name="count"/> objects one at a time where they cannot all be numbered, before it changes anything (<see cref="AddObject"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">No number is left for one of them.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut a read of the scan for the numbers the file names.
    /// </exception>
    internal void ThrowIfNotNumbered(long count)
    {
        var (next, named) = NewNumbers();

        if (named.Next(next) + count > int.MaxValue)
        {
            throw new InvalidOperationException("The object numbers left above the highest the document names or holds, up to 2147483647, may be too few for what is added.");
        }
    }

    /// <summary>
    /// Gives what new objects are numbered from for an edit that numbers them one at a time and records them only once all
    /// are made (<see cref="ChangeSetOutput"/>): the first number to try, and the numbers the file names, which
    /// <see cref="NamedNumbers.Next"/> skips. Nothing is recorded: the edit records each number it gives with
    /// <see cref="RecordWritten"/>, and no other edit may come between.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut a read of the scan for the numbers the file names.
    /// </exception>
    internal (long Next, NamedNumbers Named) NewNumbers()
    {
        var changes = StartEdit();
        var named = GetNamedNumbers();
        return (_nextNumber == 0 ? Math.Max(changes.HighestNumber, named.Highest) + 1L : _nextNumber, named);
    }

    /// <summary>
    /// Records <paramref name="value"/> as object <paramref name="id"/>'s, written by a copy into the document
    /// (<see cref="ChangeSetOutput"/>): an object <paramref name="added"/> by the copy, numbered from
    /// <see cref="NewNumbers"/>, or one of the document's it writes again. The value is the copy's own, built for the
    /// document, and a reference to nothing may stand for an object, as a writer would write it.
    /// </summary>
    internal void RecordWritten(PdfObjectId id, PdfObject value, bool added)
    {
        var changes = StartEdit();

        if (added)
        {
            changes.Copied(id.Number);
        }

        added |= changes.TryGet(id.Number, out var held) && held.Kind == PdfChangeKind.Added && held.Id == id;
        Record(changes, new PdfChange(id, added ? PdfChangeKind.Added : PdfChangeKind.Changed, value));
    }

    /// <summary>Records the last form brought from a page of another document, null for a page that draws nothing, and what those brought share.</summary>
    internal void KeepOverlay(PdfFormReference? form, PageOverlay.Shared shared) => StartEdit().Overlay(form?.Reference.Id.Number, shared);

    /// <summary>Records that what an edit copied in needs <paramref name="version"/>, for <paramref name="cause"/>: the save raises to it.</summary>
    internal void Require(int version, string cause) => StartEdit().Require(version, cause);

    /// <summary>Gives the changes a save writes, ordered by object number (<see cref="PdfChangeSet.Written"/>); none where nothing changed.</summary>
    internal PdfChange[] WrittenChanges()
    {
        if (_changes is not { HasForms: true } changes)
        {
            return _changes?.Changes() ?? [];
        }

        return changes.Written(ListedPages());
    }

    /// <summary>Gives the number of the object of each page the document lists.</summary>
    private HashSet<int> ListedPages()
    {
        var list = Pages.Listed();
        var pages = new HashSet<int>(list.Count, SeededComparer.Instance);

        for (var i = 0; i < list.Count; i++)
        {
            _ = pages.Add(list[i].Id.Number);
        }

        return pages;
    }

    /// <summary>
    /// Forgets the objects insertions of pages added that the document no longer reaches (<see cref="PdfChangeSet.ForgetUnreached"/>).
    /// </summary>
    internal void ForgetUnreached() => _changes?.ForgetUnreached();

    /// <summary>
    /// Tells whether object <paramref name="id"/> was taken out by an edit: removed or made null, whoever added it, or added by an
    /// edit and forgotten since. One the file names and lacks, or holds as null, and that no edit gave a value, was not, though
    /// an edit removed it: a reference to it was null always (ISO 32000-1, 7.3.10).
    /// </summary>
    internal bool IsTakenOut(PdfObjectId id)
    {
        if (_changes is not { } changes)
        {
            return false;
        }

        // The numbers the file names, which a copy numbered its objects above, were scanned for it and are kept.
        return changes.TryGet(id.Number, out var change)
            ? change.Value is null or PdfNull && (changes.Emptied(id.Number) || _reader.GetObject(id) is not PdfNull)
            : changes.FirstCopied > 0 && id.Number >= changes.FirstCopied && GetNamedNumbers().Next(id.Number) == id.Number;
    }

    /// <summary>Tells whether outline item <paramref name="id"/> holds the action it was given first, by the file or by the edit of the outline that wrote it as a copy of another: no edit recorded it since, or the last that did is one of the outline that found the action there and kept it. One whose action an edit took off and put back does not.</summary>
    internal bool HoldsItsAction(PdfObjectId id) => _changes is not { } changes || !changes.TryGet(id.Number, out _) || changes.KeepsAction(id.Number);

    /// <summary>Notes that the edit that recorded outline item <paramref name="id"/> kept its action (<see cref="HoldsItsAction"/>).</summary>
    internal void KeepAction(PdfObjectId id) => StartEdit().KeepAction(id.Number);

    /// <summary>Records which objects an edit of the outline added, and forgets those an earlier one did that nothing reaches.</summary>
    internal void ForgetItems(ReadOnlySpan<PdfObjectId> added)
    {
        var changes = StartEdit();

        foreach (var id in added)
        {
            changes.AddedItem(id.Number);
        }

        changes.ForgetUnreached(itemsOnly: true);
    }

    /// <summary>
    /// Records that the change set holds stream data <paramref name="source"/> reads when this document is saved: the
    /// pages inserted from it (#1038). A save refuses once it is disposed.
    /// </summary>
    internal void ReadFrom(PdfDocument source)
    {
        var changes = StartEdit();
        changes.ReadFrom(source);

        // What its own edits read from, the pages inserted carry too.
        if (source._changes is { } held)
        {
            foreach (var further in held.Sources())
            {
                changes.ReadFrom(further);
            }
        }
    }

    /// <summary>The documents this one opened for its own edits, and closes with itself: the images inserted (<see cref="Own"/>).</summary>
    private readonly List<PdfDocument> _owned = [];

    /// <summary>Takes over <paramref name="source"/>, whose data the change set holds: it is disposed of with this document.</summary>
    internal void Own(PdfDocument source) => _owned.Add(source);

    /// <summary>Disposes of each document owned, though a caller's stream throws from one; the first exception goes to the caller.</summary>
    private void DisposeOwned()
    {
        ExceptionDispatchInfo? thrown = null;

        foreach (var owned in _owned)
        {
            try
            {
                owned.Dispose();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                thrown ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        thrown?.Throw();
    }

    /// <summary>
    /// Refuses a save once a document whose stream data the change set holds — one whose pages were inserted — is disposed:
    /// the save would fail at its first read of it, part of the output written.
    /// </summary>
    /// <exception cref="ObjectDisposedException">A document the change set reads from was disposed.</exception>
    internal void ThrowIfSourceDisposed()
    {
        if (_changes is not { } changes)
        {
            return;
        }

        foreach (var source in changes.Sources())
        {
            if (source._disposed)
            {
                throw new ObjectDisposedException(
                    nameof(PdfDocument),
                    "A document whose pages were inserted into this one, or drawn on it, was disposed: the save reads their content from it. Keep it open until this document is saved.");
            }
        }
    }

    /// <inheritdoc/>
    public void RemoveObject(PdfObjectId id)
    {
        ThrowIfInvalidId(id);
        var changes = StartEdit();
        NoteLetGo(changes, id);
        Record(changes, new PdfChange(id, PdfChangeKind.Removed));
    }

    /// <summary>
    /// Notes object <paramref name="id"/>, about to be recorded by the caller, as one an edit gave a value where an insertion of
    /// pages added it and a later one let go of it: once it is recorded, it reads as a number no edit gave. One recorded
    /// already is told by its record, and is not looked for in the file.
    /// </summary>
    private void NoteLetGo(PdfChangeSet changes, PdfObjectId id)
    {
        if (!changes.TryGet(id.Number, out _) && IsTakenOut(id))
        {
            changes.Empty(id.Number);
        }
    }

    /// <inheritdoc/>
    public void SetInfo(PdfDictionary info)
    {
        ArgumentNullException.ThrowIfNull(info);
        _ = StartEdit();
        var trailer = Trailer;

        if (trailer[PdfName.Info] is PdfReference reference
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

    /// <inheritdoc/>
    public void RemoveInfo()
    {
        _ = StartEdit();
        SetTrailerInfo();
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

    /// <inheritdoc/>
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
    /// <see cref="RemoveObject"/>, <see cref="SetInfo"/> and <see cref="RemoveInfo"/>, and put back with the change set by
    /// <see cref="RestoreChanges"/>. A repair plan keeps it to tell a document changed since it was made (ADR 62); a cache
    /// keeps <see cref="ChangeState"/> instead.
    /// </summary>
    internal int ChangeVersion { get; private set; }

    /// <summary>The name trees of <c>/Names</c> whose faults were reported, by the key holding them; null before the first.</summary>
    private HashSet<PdfName>? _nameTreesReported;

    /// <summary>
    /// Tells whether the faults of the name tree <c>/Names</c> holds under <paramref name="tree"/> are to be reported: true the
    /// first time only, so that a tree read again reports nothing twice (<see cref="NameTreeReader.Report"/>).
    /// </summary>
    internal bool FirstNameTreeReport(PdfName tree) => (_nameTreesReported ??= []).Add(tree);

    /// <summary>
    /// The state of the change set, for a cache of what the document reads: a number given anew by every edit that moves
    /// <see cref="ChangeVersion"/>, from a count that only rises, and put back by <see cref="RestoreChanges"/> to the one the
    /// mark took. Two equal states hold the same edits; <see cref="ChangeVersion"/>, which a restored mark puts back, meets
    /// a count it had again for edits of another state (#1000).
    /// </summary>
    internal long ChangeState { get; private set; }

    /// <summary>
    /// Records the pages <paramref name="reattachment"/> attaches again at the page tree root's end (#849), which a save writes
    /// as it comes to each — as an edit, refused as <see cref="SetObject"/> refuses one. A repair's own, the root recorded
    /// before it with <see cref="SetObject"/>.
    /// </summary>
    internal void ReattachPages(PageReattachment reattachment)
    {
        StartEdit().Reattach(reattachment);
        Changed();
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
        Changed();
    }

    /// <summary>
    /// Records the objects <paramref name="leftOut"/> holds as written by a full rewrite without the references to nothing of
    /// their array of content streams, read as it comes to each (<see cref="PdfChangeSet.ContentsLeftOut"/>): a repair's own,
    /// which holds no copy of them (#859).
    /// </summary>
    internal void LeaveOutOfContents(IContentsLeftOut leftOut)
    {
        StartEdit().LeaveOutOfContents(leftOut);
        Changed();
    }

    /// <summary>
    /// Takes what the change set holds, so that <see cref="RestoreChanges"/> can put it back after edits made for the time of
    /// one operation — a repair's remedies, recorded for its save and taken back after it (ADR 62).
    /// </summary>
    internal ChangesMark MarkChanges() => new(_changes?.Clone(), ChangeVersion, ChangeState, _nextNumber);

    /// <summary>Puts the change set back as <paramref name="mark"/> took it, every edit made since forgotten.</summary>
    internal void RestoreChanges(ChangesMark mark)
    {
        _changes = mark.Changes?.Clone();
        ChangeVersion = mark.Version;
        ChangeState = mark.State;
        _nextNumber = mark.NextNumber;
        _editedTrailer = null;
        _editedTrailerBase = null;
    }

    /// <summary>
    /// What <see cref="MarkChanges"/> took: a copy of the change set, the count of edits, the state of the change set, the next
    /// number to give.
    /// </summary>
    internal readonly record struct ChangesMark(PdfChangeSet? Changes, int Version, long State, long NextNumber);

    /// <summary>Gets the options the document was opened with.</summary>
    internal PdfReaderOptions Options => _options;

    /// <summary>
    /// Gives <paramref name="document"/> as the document a <see cref="PdfReader"/> opened, whose state a service of the
    /// library reads (ADR 64): another implementation of <see cref="IPdfDocument"/>, a test's substitute for instance, is
    /// refused.
    /// </summary>
    /// <param name="document">The document a service was given.</param>
    /// <param name="parameter">The name of the service's parameter, which the exception names.</param>
    /// <returns>The document.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="document"/> is not one a <see cref="PdfReader"/> opened.</exception>
    internal static PdfDocument Of(IPdfDocument document, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(document))] string? parameter = null)
    {
        ArgumentNullException.ThrowIfNull(document, parameter);
        return document as PdfDocument ?? throw new ArgumentException(
            "The document is not one PdfReader opened: a service of AdCodicem.Pdf reads the state of the document it opened. Open it with PdfReader, or substitute the service as well.",
            parameter);
    }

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

    /// <summary>Gets a value indicating whether the document now answers as its file holds it, its edits left aside: what is read is not what it is otherwise.</summary>
    internal bool LeavesEditsAside => _fileReads > 0 && _changes is not null;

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

    /// <summary>Refuses an edit of a revision's view: an update of an old revision would fork the history (M04).</summary>
    internal void ThrowIfReadOnly()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException(
                "A revision opened with PdfRevision.Open is read-only: open the document itself to change it.");
        }
    }

    /// <summary>
    /// Readies the change set for an edit: refuses one once the document is disposed, or while an operation or a read of it is
    /// under way; and before the first, settles the index reading the file alone, so that no rebuild after it reads an edit
    /// (<see cref="SetObject"/>).
    /// </summary>
    private PdfChangeSet StartEdit()
    {
        ThrowIfDisposed();
        ThrowIfReadOnly();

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

        SettleIndex();
        return _changes = new PdfChangeSet();
    }

    /// <summary>
    /// Settles the index, reading the file alone (<see cref="PdfFileReader.SettleIndex"/>): before the first edit, and before what an
    /// edit is made of is read, which a rebuild after it could contradict. Does nothing while the document is busy: the edit is
    /// refused then, and a rebuild a load set off is that load's to finish.
    /// </summary>
    internal void SettleIndex()
    {
        if (IsBusy)
        {
            return;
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

    /// <summary>Counts an edit recorded: one more in <see cref="ChangeVersion"/>, and a state no edit gave before.</summary>
    private void Changed()
    {
        ChangeVersion++;
        ChangeState = ++_states;
    }

    /// <summary>Records <paramref name="change"/>, and keeps <see cref="AddObject"/> from giving its number or one below.</summary>
    private void Record(PdfChangeSet changes, PdfChange change)
    {
        changes.Record(change);
        Changed();

        if (_nextNumber != 0 && change.Id.Number >= _nextNumber)
        {
            _nextNumber = change.Id.Number + 1L;
        }
    }

    /// <summary>Records the trailer's new <c>/Info</c>, or its removal where none is given, and lets go of the trailer made with the old one.</summary>
    private void SetTrailerInfo(PdfReference? info = null)
    {
        _changes!.SetInfo(info);
        Changed();
        _editedTrailer = null;
        _editedTrailerBase = null;
    }

    /// <summary>Closes the file or the stream the document reads, and lets go of what it holds.</summary>
    /// <remarks>
    /// It throws nothing but what a stream the caller gave throws when it is closed, everything else closed all the same, and a
    /// second call does nothing. Disposing a document whose <c>SaveAsync</c> has not completed closes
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

        try
        {
            _reader.Close();
        }
        finally
        {
            DisposeOwned();
        }
    }
}
