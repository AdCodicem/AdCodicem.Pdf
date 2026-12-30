using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Appends a document's change set to the file it was read from (M03, *Incremental update*): the file's bytes copied as they
/// are, then a revision — each object changed or added under its own number and generation, each one removed as a free
/// entry, a cross-reference section of the kind the file's newest is, and a trailer whose <c>/Prev</c> names that section.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is renumbered: a reference the change set holds is written as it is, but for one that names nothing, which reads
/// null through the document and is written so, as a full rewrite writes it. A stream an object of the change set holds as a
/// direct value is written as an object of its own, under a number above every number the file names (#654), as is the
/// cross-reference stream. The revision is built whole in the writer's held buffer before a byte reaches the stream — so that
/// a value no file holds, or a cancellation, leaves the output untouched, and so that a region of it can be patched until
/// it is given (ADR 18) —, past <see cref="PdfSaveOptions.IncrementalMemoryLimit"/> in a temporary file (#932), then the
/// file's bytes are copied a piece of <see cref="DocumentRewriter.CopyBufferLength"/> bytes at a time, and the revision given
/// after them.
/// </para>
/// <para>
/// Offsets are written in the frame the file's own count in, from its header (#125): bytes before <c>%PDF</c> shift the
/// revision's as they shift the file's. <c>/Prev</c> names the newest section where the reader read it, which is not where
/// the file's <c>startxref</c> named it when that was a byte or a line off. A file the reader could not take its index from —
/// rebuilt, as a damaged file is — has no section to name: the revision's section then lists every object the index holds,
/// where the reader found it, and names no <c>/Prev</c>, so that the file written opens without the repair the input needed.
/// The streams whose <c>/Length</c> the reader corrected are written again with it, under the length their data has
/// (<see cref="CorrectLengths"/>): a viewer that found that length by repairing the file no longer repairs, and would read
/// each by the length the file declares (#1363).
/// </para>
/// <para>
/// A repair's index remedies write a section listing every object too (<see cref="PdfSaveOptions.RewriteIndex"/>), naming as
/// <c>/Prev</c> the newest revision a signature covers, if any (<see cref="PdfSaveOptions.RewriteIndexPrevious"/>), and then restating
/// none of the rows that revision's chain gives (<see cref="PdfSaveOptions.RewriteIndexBase"/>).
/// </para>
/// </remarks>
internal sealed class UpdateWriter : IPdfReferenceMap, IDisposable
{
    private static readonly PdfName Version = PdfName.Version;

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PdfWriter _writer;
    private readonly int _cuts;
    private readonly MetadataPlan _metadata;

    /// <summary>The object the plan's packet is written as — the stream it replaces, or a new one —; default for none.</summary>
    private PdfObjectId _packetId;

    /// <summary>Whether the metadata is written, once the pages are, only where what they drew breaks its claim: the file's own section lists it otherwise.</summary>
    private bool _isLateOptional;

    /// <summary>The object the plan's information dictionary is written as — the file's, or a new one —; default for none.</summary>
    private PdfObjectId _infoId;

    /// <summary>The information dictionary written as <see cref="_infoId"/>.</summary>
    private PdfDictionary? _info;

    /// <summary>
    /// The direct streams the object being written holds, reserved as the serializer met them: written right after it, with
    /// those they hold, then let go.
    /// </summary>
    private readonly List<(PdfObjectId Id, PdfStream Stream)> _held = [];

    /// <summary>
    /// The identifier written for each stream of the caller's met as a direct value, by identity: the same instance met again
    /// — a value of the caller's that holds itself, or shares a stream — is the same object.
    /// </summary>
    private readonly Dictionary<PdfStream, PdfObjectId> _streams = new(ReferenceEqualityComparer.Instance);

    /// <summary>The changes the update writes, ordered by object number.</summary>
    private readonly PdfChange[] _changed;

    /// <summary>What adds to the pages written what the change set says of them, or null where it says nothing.</summary>
    private readonly PageEditWriter? _pageEdits;

    /// <summary>
    /// The streams of a rebuilt index written again under the length the reader found (<see cref="CorrectLengths"/>): the
    /// generation of each, by its number, in the order of the numbers. Their values are read as each is written.
    /// </summary>
    private readonly SortedDictionary<int, int> _corrected = [];

    private int _dangling;
    private PdfObjectId _firstDangling;

    /// <summary>The objects written so far: the units of <see cref="PdfProgressStage.Writing"/>.</summary>
    private long _written;

    private UpdateWriter(PdfDocument document, PdfWriter writer, int cuts, MetadataPlan metadata, int version, PdfDiagnostics diagnostics)
    {
        _metadata = metadata;
        _document = document;
        _reader = document.Reader;
        _writer = writer;
        _cuts = cuts;
        _changed = document.WrittenChanges();

        // The root's /Kids, written with a reference to each page the change set attaches again after its own kids (#849).
        if (document.Changes?.Reattachment is { } reattachment)
        {
            writer.ContinueArray(reattachment.Kids, reattachment.Attached);
        }

        _pageEdits = PageEditWriter.For(document, writer, this, grouped: false, version, diagnostics);
        DocumentRewriter.ThrowIfCut(_reader, cuts);
    }

    /// <summary>Gives the report of the save: what the edits reported, then what adding to the pages did.</summary>
    private PdfOperationReport Report => _pageEdits?.Report(_document.PendingReport) ?? _document.PendingReport;

    /// <summary>Closes the fonts the pages were added to with.</summary>
    public void Dispose() => _pageEdits?.Dispose();

    /// <summary>
    /// Writes <paramref name="document"/>, whose index is settled, into <paramref name="output"/> as an incremental update of
    /// the file it was read from.
    /// </summary>
    /// <remarks>
    /// An empty change set writes the file as it is, byte for byte, unless <see cref="PdfSaveOptions.Version"/> asks a version
    /// later than the one the file declares. The version written is raised, when it must be, through the catalog's
    /// <c>/Version</c>, the header being part of the bytes copied: the catalog is then written in the revision with it, the
    /// change set's catalog where the caller changed it. The metadata is written as a full rewrite writes it
    /// (<see cref="MetadataPlanner"/>), its objects in the revision: the packet in place of the stream the catalog names, or as
    /// a new object the catalog is written again to name; the information dictionary as a new object — the one the change set
    /// holds for the trailer's <c>/Info</c> where it holds one, and did not remove, and that is not the catalog —, written
    /// empty where the plan leaves it with nothing or the caller removed it, so that a reader does not take the previous
    /// trailer's. A packet a damaged file's catalog, held by no object, cannot name is not added, reported
    /// (<see cref="PdfDiagnosticCode.WriteMetadataNotMoved"/>).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <see cref="PdfSaveOptions.CrossReference"/> names another kind of section than the one the update writes.
    /// </exception>
    /// <exception cref="PdfWriteException">
    /// The version must be raised, or a metadata packet added, and the document has no catalog object to carry it; an object
    /// of the change set holds a value no file holds; an object the index places before the file's header must be listed
    /// again; or the revision holds more bytes than an array can.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// The save decoded again the object streams the reader let go past <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>,
    /// the look for the file's signatures included.
    /// </exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The revision breaks a signature's permission (<paramref name="guard"/>) and
    /// <see cref="PdfSaveOptions.Signatures"/> does not allow it, or the document is signed and that policy refuses any change of it.
    /// </exception>
    /// <exception cref="IOException">The source ended before its length: the file changed since it was read.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    public static async ValueTask<PdfSaveResult> Update(PdfDocument document, Stream output, PdfSaveOptions options, SignatureGuard.Run? guard, bool async, CancellationToken cancellationToken)
    {
        var reader = document.Reader;

        // Where a revision may be written — a change to append, or a version the caller asks for —, the numbers the file names
        // are scanned first, in a walk of their own, as AddObject scans them: what the revision numbers its own objects above.
        var named = document.Changes is { IsEmpty: false } || options.Version is not null ? document.GetNamedNumbers() : new NamedNumbers(0);

        // One of the library's walks, as a full rewrite is: an object read again — the catalog, a stream's data — decodes the
        // object streams the reader let go under the same bound.
        reader.BeginWalk("save");
        var buffer = ArrayPool<byte>.Shared.Rent(DocumentRewriter.CopyBufferLength);

        try
        {
            return await UpdateWalked(document, output, options, guard, named, buffer, async, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            reader.EndWalk();
        }
    }

    /// <inheritdoc/>
    public bool TryMap(PdfReference reference, out PdfObjectId mapped)
    {
        mapped = reference.Id;

        if (reference.Source is null)
        {
            // A reference with no source reads as null, through the document as anywhere: written as its number, it would name
            // the file's object of that number.
            NoteDangling(reference.Id);
            return false;
        }

        if (ReferenceEquals(reference.Source, PdfObjectCopier.Written.Instance))
        {
            // A reference the save built to an object it writes itself: a font a mark is drawn with.
            return true;
        }

        if (!ReferenceEquals(reference.Source, _document.ObjectSource))
        {
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The reference {mapped.Number} {mapped.Generation} R resolves through another source than the document saved — another document's, or one of the caller's —: the object it reads is not this document's, and writing the number would name another one."));
        }

        return true;
    }

    /// <inheritdoc/>
    /// <remarks>An update writes the number as it is, as it writes the references the document holds.</remarks>
    public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
    {
        mapped = id;
        return true;
    }

    /// <inheritdoc/>
    /// <remarks>An update writes <c>null</c>: the only reference to nothing it meets is one built with no source, in the
    /// caller's own objects, which name no number of the file.</remarks>
    public PdfObjectId MapNothing(PdfObjectId id) => default;

    /// <inheritdoc/>
    public PdfObjectId MapStream(PdfStream stream)
    {
        if (_streams.TryGetValue(stream, out var mapped))
        {
            return mapped;
        }

        mapped = _writer.Reserve();

        // A stream whose dictionary was read from the file is written once for each place it stands, as any direct value is.
        if (!stream.Dictionary.IsReadOnly)
        {
            _streams.Add(stream, mapped);
        }

        _held.Add((mapped, stream));
        return mapped;
    }

    private static async ValueTask<PdfSaveResult> UpdateWalked(
        PdfDocument document, Stream output, PdfSaveOptions options, SignatureGuard.Run? guard, NamedNumbers named, byte[] buffer, bool async, CancellationToken cancellationToken)
    {
        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        var source = reader.Source;
        var diagnostics = new PdfDiagnostics();
        DocumentRewriter.ReportPagesLost(document.Catalog, diagnostics);
        DocumentRewriter.ThrowIfCut(reader, cuts);
        var changes = document.Changes;
        var empty = changes is null || changes.IsEmpty;
        // A repair's index remedies take no section of the file for the index: the revision lists every object, as after a
        // rebuild — but for those a signed revision it names by /Prev already places where the index does, which its chain
        // gives (#801).
        var newest = options.RewriteIndex ? null : NewestSection(reader);
        var chain = options.RewriteIndex ? (PdfFileReader?)options.RewriteIndexBase : null;
        empty &= !options.RewriteIndex;
        var stream = newest is not null ? newest.Kind == XRefSectionKind.Stream
            : chain is not null ? ChainUsesStreams(reader, chain)
            : RebuiltUsesStreams(reader);
        CheckFormat(options, stream);

        // The file is written as it is, whatever version it declares: nothing the caller asked for needs another (#604).
        if (empty && options.Version is null)
        {
            // What the version the file declares reports is kept, as a copy asked under a version reports it; a raise the
            // document would need written anew is not, the file being written as it is.
            var resolved = new PdfDiagnostics();
            _ = PdfVersionRequirements.Resolve(document, options.Version, crossReferenceStreams: false, resolved, out var declared);
            DocumentRewriter.ThrowIfCut(reader, cuts);

            foreach (var report in resolved)
            {
                if (report.Code == PdfDiagnosticCode.WriteVersionUnknown)
                {
                    diagnostics.Add(report.Severity, report.Code, report.Message, report.Position);
                }
            }

            await CopyFile(reader, output, buffer, async, cancellationToken).ConfigureAwait(false);
            return new PdfSaveResult(source.Length, PdfVersionRequirements.Format(declared), PdfSaveMode.Incremental, 0, diagnostics) { Report = document.PendingReport };
        }

        // A cross-reference stream raises nothing: the update writes one only after a file that has one.
        var reported = diagnostics.Count;
        var version = PdfVersionRequirements.Resolve(document, options.Version, crossReferenceStreams: false, diagnostics, out _);
        var floor = WrittenVersion(reader, document.Catalog);
        DocumentRewriter.ThrowIfCut(reader, cuts);
        var raise = version > floor;
        var raiseReported = false;

        for (var i = reported; i < diagnostics.Count; i++)
        {
            raiseReported |= diagnostics[i].Code == PdfDiagnosticCode.WriteVersionRaised;
        }

        if (empty && !raise)
        {
            await CopyFile(reader, output, buffer, async, cancellationToken).ConfigureAwait(false);
            return new PdfSaveResult(source.Length, PdfVersionRequirements.Format(version), PdfSaveMode.Incremental, 0, diagnostics) { Report = document.PendingReport };
        }

        // A read the walks' guard cut in it refuses the save below, with the metadata's.
        var signatures = DocumentRewriter.FindSignatures(document);

        if (guard is not { JudgeOnly: true })
        {
            SignedDocumentRules.Refuse(signatures, options);
        }

        var trailer = document.Trailer;

        // The metadata a full rewrite would write, written in the revision: an /Info carried into XMP in 2.0, the two forms
        // kept in step in 1.7 where the change set touches either (#647), with the same reports.
        var planned = new PdfDiagnostics();
        var metadata = document.Catalog is null ? MetadataPlan.None : MetadataPlanner.Plan(document, version, planned);
        DocumentRewriter.ThrowIfCut(reader, cuts);
        var addPacket = metadata.Packet is not null && metadata.PacketTarget == default;

        // A packet the catalog must be written again to name, which a damaged file's /Root does not let the update do, is not
        // added: the metadata stays as the change set left it, reported, rather than the update refused where it is not
        // raising the version, as it was before it planned the metadata.
        if (addPacket && !raise && CatalogObject(document, trailer) is null)
        {
            metadata = MetadataPlan.None;
            addPacket = false;
            planned = new PdfDiagnostics();
            planned.Warn(
                PdfDiagnosticCode.WriteMetadataNotMoved,
                "The metadata was not brought in step: the packet it needs must be named by the catalog, which the update writes again, and the trailer's /Root names no catalog object to carry it. Save the document in full to keep the two forms in step.");
        }

        foreach (var report in planned)
        {
            diagnostics.Add(report.Severity, report.Code, report.Message, report.Position);
        }
        var (catalogId, catalog) = raise || addPacket ? CatalogToWrite(document, trailer) : (default, null);
        DocumentRewriter.ThrowIfCut(reader, cuts);

        var documentId = options.DocumentId;
        var first = documentId is not null ? documentId.Permanent : DocumentRewriter.FirstIdentifier(trailer);
        var second = documentId is not null ? documentId.Changing : default;
        var lineFeed = !EndsOnLineEnd(source);
        // The objects the signed revision's chain has that the index lacks are listed free, under the revision's /Size.
        var size = Math.Max(Size(reader, changes), chain is null ? 0 : Size(chain));

        // The writer refuses what nests past the bound the reader read under, but for the trailer it builds itself, whose
        // /ID array needs a depth of 2 whatever bound the caller set.
        using var writer = PdfWriter.ForRevision(
            output,
            Math.Max(2, reader.Guard.Bound(PdfLimit.NestingDepth)),
            source.Length - reader.HeaderOffset,
            documentId is null ? SecondIdentifier(trailer).Span : default,
            stream,
            lineFeed,
            size,
            Math.Max(size, named.Highest + 1L),
            named,
            options.IncrementalMemoryLimit is null ? null : options.TemporaryDirectory,
            options.IncrementalMemoryLimit ?? long.MaxValue);

        if (raise && !raiseReported)
        {
            diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.WriteVersionRaised,
                $"The update raised the version the file declares, {PdfVersionRequirements.Format(floor)}, to {PdfVersionRequirements.Format(version)} through the catalog's /Version, object {catalogId.Number} {catalogId.Generation}, written in the revision: the header is among the bytes the update copies.");
        }

        using var update = new UpdateWriter(document, writer, cuts, metadata, version, diagnostics);
        update.PlaceMetadata(changes, trailer, addPacket, complete: newest is null);

        // A repair corrects the lengths its plan says, and no other.
        if (newest is null && !options.LeaveStreamLengths)
        {
            update.CorrectLengths(changes, catalogId);
        }

        update.List(changes, catalogId, complete: newest is null, chain?.Index);
        await update.WriteObjects(changes, catalogId, catalog, raise ? PdfVersionRequirements.Format(version) : null, addPacket, buffer, cancellationToken).ConfigureAwait(false);
        update.ReportDangling(diagnostics);

        // A stream the trailer holds as a direct value, which only an invalid file writes there (#613), is written as an
        // object of its own before the section, as a full rewrite writes one, the trailer naming it.
        var revisionTrailer = update.RevisionTrailer(trailer);
        var trailerStreams = await update.WriteTrailerStreams(revisionTrailer, buffer, cancellationToken).ConfigureAwait(false);
        update.EndWriting();

        // What the update read besides the objects — the trailer's /ID — is read under the guard too.
        DocumentRewriter.ThrowIfCut(reader, cuts);

        // A repair's index names the newest signed revision, which its signatures cover only while the chain reaches it.
        var previous = options.RewriteIndex ? options.RewriteIndexPrevious : newest is null ? -1 : newest.Offset - reader.HeaderOffset;
        writer.FinishRevision(revisionTrailer, previous, first.Span, second.Span, trailerStreams);

        // The write guard judges the revision built, before a byte goes to the stream: the file followed by it, as the update
        // leaves it, classified against each signature's permissions (SignatureGuard).
        if (guard is not null)
        {
            guard.Broken = SignatureGuard.Judge(document, guard.Baseline, writer.FinishedRevision, ref reader.Monitor);

            if (guard.JudgeOnly)
            {
                return new PdfSaveResult(0, PdfVersionRequirements.Format(version), PdfSaveMode.Incremental, writer.Count, diagnostics) { Report = update.Report };
            }

            SignatureGuard.Refuse(guard.Broken, options, diagnostics);
        }

        await CopyFile(reader, output, buffer, async, cancellationToken).ConfigureAwait(false);

        if (async)
        {
            await writer.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            writer.Commit();
        }

        return new PdfSaveResult(
            source.Length + writer.BytesWritten,
            PdfVersionRequirements.Format(version),
            PdfSaveMode.Incremental,
            writer.Count,
            diagnostics,
            new CrossReferencePlan(stream, ObjectStreams: false))
        { Report = SignedDocumentRules.AfterUpdate(update.Report, document, signatures, guard?.Broken ?? []) };
    }

    /// <summary>
    /// The file's newest section the reader took its index from, which the revision's <c>/Prev</c> names: the first the chain
    /// read, but for the cross-reference stream a hybrid file's table names, which the table stands for. Null when the index
    /// was rebuilt, or no section was read.
    /// </summary>
    private static XRefSectionRecord? NewestSection(PdfFileReader reader)
    {
        if (reader.WasRepaired)
        {
            return null;
        }

        foreach (var section in reader.Structure.Sections)
        {
            if (section.State is (XRefSectionState.Read or XRefSectionState.Relocated) && !section.IsHybridStream)
            {
                return section;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the section listing a rebuilt index is a stream: where the index places an object in an object stream, which
    /// only a stream can say, or where the file locates its objects with streams, as a full rewrite's <c>Auto</c> reads it.
    /// </summary>
    private static bool RebuiltUsesStreams(PdfFileReader reader)
    {
        foreach (var (_, entry) in reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed)
            {
                return true;
            }
        }

        return CrossReferencePlan.InputUsesStreams(reader);
    }

    /// <summary>
    /// Whether the section listing a rebuilt index after the signed revision <paramref name="chain"/> reads is a stream: where
    /// that revision's newest section is one, so that a reader that reads the signed revision reads the update in the form it
    /// read that revision's; or where the index places in an object stream an object the chain does not place there, which
    /// only a stream can say.
    /// </summary>
    private static bool ChainUsesStreams(PdfFileReader reader, PdfFileReader chain)
    {
        if (NewestSection(chain) is { Kind: XRefSectionKind.Stream })
        {
            return true;
        }

        foreach (var (number, entry) in reader.Index)
        {
            if (entry.Kind == XRefEntryKind.Compressed && !(chain.Index.TryGet(number, out var kept) && SamePlace(kept, entry)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the row <paramref name="kept"/>, which a section of the file gives, places its object where
    /// <paramref name="entry"/> does: the same kind, and the same offset and generation, or the same object stream and
    /// index in it. A row the reader corrected — the object found near where the file placed it — places it elsewhere in the
    /// file's bytes, which a reader that does not look nearby follows.
    /// </summary>
    private static bool SamePlace(XRefEntry kept, XRefEntry entry) =>
        !kept.FoundByReader && kept.Kind == entry.Kind && kept.Kind switch
        {
            XRefEntryKind.Regular => kept.Offset == entry.Offset && kept.Generation == entry.Generation,
            XRefEntryKind.Compressed => kept.ObjectStreamNumber == entry.ObjectStreamNumber && kept.IndexInObjectStream == entry.IndexInObjectStream,
            _ => false,
        };

    /// <summary>
    /// The version the file written declares unless the update raises it: the later of its header's, which the update copies,
    /// and the <c>/Version</c> of the catalog it holds — the change set's where the caller changed it —, each as ISO 32000
    /// defines one; a file that declares none is read as a new document is, in 1.7.
    /// </summary>
    private static int WrittenVersion(PdfFileReader reader, PdfDictionary? catalog)
    {
        var header = PdfVersionRequirements.TryParse(reader.Structure.HeaderVersion, out var headerVersion) ? PdfVersionRequirements.Normalize(headerVersion) : 0;
        var written = PdfVersionRequirements.TryParse(catalog.GetName(Version)?.Value, out var catalogVersion) ? PdfVersionRequirements.Normalize(catalogVersion) : 0;
        var declared = Math.Max(header, written);
        return declared == 0 ? PdfVersionRequirements.NewDocument : declared;
    }

    /// <summary>The catalog object the trailer's <c>/Root</c> names, and its identifier; null where it names none, or no dictionary.</summary>
    private static (PdfObjectId Id, PdfDictionary Catalog)? CatalogObject(PdfDocument document, PdfDictionary trailer) =>
        trailer.GetRaw(PdfName.Root) is PdfReference root && document.GetObject(root.Id) is PdfDictionary catalog ? (root.Id, catalog) : null;

    /// <summary>Refuses a section kind the caller named that is not the one the update writes.</summary>
    private static void CheckFormat(PdfSaveOptions options, bool stream)
    {
        if (options.CrossReference == PdfCrossReferenceFormat.Auto || (options.CrossReference == PdfCrossReferenceFormat.Stream) == stream)
        {
            return;
        }

        throw new ArgumentException(
            stream
                ? "PdfSaveOptions.CrossReference is Table, and the file's newest section is a cross-reference stream: an incremental update appends a section of the kind the file's newest is. Leave it Auto."
                : "PdfSaveOptions.CrossReference is Stream, and the file's newest section is a classic table: an incremental update appends a section of the kind the file's newest is, so that a reader from before PDF 1.5 still reads it. Leave it Auto.",
            nameof(options));
    }

    /// <summary>
    /// The catalog the revision writes with a raised <c>/Version</c> or the metadata plan's packet as its <c>/Metadata</c>,
    /// and its identifier: the change set's where the caller changed it, the file's otherwise.
    /// </summary>
    /// <exception cref="PdfWriteException">The trailer's <c>/Root</c> names no object, or one that is no dictionary.</exception>
    private static (PdfObjectId Id, PdfDictionary Catalog) CatalogToWrite(PdfDocument document, PdfDictionary trailer)
    {
        if (CatalogObject(document, trailer) is { } catalog)
        {
            return catalog;
        }

        throw new PdfWriteException("The update must write the catalog again — to raise the version through its /Version, or to name the metadata packet it adds —, and the trailer's /Root names no catalog object to carry it: save the document in full.");
    }

    /// <summary>
    /// One above the highest number any section of the file defines — the index holds what each gave, free entries included —
    /// or the change set records: the revision's <c>/Size</c>, unless it reserves a number past it. Its own objects are
    /// numbered above every number the file names (<see cref="PdfDocument.GetNamedNumbers"/>), which may be higher: the
    /// numbers between stay undefined.
    /// </summary>
    private static long Size(PdfFileReader reader, PdfChangeSet? changes = null)
    {
        long highest = changes?.HighestNumber ?? 0;

        foreach (var number in reader.ObjectNumbers)
        {
            highest = Math.Max(highest, number);
        }

        return highest + 1;
    }

    /// <summary>The second element of the file's identifier, which the revision's own is computed after; empty when it has none.</summary>
    private static ReadOnlyMemory<byte> SecondIdentifier(PdfDictionary trailer) =>
        trailer.Get(PdfName.ID) is PdfArray { Count: > 1 } id && id[1].Resolved() is PdfString second
            ? second.Bytes
            : default;

    /// <summary>Whether the file's last byte ends a line: a revision glued to the last <c>%%EOF</c> would not be read.</summary>
    private static bool EndsOnLineEnd(PdfFileSource source)
    {
        Span<byte> last = stackalloc byte[1];
        return source.Length > 0 && source.Fill(source.Length - 1, last) == 1 && last[0] is (byte)'\n' or (byte)'\r';
    }

    /// <summary>
    /// Copies the file's bytes into <paramref name="output"/>, a piece at a time: the token checked before each piece, the
    /// copy reported as <see cref="PdfProgressStage.Copying"/>, one unit a byte.
    /// </summary>
    /// <exception cref="IOException">The source ended before its length.</exception>
    private static async ValueTask CopyFile(PdfFileReader reader, Stream output, byte[] buffer, bool async, CancellationToken cancellationToken)
    {
        var source = reader.Source;
        var length = source.Length;
        reader.Monitor.Start(PdfProgressStage.Copying, length);

        for (var copied = 0L; copied < length;)
        {
            if (copied > 0)
            {
                reader.Monitor.Advance(copied);
            }

            var count = (int)Math.Min(DocumentRewriter.CopyBufferLength, length - copied);
            var read = source.Fill(copied, buffer.AsSpan(0, count));

            if (read < count)
            {
                throw new IOException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The source ended at byte {copied + read}, {length - copied - read} bytes short of the {length} it held when the document was read: the file changed since."));
            }

            if (async)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }
            else
            {
                output.Write(buffer, 0, read);
            }

            copied += read;
        }

        reader.Monitor.End(length);
    }

    /// <summary>
    /// Lists in the revision's section each number it writes, each one the caller removed — free, its generation raised, in a
    /// free list headed by object 0 —, and, when the section stands alone, every object the index holds where it is: but,
    /// after a signed revision whose index <paramref name="chain"/> is, only those it does not place there, and free each it
    /// has in use that the index lacks or frees.
    /// </summary>
    private void List(PdfChangeSet? changes, PdfObjectId catalogId, bool complete, PdfXRefTable? chain)
    {
        var changed = _changed;
        var free = default(FreeList);

        foreach (var change in changed)
        {
            if (change.Kind != PdfChangeKind.Removed)
            {
                _writer.Declare(change.Id);
                continue;
            }

            free.Add(_writer, change.Id.Number, FreedGeneration(change.Id));
        }

        foreach (var id in changes?.Reattachment is { } reattachment ? reattachment.Rewritten : [])
        {
            if (!changes!.TryGet(id.Number, out _))
            {
                _writer.Declare(id);
            }
        }

        foreach (var number in changes?.Restated ?? [])
        {
            _writer.Declare(new PdfObjectId(number, 0));
        }

        if (catalogId.Number > 0 && changes?.Holds(catalogId.Number) != true)
        {
            _writer.Declare(catalogId);
        }

        foreach (var id in EditedAlone(changes))
        {
            _writer.Declare(id);
        }

        if (complete)
        {
            ListIndex(changes, catalogId, chain);

            if (chain is not null)
            {
                FreeWhatTheChainKeeps(changes, catalogId, chain, ref free);
            }
        }

        free.Close(_writer, headed: complete);
    }

    /// <summary>
    /// The generation the free row of a removed number carries: one above the later of the generation the caller named and
    /// the one the file's index gives the object of that number, so that a removal under a stale generation still frees the
    /// object in use; 65,535 at most, which no object takes again (ISO 32000-1, 7.5.4).
    /// </summary>
    private int FreedGeneration(PdfObjectId id)
    {
        var generation = id.Generation;

        if (_reader.Index.TryGet(id.Number, out var entry) && entry.Kind == XRefEntryKind.Regular)
        {
            generation = Math.Max(generation, entry.Generation);
        }

        return Math.Min(generation + 1, 65_535);
    }

    /// <summary>
    /// Lists every object the index holds that the revision does not write, where the reader found it — at its header's first
    /// byte, past the white space before it where a row of the file names that (<see cref="PdfFileReader.HeaderStartOf"/>) —:
    /// but for one the signed revision's index <paramref name="chain"/> places there already, which a row would move into this
    /// revision: at the same offset, or at the white space before the header the index names (<see cref="SameHeader"/>). Its
    /// row is compared as written before any header is read, and kept as written, the white space it names with it.
    /// </summary>
    /// <exception cref="PdfWriteException">The index places an object before the file's header, which no offset names.</exception>
    private void ListIndex(PdfChangeSet? changes, PdfObjectId catalogId, PdfXRefTable? chain)
    {
        // What the headers read past the first window of each may consume, as the validator's probe of the entries reads them.
        var reading = new HeaderReading(_reader.HeaderReadingAllowance);

        foreach (var (number, entry) in _reader.Index)
        {
            // The packet the plan writes in place of the file's stream is written again; the information dictionary it writes is
            // the change set's or a new object, which the index holds neither of.
            if (Writes(changes, catalogId, number) ||
                (chain is not null && chain.TryGet(number, out var kept) && (SamePlace(kept, entry) || SameHeader(number, kept, entry, reading))))
            {
                continue;
            }

            switch (entry.Kind)
            {
                case XRefEntryKind.Regular when entry.Offset < 0:
                    throw new PdfWriteException(string.Create(
                        CultureInfo.InvariantCulture,
                        $"Object {number} lies before the file's header, where no offset of the file's frame can name it, and the update's section must list it again, the index having been rebuilt: save the document in full."));
                case XRefEntryKind.Regular:
                    // Under the generation the object carries where the reader found it, once read: a row whose generation
                    // its header contradicts, listed as the row gave it, would leave the file written as damaged (#838).
                    _writer.ListPlaced(number, _reader.HeaderStartOf(number, entry, reading), _reader.TryGetCarriedGeneration(number, out var carried) ? carried : entry.Generation);
                    break;
                case XRefEntryKind.Compressed:
                    // At the place the stream's header lists the object, where a load found it by its number (#839).
                    _writer.ListCompressed(number, entry.ObjectStreamNumber, _reader.TryGetMovedMember(number, out var moved) ? moved : entry.IndexInObjectStream);
                    break;
            }
        }
    }

    /// <summary>
    /// Whether the signed revision's row <paramref name="kept"/> names the header of object <paramref name="number"/> that the
    /// index's <paramref name="entry"/> names, under the same generation, though the offsets differ: a row of the file that
    /// names the white space before the header, where a rebuild found the header itself (#855). Read only where the places
    /// differ, so that a row the index took as the signed revision gives it is never read again.
    /// </summary>
    private bool SameHeader(int number, XRefEntry kept, XRefEntry entry, HeaderReading reading) =>
        kept is { Kind: XRefEntryKind.Regular, FoundByReader: false } && entry.Kind == XRefEntryKind.Regular &&
        kept.Generation == entry.Generation &&
        _reader.HeaderStartOf(number, kept, reading) == _reader.HeaderStartOf(number, entry, reading);

    /// <summary>
    /// Lists free each object the signed revision's index <paramref name="chain"/> has in use that the index lacks or frees, and
    /// the revision does not write — under the next generation, so that no reference of the chain's reads it again —: the
    /// chain the section names by <c>/Prev</c> would otherwise give it back.
    /// </summary>
    private void FreeWhatTheChainKeeps(PdfChangeSet? changes, PdfObjectId catalogId, PdfXRefTable chain, ref FreeList free)
    {
        foreach (var (number, kept) in chain)
        {
            if (kept.Kind == XRefEntryKind.Free || Writes(changes, catalogId, number) ||
                (_reader.Index.TryGet(number, out var entry) && entry.Kind != XRefEntryKind.Free))
            {
                continue;
            }

            free.Add(_writer, number, Math.Min(kept.Generation + 1, 65_535));
        }
    }

    /// <summary>
    /// Whether the revision writes object <paramref name="number"/> itself, or lists it otherwise than as an object of the
    /// index: object 0, the catalog it writes again, the plan's packet, an object of the change set, a stream whose length it
    /// corrects.
    /// </summary>
    private bool Writes(PdfChangeSet? changes, PdfObjectId catalogId, int number) =>
        number <= 0 || number == catalogId.Number || number == _packetId.Number || changes?.Holds(number) == true || _pageEdits?.Holds(number) == true ||
        _corrected.ContainsKey(number);

    /// <summary>
    /// Declares each stream of the index the revision does not write already whose <c>/Length</c> the reader corrected
    /// (<see cref="StreamLengthJudge.IsCorrected"/>), under the number and the generation it carries: object streams among them,
    /// but no cross-reference stream, which the revision's section stands for and whose rows, written after the objects they
    /// place, a later rebuild would take for the newest.
    /// </summary>
    /// <remarks>
    /// The scan of the numbers the file names (<see cref="PdfDocument.GetNamedNumbers"/>) read every object, so that the reader
    /// has noted each such stream: only those are read here, and each is judged by what this reading notes, since the scan may
    /// have read a <c>/Length</c> as null at the walks' guard, where this walk reads it or refuses the save.
    /// </remarks>
    private void CorrectLengths(PdfChangeSet? changes, PdfObjectId catalogId)
    {
        foreach (var number in _reader.Index.Numbers)
        {
            if (!_reader.TryGetStreamLengthFault(number, out _) || Writes(changes, catalogId, number))
            {
                continue;
            }

            _reader.Monitor.Check();

            // A fault noted for another definition of the number, where the data starts elsewhere, is not this stream's.
            if (_reader.GetIndexedObject(number) is PdfStream stream &&
                _reader.TryGetStreamLengthFault(number, out var fault) && fault.DataStart == stream.Data.Position &&
                StreamLengthJudge.IsCorrected(fault) && !stream.Dictionary.IsOfType(PdfName.XRef))
            {
                _ = _reader.TryGetCarriedGeneration(number, out var generation);
                _corrected.Add(number, generation);
                _writer.Declare(new PdfObjectId(number, generation));
            }
        }
    }

    /// <summary>
    /// The free rows of a revision's section, linked as they are listed: each names the next, the last 0, and object 0's the
    /// first (ISO 32000-1, 7.5.4). A row is listed once its next is known.
    /// </summary>
    private struct FreeList
    {
        private int _first;
        private int _previous;
        private int _previousGeneration;
        private bool _any;

        /// <summary>Adds object <paramref name="number"/> to the list, free under <paramref name="generation"/>.</summary>
        public void Add(PdfWriter writer, int number, int generation)
        {
            if (!_any)
            {
                _first = number;
                _any = true;
            }
            else
            {
                writer.ListFree(_previous, number, _previousGeneration);
            }

            _previous = number;
            _previousGeneration = generation;
        }

        /// <summary>Lists the last row, and object 0's where the list holds one or <paramref name="headed"/> asks for it.</summary>
        public readonly void Close(PdfWriter writer, bool headed)
        {
            if (_any)
            {
                writer.ListFree(_previous, 0, _previousGeneration);
            }

            if (_any || headed)
            {
                writer.ListFree(0, _first, 65_535);
            }
        }
    }

    /// <summary>
    /// Writes each object the revision declared, in the order of their numbers — the catalog with its raised <c>/Version</c>
    /// —, each a unit of <see cref="PdfProgressStage.Writing"/>, which it starts, and the direct streams each holds right
    /// after it.
    /// </summary>
    private async ValueTask WriteObjects(
        PdfChangeSet? changes, PdfObjectId catalogId, PdfDictionary? catalog, string? version, bool addPacket, byte[] buffer, CancellationToken cancellationToken)
    {
        _reader.Monitor.Start(PdfProgressStage.Writing, -1);
        KeyValuePair<PdfName, PdfObject?>[] catalogEntries =
            version is null ? [] : [new(Version, PdfName.Get(version))];

        if (addPacket)
        {
            // A replacing value is written as it is, not mapped: the number reserved for the packet.
            catalogEntries = [.. catalogEntries, new(PdfName.Metadata, new PdfReference(_packetId))];
        }

        var changed = _changed;
        var reattachment = changes?.Reattachment;
        var attached = 0;
        var restated = changes?.Restated ?? [];
        var stated = 0;

        var edited = EditedAlone(changes);
        var added = 0;

        // The changes, the pages attached again, the objects written again as the file holds them and the pages added to, which no
        // change records, merged in the order of their numbers: each read from the file as the writer comes to it (#856).
        for (var next = 0; next < changed.Length || (reattachment is not null && attached < reattachment.Rewritten.Length) || stated < restated.Length || added < edited.Length;)
        {
            PdfObjectId id;
            PdfObject? value;
            var changeNumber = next < changed.Length ? changed[next].Id.Number : int.MaxValue;
            var restatedNumber = stated < restated.Length ? restated[stated] : int.MaxValue;
            var editedNumber = added < edited.Length ? edited[added].Number : int.MaxValue;
            var attachedNumber = reattachment is not null && attached < reattachment.Rewritten.Length ? reattachment.Rewritten[attached].Number : int.MaxValue;

            if (editedNumber < Math.Min(attachedNumber, Math.Min(changeNumber, restatedNumber)))
            {
                id = edited[added++];
                value = _document.GetRecorded(id);
            }
            else if (reattachment is not null && attached < reattachment.Rewritten.Length &&
                reattachment.Rewritten[attached].Number < Math.Min(changeNumber, restatedNumber))
            {
                id = reattachment.Rewritten[attached++];

                if (changes!.TryGet(id.Number, out _))
                {
                    continue;
                }

                value = reattachment.Written(id.Number, _document.GetRecorded(id));
            }
            else if (restatedNumber < changeNumber)
            {
                id = new PdfObjectId(restated[stated++], 0);
                value = _document.GetRecorded(id);
            }
            else
            {
                var change = changed[next++];

                if (change.Kind == PdfChangeKind.Removed)
                {
                    continue;
                }

                // A value a repair reserved a number for is read from the node that gives it, as its turn comes.
                (id, value) = (change.Id, reattachment?.Shared(change.Id.Number) ?? change.Value!);
            }

            if (_pageEdits is not null)
            {
                if (_pageEdits.IsLate(id.Number))
                {
                    continue;
                }

                value = _pageEdits.Written(id.Number, value);
            }

            var written = id == catalogId ? catalog : null;
            await WriteOne(id, written ?? Planned(id) ?? value, written is not null ? catalogEntries : [], buffer, cancellationToken).ConfigureAwait(false);
        }

        if (catalog is not null && changes?.Holds(catalogId.Number) != true)
        {
            await WriteOne(catalogId, catalog, catalogEntries, buffer, cancellationToken).ConfigureAwait(false);
        }

        // Each read again as its turn comes, and let go once written: its data copied as the file encodes it.
        foreach (var (number, generation) in _corrected)
        {
            await WriteOne(new PdfObjectId(number, generation), _reader.GetIndexedObject(number), [], buffer, cancellationToken).ConfigureAwait(false);
        }

        // The plan's objects the change set does not hold: the file's /Info or packet written again, or new ones. An
        // array, since a span does not outlive the await (#1262).
        foreach (var id in (PdfObjectId[])[_infoId, _packetId])
        {
            if (_pageEdits?.IsLate(id.Number) == true)
            {
                // Once the pages are written: what they drew may have broken what it claims. Where nothing else has it written, only then.
                if (_isLateOptional)
                {
                    if (!_pageEdits.ChangesLate)
                    {
                        continue;
                    }

                    _writer.Declare(id);
                }

                await WriteOne(id, _pageEdits.Written(id.Number, Planned(id) ?? _document.GetRecorded(id)), [], buffer, cancellationToken).ConfigureAwait(false);
            }
            else if (id != default && changes?.Holds(id.Number) != true)
            {
                await WriteOne(id, Planned(id)!, [], buffer, cancellationToken).ConfigureAwait(false);
            }
        }

        // What the pages were added to with, once the last is written.
        _pageEdits?.Finish();
    }

    /// <summary>Gives the pages added to that nothing else has the revision write, ordered by number.</summary>
    private PdfObjectId[] EditedAlone(PdfChangeSet? changes) =>
        _pageEdits is null ? [] : Array.FindAll(_pageEdits.Pages, id => changes?.Holds(id.Number) != true);

    /// <summary>Writes object <paramref name="id"/>, then the direct streams it holds; a dictionary with <paramref name="replaced"/> in place of its entries of those keys.</summary>
    private async ValueTask WriteOne(PdfObjectId id, PdfObject value, KeyValuePair<PdfName, PdfObject?>[] replaced, byte[] buffer, CancellationToken cancellationToken)
    {
        await WriteValue(id, value, replaced, buffer, cancellationToken).ConfigureAwait(false);

        // The direct streams the object held, and those they hold, are written now.
        for (var k = 0; k < _held.Count; k++)
        {
            var (streamId, stream) = _held[k];
            await WriteValue(streamId, stream, [], buffer, cancellationToken).ConfigureAwait(false);
        }

        _held.Clear();
    }

    private async ValueTask WriteValue(PdfObjectId id, PdfObject value, KeyValuePair<PdfName, PdfObject?>[] replaced, byte[] buffer, CancellationToken cancellationToken)
    {
        _reader.Monitor.Advance(_written++);

        switch (value)
        {
            case PdfStream stream:
                // The revision is held whole until it is committed: nothing is given to the stream between its objects.
                await StreamCopy.Write(_writer, _reader, id, stream, buffer, this, flush: false, cancellationToken).ConfigureAwait(false);
                break;
            case PdfDictionary dictionary when replaced.Length > 0:
                _writer.WriteDictionary(id, dictionary, replaced, this);
                break;
            default:
                _writer.WriteObject(id, value, this);
                break;
        }

        DocumentRewriter.ThrowIfCut(_reader, _cuts);
    }

    /// <summary>
    /// Numbers the metadata plan's objects: the packet as the stream the catalog names, or a new object the catalog is written
    /// to name; the information dictionary as the object the change set holds for the trailer's <c>/Info</c>, or a new one —
    /// never the file's, which another value may share.
    /// </summary>
    private void PlaceMetadata(PdfChangeSet? changes, PdfDictionary trailer, bool addPacket, bool complete)
    {
        if (_metadata.Packet is not null)
        {
            _packetId = addPacket ? _writer.Reserve() : _metadata.PacketTarget;

            if (!addPacket && changes?.Holds(_packetId.Number) != true)
            {
                _writer.Declare(_packetId);
            }
        }
        else if (_pageEdits?.Late is { } late)
        {
            _packetId = late;
            _isLateOptional = !complete && changes?.Holds(late.Number) != true;

            // A section that stands alone is settled before the pages are drawn, and lists every object: this one is written, whatever they draw.
            if (complete && changes?.Holds(late.Number) != true)
            {
                _writer.Declare(late);
            }
        }

        // A revision whose trailer would name no /Info — the plan left it with nothing, or the caller removed it — writes it
        // empty where the file's trailer names one: a reader takes a key a revision's trailer lacks from the previous one.
        var named = _metadata.InfoReplaced ? _metadata.Info is not null : trailer.GetRaw(PdfName.Info) is not null;
        _info = _metadata.InfoReplaced ? _metadata.Info : null;

        if (!named && _reader.Trailer.GetRaw(PdfName.Info) is not null)
        {
            _info = new PdfDictionary();
        }

        if (_info is not null)
        {
            // The change set's own object for the trailer's /Info is written as the plan's, unless the caller removed it, or it
            // is the catalog or the metadata, as only a damaged file names it.
            _infoId = trailer.GetRaw(PdfName.Info) is PdfReference info && changes?.Holds(info.Id.Number) == true
                && !(changes.TryGet(info.Id.Number, out var change) && change.Kind == PdfChangeKind.Removed)
                && !(trailer.GetRaw(PdfName.Root) is PdfReference root && root.Id.Number == info.Id.Number)
                && !(_document.Catalog.GetRaw(PdfName.Metadata) is PdfReference packet && packet.Target().Number == info.Id.Number)
                    ? info.Id
                    : _writer.Reserve();
        }
    }

    /// <summary>The value the metadata plan writes as object <paramref name="id"/>, or null where it writes none.</summary>
    /// <remarks>By number, as the change set records its objects: a generation the caller recorded otherwise is the same object.</remarks>
    private PdfObject? Planned(PdfObjectId id) =>
        _infoId != default && id.Number == _infoId.Number ? _info : _packetId != default && id.Number == _packetId.Number ? _metadata.Packet : null;

    /// <summary>The trailer the revision writes: <paramref name="trailer"/>, its <c>/Info</c> the plan's where it replaces it.</summary>
    private PdfDictionary RevisionTrailer(PdfDictionary trailer)
    {
        if (!_metadata.InfoReplaced && _infoId == default)
        {
            return trailer;
        }

        var written = new PdfDictionary(trailer.Count);

        foreach (var (key, value) in trailer)
        {
            if (key != PdfName.Info)
            {
                written.Set(key, value);
            }
        }

        if (_infoId != default)
        {
            written.Set(PdfName.Info, new PdfReference(_infoId));
        }

        return written;
    }

    /// <summary>
    /// Writes each stream <paramref name="trailer"/> holds as a direct value — an entry's, or inside a direct array or
    /// dictionary — but under a key the writer gives itself, as an object of its own, each a unit of
    /// <see cref="PdfProgressStage.Writing"/>, and gives the map the trailer is then written through; null when it holds none.
    /// </summary>
    /// <remarks>
    /// The trailer's values are the file's, as the reader parsed them — the change set's <c>/Info</c> is a reference —: a
    /// tree of fresh instances, which the reader's nesting bound limits, each stream in one place. The walk so visits each
    /// value once, and its list of values to visit holds no more than the trailer does. A stream's own dictionary is not
    /// walked: a stream it holds is written after it, as an object's are.
    /// </remarks>
    private async ValueTask<TrailerStreams?> WriteTrailerStreams(PdfDictionary trailer, byte[] buffer, CancellationToken cancellationToken)
    {
        TrailerStreams? map = null;
        var pending = new List<PdfObject>();

        foreach (var (key, value) in trailer)
        {
            if (!PdfWriter.ReplacesInRevision(key))
            {
                pending.Add(value);
            }
        }

        while (pending.Count > 0)
        {
            var value = pending[^1];
            pending.RemoveAt(pending.Count - 1);

            switch (value)
            {
                case PdfStream stream:
                    var id = _writer.Reserve();
                    map ??= new TrailerStreams();
                    map.Ids[stream] = id;
                    await WriteOne(id, stream, [], buffer, cancellationToken).ConfigureAwait(false);
                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        pending.Add(entry);
                    }

                    break;
                case PdfArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        pending.Add(array[i]);
                    }

                    break;
            }
        }

        return map;
    }

    /// <summary>Ends <see cref="PdfProgressStage.Writing"/>, once the objects and the trailer's streams are written.</summary>
    private void EndWriting() => _reader.Monitor.End(_written);

    private void NoteDangling(PdfObjectId id)
    {
        if (_dangling++ == 0)
        {
            _firstDangling = id;
        }
    }

    private void ReportDangling(PdfDiagnostics diagnostics)
    {
        if (_dangling > 0)
        {
            diagnostics.Warn(
                PdfDiagnosticCode.WriteDanglingReference,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_dangling} {(_dangling == 1 ? "reference names" : "references name")} nothing the document can read — the first {_firstDangling.Number} {_firstDangling.Generation} R, which resolves through no document —, left out of the dictionaries that held them and written null elsewhere."));
        }
    }

    /// <summary>
    /// The map a revision's trailer is written through when it holds a direct stream: each reference written as it is, as
    /// the trailer's are, and each stream as the object <see cref="WriteTrailerStreams"/> wrote it as.
    /// </summary>
    private sealed class TrailerStreams : IPdfReferenceMap
    {
        /// <summary>The object each stream of the trailer was written as, by identity, as the serializer meets it again.</summary>
        public Dictionary<PdfStream, PdfObjectId> Ids { get; } = new(ReferenceEqualityComparer.Instance);

        /// <inheritdoc/>
        public bool TryMap(PdfReference reference, out PdfObjectId mapped)
        {
            mapped = reference.Id;
            return true;
        }

        /// <inheritdoc/>
        public bool TryMap(PdfObjectId id, out PdfObjectId mapped)
        {
            mapped = id;
            return true;
        }

        /// <inheritdoc/>
        /// <remarks>Never called: <see cref="TryMap(PdfReference, out PdfObjectId)"/> maps every reference.</remarks>
        public PdfObjectId MapNothing(PdfObjectId id) => default;

        /// <inheritdoc/>
        public PdfObjectId MapStream(PdfStream stream) => Ids[stream];
    }
}
