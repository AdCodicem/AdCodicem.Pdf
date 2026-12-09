using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    private void Initialize()
    {
        DetectHeader();

        // The startxref of the tail is recorded even where the chain is read from elsewhere, so that a validation reports the
        // one a revision's view finds — the previous revision's, stale — rather than a missing one (#721).
        var found = FindStartXRef();
        var startXref = StartXRefOverride == RebuildIndex ? -1 : StartXRefOverride >= 0 ? StartXRefOverride : found;
        _structure.ChainReadFrom = StartXRefOverride >= 0 ? StartXRefOverride : -1;
        bool chainRead;
        _readingChain = true;

        try
        {
            // The chain is read a section at a time, each a unit of the indexing, their number known once the last is read.
            _monitor.Start(PdfProgressStage.Indexing, -1);
            chainRead = startXref >= 0 && TryReadXRefChain(startXref);
            _monitor.End(_structure.Sections.Count);
        }
        finally
        {
            _readingChain = false;
            _readWhileChainIsRead = null;
            _cutWhileChainIsRead = null;
            _refusedNumbers = null;
            _refusedOrder = null;
            ReleaseRefusedRanges();
            _rowsLost = null;
            _rowsNotedAt = null;
            _streamsPassedOver = null;
            _sectionsReadAt.Clear();
            _sectionsReadAt.TrimExcess();
            _sectionsByNumberEnd.Clear();
            _sectionsByNumberEnd.TrimExcess();
        }

        if (!chainRead)
        {
            // A rebuild reads every object again, and loads none the chain read through.
            _chainValuesCut = null;
            Repair();
            return;
        }

        _structure.ChainRead = true;
        _structure.TrailerRead = Trailer.Count > 0;
        _structure.SizeAsWritten = Trailer.GetRaw(PdfName.Size);
        _structure.RootAsWritten = Trailer.GetRaw(PdfName.Root);
        CheckDeferredLengths();
        ReachChainValuesCut();

        if (!HasUsableRoot())
        {
            _structure.RootUsable = false;
            _structure.RootResolved = _structure.RootAsWritten is PdfReference root ? root.Resolve() : null;
            _structure.RootResolvedByChain = !_repaired;
            _structure.RootChainCut =
                _structure.RootAsWritten is PdfReference chained && _structure.RootResolved is PdfNull && IsChainCut(chained.Id, out var loopsBackTo)
                    ? DescribeChainCut(loopsBackTo)
                    : null;
            _structure.RootHiddenByGuard = RootHiddenByGuard();
            _structure.RootCutByGuard = RootCutByGuard();

            // Resolving /Root may itself have rebuilt the index — its object was neither where its entry said nor
            // near it —, and the rebuild looked for the catalog in the rebuilt index. A catalog a guard cut is taken as
            // read: what it lacks may lie past the cut, and another found for it would be the reader's guess; so is one a
            // guard left out of the index, which reads as null until the guard is lifted (#175).
            if (!_repaired && !_structure.RootCutByGuard && !RootLeftOutByGuard())
            {
                RecoverCatalog();
            }
        }
    }

    /// <summary>
    /// Reads, once the chain is read, the <c>/Length</c> of each cross-reference stream the chain read without it, and
    /// reports one that is no length, one the data does not confirm, and one that gives data past the <c>endstream</c> the
    /// chain took the data up to (#182).
    /// </summary>
    /// <remarks>
    /// The <c>/Length</c> is loaded as any object is: what that load finds or changes comes after the chain's index is
    /// copied (<see cref="PreserveChainIndex"/>) — but where it reaches a guard on the header of the object its entry
    /// places, which it stops at, as <see cref="ReachChainValuesCut"/> does: nothing near the entry searched, nothing
    /// rebuilt, the length the guard's (#292). A length the <c>endstream</c> the chain stopped at confirms — the white
    /// space before it counted, or not all of it — is the stream's own, as the parser takes it for any stream, and says
    /// nothing; so is one the data was taken again to, the section's own row placing it (<see cref="RetakeDeferred"/>).
    /// One that leaves out the carriage return the data the chain took ends in makes that byte the end-of-line's, as a
    /// length that is no length does, the stream then parsed as any such stream: what decoding the data reported is made
    /// again without it (<see cref="DecodeAgainAtLength"/>), the rows read with it standing (#288, #402). One confirmed by an
    /// <c>endstream</c> past it gives data the chain did not read, rows included — the section's row for the
    /// <c>/Length</c> among them, or one that does not stand —: they are not read again, and the report says so, but what
    /// decoding the data reported is made again at the length, as a load of the stream reports it (#401). The stream is not
    /// parsed again, and each is reported once.
    /// </remarks>
    private void CheckDeferredLengths()
    {
        if (_deferredLengths is null)
        {
            return;
        }

        foreach (var (dataStart, deferred) in _deferredLengths)
        {
            var reentries = _reentries;
            var (number, generation) = (deferred.Length.Number, deferred.Length.Generation);
            string? message = null;
            PdfObject value;
            PdfObject resolved;
            bool leftByGuard;

            // The /Length is a value the chain read with, loaded as the chain's own: the load stops at a header a guard cuts
            // where its entry places it, as for the objects the chain's values led to (ReachChainValuesCut, #292).
            _loadingChainValues = true;

            try
            {
                value = GetObject(deferred.Length);

                // The chain is resolved as the parse resolves a /Length, the one it names counted among the references a
                // resolution follows (#173): the object it leads to is read before it is asked whether a guard cut it, and
                // what it holds is what is judged.
                resolved = value is PdfReference next ? next.ResolveThrough(PdfReference.MaxChainLength - 1, new PdfReference(deferred.Length, _referenceSource)) : value;

                // A /Length a guard cut or left out of the index — or the object a chain of references from it leads to — is
                // unknown, not wrong: the guard's report says why, and what the cut left of it, null or an integer it left
                // whole, is none the file gave (#224).
                leftByGuard = LeftByGuard(new PdfReference(deferred.Length, _referenceSource));
            }
            finally
            {
                _loadingChainValues = false;
            }

            if (leftByGuard)
            {
                continue;
            }

            if (resolved.AsInteger() is not { } length || length is < 0 or > int.MaxValue)
            {
                // The link of a chain that names a generation its object does not carry is the one the file lacks (#185).
                var target = new PdfReference(deferred.Length, _referenceSource).Target();
                var presence = value is PdfNull && reentries != _reentries ? ObjectPresence.Unproduced
                    : NamesAnotherGeneration(target) ? ObjectPresence.Missing
                    : GetReferencePresence(deferred.Length);
                (number, generation) = presence == ObjectPresence.Missing && NamesAnotherGeneration(target) ? (target.Number, target.Generation) : (number, generation);
                var held = presence switch
                {
                    ObjectPresence.Missing => "which the file lacks",
                    ObjectPresence.Unproduced => "which could not be read",
                    _ when resolved is PdfNull && new PdfReference(deferred.Length, _referenceSource).ReachesNoValue() => ChainReachesNoValue,
                    _ => "which holds " + DescribeValue(resolved) + ", not a length",
                };
                message = string.Create(
                    CultureInfo.InvariantCulture,
                    $"The /Length of cross-reference stream {deferred.Stream} names object {number} {generation}, {held}; the chain took its data up to its endstream, after {CountText.Bytes(deferred.Taken)}.");

                // A stream whose length is no length is parsed as any such stream, its end-of-line before its endstream
                // stripped, a carriage return included: its data, decoded so, reports as the stream does (#402).
                if (EndsInCarriageReturn(deferred.Read))
                {
                    DecodeAgainAtLength(deferred, deferred.Taken - 1);
                }
            }
            else if (LeavesOutCarriageReturn(dataStart, deferred.Taken, length))
            {
                DecodeAgainAtLength(deferred, (int)length);
            }
            else if (length != deferred.Taken)
            {
                var stopped = EndStreamAfter(dataStart + deferred.Taken);

                if (((IPdfStreamDataProvider)this).CheckEndStream(dataStart + length) is null)
                {
                    message = string.Create(CultureInfo.InvariantCulture, $"The stream declared {CountText.Bytes(length)} but ended after {deferred.Taken}.");
                }
                else if (dataStart + length > stopped)
                {
                    // The data runs past where the chain stopped: decoded at its length, it reports as the stream does when
                    // it is loaded, the rows read standing (#401).
                    DecodeAgainAtLength(deferred, (int)length);
                    message = string.Create(
                        CultureInfo.InvariantCulture,
                        $"The /Length of cross-reference stream {deferred.Stream} gives {CountText.Bytes(length)}, which an endstream confirms; the chain, which could not read it, took the data up to an endstream {CountText.Bytes(deferred.Taken)} in, and read no row past it.");
                }
            }

            if (message is not null && _lengthFaultsReported.Add(dataStart))
            {
                _diagnostics.RecordWarning(PdfDiagnosticCodes.StreamLengthInvalid, message, dataStart);
            }
        }
    }

    /// <summary>
    /// Decodes again, at <paramref name="length"/>, the data of the cross-reference stream <paramref name="deferred"/> holds,
    /// which the chain took up to an <c>endstream</c> without its <c>/Length</c>: what decoding the data as taken reported is
    /// withdrawn from the document's diagnostics, and what decoding it at the length reports takes its place, as for the
    /// stream's direct twin and for a load of the stream (#288, #401, #402). The diagnostics are not handed out yet, the
    /// document opening (<see cref="PdfDiagnostics.WithdrawDecodingReports"/>).
    /// </summary>
    /// <remarks>
    /// The reports stand as they were where the data was cut, or its end hidden, by a guard, whose end is the guard's, and
    /// where the data at the length holds fewer whole rows than the chain read from it, the reports then describing the rows
    /// the index holds. A guard's report is never withdrawn: the guard was reached. The decoding at the length is first made
    /// apart, under guards that neither throw nor report: where it reaches a guard the decoding as taken did not, what it
    /// reports is left to a load of the stream, which reaches the guard as the caller asked.
    /// </remarks>
    private void DecodeAgainAtLength(DeferredLength deferred, int length)
    {
        var taken = deferred.Read;

        if (taken.Data.CutByGuard || taken.Data.EndHidden)
        {
            return;
        }

        // Each decoding is made apart, to know what it reports: the reports are the document's to hold once each, whatever the
        // data the stream was decoded from, and only their messages tell them apart (#144).
        var first = new PdfDiagnostics { Capacity = int.MaxValue };
        _ = Filters.PdfFilterPipeline.Decode(taken, first);

        // Data past MaxStreamLength is the guard's to cut, where a load of the stream reaches it, as for a guard on decoding.
        if (length > _guard.Bound(PdfLimit.StreamLength))
        {
            _ = _diagnostics.WithdrawDecodingReports(first);
            return;
        }

        var apart = new PdfDiagnostics { Capacity = int.MaxValue };
        var decoded = Filters.PdfFilterPipeline.Decode(new PdfStream(taken.Dictionary, new FileStreamData(this, taken.Data.Position, length, _guard.Apart())), apart);

        if (deferred.Row > 0 && decoded.Length / deferred.Row < deferred.RowsRead)
        {
            return;
        }

        var at = _diagnostics.WithdrawDecodingReports(first);

        foreach (var entry in apart)
        {
            if (entry.Code.StartsWith("limit.", StringComparison.Ordinal) && !first.Contains(entry))
            {
                return;
            }
        }

        var count = _diagnostics.Count;
        var data = ((IPdfStreamDataProvider)this).Create(taken.Data.Position, length);
        _ = Filters.PdfFilterPipeline.Decode(new PdfStream(taken.Dictionary, data), _diagnostics);
        _diagnostics.MoveRecordedSince(count, at);
    }

    /// <summary>
    /// Forgets the objects read through since <see cref="_chainValuesCut"/> held <paramref name="mark"/> of them, which a
    /// place the section may have been moved to, and that the search does not take, led to: what the place read through is
    /// not kept, and a value the chain keeps that leads to one of them reads it anew, for it to be loaded once the chain is
    /// read. What the place's reading reported is not this method's to drop (<see cref="TryRelocateXRefSection"/>).
    /// </summary>
    private void ForgetReadThrough(int mark)
    {
        if (_chainValuesCut is not { } cut)
        {
            return;
        }

        for (var i = mark; i < cut.Count; i++)
        {
            _readWhileChainIsRead?.Remove(cut[i]);
        }

        cut.RemoveRange(mark, cut.Count - mark);
    }

    /// <summary>
    /// Loads, once the chain is read, each object a guard cut that a cross-reference stream's value led to, which the chain
    /// ended at or read through: the guard is reached, and reported, where a load reaches it — and thrown, when the caller
    /// asked for it —, as for a <c>/Length</c> read once the chain is (#263).
    /// </summary>
    /// <remarks>
    /// A load that reaches the guard on the object's header, where its entry places it, stops there, as the chain did: it
    /// looks for nothing near the entry, rebuilds nothing, and keeps no null, the object marked cut. A later read of the
    /// object, or a validation, reads it as any read does, which may search near the entry and rebuild the index, and what
    /// it reads decides whether the object is cut (<see cref="TryParseWhereEntryPlaces"/>, #292).
    /// </remarks>
    private void ReachChainValuesCut()
    {
        if (_chainValuesCut is not { } cut)
        {
            return;
        }

        _chainValuesCut = null;
        _loadingChainValues = true;

        try
        {
            foreach (var id in cut)
            {
                GetObject(id);
            }
        }
        finally
        {
            _loadingChainValues = false;
        }
    }

    /// <summary>
    /// Gives where the <c>endstream</c> keyword starts that the white space and comments at <paramref name="position"/>
    /// lead to, or <paramref name="position"/> itself when none follows them.
    /// </summary>
    /// <remarks>
    /// The chain took the data up to the keyword, the line feed before it left out — a carriage return before it is the
    /// data's, a row's last byte or the end-of-line's as the length says (#220) —: a keyword that follows that line feed,
    /// or follows <paramref name="position"/> at once, is read where it lies, so that where it starts does not hang on what
    /// the document's searches for <c>endstream</c> may still read. Spent, they would give no answer, and a length that
    /// counts the end-of-line would be taken for one past the keyword (#293).
    /// </remarks>
    private long EndStreamAfter(long position)
    {
        // The chain took the data from within the file, up to a keyword the file holds: the read starts inside it.
        Span<byte> bytes = stackalloc byte[StreamEnds.EndStreamKeyword.Length + 1];
        var head = bytes[.._source.Fill(position, bytes[..(int)Math.Clamp(_source.Length - position, 0, bytes.Length)])];
        var endOfLine = head.StartsWith("\n"u8) ? 1 : 0;

        if (head[endOfLine..].StartsWith(StreamEnds.EndStreamKeyword))
        {
            return position + endOfLine;
        }

        var at = NextSignificant(position);
        Span<byte> keyword = stackalloc byte[StreamEnds.EndStreamKeyword.Length];
        var read = at < 0 || at >= _source.Length ? 0 : _source.Fill(at, keyword[..(int)Math.Min(keyword.Length, _source.Length - at)]);
        return keyword[..read].SequenceEqual(StreamEnds.EndStreamKeyword) ? at : position;
    }

    /// <summary>
    /// A cross-reference stream's <c>/Length</c> the chain could not read: the object it names, the stream as the chain read
    /// it, its data taken up to an <c>endstream</c>, and the stream's own number.
    /// </summary>
    private readonly record struct DeferredLength(PdfObjectId Length, PdfStream Read, int Stream)
    {
        /// <summary>Gets how many bytes of data the chain took.</summary>
        public int Taken => Read.Data.Length;

        /// <summary>Gets how long a row of the section is; 0 where the data holds none whole.</summary>
        public int Row { get; init; }

        /// <summary>Gets how many rows the chain read from the data.</summary>
        public long RowsRead { get; init; }
    }

    /// <summary>
    /// Looks for the catalog among the objects the chain indexed, the trailer's <c>/Root</c> leading to none, and
    /// rebuilds the index only when none of them is one.
    /// </summary>
    /// <remarks>
    /// A broken <c>/Root</c> says nothing against the index: the objects are where the chain says. Keeping the index
    /// keeps what an incremental update superseded superseded, which a rebuild — the last definition in the file
    /// winning — does not always manage. Nor does a candidate <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> cut
    /// say anything against it: the search reads such candidates again before the index is rebuilt (<see cref="FindCatalog"/>).
    /// </remarks>
    private void RecoverCatalog()
    {
        var reached = FindCatalog();

        if (!HasUsableRoot() && !_repaired && !RootHiddenByGuard())
        {
            Repair();
        }

        reached?.Throw();
    }

    /// <summary>
    /// Determines whether <c>/Root</c> names an object the index lacks because a guard stopped it short: the catalog lies
    /// past the cut, and reads as null until the guard is lifted, as any object there does. A <c>/Root</c> that names an
    /// object the index holds, or none, says the file is damaged.
    /// </summary>
    /// <remarks>
    /// So is a <c>/Root</c> the trailers lack where a guard kept one of them from being read whole: it may lie past the cut, or
    /// in an older trailer the chain stopped short of.
    /// </remarks>
    private bool RootHiddenByGuard() => Trailer.GetRaw(PdfName.Root) switch
    {
        PdfReference => RootLeftOutByGuard(),
        null => _structure.TrailersHiddenByGuard,
        _ => false,
    };

    /// <summary>
    /// Gets a value indicating whether the trailer lacks <c>/Root</c> where <see cref="PdfReaderLimits.MaxTrailerLength"/> cut
    /// a cross-reference stream's dictionary the rebuild merged: the newest revision's <c>/Root</c> may lie past the cut, and
    /// the rebuild looks for no catalog in its place (#355) — where a guard cut the chain's trailers, the opening looks for
    /// one among the objects the chain indexed all the same (<see cref="RecoverCatalog"/>), a disagreement left open.
    /// </summary>
    private bool RootHiddenInRebuild => _trailerCutInRebuild && Trailer.GetRaw(PdfName.Root) is null;

    /// <summary>
    /// Determines whether <c>/Root</c>, resolved — through a chain of references too —, names an object a guard left out of
    /// the index: the catalog, which reads as null until the guard is lifted, rather than looked for among the objects the
    /// index holds — any found there is another object than the one <c>/Root</c> names, which an update may have superseded
    /// (#175).
    /// </summary>
    private bool RootLeftOutByGuard() => Trailer.GetRaw(PdfName.Root) is PdfReference root && HiddenByGuard(root.Target().Number);

    /// <summary>
    /// Determines whether <c>/Root</c>, resolved, names an object a guard cut: it may be the catalog, its <c>/Type</c> or its
    /// <c>/Pages</c> past the cut, and it is taken for the catalog as read, until the guard is lifted, rather than looked
    /// for elsewhere — a search could take a catalog an update superseded, and a rebuild would scan the file for what the
    /// guard's report already names (ADR 34).
    /// </summary>
    /// <remarks>A catalog written in a trailer a guard cut, rather than referred to, is so cut (#175).</remarks>
    private bool RootCutByGuard() => Trailer.GetRaw(PdfName.Root) is PdfReference root
        ? IsCutAtLimit(root.Target().Number)
        : IsWrittenInCutTrailer(PdfName.Root);

    /// <summary>
    /// Merges the trailer of <paramref name="section"/> into the document's, keeping it apart when one of the reader's limits
    /// cut it: the chain ends there, and a value the document's trailer takes from it may lie past the cut in part.
    /// </summary>
    private void MergeSectionTrailer(PdfDictionary trailer, XRefSectionRecord section)
    {
        if (section.TrailerCutByLimit)
        {
            _cutTrailer = trailer;
        }

        _xref.MergeTrailer(trailer);
    }

    /// <summary>
    /// Determines whether the trailer's <paramref name="key"/> is a value written in a trailer one of the reader's limits
    /// cut — a catalog written there rather than referred to —, which it was read only as far as the limit let it be: what
    /// it lacks may lie past the cut. A reference is whole, and the object it names judged as it was read.
    /// </summary>
    internal bool IsWrittenInCutTrailer(PdfName key) =>
        _cutTrailer?.GetRaw(key) is { } value and not PdfReference && ReferenceEquals(Trailer.GetRaw(key), value);

    /// <summary>
    /// Determines whether <paramref name="trailer"/> names an older section of the chain — through <c>/Prev</c>, or a
    /// hybrid table's stream through <c>/XRefStm</c>, which a cross-reference stream's dictionary does not name —, whose
    /// trailer a chain that ends at it leaves unread: an offset in the file the chain has not reached, by the offsets it
    /// <paramref name="visited"/> or where it read a section (<see cref="ReachedBefore"/>), read as
    /// <see cref="SectionOffset"/> reads it.
    /// </summary>
    private bool NamesOlderSection(PdfDictionary trailer, bool stream, HashSet<long> visited) =>
        NamesSection(trailer.GetRaw(PdfName.Prev), visited) ||
        (!stream && NamesSection(trailer.GetRaw(PdfName.XRefStm), visited));

    /// <summary>
    /// Determines whether <paramref name="value"/>, a <c>/Prev</c> or an <c>/XRefStm</c>, names a section the chain has
    /// not read: an offset in the file it has not reached (<see cref="ReachedBefore"/>) — where it read a section found
    /// moved too, which a section the chain ends at may name in a loop (#264) —; or a reference, or a chain of them, that
    /// leads to what the guard that ended the chain hides (<see cref="LeadsPastIndex"/>). One that leads elsewhere reads as a
    /// whole read reads it, rows read first winning.
    /// </summary>
    private bool NamesSection(PdfObject? value, HashSet<long> visited) =>
        LeadsPastIndex(value, out var read) ||
        (read?.AsInteger() is { } offset and >= 0 && IsInFile(PositionOf(offset)) && !ReachedBefore(offset, visited));

    /// <summary>
    /// Follows <paramref name="value"/> through a chain of references, each read where a section already read places it,
    /// as many as a resolution follows, and determines whether the chain leads to what a guard hides: an object that runs
    /// past <see cref="PdfReaderLimits.MaxObjectLength"/>, or one whose number the index read so far lacks, no section refused
    /// — a row it refused, or the numbers a newer section that lost rows refused to the older sections' rows
    /// (<see cref="RefusedToOlderRows"/>) —, and whose row may be among those a guard left unread. <paramref name="read"/> is
    /// where the chain ends: null at a link that reads as nothing, or past the links a resolution follows, where a whole read
    /// finds no value either.
    /// </summary>
    private bool LeadsPastIndex(PdfObject? value, out PdfObject? read)
    {
        for (var link = 0; value is PdfReference reference && link < PdfReference.MaxChainLength; link++)
        {
            value = ReadWithoutLoading(reference.Id);

            if (value is null)
            {
                // Object 0 is never read, and a number the chain refused is never placed: no row past a guard changes either.
                // Nor does one a newer section that lost rows refused to the older sections' rows — those past the guard
                // among them —, a cross-reference stream it went on past, or one it kept read only in part (#208, #210); the
                // section the guard stopped refuses what it lost once this is judged, its own rows past the guard placing it
                // as read whole. An object a guard cut is the guard's, whatever row placed it.
                var number = reference.Id.Number;
                read = null;
                return number > 0 && _refusedNumbers?.ContainsKey(number) != true &&
                    (_cutWhileChainIsRead?.ContainsKey(reference.Id) == true ||
                        (!_xref.TryGet(number, out _) && !RefusedToOlderRows(number) && MayBeLeftUnread(number)));
            }
        }

        read = value is PdfReference ? null : value;
        return false;
    }

    /// <summary>
    /// Determines whether a row a guard left unread in the section just read may number object <paramref name="number"/>:
    /// any row of a table may, and of a cross-reference stream, only those its <c>/Index</c> or <c>/Size</c> declares past
    /// where the guard stopped it.
    /// </summary>
    private bool MayBeLeftUnread(int number)
    {
        if (_rowsLeftUnread is not { } rows)
        {
            return true;
        }

        for (var i = 0; i + 1 < rows.Length; i += 2)
        {
            if (number >= rows[i] && number - rows[i] < rows[i + 1])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a guard keeps object <paramref name="number"/> from the reader: it stopped the index short of
    /// the file, and the index lacks the object, or holds it in an object stream it lacks.
    /// </summary>
    private bool HiddenByGuard(int number) =>
        IndexStoppedByGuard &&
        (!_xref.TryGet(number, out var entry) ||
            (entry.Kind == XRefEntryKind.Compressed && !_xref.TryGet(entry.ObjectStreamNumber, out _)));

    private void DetectHeader()
    {
        using var window = _source.GetWindow(0, (int)Math.Min(HeaderSearchLength, _source.Length));
        var span = window.Memory.Span;
        var index = span.IndexOf(HeaderMarker);

        if (index < 0)
        {
            // Nothing is rebuilt for it: the offsets the file gives are counted from its first byte, as from a header
            // there. An empty source has no first byte to point at.
            _diagnostics.RecordRepair(
                PdfDiagnosticCodes.HeaderMissing,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The file has no PDF header (%PDF-) in its first {HeaderSearchLength} bytes; its offsets were counted from its first byte."),
                _source.Length > 0 ? 0 : -1);
            return;
        }

        _structure.HeaderPosition = index;

        if (index > 0)
        {
            // Bytes before the header shift every offset in the file by the same amount.
            _headerOffset = index;
            _diagnostics.RecordRepair(
                PdfDiagnosticCodes.XRefOffsetAdjusted,
                string.Create(CultureInfo.InvariantCulture, $"The PDF header starts {CountText.Bytes(index)} into the file; offsets were shifted accordingly."),
                index);
        }

        // What follows %PDF- runs to the white space, the comment or the end of the file that ends it, and names a version
        // only when it is one digit, a period and one digit (ISO 32000-1, 7.5.2): 1.4.5.6, 1.7abc and 14 name none. Text
        // the window cuts names none either, what follows it being unknown; the window bounds what is kept of it.
        var versionStart = index + HeaderMarker.Length;
        var versionEnd = versionStart;
        while (versionEnd < span.Length && !PdfCharacters.IsWhitespace(span[versionEnd]) && span[versionEnd] != (byte)'%')
        {
            versionEnd++;
        }

        var written = span[versionStart..versionEnd];
        _structure.HeaderVersion = System.Text.Encoding.Latin1.GetString(written);
        _structure.HeaderVersionCut = versionEnd == span.Length && span.Length < _source.Length;

        if (written is [>= (byte)'0' and <= (byte)'9', (byte)'.', >= (byte)'0' and <= (byte)'9'] &&
            !_structure.HeaderVersionCut)
        {
            _headerVersion = _structure.HeaderVersion;
        }
    }

    /// <summary>
    /// Works out the version the file declares: its header's, or its catalog's <c>/Version</c> when that is later (ISO
    /// 32000-1, 7.5.2 and 7.7.2); none when the header names none, whatever the catalog says.
    /// </summary>
    /// <remarks>
    /// A catalog's <c>/Version</c> is written as the header's is, one digit, a period and one digit; any other value, or
    /// a catalog the reader cannot read — one in an object stream of an encrypted document —, leaves the header's. The
    /// catalog is the one the document opened with: worked out once, the version does not move as more is read.
    /// </remarks>
    private string? DeclaredVersion()
    {
        if (_headerVersion is not { } header)
        {
            return null;
        }

        return Trailer.GetDictionary(PdfName.Root)?.GetName(PdfName.Version)?.Value is
            [>= '0' and <= '9', '.', >= '0' and <= '9'] catalog && string.CompareOrdinal(catalog, header) > 0
            ? catalog
            : header;
    }

    private long FindStartXRef()
    {
        var length = (int)Math.Min(TailSearchLength, _source.Length);
        if (length <= 0)
        {
            return -1;
        }

        using var window = _source.GetWindow(_source.Length - length, length);
        var span = window.Memory.Span;
        var index = span.LastIndexOf(StartXRefKeyword);

        if (index < 0)
        {
            return -1;
        }

        _structure.StartXRefPosition = window.Offset + index;

        var lexer = new PdfLexer(span, index + StartXRefKeyword.Length);
        var token = lexer.Read();

        if (token.Kind == PdfTokenKind.Integer && token.Integer >= 0)
        {
            _structure.StartXRef = token.Integer;
            return token.Integer;
        }

        return -1;
    }
}
