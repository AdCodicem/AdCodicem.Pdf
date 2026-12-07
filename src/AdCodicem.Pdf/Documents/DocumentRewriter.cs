using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Writes a document anew from its trailer (M03, *Full rewrite*): every object reachable from <c>/Root</c> and <c>/Info</c>,
/// renumbered in the order it is met, its streams copied as they are encoded, then a classic table and a trailer.
/// </summary>
/// <remarks>
/// <para>
/// A number is reserved when a reference to the object is first written, and the object written when its turn comes, in
/// the order of the numbers: what waits is the identifiers the file names, never the objects, which the reader reads again
/// when their turn comes, whatever its cache let go of. References are met depth first, in dictionary and array order,
/// within each object. Nothing is changed that the caller did not change, but for what a rewrite must: a catalog
/// <c>/Version</c> lower than the header written is removed (#240), and a reference to nothing is left out of the dictionary
/// that holds it, as an entry whose value is null is no entry (ISO 32000-1, 7.3.7), or written <c>null</c> where an array
/// or an object's value holds it.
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
/// </remarks>
internal sealed class DocumentRewriter : IPdfReferenceMap
{
    /// <summary>The bytes of a stream's data copied at a time: 1 MB.</summary>
    internal const int CopyBufferLength = 1024 * 1024;

    private static readonly PdfName Linearized = PdfName.Get("Linearized");

    private readonly PdfDocument _document;
    private readonly PdfFileReader _reader;
    private readonly PdfWriter _writer;
    private readonly PdfDiagnostics _diagnostics;

    /// <summary>The caller's edits (ADR 59), which the rewrite applies, or null when there are none.</summary>
    private readonly PdfChangeSet? _changes;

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

    /// <summary>The object the trailer's <c>/Info</c> names, which the plan's information dictionary is written in place of.</summary>
    private PdfObjectId _infoSource;

    /// <summary>
    /// The reference the catalog is written with as its <c>/Metadata</c> when the plan adds a packet, known by its identity:
    /// mapped as the serializer meets it, as a reference read from the file is, so that the packet's number and place are
    /// those a save of the file written gives it again.
    /// </summary>
    private readonly PdfReference _packetReference = new(new PdfObjectId(1, 0));

    /// <summary>The identifier the added packet was given, once the serializer met <see cref="_packetReference"/>.</summary>
    private PdfObjectId _packetId;

    /// <summary>The number of the information dictionary the plan leaves out, which is not counted dropped; -1 for none.</summary>
    private int _droppedInfo = -1;

    private int _dangling;
    private PdfObjectId _firstDangling;

    private DocumentRewriter(PdfDocument document, PdfWriter writer, PdfDiagnostics diagnostics, int cuts, MetadataPlan metadata)
    {
        _metadata = metadata;
        _document = document;
        _reader = document.Reader;
        _writer = writer;
        _diagnostics = diagnostics;
        _changes = document.Changes;
        _cuts = cuts;
    }

    /// <summary>Writes <paramref name="document"/> anew into <paramref name="output"/>.</summary>
    /// <exception cref="PdfEncryptedException">The document is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// The document is signed, and <see cref="PdfSaveOptions.AllowInvalidatingSignatures"/> is not set.
    /// </exception>
    /// <exception cref="PdfWriteException">The document has no catalog, or an object holds a value no file holds.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The save decoded again the object streams the reader let go past <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>.
    /// </exception>
    /// <exception cref="IOException">The source ended before a stream's data: the file changed since it was read.</exception>
    public static PdfSaveResult Rewrite(PdfDocument document, Stream output, PdfSaveOptions options)
    {
        if (document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: saving it needs the file key to write its strings and streams back, which the library cannot use yet.");
        }

        // The index is settled first, as a validation settles it: no read the rewrite makes rebuilds it midway, and two saves
        // of one document, whatever was read between them, see the same index.
        var reader = document.Reader;
        reader.SettleIndex();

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
            var signatures = FindSignatures(document);
            ThrowIfCut(reader, cuts);

            if (signatures.Count > 0 && !options.AllowInvalidatingSignatures)
            {
                throw new PdfSignatureInvalidationException(string.Create(
                    CultureInfo.InvariantCulture,
                    $"The document holds {(signatures.Count == 1 ? $"a signature, {signatures[0]}," : $"{signatures.Count} signatures, the first {signatures[0]},")} which a full rewrite invalidates by rewriting the bytes {(signatures.Count == 1 ? "it covers" : "they cover")}: set PdfSaveOptions.AllowInvalidatingSignatures to rewrite it all the same."));
            }

            foreach (var signature in signatures)
            {
                diagnostics.Add(
                    PdfDiagnosticSeverity.ConformanceLoss,
                    PdfDiagnosticCodes.WriteSignatureInvalidated,
                    $"The full rewrite invalidated {signature}, as PdfSaveOptions.AllowInvalidatingSignatures allowed.");
            }

            // The version is worked out before the header, the first bytes written: the rows read only what the save knows
            // before it writes an object. A rewrite writes classic tables, so no cross-reference stream raises it (slice 4).
            var resolved = PdfVersionRequirements.Resolve(document, options.Version, crossReferenceStreams: false, diagnostics);
            var version = PdfVersionRequirements.Format(resolved);
            ThrowIfCut(reader, cuts);

            // What the save writes of the metadata depends on the version (ADR 40), and is worked out before the first object:
            // a packet that changes is written in place of the file's, or added to the catalog.
            var metadata = MetadataPlanner.Plan(document, resolved, diagnostics);
            ThrowIfCut(reader, cuts);

            // The writer refuses what nests past the bound the reader read under, but for the trailer it builds itself, whose
            // /ID array needs a depth of 2 whatever bound the caller set.
            using var writer = new PdfWriter(output, version, Math.Max(2, reader.Guard.Bound(PdfLimit.NestingDepth)));
            new DocumentRewriter(document, writer, diagnostics, cuts, metadata).Write(version, options.DocumentId);
            return new PdfSaveResult(writer.Position, version, PdfSaveMode.FullRewrite, writer.Count, diagnostics);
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
    private static void ThrowIfCut(PdfFileReader reader, int cuts)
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
    private static List<string> FindSignatures(PdfDocument document)
    {
        document.BeginFileRead();

        try
        {
            return SignatureFinder.Find(document.Catalog);
        }
        finally
        {
            document.EndFileRead();
        }
    }

    /// <inheritdoc/>
    public bool TryMap(PdfReference reference, out PdfObjectId mapped)
    {
        var id = reference.Id;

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

        if (_numbers.TryGetValue(id, out mapped))
        {
            return true;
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
        _pending.Add(new Pending(mapped, id, null));
        return true;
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

    private void Write(string version, PdfDocumentId? documentId)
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
            WritePending(rootId, version, buffer);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        ReportDropped();

        var first = documentId is not null ? documentId.Permanent.Span : FirstIdentifier(trailer);

        // What the rewrite read besides the objects — a stream's dictionary entries, the trailer's /ID — is read under the guard
        // too.
        ThrowIfCut(_reader, _cuts);
        _writer.Finish(written, first, documentId is not null ? documentId.Changing.Span : default);
    }

    /// <summary>
    /// Writes the trailer's <c>/Info</c> as the metadata plan has it: none, or its dictionary in place of the object the
    /// trailer names — or as an object of its own, where the trailer names none.
    /// </summary>
    private void WriteInfo(PdfDictionary trailer, PdfDictionary written)
    {
        if (_metadata.Info is not { } info)
        {
            // The dictionary the plan leaves out is no object nothing refers to: its entries went into the packet, reported.
            _droppedInfo = trailer.GetRaw(PdfName.Info) is PdfReference dropped ? dropped.Id.Number : -1;
            return;
        }

        if (trailer.GetRaw(PdfName.Info) is PdfReference reference && TryMap(reference, out var mapped))
        {
            _infoSource = reference.Id;
        }
        else
        {
            mapped = _writer.Reserve();
            _pending.Add(new Pending(mapped, default, info));
        }

        written.Set(PdfName.Info, new PdfReference(mapped));
    }

    /// <summary>
    /// Writes the objects reserved, in the order of their numbers, those met on the way included — but for the direct streams
    /// an object holds, written right after it.
    /// </summary>
    private void WritePending(PdfObjectId rootId, string version, byte[] buffer)
    {
        for (var i = 0; i < _pending.Count; i++)
        {
            var (id, source, direct) = _pending[i];
            WriteOne(id, source, direct, rootId, version, buffer);

            if (direct is not null)
            {
                // A direct value is held only until its turn.
                _pending[i] = new Pending(id, source, null);
            }

            // The direct streams the object held, and those they hold, are written now, whatever was reserved before them.
            for (var k = 0; k < _held.Count; k++)
            {
                var (streamId, _, stream) = _held[k];
                WriteOne(streamId, default, stream, rootId, version, buffer);
            }

            _held.Clear();
        }
    }

    /// <summary>Writes object <paramref name="id"/>: <paramref name="direct"/>, or else what <paramref name="source"/> names.</summary>
    private void WriteOne(PdfObjectId id, PdfObjectId source, PdfObject? direct, PdfObjectId rootId, string version, byte[] buffer)
    {
        var value = direct ?? Substitute(source) ?? Read(source);

        if (value is PdfNull && direct is null && !IsDefined(source))
        {
            // An object read as defined when its reference was mapped, which the reader cannot produce again — the
            // file changed under the document —: its number is written already, and the object is written null.
            NoteDangling(source);
        }

        switch (value)
        {
            case PdfStream stream:
                WriteStream(id, stream, buffer);
                break;
            case PdfDictionary catalog when id == rootId:
                WriteCatalog(id, catalog, version);
                break;
            default:
                _writer.WriteObject(id, value, this);
                break;
        }
    }

    /// <summary>
    /// What the metadata plan writes in place of object <paramref name="source"/>: its information dictionary, or its
    /// packet; null for an object written as the document holds it.
    /// </summary>
    private PdfObject? Substitute(PdfObjectId source)
    {
        if (_metadata.Info is { } info && _infoSource != default && source == _infoSource)
        {
            return info;
        }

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
            _writer.WriteObject(id, written, this);
        }
        else if (dropVersion)
        {
            _writer.WriteDictionary(id, catalog, [new(PdfName.Version, null)], this);
        }
        else
        {
            _writer.WriteObject(id, catalog, this);
        }
    }

    private void WriteStream(PdfObjectId id, PdfStream stream, byte[] buffer)
    {
        var length = stream.Data.Length;

        if (stream.Dictionary.GetRaw(PdfName.Length) is PdfReference indirect)
        {
            _ = _lengths.Add(indirect.Id.Number);
        }

        var body = _writer.BeginStream(id, stream.Dictionary, length, compress: false, this);
        var copied = stream.Data.CopyTo(body, buffer);

        if (copied != length && stream.Data.Position < 0)
        {
            // Data that came from no file is the caller's: a PdfStreamData of their own whose bytes and length disagree.
            throw new PdfWriteException(string.Create(
                CultureInfo.InvariantCulture,
                $"The data of the stream written as object {id.Number} gave {copied} bytes where its Length says {length}: data that came from no file gives as many bytes as its Length says."));
        }

        if (copied != length)
        {
            throw new IOException(string.Create(
                CultureInfo.InvariantCulture,
                $"The source ended {length - copied} bytes before the end of a stream's data, at byte {stream.Data.Position + copied}: the file changed since the document was read."));
        }

        _writer.EndStream();
    }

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
            PdfDiagnosticCodes.WriteCatalogVersionDropped,
            catalogVersion < header
                ? $"The catalog's /Version {declared.Value} is lower than the {version} the header names, which a reader takes: it was removed."
                : $"The catalog's /Version {declared.Value} names a version ISO 32000 does not define, which the save read as the {version} the header names: it was removed.");
        return true;
    }

    /// <summary>The input's permanent identifier, the first element of its <c>/ID</c>, or nothing.</summary>
    private static ReadOnlySpan<byte> FirstIdentifier(PdfDictionary trailer) =>
        trailer.Get(PdfName.ID) is PdfArray { Count: > 0 } id && id[0].Resolved() is PdfString { Bytes.Length: > 0 } first
            ? first.Bytes.Span
            : default;

    /// <summary>Reads object <paramref name="id"/>, refusing the save if the walks' guard cut a read on the way.</summary>
    /// <exception cref="PdfLimitExceededException">The guard cut a read.</exception>
    private PdfObject Read(PdfObjectId id)
    {
        var value = _document.GetObject(id);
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
                PdfDiagnosticCodes.WriteDanglingReference,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{_dangling} {(_dangling == 1 ? "reference names" : "references name")} an object the document does not hold, or one the reader could not produce — the first {_firstDangling.Number} {_firstDangling.Generation} R —, left out of the dictionaries that held them and written null elsewhere."));
        }

        var (dropped, linearization) = CountDropped();

        if (dropped > 0)
        {
            _diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCodes.WriteUnreferencedDropped,
                string.Create(CultureInfo.InvariantCulture, $"{dropped} {(dropped == 1 ? "object" : "objects")}, which nothing written refers to, {(dropped == 1 ? "was" : "were")} left out."));
        }

        if (linearization >= 0)
        {
            _diagnostics.Add(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCodes.WriteLinearizationDropped,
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
                if (change.Kind != PdfChangeKind.Removed && !written.Contains(change.Id.Number) && !_lengths.Contains(change.Id.Number) && change.Id.Number != _droppedInfo)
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
    private readonly record struct Pending(PdfObjectId Id, PdfObjectId Source, PdfObject? Direct);
}
