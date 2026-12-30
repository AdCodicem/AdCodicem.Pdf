using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a document anew from its trailer (M03, *Full rewrite*): every object reachable from <c>/Root</c> and <c>/Info</c>,
/// renumbered in the order it is met, its streams copied as they are encoded, then a classic table and a trailer, or a
/// cross-reference stream, its objects gathered into object streams or not, as <see cref="CrossReferencePlan"/> decides.
/// </summary>
/// <remarks>
/// <para>
/// A number is reserved when a reference to the object is first written, and the object written when its turn comes, in
/// the order of the numbers: what waits is the identifiers the file names, never the objects, which the reader reads again
/// when their turn comes, whatever its cache let go of. References are met depth first, in dictionary and array order,
/// within each object. Nothing is changed that the caller did not change, but for what a rewrite must: a catalog
/// <c>/Version</c> lower than the header written is removed (#240), and a reference to nothing is left out of the dictionary
/// that holds it, as an entry whose value is null is no entry (ISO 32000-1, 7.3.7), or written as a reference to an object
/// whose value is null where an array or an object's value holds it.
/// </para>
/// <para>
/// A stream's data is copied through one pooled buffer of <see cref="CopyBufferLength"/> bytes, under the length the reader took
/// for it — the true one, where the file's <c>/Length</c> lied. A stream an invalid file holds as a direct value is written
/// as an object of its own, referred to where it stood (#613), and written right after the object that holds it, so that
/// none waits for the objects reserved before it. One whose dictionary is the caller's is known by its identity until the
/// save ends, so that one met again — a value of the caller's that holds itself, or shares it — is written once: the only
/// objects the rewriter holds past their turn. One whose dictionary was read from the file is not: it is written once for
/// each place it stands, as any direct value is — once, where the file alone places it, the one object that holds it
/// written once —, and can hold nothing of the caller's, hence not itself.
/// </para>
/// <para>
/// With object streams, every object but a stream goes into one, but for a signature dictionary, whose <c>/Contents</c> must
/// stay at a byte position a <c>/ByteRange</c> can exclude (M03, *Cross-reference output*). The streams' <c>/Length</c> are
/// written direct, so that none lies in an object stream (M03, *Traps*), and an encryption dictionary is never written: an
/// encrypted document is refused.
/// </para>
/// </remarks>
internal sealed class DocumentRewriter : IPdfReferenceMap, IDisposable
{
    /// <summary>The bytes of a stream's data copied at a time: 1 MB.</summary>
    internal const int CopyBufferLength = 1024 * 1024;

    private static readonly PdfName Linearized = PdfName.Get("Linearized");
    private static readonly PdfName Sig = PdfName.Get("Sig");
    private static readonly PdfName DocTimeStamp = PdfName.Get("DocTimeStamp");
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PdfWriter _writer;
    private readonly PdfDiagnostics _diagnostics;

    /// <summary>Whether the objects but streams and signature dictionaries go into object streams.</summary>
    private readonly bool _objectStreams;

    /// <summary>The caller's edits (ADR 59), which the rewrite applies, or null when there are none.</summary>
    private readonly PdfChangeSet? _changes;

    /// <summary>The pages the change set attaches again, written from the file as their turn comes (#849); null for none.</summary>
    private readonly PageReattachment? _reattachment;

    /// <summary>
    /// The direct streams the object being written holds, reserved as the serializer met them: written right after it, with
    /// those they hold, then let go.
    /// </summary>
    private readonly List<Pending> _held = [];

    /// <summary>The identifier written for each identifier the file names, reserved when it was first met.</summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _numbers = [];

    /// <summary>The objects to write, in the order of their numbers in the file written.</summary>
    private readonly List<Pending> _pending = [];

    /// <summary>The identifiers found to name nothing, which no later reference reads again: the index is settled.</summary>
    private readonly HashSet<PdfObjectId> _nothing = [];

    /// <summary>
    /// The identifier written for each stream of the caller's met as a direct value, by identity: the same instance met again
    /// — a value of the caller's that holds itself, or shares a stream — is the same object.
    /// </summary>
    private readonly Dictionary<PdfStream, PdfObjectId> _streams = new(ReferenceEqualityComparer.Instance);

    /// <summary>The numbers of the objects that held a stream's <c>/Length</c>, which the rewrite writes direct.</summary>
    private readonly HashSet<int> _lengths = new(SeededComparer.Instance);

    /// <summary>The reads the walks' guard had cut when the save began (<see cref="PdfFileReader.WalkCuts"/>).</summary>
    private readonly int _cuts;

    /// <summary>What the save writes in place of the document's metadata.</summary>
    private readonly MetadataPlan _metadata;

    /// <summary>
    /// The reference the catalog is written with as its <c>/Metadata</c> when the plan adds a packet, known by its identity:
    /// mapped as the serializer meets it, as a reference read from the file is, so that the packet's number and place are
    /// those a save of the file written gives it again.
    /// </summary>
    private readonly PdfReference _packetReference = new(new PdfObjectId(1, 0));

    /// <summary>The identifier the added packet was given, once the serializer met <see cref="_packetReference"/>.</summary>
    private PdfObjectId _packetId;

    /// <summary>
    /// The objects whose value is null that references to nothing become where they cannot be left out
    /// (<see cref="MapNothing"/>), by the identifier they name: one for each, as the file held one missing object for each,
    /// reserved where the first reference to it is met.
    /// </summary>
    private readonly Dictionary<PdfObjectId, PdfObjectId> _nulls = [];

    /// <summary>The number of the object the trailer's <c>/Info</c> named when the plan replaces it, not counted dropped; -1 for none.</summary>
    private int _droppedInfo = -1;

    /// <summary>Whether the writer is deferred, its bytes given to the stream through <c>WriteAsync</c> between objects.</summary>
    private readonly bool _async;

    /// <summary>The token given to the stream's asynchronous writes.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The page tree written fresh after the pages were edited, or null where the document's is written as it is.</summary>
    private readonly BalancedPageTree? _tree;

    /// <summary>The pages <see cref="_tree"/> holds, by the number written: their index in the document.</summary>
    private readonly Dictionary<PdfObjectId, int> _treePages = [];

    /// <summary>The nodes of the document's tree that <see cref="_tree"/> replaces: a reference to one names nothing.</summary>
    private readonly HashSet<PdfObjectId> _replacedNodes = [];

    /// <summary>What adds to the pages written what the change set says of them, or null where it says nothing.</summary>
    private readonly PageEditWriter? _pageEdits;

    private int _dangling;
    private PdfObjectId _firstDangling;

    /// <summary>The objects written so far: the units of <see cref="PdfProgressStage.Writing"/>.</summary>
    private long _written;

    private DocumentRewriter(PdfDocument document, PdfWriter writer, PdfDiagnostics diagnostics, int cuts, MetadataPlan metadata, bool objectStreams, int version, bool async, CancellationToken cancellationToken)
    {
        _metadata = metadata;
        _objectStreams = objectStreams;
        _async = async;
        _cancellationToken = cancellationToken;
        _document = document;
        _reader = document.Reader;
        _writer = writer;
        _diagnostics = diagnostics;
        _changes = document.Changes;
        _reattachment = _changes?.Reattachment;
        _cuts = cuts;

        // The root's /Kids, written with a reference to each page attached after its own kids.
        if (_reattachment is { } reattachment)
        {
            writer.ContinueArray(reattachment.Kids, reattachment.Attached);
        }

        _tree = PlanTree();
        _pageEdits = PageEditWriter.For(document, writer, this, objectStreams, version, diagnostics);
        ThrowIfCut(_reader, cuts);
    }

    /// <summary>Gives the report of the save: what the edits reported, then what adding to the pages did.</summary>
    private PdfOperationReport Report => _pageEdits?.Report(_document.PendingReport) ?? _document.PendingReport;

    /// <summary>
    /// Reserves a fresh balanced tree (M06, *Catalog structures*) when a page was moved, removed or added through the document's
    /// pages, mapping each page to its number in it, the root node to its root, and every other node to nothing; null,
    /// and the tree written as it is, when nothing moved, when the repair attaches pages again, or when the tree is not one
    /// a fresh one can stand for page for page: cut, or irregular — naming a kid that is no page, or one page twice.
    /// </summary>
    private BalancedPageTree? PlanTree()
    {
        if (_changes is not { PagesMoved: true } || _reattachment is not null || _document.Catalog?.GetRaw(PdfName.Pages) is not PdfReference root)
        {
            return null;
        }

        var list = _document.Pages.Listed();

        // A regular tree lists each kid once, as a page of its own number: one a fresh tree stands for page for page.
        if (list.Count == 0 || list.Cut || !list.Regular)
        {
            return null;
        }

        var tree = BalancedPageTree.Reserve(_writer, list.Count);

        for (var i = 0; i < list.NodeCount; i++)
        {
            _ = _replacedNodes.Add(list.NodeAt(i).Id);
        }

        _ = _replacedNodes.Remove(root.Id);
        _numbers.Add(root.Id, tree.Root);

        for (var i = 0; i < list.Count; i++)
        {
            var target = tree.Page(i);
            _numbers.Add(list[i].Id, target);
            _treePages.Add(target, i);
            _pending.Add(new Pending(target, list[i].Id));
        }

        return tree;
    }

    /// <summary>
    /// Writes <paramref name="document"/> anew into <paramref name="output"/>, under <paramref name="monitor"/> — or, for
    /// <see cref="PdfSaveMode.Incremental"/>, as an update of the file it was read from (<see cref="UpdateWriter"/>), within the
    /// same operation.
    /// </summary>
    /// <remarks>
    /// One traversal serves both ways of saving. Synchronous, the writer gives the stream its bytes a full buffer at a time
    /// through its <c>Write</c>, and the task returned is complete. Asynchronous, the writer is deferred: it gives the stream
    /// nothing of its own, and the traversal gives it what the buffer holds through its <c>WriteAsync</c> between objects
    /// and between the pieces of a stream's data, one object's serialization staying synchronous (ADR 61). The save is one
    /// operation of the reader's: its token is checked, and its progress reported, before each object written and each
    /// piece of a stream's data past the first, and through the rebuild the settling of the index may run first.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="options"/> ask for object streams with a classic table or with an incremental update, or for a section
    /// of another kind than an incremental update writes.
    /// </exception>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// A full rewrite of a signed document, or an update whose change set breaks a signature's permission
    /// (<see cref="SignatureGuard"/>), and <see cref="PdfSaveOptions.Signatures"/> does not allow it.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// The document has no catalog, or an object holds a value no file holds; or as <see cref="UpdateWriter.Update"/> says.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The save decoded again the object streams the reader let go past <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>.
    /// </exception>
    /// <exception cref="IOException">The source ended before a stream's data: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another save or a validation runs on the document, or it is reading an object or rebuilding its index — refused at the call.
    /// </exception>
    public static ValueTask<PdfSaveResult> Rewrite(
        PdfDocument document, Stream output, PdfSaveOptions options, OperationMonitor monitor, bool async, CancellationToken cancellationToken)
    {
        // A save begun from inside another operation, or while one is pending, is refused at the call, before the write guard
        // reads anything.
        document.ThrowIfBusy(PdfDocument.SaveOperation);
        SignatureGuard.Run? guard = null;

        if (options.Mode == PdfSaveMode.Incremental)
        {
            // The write guard: the signatures and the history they close revisions in are read before the save starts, under
            // the save's token and reporter, as operations of their own, which a save would refuse inside it; the classification
            // runs inside the save once the revision is built, where no reporter can edit the document. What it throws, as what the save throws, an
            // asynchronous save delivers in its task.
            try
            {
                CrossReferencePlan.Check(options);
                guard = SignatureGuard.Before(document, options, ref monitor) is { } baseline ? new SignatureGuard.Run(baseline, JudgeOnly: false) : null;
            }
            catch (OperationCanceledException canceled) when (async && canceled.CancellationToken.IsCancellationRequested)
            {
                // Canceled, as a cancellation anywhere later in the save ends the task, where the token it names was canceled.
                return ValueTask.FromCanceled<PdfSaveResult>(canceled.CancellationToken);
            }
            catch (Exception exception) when (async)
            {
                return ValueTask.FromException<PdfSaveResult>(exception);
            }
        }

        // Started before the task exists, so that a save begun from inside another operation is refused at the call; the task
        // ends it, however it ends.
        document.BeginOperation(PdfDocument.SaveOperation);

        // Asynchronous, the save hands the caller its pending task only while a write waits: the document is not read then.
        return RewriteStarted(document, async ? new SaveOutputStream(output, document) : output, options, guard, monitor, async, cancellationToken);
    }

    /// <summary>
    /// Gives the signatures whose permissions an incremental update of <paramref name="document"/>'s change set under
    /// <paramref name="options"/> would break: the update's revision built and judged as a save builds and judges it, no output
    /// written (<see cref="PdfDocument.WouldBreakSignatures"/>).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="options">The save's options, its mode taken as incremental; null for the defaults.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    /// <exception cref="InvalidOperationException">Another operation runs on the document, or it is reading an object or rebuilding its index.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> ask for object streams, or for a section of another kind than an incremental update writes.</exception>
    /// <exception cref="PdfWriteException">As <see cref="UpdateWriter.Update"/> says: the update could not be written.</exception>
    /// <exception cref="IOException">
    /// The source ended before a stream's data: the file changed since it was read; or the revision's temporary file could not
    /// be made, written or read back.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException"><see cref="PdfSaveOptions.TemporaryDirectory"/> refuses the revision's temporary file.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static IReadOnlyList<PdfSignatureChanges> JudgeUpdate(PdfDocument document, PdfSaveOptions? options, ref OperationMonitor monitor)
    {
        document.ThrowIfBusy(PdfDocument.SaveOperation);
        var update = (options ?? PdfSaveOptions.Default) with { Mode = PdfSaveMode.Incremental };
        CrossReferencePlan.Check(update);

        // Nothing to judge — a copy of the file, an encrypted document, no signature the classification can judge — is nothing
        // broken.
        if (SignatureGuard.Before(document, update, ref monitor) is not { } baseline)
        {
            return [];
        }

        var guard = new SignatureGuard.Run(baseline, JudgeOnly: true);
        document.BeginOperation(PdfDocument.SaveOperation);
        var task = RewriteStarted(document, Stream.Null, update, guard, monitor, async: false, default);
        Debug.Assert(task.IsCompleted, "A synchronous update completes before it returns.");
        _ = task.GetAwaiter().GetResult();
        return guard.Broken;
    }

    /// <summary>Writes the document, its save started, as <see cref="Rewrite"/> says, and ends the save.</summary>
    private static async ValueTask<PdfSaveResult> RewriteStarted(
        PdfDocument document, Stream output, PdfSaveOptions options, SignatureGuard.Run? guard, OperationMonitor monitor, bool async, CancellationToken cancellationToken)
    {
        // The save's own reads, wherever its frames resume; the monitor is this save's alone.
        document.EnterSave(monitor);

        try
        {
            CrossReferencePlan.Check(options);

            if (document.IsEncrypted)
            {
                throw new PdfEncryptedException("The document is encrypted: saving it needs the file key to write its strings and streams back, which the library cannot use yet.");
            }

            // The save is one operation under the caller's token and reporter, the rebuild that settles the index included; what
            // the caller reads after checks and reports nothing (ADR 61).
            var reader = document.Reader;
            reader.BeginOperation(monitor);

            try
            {
                reader.Monitor.Check();

                // The index is settled first, as a validation settles it: no read the rewrite makes rebuilds it midway, and two
                // saves of one document, whatever was read between them, see the same index.
                reader.SettleIndex();
                return options.Mode == PdfSaveMode.Incremental
                    ? await UpdateWriter.Update(document, output, options, guard, async, cancellationToken).ConfigureAwait(false)
                    : await RewriteSettled(document, output, options, async, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                reader.EndOperation();
            }
        }
        finally
        {
            document.EndOperation();
        }
    }

    /// <summary>
    /// Reports <see cref="PdfDiagnosticCode.WritePagesLost"/> where <paramref name="catalog"/>'s <c>/Pages</c> names no page
    /// tree: the file written has none, a save writing what the reader reads (#869).
    /// </summary>
    internal static void ReportPagesLost(PdfDictionary? catalog, PdfDiagnostics diagnostics)
    {
        if (catalog is not null && catalog.GetDictionary(PdfName.Pages) is null)
        {
            diagnostics.Add(
                PdfDiagnosticSeverity.Warning,
                PdfDiagnosticCode.WritePagesLost,
                "The catalog's /Pages names no page tree, so the file written has no page: a repair in PdfRepairMode.Rebuild (IPdfRepairer) gathers the pages the file holds under a new root.");
        }
    }

    /// <summary>Writes a document whose index is settled, as <see cref="Rewrite"/> says.</summary>
    private static async ValueTask<PdfSaveResult> RewriteSettled(PdfDocument document, Stream output, PdfSaveOptions options, bool async, CancellationToken cancellationToken)
    {
        var reader = document.Reader;

        // The save is one of the library's walks: the object streams it decodes again once the reader let them go are bounded
        // by MaxObjectStreamDecodePasses, past which an object reads as null — which the file written cannot hold in its
        // place, so the save is refused.
        reader.BeginWalk("save");

        try
        {
            var cuts = reader.WalkCuts;

            var catalog = document.Catalog;
            ThrowIfCut(reader, cuts);

            if (catalog is null)
            {
                throw new PdfWriteException("The document has no catalog — its trailer's /Root names none, an object it does not hold, or one that is no dictionary —: a file written without one is no PDF a reader opens.");
            }

            var diagnostics = new PdfDiagnostics();
            ReportPagesLost(catalog, diagnostics);
            ThrowIfCut(reader, cuts);
            var signatures = FindSignatures(document);
            ThrowIfCut(reader, cuts);

            if (document.Changes is { IsEmpty: false })
            {
                SignedDocumentRules.Refuse(signatures, options);
            }

            if (signatures.Count > 0 && options.Signatures != PdfSignaturePolicy.AllowInvalidatingSignatures)
            {
                throw new PdfSignatureInvalidationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The document holds {(signatures.Count == 1 ? $"a signature, {signatures[0].Describe()}," : $"{signatures.Count} signatures, the first {signatures[0].Describe()},")} which a full rewrite invalidates by rewriting the bytes {(signatures.Count == 1 ? "it covers" : "they cover")}: save it with PdfSaveMode.Incremental, which keeps them{(signatures.Exists(static signature => signature.IsDocMdp) ? " where the certification allows the change" : string.Empty)}, or set PdfSignaturePolicy.AllowInvalidatingSignatures to rewrite it all the same."));
            }

            foreach (var signature in signatures)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.ConformanceLoss,
                    PdfDiagnosticCode.WriteSignatureInvalidated,
                    $"The full rewrite invalidated {signature.Describe()}, as PdfSignaturePolicy.AllowInvalidatingSignatures allowed.");
            }

            var plan = CrossReferencePlan.For(document, catalog, options, diagnostics);
            ThrowIfCut(reader, cuts);

            // The version is worked out before the header, the first bytes written: the rows read only what the save knows
            // before it writes an object, a cross-reference stream or object streams among them.
            var resolved = PdfVersionRequirements.Resolve(document, options.Version, crossReferenceStreams: plan.NeedsPdf15, diagnostics);
            var version = PdfVersionRequirements.Format(resolved);
            ThrowIfCut(reader, cuts);

            // What the save writes of the metadata depends on the version (ADR 40), and is worked out before the first object:
            // a packet that changes is written in place of the file's, or added to the catalog.
            var metadata = MetadataPlanner.Plan(document, resolved, diagnostics);
            ThrowIfCut(reader, cuts);

            // The writer refuses what nests past the bound the reader read under, but for the trailer it builds itself, whose
            // /ID array needs a depth of 2 whatever bound the caller set.
            using var writer = new PdfWriter(
                output,
                version,
                Math.Max(2, reader.Guard.Bound(PdfLimit.NestingDepth)),
                deferred: async,
                crossReferenceStream: plan.Stream,
                objectStreams: plan.ObjectStreams);
            using var rewriter = new DocumentRewriter(document, writer, diagnostics, cuts, metadata, plan.ObjectStreams, resolved, async, cancellationToken);
            await rewriter.Write(version, options.DocumentId).ConfigureAwait(false);
            return new PdfSaveResult(writer.Position, version, PdfSaveMode.FullRewrite, writer.Count, diagnostics, plan) { Report = SignedDocumentRules.AfterRewrite(rewriter.Report, document, signatures) };
        }
        finally
        {
            reader.EndWalk();
        }
    }

    /// <summary>
    /// Refuses the save once the walks' guard cut a read since it began: what it read as null in place of an object of the
    /// file — and what was read through it — is not what the file holds.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The guard cut a read.</exception>
    internal static void ThrowIfCut(PdfFileReader reader, int cuts)
    {
        if (reader.WalkCuts == cuts)
        {
            return;
        }

        var passes = reader.Guard.Bound(PdfLimit.ObjectStreamDecodes);
        var weighed = passes == 1
            ? "what its first decodings of them weighed"
            : string.Create(CultureInfo.InvariantCulture, $"{passes} times what its first decodings of them weighed");
        throw reader.Guard.Refusal(
            PdfLimit.ObjectStreamDecodes,
            $"The save decoded again the object streams the reader let go as much as {weighed}: the objects a stream it did not decode again holds read as null, which the file written cannot hold in their place.");
    }

    /// <summary>
    /// The signatures of the file, whatever the change set holds: a full rewrite invalidates what signs the file's bytes,
    /// whether an edit took its field out of the form or not, and a value of the caller's signs nothing yet.
    /// </summary>
    internal static List<FoundSignature> FindSignatures(PdfDocument document)
    {
        document.BeginFileRead();

        try
        {
            return SignatureFinder.FindSigned(document.Catalog);
        }
        finally
        {
            document.EndFileRead();
        }
    }

    /// <summary>Closes the fonts the pages were added to with.</summary>
    public void Dispose() => _pageEdits?.Dispose();

    /// <inheritdoc/>
    public bool TryMap(PdfReference reference, out PdfObjectId mapped)
    {
        var id = reference.Id;

        if (ReferenceEquals(reference.Source, PdfObjectCopier.Written.Instance))
        {
            // A reference the save built to an object it writes itself: a node of the fresh tree.
            mapped = id;
            return true;
        }

        if (ReferenceEquals(reference, _packetReference))
        {
            if (_packetId == default)
            {
                _packetId = _writer.Reserve();
                _pending.Add(new Pending(_packetId, default, _metadata.Packet));
            }

            mapped = _packetId;
            return true;
        }

        if (reference.Source is null)
        {
            // A reference with no source reads as null, through the document as anywhere: it names nothing.
            NoteDangling(id);
            mapped = default;
            return false;
        }

        if (!ReferenceEquals(reference.Source, _document.ObjectSource))
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The reference {id.Number} {id.Generation} R resolves through another source than the document saved — another document's, or one of the caller's —: the object it reads is not this document's, and writing the number would name another one."));
        }

        return TryMap(id, out mapped);
    }

    /// <inheritdoc/>
    public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
    {
        if (_numbers.TryGetValue(id, out mapped))
        {
            return true;
        }

        if (_replacedNodes.Contains(id))
        {
            // A node of the tree written fresh: the file written has no counterpart to it.
            return false;
        }

        if (_nothing.Contains(id))
        {
            NoteDangling(id);
            return false;
        }

        // The object is read before its presence is asked: whether the reader can produce it, and under which generation,
        // is known only once it was read, and asking first would let what was read before the save decide (invariant 6).
        _ = Read(id);

        if (!IsDefined(id))
        {
            _ = _nothing.Add(id);
            NoteDangling(id);
            mapped = default;
            return false;
        }

        mapped = _writer.Reserve();
        _numbers.Add(id, mapped);
        _pending.Add(new Pending(mapped, id));
        return true;
    }

    /// <inheritdoc/>
    public PdfObjectId MapNothing(PdfObjectId id)
    {
        if (!_nulls.TryGetValue(id, out var mapped))
        {
            mapped = _writer.Reserve();
            _nulls.Add(id, mapped);
            _pending.Add(new Pending(mapped, default, PdfNull.Instance));
        }

        return mapped;
    }

    /// <inheritdoc/>
    public PdfObjectId MapStream(PdfStream stream)
    {
        if (_streams.TryGetValue(stream, out var mapped))
        {
            return mapped;
        }

        mapped = _writer.Reserve();

        // A stream whose dictionary was read from the file is not kept past its turn: a file of many would be held whole
        // until the save ends.
        if (!stream.Dictionary.IsReadOnly)
        {
            _streams.Add(stream, mapped);
        }

        _held.Add(new Pending(mapped, default, stream));
        return mapped;
    }

    private async ValueTask Write(string version, PdfDocumentId? documentId)
    {
        var trailer = _document.Trailer;
        var written = new PdfDictionary(2);
        var rootId = default(PdfObjectId);

        // The trailer's entries, /Root then /Info: a reference given its number, a direct dictionary or stream — which only an
        // invalid file writes there — an object of its own; any other value, which names no catalog or information
        // dictionary, is not written.
        foreach (var key in (ReadOnlySpan<PdfName>)[PdfName.Root, PdfName.Info])
        {
            if (key == PdfName.Info && _metadata.InfoReplaced)
            {
                WriteInfo(trailer, written);
                continue;
            }

            switch (trailer.GetRaw(key))
            {
                case PdfReference reference when TryMap(reference, out var mapped):
                    written.Set(key, new PdfReference(mapped));
                    rootId = key == PdfName.Root ? mapped : rootId;
                    break;
                case PdfObject direct when direct is PdfDictionary or PdfStream:
                    var own = _writer.Reserve();
                    _pending.Add(new Pending(own, default, direct));
                    written.Set(key, new PdfReference(own));
                    rootId = key == PdfName.Root ? own : rootId;
                    break;
            }
        }

        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferLength);

        try
        {
            await WritePending(rootId, version, buffer).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        ReportDropped();

        var first = documentId is not null ? documentId.Permanent : FirstIdentifier(trailer);
        var second = documentId is not null ? documentId.Changing : default;

        // What the rewrite read besides the objects — a stream's dictionary entries, the trailer's /ID — is read under the guard
        // too.
        ThrowIfCut(_reader, _cuts);

        if (_async)
        {
            await _writer.FinishAsync(written, first, second, _cancellationToken).ConfigureAwait(false);
        }
        else
        {
            _writer.Finish(written, first.Span, second.Span);
        }
    }

    /// <summary>
    /// Writes the trailer's <c>/Info</c> as the metadata plan has it: none, or its dictionary as an object of its own. The
    /// object the trailer named is written only where something else refers to it, as it was — a damaged file can name a page
    /// as its /Info —; otherwise it is not counted dropped: its entries went where the save's reports say.
    /// </summary>
    private void WriteInfo(PdfDictionary trailer, PdfDictionary written)
    {
        _droppedInfo = trailer.GetRaw(PdfName.Info) is PdfReference dropped ? dropped.Id.Number : -1;

        if (_metadata.Info is { } info)
        {
            var own = _writer.Reserve();
            _pending.Add(new Pending(own, default, info));
            written.Set(PdfName.Info, new PdfReference(own));
        }
    }

    /// <summary>
    /// Writes the objects reserved, in the order of their numbers, those met on the way included — but for the direct streams
    /// an object holds, written right after it —, each a unit of <see cref="PdfProgressStage.Writing"/>, whose total is not
    /// known until the last is written.
    /// </summary>
    private async ValueTask WritePending(PdfObjectId rootId, string version, byte[] buffer)
    {
        _reader.Monitor.Start(PdfProgressStage.Writing, -1);

        PdfObjectId? late = null;
        var pages = true;

        for (var i = 0; i < _pending.Count || late is not null; i++)
        {
            if (i == _pending.Count)
            {
                // The pages are written: the metadata, which what they drew may have changed, then what it alone refers to.
                _pending.Add(new Pending(late!.Value, _pageEdits!.Late!.Value));
                (late, pages) = (null, false);
            }

            var (id, source, direct) = _pending[i];

            if (pages && _pageEdits?.IsLate(source.Number) == true)
            {
                late = id;
                continue;
            }

            await WriteOne(id, source, direct, rootId, version, buffer).ConfigureAwait(false);
            await Flush().ConfigureAwait(false);

            if (direct is not null)
            {
                // A direct value is held only until its turn.
                _pending[i] = new Pending(id, source);
            }

            // The direct streams the object held, and those they hold, are written now, whatever was reserved before them.
            for (var k = 0; k < _held.Count; k++)
            {
                var (streamId, _, stream) = _held[k];
                await WriteOne(streamId, default, stream, rootId, version, buffer).ConfigureAwait(false);
                await Flush().ConfigureAwait(false);
            }

            _held.Clear();
        }

        if (_pageEdits is not null)
        {
            _pageEdits.Finish();
            await Flush().ConfigureAwait(false);
        }

        if (_tree is { } tree)
        {
            // The nodes of the fresh tree, each a unit of the writing too.
            foreach (var _ in tree.Nodes(_writer, _objectStreams))
            {
                _reader.Monitor.Advance(_written++);
                await Flush().ConfigureAwait(false);
            }
        }

        _reader.Monitor.End(_written);
    }

    /// <summary>Writes object <paramref name="id"/>: <paramref name="direct"/>, or else what <paramref name="source"/> names.</summary>
    /// <remarks>
    /// The token is checked first, and the progress reported; the caller gives the stream the bytes the buffer holds once it
    /// is full (<see cref="Flush"/>). Not an asynchronous method itself: only a stream's copy awaits anything, and a frame
    /// that is on the stack when a write the stream completes later suspends the save costs a continuation each time (#632).
    /// </remarks>
    private ValueTask WriteOne(PdfObjectId id, PdfObjectId source, PdfObject? direct, PdfObjectId rootId, string version, byte[] buffer)
    {
        _reader.Monitor.Advance(_written++);
        var value = direct ?? Substitute(source) ?? Read(source);

        // A page the change set attaches again, written from the file under its new parent; an array of content streams it
        // names, without its references to nothing.
        if (direct is null && _reattachment is { } reattachment && reattachment.Rewrites(source.Number) && !_changes!.TryGet(source.Number, out _))
        {
            value = reattachment.Written(source.Number, value);
        }
        else if (direct is null && _changes?.ContentsLeftOut is { } leftOut && leftOut.Holds(source.Number) && !_changes.TryGet(source.Number, out _))
        {
            // A page of the tree, or an array of content streams one names, written without its references to nothing (#859).
            value = leftOut.Written(value);
        }

        if (direct is null && _treePages.TryGetValue(id, out var index) && value is PdfDictionary page)
        {
            // A page of the fresh tree, under its node, with what it inherited from the nodes it leaves made its own.
            var values = _document.Pages[(PdfPageIndex)index].Values;
            value = PdfObjectCopier.Flattened(page, values, PdfObjectCopier.Own(_tree!.ParentOf(index)), copy: false);
        }

        if (direct is null && _pageEdits is { } edits)
        {
            // After every other rewriting of the page: what is added to it goes around the page as it is written.
            value = edits.Written(source.Number, value);
            ThrowIfCut(_reader, _cuts);
        }

        if (value is PdfNull && direct is null && !IsDefined(source))
        {
            // An object read as defined when its reference was mapped, which the reader cannot produce again — the
            // file changed under the document —: its number is written already, and the object is written null.
            NoteDangling(source);
        }

        switch (value)
        {
            case PdfStream stream:
                return WriteStream(id, stream, buffer);
            case PdfDictionary catalog when id == rootId:
                WriteCatalog(id, catalog, version);
                return ValueTask.CompletedTask;
            default:
                _writer.WriteObject(id, value, this, _objectStreams && !IsSignature(value));
                return ValueTask.CompletedTask;
        }
    }

    /// <summary>Gives the stream the bytes the buffer holds once it is full, asynchronously when the save is.</summary>
    private ValueTask Flush() => _async ? _writer.FlushAsync(_cancellationToken) : ValueTask.CompletedTask;

    /// <summary>
    /// What the metadata plan writes in place of object <paramref name="source"/>: its packet; null for an object written as
    /// the document holds it.
    /// </summary>
    private PdfStream? Substitute(PdfObjectId source)
    {
        return _metadata.Packet is { } packet && _metadata.PacketTarget != default && source == _metadata.PacketTarget ? packet : null;
    }

    /// <summary>
    /// Writes the catalog: a <c>/Version</c> other than the header's removed, and the metadata plan's packet as its
    /// <c>/Metadata</c> where it names no stream to write it in place of, an object of its own.
    /// </summary>
    private void WriteCatalog(PdfObjectId id, PdfDictionary catalog, string version)
    {
        var dropVersion = CatalogVersionToDrop(catalog, version);

        if (_metadata.Packet is not null && _metadata.PacketTarget == default)
        {
            var written = new PdfDictionary(catalog.Count + 1);

            foreach (var (key, value) in catalog)
            {
                if (key != PdfName.Metadata && !(dropVersion && key == PdfName.Version))
                {
                    written.Set(key, value);
                }
            }

            written.Set(PdfName.Metadata, _packetReference);
            _writer.WriteObject(id, written, this, _objectStreams);
        }
        else if (dropVersion)
        {
            _writer.WriteDictionary(id, catalog, [PdfWriter.Without(PdfName.Version)], this, _objectStreams);
        }
        else
        {
            _writer.WriteObject(id, catalog, this, _objectStreams);
        }
    }

    /// <summary>Writes a stream, as <see cref="StreamCopy.Write"/> says, noting the object that held its <c>/Length</c>.</summary>
    private ValueTask WriteStream(PdfObjectId id, PdfStream stream, byte[] buffer)
    {
        if (stream.Dictionary.GetRaw(PdfName.Length) is PdfReference indirect)
        {
            _ = _lengths.Add(indirect.Id.Number);
        }

        return StreamCopy.Write(_writer, _reader, id, stream, buffer, this, _async, _cancellationToken);
    }

    /// <summary>
    /// Whether <paramref name="value"/> is a signature dictionary — typed <c>/Sig</c> or <c>/DocTimeStamp</c>, or giving a
    /// <c>/ByteRange</c> —, which stays out of an object stream so that its <c>/Contents</c> keeps a byte position.
    /// </summary>
    private static bool IsSignature(PdfObject value) =>
        value is PdfDictionary dictionary
        && (dictionary.ContainsKey(ByteRange) || dictionary.GetRaw(PdfName.Type) is PdfName type && (type == Sig || type == DocTimeStamp));

    /// <summary>
    /// Whether the catalog's <c>/Version</c> names a version other than the header written, which is removed: a lower one
    /// (#240), or a later one ISO 32000 does not define, which the save read as the version it wrote.
    /// </summary>
    private bool CatalogVersionToDrop(PdfDictionary catalog, string version)
    {
        if (catalog.GetName(PdfName.Version) is not { } declared || !PdfVersionRequirements.TryParse(declared.Value, out var catalogVersion)
            || !PdfVersionRequirements.TryParse(version, out var header) || catalogVersion == header)
        {
            return false;
        }

        _diagnostics.Add(
            PdfDiagnosticSeverity.Information,
            PdfDiagnosticCode.WriteCatalogVersionDropped,
            catalogVersion < header
                ? $"The catalog's /Version {declared.Value} is lower than the {version} the header names, which a reader takes: it was removed."
                : $"The catalog's /Version {declared.Value} names a version ISO 32000 does not define, which the save read as the {version} the header names: it was removed.");
        return true;
    }

    /// <summary>
    /// The input's permanent identifier, the first element of its <c>/ID</c>, or nothing — an empty element too, which counts
    /// as none, as <see cref="PdfDocumentId"/> refuses one.
    /// </summary>
    internal static ReadOnlyMemory<byte> FirstIdentifier(PdfDictionary trailer) =>
        trailer.Get(PdfName.ID) is PdfArray { Count: > 0 } id && id[0].Resolved() is PdfString { Bytes.Length: > 0 } first
            ? first.Bytes
            : default;

    /// <summary>
    /// Reads object <paramref name="id"/> as the change set records it — a page it attaches again as the file holds it, the
    /// root without them (<see cref="PdfDocument.GetRecorded"/>) —, refusing the save if the walks' guard cut a read on the way.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">The guard cut a read.</exception>
    private PdfObject Read(PdfObjectId id)
    {
        var value = _document.GetRecorded(id);
        ThrowIfCut(_reader, _cuts);
        return value;
    }

    /// <summary>
    /// Whether <paramref name="id"/> names an object the document holds: the change set's version where it holds the
    /// number — none once removed, or under another generation —, otherwise the file's, as the reader found it.
    /// </summary>
    private bool IsDefined(PdfObjectId id) =>
        _changes is not null && _changes.TryGet(id.Number, out var change)
            ? change.Kind != PdfChangeKind.Removed && change.Id.Generation == id.Generation
            : _reader.GetReferencePresence(id) == ObjectPresence.Defined;

    private void NoteDangling(PdfObjectId id)
    {
        if (_dangling++ == 0)
        {
            _firstDangling = id;
        }
    }

    private void ReportDropped()
    {
        if (_dangling > 0)
        {
            _diagnostics.Warn(
                PdfDiagnosticCode.WriteDanglingReference,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_dangling} {(_dangling == 1 ? "reference names" : "references name")} an object the document does not hold, or one the reader could not produce — the first {_firstDangling.Number} {_firstDangling.Generation} R —, left out of the dictionaries that held them and written elsewhere as a reference to an object whose value is null, one for each object named."));
        }

        var (dropped, linearization) = CountDropped();

        if (dropped > 0)
        {
            _diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.WriteUnreferencedDropped,
                string.Create(CultureInfo.InvariantCulture, $"{dropped} {(dropped == 1 ? "object" : "objects")}, which nothing written refers to, {(dropped == 1 ? "was" : "were")} left out."));
        }

        if (linearization >= 0)
        {
            _diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.WriteLinearizationDropped,
                string.Create(CultureInfo.InvariantCulture, $"The file was linearized, its linearization dictionary object {linearization}: the file written is not."));
        }
    }

    /// <summary>
    /// Counts the objects the document holds that were not written — those the index holds in use, but for the object
    /// streams and cross-reference streams, whose objects a rewrite writes on their own, the objects that held a stream's
    /// <c>/Length</c>, which it writes direct, and those the caller removed; and those the change set holds —, and finds the
    /// linearization dictionary, the first object of a linearized file, or -1.
    /// </summary>
    private (int Dropped, int Linearization) CountDropped()
    {
        var structural = new HashSet<int>(SeededComparer.Instance);
        var streamSections = new HashSet<long>(SeededComparer.Instance);

        foreach (var section in _reader.Structure.Sections)
        {
            if (section.Kind == XRefSectionKind.Stream)
            {
                _ = streamSections.Add(_reader.PositionOf(section.Offset));
            }
        }

        foreach (var position in _reader.ScannedCrossReferenceStreams)
        {
            _ = streamSections.Add(position);
        }

        var written = new HashSet<int>(SeededComparer.Instance);

        foreach (var (id, _) in _numbers)
        {
            _ = written.Add(id.Number);
        }

        // The nodes a fresh tree replaced were written in its nodes.
        foreach (var id in _replacedNodes)
        {
            _ = written.Add(id.Number);
        }

        var dropped = 0;
        var first = -1;
        var firstPosition = long.MaxValue;

        foreach (var (number, entry) in _reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed)
            {
                _ = structural.Add(entry.ObjectStreamNumber);
            }
            else if (entry.Kind == XRefEntryKind.Regular)
            {
                var position = _reader.PositionOf(entry);

                if (streamSections.Contains(position))
                {
                    _ = structural.Add(number);
                }

                if (position < firstPosition)
                {
                    firstPosition = position;
                    first = number;
                }
            }
        }

        foreach (var (number, entry) in _reader.Index)
        {
            if (entry.Kind != XRefEntryKind.Free && number > 0 && !written.Contains(number) && !structural.Contains(number) && !_lengths.Contains(number)
                && _changes?.TryGet(number, out _) != true && number != _droppedInfo && !_metadata.Unwritten.Contains(number))
            {
                dropped++;
            }
        }

        if (_changes is not null)
        {
            foreach (var change in _changes.Changes())
            {
                if (change.Kind != PdfChangeKind.Removed && !written.Contains(change.Id.Number) && !_lengths.Contains(change.Id.Number) && change.Id.Number != _droppedInfo
                    && !_metadata.Unwritten.Contains(change.Id.Number))
                {
                    dropped++;
                }
            }
        }

        var linearization = -1;

        if (first > 0 && !written.Contains(first))
        {
            var value = _document.GetObject(first);
            ThrowIfCut(_reader, _cuts);
            linearization = value is PdfDictionary dictionary && dictionary.ContainsKey(Linearized) ? first : -1;
        }

        return (dropped, linearization);
    }

    /// <summary>An object to write: the identifier written, and the one the file names or the direct value to write.</summary>
    private readonly record struct Pending(PdfObjectId Id, PdfObjectId Source, PdfObject? Direct = null);
}
