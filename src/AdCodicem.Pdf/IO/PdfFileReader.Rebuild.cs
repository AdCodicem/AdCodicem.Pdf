using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    /// <summary>
    /// Rebuilds the index by scanning the whole file for object headers and taking in what the object streams among them
    /// hold, keeping the definition of each object number the file writes last
    /// (<see cref="PdfDiagnosticCodes.ObjectRedefined"/>), and then looking for a trailer and for anything that can act as
    /// one.
    /// </summary>
    private void Repair()
    {
        if (_repaired)
        {
            return;
        }

        _repaired = true;
        _diagnostics.Repair(PdfDiagnosticCodes.XRefRebuilt, "The cross-reference index was rebuilt by scanning the file.");

        PreserveChainIndex();

        // What the rebuild sets in the trailer and merges into it — the file's /Root again for a search's guess, the
        // trailers the scan finds, a catalog it searches for — goes into a copy: a trailer a caller took before is left as
        // it was, and the next one taken is the rebuilt one (#167).
        _xref.RenewTrailer();

        // A catalog a search took is the reader's guess, which the trailer's /Root holds in place of the file's own: the
        // rebuilt index is read with the file's, which it may now serve as a catalog — whole, or cut by a guard and taken
        // as read —, and searched again only when it does not (#175).
        if (_catalogFoundAs != 0 && Trailer.GetRaw(PdfName.Root) is PdfReference guess && guess.Id.Number == _catalogFoundAs)
        {
            if (_structure.RootAsWritten is { } written)
            {
                Trailer.Set(PdfName.Root, written);
            }
            else
            {
                Trailer.Remove(PdfName.Root);
            }

            _catalogFoundAs = 0;
        }

        // What a chain a guard cut kept is kept through a rebuild that damage set off: the scan finds every header the file
        // holds, the objects the guard hid included, but not every entry the chain gave — an object stream's members it has
        // not expanded, a header it cannot read.
        Rebuild(_cutByGuard ? _chainIndex : null);
    }

    /// <summary>
    /// Runs a rebuild from its scan: empties the index, indexes the object headers and the trailers the whole file holds,
    /// and finishes the rebuild from what the scan indexed — at once, or, loads being in flight, once the outermost returns.
    /// </summary>
    /// <remarks>
    /// The source may fail to give its bytes in the scan, or in the finish run here — the one the start of a validation
    /// runs, or the document's opening —: what the rebuild reported since its scan began is withdrawn, the rebuild is left
    /// for the next read or validation to run again from the scan's start, and the failure leaves (#167). Run again from the
    /// scan rather than from a copy of the scan's index, a finish the source fails costs a sound rebuild no copy, which would
    /// take 40 bytes an entry; a finish the outermost load runs starts from the copy its loads in flight keep. A guard
    /// reached is no failure: a document opened to throw on one throws once the index is whole.
    /// </remarks>
    /// <param name="kept">The entries a chain a guard cut gave, kept through the rebuild; null when no guard cut it.</param>
    private void Rebuild(PdfXRefTable? kept)
    {
        // Taken before the scan reports anything, the mark withdraws what a rebuild the source fails reported, for the rebuild
        // run again to report it again; brought past the scan, it marks what the loads in flight report. What was reported
        // is so copied once a rebuild (#273).
        var reports = MarkReports();
        var indexFullAt = _indexFullAt;
        _indexFull = false;
        _rebuildReadsBoundedAt = _rebuildReadsReportedAt = -1;
        _xref.Clear();
        ForgetWhatWasRead();
        var redefinitions = new Redefinitions();

        try
        {
            // Indexing and loading objects can reach a guard; the scan for trailers, which loads nothing, cannot. A document
            // opened to throw on one throws once the index is whole, not half-way through rebuilding it: one abandoned mid-way
            // would leave the document unable to find the objects it had not reached. The first guard reached is the one
            // thrown.
            var reached = IndexScannedObjects(redefinitions, out var trailers);
            MergeScannedTrailers(trailers);
            ReportEncryptFoundLate();

            // A rebuild a load sets off runs with that load, and those it is part of, still in flight: the objects they are
            // loading read as null meanwhile, and so would the values an object stream among them needs, so that expanding
            // the object streams now would expand such a stream without them, or not at all. The loads in flight read
            // through the scan's index, and the rebuild is finished from it once the outermost returns, or throws, as a
            // rebuild run before them would have been: a member is not lost to the load that set the rebuild off, nor read
            // otherwise than had the rebuild run first, and the object streams are expanded once. A guard the scan reached is
            // the first this read reaches: it is thrown now, and the outermost load finishes the index before it lets the
            // exception go.
            if (_loading.Count > 0 || _objectStreamsLoading.Count > 0)
            {
                _unfinishedRebuild = new RebuildAwaitingFinish(
                    _xref.CopyEntries(), redefinitions, kept, _indexFull, _indexFullAt, BringForward(reports));
                reached?.Throw();
                return;
            }

            FinishRebuild(redefinitions, kept, reached);
        }
        catch (Exception exception) when (exception is not PdfLimitExceededException)
        {
            // The rebuild stops where the source failed it: the index holds what it had reached, and the trailer what the scan
            // had merged, until the rebuild is run again from its scan, into a copy of that trailer. Where the index filled is
            // forgotten, for the scan run again to reach it and report it.
            WithdrawReportsSince(reports);
            _indexFullAt = indexFullAt;
            _unfinishedRebuild = new RebuildAwaitingScan(kept);
            throw;
        }
    }

    /// <summary>
    /// Lets go of what the reader kept of the objects it read, and of what it noted of them, for an index a rebuild changes:
    /// each is read again, and noted again, from the rebuilt index.
    /// </summary>
    private void ForgetWhatWasRead()
    {
        ForgetThrows();
        _walkDecoded = null;
        _walkCut = null;
        _walkLoads = null;
        _cache.Clear();
        _cacheOrder.Clear();
        _carriedGenerations.Clear();
        ForgetCutReads();
        _objectStreams.Clear();
        _objectStreamsHiddenByGuard.Clear();

        // What read as null while loads were in flight was theirs, not the file's. What was noted of each object as it was
        // read is noted again as each is read from the rebuilt index — every object written directly in the file is, as the
        // rebuild is finished —: kept, a note of a definition the rebuilt index no longer serves, or of a number it no longer
        // holds, would be read as the note of the one it serves. What could not be produced is noted again as each number is
        // resolved, which every caller of GetPresence does first: cleared, the note is true before that too.
        _nullWhileDecoding.Clear();
        _unproduced.Clear();
        _cutAtLimit.Clear();
        _cutAtStop = null;
        _endObjMissing.Clear();
        _streamLengthFaults.Clear();
    }

    /// <summary>
    /// Finishes a rebuild from the index its scan made: takes in what the object streams hold, keeps the entries a chain a
    /// guard cut gave that the scan did not find, reports the definitions met again, and looks for a catalog when
    /// <c>/Root</c> leads to none.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">
    /// A guard was reached, by the scan or here, and the document was opened to throw on one: the first reached.
    /// </exception>
    private void FinishRebuild(Redefinitions redefinitions, PdfXRefTable? kept, ExceptionDispatchInfo? reached)
    {
        var expanding = ExpandObjectStreams(redefinitions);
        reached ??= expanding;

        if (kept is not null)
        {
            var merging = MergeChainIndex(kept);
            reached ??= merging;
        }

        var hiding = KeepMembersHiddenByGuard();
        reached ??= hiding;

        if (redefinitions.Count > 0)
        {
            // An updated file defines its changed objects again, so this is what most rebuilds meet: worth knowing,
            // once, rather than a report for each number.
            _diagnostics.Add(PdfDiagnosticSeverity.Information, PdfDiagnosticCodes.ObjectRedefined, redefinitions.Describe());
        }

        // The file's /Root, a search's guess having been set aside as the rebuild began, is read through the rebuilt index;
        // a guard reached reading it is held, as any reached in a rebuild, and it is then a /Root a guard cut.
        bool usable;

        try
        {
            usable = HasUsableRoot();
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
            usable = true;
        }

        // A /Root a guard cut, or left out of the rebuilt index, is taken as read, and no other is looked for. Searched even
        // when the expansion reached a guard; the first guard reached is the one thrown.
        if (!usable && !RootCutByGuard() && !RootLeftOutByGuard())
        {
            var searching = FindCatalog();
            reached ??= searching;
        }

        reached?.Throw();
    }

    /// <summary>
    /// Finishes the rebuild a load set off, now that no load is in flight, or one the source failed: the index is brought
    /// back to what the scan made, what was read meanwhile let go, and the rebuild finished as one run before the load
    /// would have been; or, the source having failed the scan, or a finish run with no load in flight, the rebuild is run
    /// again from its scan. A finish that fails — the source failing to give its bytes — leaves the rebuild to be finished
    /// again, from the scan's index, by the next read or validation; a rebuild run again from its scan, to be run so again.
    /// </summary>
    /// <remarks>
    /// The finish's loads are the rebuild's, and follow the load rule, though the load that finishes it be one the chain
    /// makes of its own values, which stops at a guard that cuts a header (<see cref="_loadingChainValues"/>): the root, a
    /// catalog candidate or an object stream it reads is no value of the chain's (#292).
    /// </remarks>
    /// <exception cref="PdfLimitExceededException">
    /// A guard was reached in finishing, and the document was opened to throw on one; the index is finished.
    /// </exception>
    private void FinishUnfinishedRebuild()
    {
        var chainValues = _loadingChainValues;
        _loadingChainValues = false;

        try
        {
            FinishUnfinishedRebuildCore();
        }
        finally
        {
            _loadingChainValues = chainValues;
        }
    }

    /// <summary>Finishes the rebuild a load set off, as <see cref="FinishUnfinishedRebuild"/> does.</summary>
    private void FinishUnfinishedRebuildCore()
    {
        var unfinished = _unfinishedRebuild!;
        _unfinishedRebuild = null;

        // A rebuild the source failed, but in a finish the outermost load ran, is run again from its scan's start, into a
        // copy of the trailer the scan merged into: a caller may have taken that one meanwhile (#167). The trailers it merged
        // are merged again, each key from the newest trailer that holds it, as they were: what it merged stands as the scan
        // run whole merges it.
        if (unfinished is not RebuildAwaitingFinish finish)
        {
            _xref.RenewTrailer();
            Rebuild(unfinished.Kept);
            return;
        }

        // What the loads in flight reported, they read through the scan's index and with each other's objects reading as
        // null: it is withdrawn, and reported again as far as the finished index's own reading reports it, as a rebuild run
        // first does (#273). Once: what is reported after a finish the source failed, before the next, stays.
        if (finish.Reports is { } reports)
        {
            WithdrawReportsSince(reports);
        }

        // A finish the source fails withdraws what it reported, which the finish run again reports. Withdrawn, the reports
        // are what the in-flight mark holds, which the withdrawal leaves as it was: it marks the finish too.
        var attempt = finish.Reports ?? MarkReports();

        _xref.Clear();

        // A catalog the finish searches for goes into a copy of the trailer too: a caller may have taken it between the
        // read that left the rebuild unfinished, its finish failed by the source, and this one (#167).
        _xref.RenewTrailer();

        foreach (var (number, entry) in finish.Scanned)
        {
            _xref.Set(number, entry);
        }

        _indexFull = finish.IndexFull;
        _indexFullAt = finish.IndexFullAt;
        ForgetWhatWasRead();

        try
        {
            FinishRebuild(finish.Redefinitions.Copy(), finish.Kept, reached: null);
        }
        catch (Exception exception) when (exception is not PdfLimitExceededException)
        {
            WithdrawReportsSince(attempt);
            _unfinishedRebuild = finish with { Reports = null };
            throw;
        }
    }

    /// <summary>
    /// Finishes the rebuild a load set off while that load's exception leaves it, which stands for the read: a guard the
    /// finish reaches afterward is left, the first guard reached being the one thrown, and a finish the source fails,
    /// whatever it throws, leaves the rebuild to the next read or validation.
    /// </summary>
    private void FinishUnfinishedRebuildAfterFailure()
    {
        try
        {
            FinishUnfinishedRebuild();
        }
        catch (PdfLimitExceededException)
        {
            // Reached after the read's own exception, which is the one thrown.
        }
        catch (Exception)
        {
            // The source failed the finish, whatever it threw — an I/O error, or what a caller's own source throws —, as the
            // rebuild's other steps take it: the rebuild is left unfinished, and finished by the next read or validation; the
            // read's own exception is the one thrown.
        }
    }

    /// <summary>
    /// Records where the document's reports stand, and what it holds as reported once, for
    /// <see cref="WithdrawReportsSince"/>. It copies what it records: it is taken as a rebuild's scan begins — brought past
    /// the scan to mark the loads in flight and their finish (<see cref="BringForward"/>) —, and as each finish after one the
    /// source failed begins: once a document, and once more for each rebuild or finish the source fails.
    /// </summary>
    private ReportsMark MarkReports() => new(
        _diagnostics.GetMarkWithDecodingReports(),
        new HashSet<long>(_lengthFaultsReported, SeededComparer.Instance),
        new HashSet<long>(_keptShortReported, SeededComparer.Instance),
        new HashSet<PdfDiagnostic>(_syntaxReported),
        new HashSet<(PdfLimit Limit, long Position)>(_limitsReached, SeededComparer.Instance),
        new HashSet<(long DataStart, int Number)>(_memberLimitsReached, SeededComparer.Instance),
        new HashSet<int>(_objectStreamsNeedingThemselves, SeededComparer.Instance),
        _objectStreamReports.Copy(),
        new HashSet<PdfObjectId>(_otherGenerationsReported),
        new HashSet<PdfObjectId>(_chainsCutReported));

    /// <summary>
    /// Brings <paramref name="mark"/> to where the document's reports stand now, for a mark nothing was withdrawn past
    /// since, so that what was reported since was only added: the copies it holds take in what was added, rather than
    /// being taken whole again — a scan reports little, while what the document had reported may be much (#273). The
    /// mark's copies are changed, and the mark given back with where the diagnostics stand now.
    /// </summary>
    private ReportsMark BringForward(ReportsMark mark)
    {
        mark.LengthFaults.UnionWith(_lengthFaultsReported);
        mark.KeptShort.UnionWith(_keptShortReported);
        mark.Syntax.UnionWith(_syntaxReported);
        mark.Limits.UnionWith(_limitsReached);
        mark.MemberLimits.UnionWith(_memberLimitsReached);
        mark.NeedingThemselves.UnionWith(_objectStreamsNeedingThemselves);
        mark.ObjectStreams.TakeIn(_objectStreamReports);
        mark.OtherGenerations.UnionWith(_otherGenerationsReported);
        mark.ChainsCut.UnionWith(_chainsCutReported);
        return mark with { Diagnostics = _diagnostics.GetMarkWithDecodingReports() };
    }

    /// <summary>
    /// Withdraws what the document reported since <paramref name="mark"/>, and forgets that it was reported: what is read
    /// again reports it again.
    /// </summary>
    private void WithdrawReportsSince(ReportsMark mark)
    {
        _diagnostics.RollBack(mark.Diagnostics);
        Restore(_lengthFaultsReported, mark.LengthFaults);
        Restore(_keptShortReported, mark.KeptShort);
        Restore(_syntaxReported, mark.Syntax);
        Restore(_limitsReached, mark.Limits);
        Restore(_memberLimitsReached, mark.MemberLimits);
        Restore(_objectStreamsNeedingThemselves, mark.NeedingThemselves);
        _objectStreamReports.RestoreFrom(mark.ObjectStreams);
        Restore(_otherGenerationsReported, mark.OtherGenerations);
        Restore(_chainsCutReported, mark.ChainsCut);
    }

    /// <summary>Brings <paramref name="set"/> back to what <paramref name="copy"/> holds.</summary>
    private static void Restore<T>(HashSet<T> set, HashSet<T> copy)
    {
        set.Clear();
        set.UnionWith(copy);
    }

    /// <summary>
    /// Takes into a rebuilt index the entries in use of <paramref name="chain"/>, the index a chain a guard cut gave, for the
    /// numbers the rebuild did not find: what the file defines last, and the scan found, wins.
    /// </summary>
    /// <returns>The exception a document opened to throw asked for, held until the index is whole; or null.</returns>
    private ExceptionDispatchInfo? MergeChainIndex(PdfXRefTable chain)
    {
        ExceptionDispatchInfo? reached = null;

        // A chain a guard cut is kept only when it was read, its first section at least.
        var position = _structure.Sections[0].Offset;

        foreach (var (number, entry) in chain)
        {
            if (entry.Kind == XRefEntryKind.Free || _xref.TryGet(number, out _))
            {
                continue;
            }

            if (HasRoomInRebuild(position, ref reached))
            {
                _xref.Set(number, entry);
            }
        }

        return reached;
    }

    /// <summary>
    /// Takes into a rebuilt index the members the chain's index places in an object stream a guard keeps from serving them,
    /// for the numbers the rebuild did not find: no header of theirs lies in the file, nor one the stream gives, and they
    /// are unread for the guard's reasons, as before the rebuild — a catalog among them is taken as read (#259).
    /// </summary>
    /// <returns>The exception a document opened to throw asked for, held until the index is whole; or null.</returns>
    private ExceptionDispatchInfo? KeepMembersHiddenByGuard()
    {
        ExceptionDispatchInfo? reached = null;

        if (_objectStreamsHiddenByGuard.Count == 0 || _chainIndex is not { } chain)
        {
            return reached;
        }

        foreach (var (number, entry) in chain)
        {
            if (entry.Kind != XRefEntryKind.Compressed ||
                !_objectStreamsHiddenByGuard.Contains(entry.ObjectStreamNumber) ||
                _xref.TryGet(number, out _))
            {
                continue;
            }

            var position = _xref.TryGet(entry.ObjectStreamNumber, out var stream) ? PositionOf(stream) : 0;

            if (HasRoomInRebuild(position, ref reached))
            {
                _xref.Set(number, entry);
            }
        }

        return reached;
    }

    /// <summary>
    /// Determines whether a rebuilt index has room for one more object number, met at <paramref name="position"/>; when it
    /// has none, reports <see cref="PdfReaderLimits.MaxIndexEntries"/> the first time, and holds the exception a document
    /// opened to throw asked for in <paramref name="reached"/>, unless one is held already: the rebuild finishes first.
    /// </summary>
    private bool HasRoomInRebuild(long position, ref ExceptionDispatchInfo? reached)
    {
        if (IndexHasRoom)
        {
            return true;
        }

        try
        {
            ReachIndexBound(position);
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
        }

        return false;
    }

    /// <summary>
    /// Merges into the trailer the trailers the scan for objects met, the newest first, so that its keys win: the dictionary
    /// after each <c>trailer</c> keyword, and the trailer keys of each cross-reference stream's dictionary — <c>/Root</c>,
    /// <c>/Encrypt</c>, <c>/Info</c> and <c>/ID</c> —, which ISO 32000-1 makes a revision's trailer (7.5.8.2), the keys that
    /// describe the stream left out (#154). The newest merged is where the rebuilt trailer lies
    /// (<see cref="TrailerLocation"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The keywords and streams merged are those the scan takes (<see cref="ScanForObjects"/>): a <c>trailer</c> keyword a
    /// load lexes as one, outside the objects the scan delimits and the comments between them, and a stream whose header the
    /// scan takes — none inside a stream's data, a string or a comment, nor at the end of a name (#171).
    /// </para>
    /// <para>
    /// What follows a keyword is parsed as the dictionary alone, and nothing is loaded (#171): a stream it introduces gives
    /// its dictionary as it was read, neither its data nor what its <c>/Length</c> names being read; a stream nested in the
    /// dictionary, which no file may write there, ends the parse at its <c>stream</c> keyword, the key that holds it and the
    /// keys after it not merged, and this is noted; a reference in the dictionary's place is none, is not followed, and is
    /// noted; any other value there is none too, and what the parse met of it is all that is noted; and the references the
    /// dictionary holds are read only as the trailer's keys that hold them are. A cross-reference stream's dictionary is
    /// parsed so too, after its header, and what its parse meets is not noted: the stream is an object, read when asked for.
    /// The merge so reaches no guard, and merges the same trailers whatever reads are in flight as it runs — the object one
    /// is loading reads as null meanwhile — and whether the document was opened to throw on a guard or not.
    /// </para>
    /// <para>
    /// A nested stream ends the parse only within the nesting the parser follows: past its 128 levels, or where the stack
    /// probe cuts sooner, the container the stream lies in or follows is skipped as any other is, which is noted as too
    /// deep (#163). A <c>stream</c> keyword left after it is a stray token to the container around it — a key a
    /// dictionary refuses, an element an array reads as null —, and what follows it is read on as that container's keys
    /// or elements, and merged (#171).
    /// </para>
    /// <para>
    /// What the merge notes goes with the faults the parse meets: kept once, and withdrawn with what the rebuild reported
    /// when the source fails it, for the rebuild run again to note it again. Every key the parse gives of the dictionary
    /// after a keyword is merged, not only the keys a trailer defines.
    /// </para>
    /// </remarks>
    private void MergeScannedTrailers(ScannedTrailers trailers)
    {
        var keywords = trailers.Keywords;
        var streams = trailers.Streams;
        var keyword = keywords.Count - 1;
        var stream = streams.Count - 1;

        // The newest trailer is the last one in the file, and its keys must win.
        while (keyword >= 0 || stream >= 0)
        {
            if (stream >= 0 && (keyword < 0 || streams[stream] > keywords[keyword]))
            {
                MergeCrossReferenceStreamTrailer(streams[stream--]);
            }
            else
            {
                MergeTrailerAfterKeyword(keywords[keyword--]);
            }
        }
    }

    /// <summary>
    /// Merges into the trailer the dictionary after the <c>trailer</c> keyword that ends at <paramref name="position"/>
    /// (<see cref="MergeScannedTrailers"/>).
    /// </summary>
    private void MergeTrailerAfterKeyword(long position)
    {
        // A trailer longer than the window is cut at its edge, which is not the file's end (#49): what the edge cuts
        // short is not reported. A window shorter than asked holds the end of the data, as every window does. One the
        // chain read already is not reported again.
        using var window = _source.GetWindow(position, XRefWindow);
        var cut = window.Length == XRefWindow && position + window.Length < _source.Length;
        var mark = _pending.GetMark();

        try
        {
            // No stream data is read: the file says where a token the window's edge reaches ends, as it does to a load.
            // The white space and comments after the keyword are skipped once, for the parse to start past them and for
            // a note to name where its value starts.
            var parser = new PdfObjectParser(
                window.Memory, position, this, _pending, endsData: !cut, fileEdge: this, readsStreams: false, maxDepth: MaxNestingDepth, guard: _guard);
            var keyword = position - TrailerKeyword.Length;
            var valueStart = ValueStart(window.Memory.Span);
            parser.Position = valueStart;
            var value = parser.ParseObject();

            if (value is PdfDictionary trailer)
            {
                // A stream inside the dictionary ended the parse at its keyword, the dictionary with it; one after the
                // dictionary ends nothing of it. Noted with the parse's own faults, the note is kept once, as they are.
                // Hostile data can hold a keyword every few bytes: the offset is quoted only for a note that is kept.
                if (parser.StreamStopDepth > 0)
                {
                    _pending.Warn(
                        PdfDiagnosticCodes.SyntaxUnexpectedToken,
                        _pending.IsFull
                            ? "A stream inside the dictionary after a trailer keyword ends what the rebuild merges of it: the key that holds it and the keys after it are not merged."
                            : string.Create(
                                CultureInfo.InvariantCulture,
                                $"A stream inside the dictionary after the trailer keyword at offset {keyword} ends what the rebuild merges of it: the key that holds it and the keys after it are not merged."),
                        position + parser.StreamStop);
                }

                _xref.MergeTrailer(trailer);

                if (_rebuiltTrailerPosition < 0)
                {
                    _rebuiltTrailerPosition = keyword;
                }
            }
            else if (value is PdfReference reference)
            {
                // The reference is the value the parse began with, past the white space and comments after the keyword.
                // The offset and the number are quoted only for a note that is kept, as the stream's are.
                _pending.Warn(
                    PdfDiagnosticCodes.SyntaxUnexpectedToken,
                    _pending.IsFull
                        ? "A trailer keyword is followed by a reference, not by a dictionary; the rebuild does not follow it."
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"The trailer keyword at offset {keyword} is followed by a reference to object {reference.Id.Number}, not by a dictionary; the rebuild does not follow it."),
                    position + valueStart);
            }

            KeepPending(mark);
        }
        finally
        {
            _pending.RollBack(mark);
        }
    }

    /// <summary>
    /// Merges into the trailer the trailer keys of the cross-reference stream whose header starts at
    /// <paramref name="position"/> (<see cref="MergeScannedTrailers"/>).
    /// </summary>
    private void MergeCrossReferenceStreamTrailer(long position)
    {
        using var window = _source.GetWindow(position, XRefWindow);
        var cut = window.Length == XRefWindow && position + window.Length < _source.Length;
        var parser = new PdfObjectParser(window.Memory, position, this, null, endsData: !cut, fileEdge: this, readsStreams: false, maxDepth: MaxNestingDepth, guard: _guard);

        if (!parser.TryReadIndirectObject(out _, out var value) || value is not PdfDictionary dictionary)
        {
            return;
        }

        var keys = new PdfDictionary();

        foreach (var key in StreamTrailerKeys)
        {
            if (dictionary.GetRaw(key) is { } held)
            {
                keys.Set(key, held);
            }
        }

        _xref.MergeTrailer(keys);

        if (_rebuiltTrailerPosition < 0)
        {
            _rebuiltTrailerPosition = position;
        }
    }

    /// <summary>The keys of a cross-reference stream's dictionary that a rebuild merges into the trailer (ISO 32000-1, Table 15).</summary>
    private static readonly PdfName[] StreamTrailerKeys = [PdfName.Root, PdfName.Encrypt, PdfName.Info, PdfName.ID];

    /// <summary>
    /// Gets where the value after a trailer keyword starts in <paramref name="data"/>, the bytes that follow the keyword:
    /// past the white space and comments there.
    /// </summary>
    /// <remarks>
    /// Kept out of <see cref="MergeTrailerAfterKeyword"/>, which calls it once a keyword: inlined there, the lexer's loop over a
    /// comment was compiled with the whole scan once tiered PGO recompiled it, and ran about a third slower —
    /// <c>TrailerScanBenchmarks</c>, under a medium job, opened past 12,000 keywords sharing long comments in 344 to 355 ms
    /// over a reference or a null, against 211 to 220 ms with the loop in a frame of its own, and alike with PGO off.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int ValueStart(ReadOnlySpan<byte> data)
    {
        var lexer = new PdfLexer(data);
        lexer.SkipWhitespaceAndComments();
        return lexer.Position;
    }

    private ExceptionDispatchInfo? ExpandObjectStreams(Redefinitions redefinitions)
    {
        _expandingObjectStreams = true;
        _objectStreamUndecoded = false;

        try
        {
            return ExpandEachObjectStream(redefinitions);
        }
        finally
        {
            _expandingObjectStreams = false;
        }
    }

    /// <summary>
    /// Takes into the rebuilt index the members of each object stream the scan placed, the stream the file writes last first:
    /// a member counts where its stream's definition lies, as an object written there directly would, and the definition the
    /// file writes last wins (<see cref="PdfDiagnosticCodes.ObjectRedefined"/>).
    /// </summary>
    /// <remarks>
    /// Every object the scan placed is loaded first, to tell the object streams, and the streams are then taken in from the
    /// last written to the first: a later stream's member that replaces an earlier stream's own number leaves that number
    /// no object stream, and its members are not taken in, whatever order the numbers were met in (#348). A stream whose
    /// dictionary names an object the index does not hold yet — a member of a stream written before it — waits until the
    /// others are taken in, and is then taken in, with the others that wait, in the order the streams were met in. A
    /// stream is loaded again before it is decoded once a definition has been replaced, and so is every object read before
    /// the expansion ends: what was read through a replaced definition — an indirect <c>/Length</c>, an <c>/N</c> — is read
    /// again from the final index.
    /// </remarks>
    private ExceptionDispatchInfo? ExpandEachObjectStream(Redefinitions redefinitions)
    {
        var numbers = _xref.CopyNumbers();
        ExceptionDispatchInfo? reached = null;
        List<(long Position, int Number)>? streams = null;

        foreach (var number in numbers)
        {
            if (!_xref.TryGet(number, out var entry) || entry.Kind != XRefEntryKind.Regular)
            {
                continue;
            }

            if (IsObjectStream(number, ref reached))
            {
                (streams ??= []).Add((PositionOf(entry), number));
            }
        }

        if (streams is null)
        {
            return reached;
        }

        // The order the streams were met in, kept for those taken in last.
        var met = streams.ToArray();
        streams.Sort(static (a, b) => b.Position.CompareTo(a.Position));
        HashSet<int>? deferred = null;
        Dictionary<int, long>? positions = null;
        var replaced = false;

        foreach (var stream in streams)
        {
            if (!IsStillObjectStream(stream.Number, replaced, ref reached))
            {
                continue;
            }

            if (NamesUnindexed(((PdfStream)GetIndexedObject(stream.Number)).Dictionary, depth: 0))
            {
                (deferred ??= new(SeededComparer.Instance)).Add(stream.Number);
                continue;
            }

            TakeInMembers(stream, redefinitions, ref positions, ref replaced, ref reached);
        }

        // A stream whose dictionary names an object the index did not hold yet — a member of a stream written before it,
        // most often — is taken in once the others are, in the order the streams were met in, loaded again first: what it
        // names is read as the index then serves it.
        if (deferred is not null)
        {
            foreach (var stream in met)
            {
                if (!deferred.Contains(stream.Number))
                {
                    continue;
                }

                if (IsStillObjectStream(stream.Number, replaced: true, ref reached))
                {
                    TakeInMembers(stream, redefinitions, ref positions, ref replaced, ref reached);
                }
            }
        }

        if (replaced)
        {
            ForgetObjectsRead();
        }

        return reached;
    }

    /// <summary>
    /// Determines whether object stream <paramref name="number"/> is still one of the rebuilt index: no later stream's member
    /// replaced its number, and, a definition having been replaced since it was loaded, it still loads as one.
    /// </summary>
    private bool IsStillObjectStream(int number, bool replaced, ref ExceptionDispatchInfo? reached)
    {
        if (!_xref.TryGet(number, out var entry) || entry.Kind != XRefEntryKind.Regular)
        {
            return false;
        }

        if (!replaced)
        {
            return true;
        }

        ForgetObject(number);
        return IsObjectStream(number, ref reached);
    }

    /// <summary>
    /// Decodes object stream <paramref name="stream"/> and takes its members into the rebuilt index where they outrank what
    /// it holds: a member counts where its stream lies, and replaces a definition written before it, directly or by a stream
    /// taken in before it that lies before it.
    /// </summary>
    private void TakeInMembers(
        (long Position, int Number) stream,
        Redefinitions redefinitions,
        ref Dictionary<int, long>? positions,
        ref bool replaced,
        ref ExceptionDispatchInfo? reached)
    {
        var contents = DecodeObjectStream(stream.Number, ref reached);

        if (contents is null)
        {
            return;
        }

        (positions ??= new(SeededComparer.Instance))[stream.Number] = stream.Position;

        for (var index = 0; index < contents.Count; index++)
        {
            var member = contents.NumberAt(index);

            if (_xref.TryGet(member, out var held))
            {
                // Replacing an entry takes no room. A number the stream lists twice keeps its first place, as does the
                // stream's own number, which lies where the stream does.
                var heldAt = held.Kind == XRefEntryKind.Regular ? PositionOf(held)
                    : positions.TryGetValue(held.ObjectStreamNumber, out var at) ? at : long.MaxValue;

                // A definition written directly after the stream that holds no value — an update cut right after a header —
                // is no newer object than the member, which is kept as a definition before it is (#351). Only such a number
                // is asked, for the header the scan indexed, which its memo may already know, and at its first listing: a
                // later one keeps that place whatever the answer, and asking again would read the definition again for each.
                var empty = held.Kind == XRefEntryKind.Regular && stream.Position < heldAt && contents.IndexOf(member) == index &&
                    DefinitionHoldsNoValue(heldAt);
                redefinitions.Add(member, empty);

                if (stream.Position > heldAt || empty)
                {
                    _xref.Set(member, XRefEntry.Compressed(stream.Number, index));
                    ForgetObject(member);
                    replaced = true;
                }
            }
            else if (HasRoomInRebuild(stream.Position, ref reached))
            {
                _xref.Set(member, XRefEntry.Compressed(stream.Number, index));
            }
        }
    }

    /// <summary>
    /// Determines whether the definition whose header starts at <paramref name="at"/>, which the rebuild's scan indexed,
    /// holds no value (<see cref="HoldsNoValue"/>): as the scan's memo noted it, where it did, else from the file.
    /// </summary>
    private bool DefinitionHoldsNoValue(long at) =>
        _scanMemo is { } memo && memo.TryGetHeaderAt(at, out var header) && header.HoldsNoValue is { } known
            ? known
            : HoldsNoValue(at, default, 0, pieceEndsData: false, objAt: -1);

    /// <summary>
    /// Determines whether <paramref name="value"/>, an object stream's dictionary or a value it holds, names an object the
    /// index does not hold, within the few levels a stream's dictionary nests its filters' parameters in.
    /// </summary>
    private bool NamesUnindexed(PdfObject value, int depth)
    {
        switch (value)
        {
            case PdfReference reference:
                return !_xref.TryGet(reference.Id.Number, out _);

            case PdfDictionary dictionary when depth < NamedDepth:
                foreach (var (_, held) in dictionary)
                {
                    if (NamesUnindexed(held, depth + 1))
                    {
                        return true;
                    }
                }

                return false;

            case PdfArray array when depth < NamedDepth:
                foreach (var held in array)
                {
                    if (NamesUnindexed(held, depth + 1))
                    {
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    /// <summary>
    /// How deep the look for what an object stream's dictionary names goes: its values, the arrays and dictionaries of its
    /// filters and their parameters, and theirs. What lies deeper decodes no stream.
    /// </summary>
    private const int NamedDepth = 3;

    /// <summary>
    /// Determines whether object <paramref name="number"/>, which the index places in the file, is an object stream: loads
    /// it, and notes it hidden by a guard where one cut it short of a stream, as the chain's index may place members in it.
    /// </summary>
    private bool IsObjectStream(int number, ref ExceptionDispatchInfo? reached)
    {
        try
        {
            var loaded = GetIndexedObject(number);

            if (loaded is not PdfStream stream)
            {
                if (IsCutAtLimit(number))
                {
                    _objectStreamsHiddenByGuard.Add(number);
                }

                return false;
            }

            return stream.Dictionary.IsOfType(PdfName.ObjStm);
        }
        catch (PdfLimitExceededException exception)
        {
            // A guard reached loading the object hides it, as one reached without throwing would.
            reached ??= ExceptionDispatchInfo.Capture(exception);
            _objectStreamsHiddenByGuard.Add(number);
            return false;
        }
    }

    /// <summary>
    /// Decodes the object stream <paramref name="number"/>, which <see cref="IsObjectStream"/> told, and keeps what it holds;
    /// null when it cannot be read, a guard that hid it noted.
    /// </summary>
    private ObjectStreamContents? DecodeObjectStream(int number, ref ExceptionDispatchInfo? reached)
    {
        ObjectStreamContents? contents;
        var reentries = _reentries;
        var depthBase = _loading.Count;
        var outerDeepest = _deepest;
        _deepest = depthBase;
        var nestingCuts = _nestingCuts;
        var transientCuts = _transientCuts;

        try
        {
            var stream = (PdfStream)GetIndexedObject(number);
            contents = ObjectStreamContents.TryCreate(this, number, stream, _diagnostics, _objectStreamReports, out var hidden);

            if (contents is null && hidden)
            {
                _objectStreamsHiddenByGuard.Add(number);
            }
            else if (contents is null)
            {
                _objectStreamUndecoded = true;
            }
        }
        catch (PdfLimitExceededException exception)
        {
            // A guard reached decoding the object hides it, as one reached without throwing would.
            reached ??= ExceptionDispatchInfo.Capture(exception);
            _objectStreamsHiddenByGuard.Add(number);
            return null;
        }
        finally
        {
            _deepest = Math.Max(outerDeepest, _deepest);
        }

        // Contents decoded without an object the index did not hold yet are decoded again when first asked for.
        if (contents is not null && reentries == _reentries)
        {
            KeepObjectStream(number, contents, DepthSince(depthBase, nestingCuts, transientCuts));
        }

        return contents;
    }

    /// <summary>
    /// Lets go of what the reader kept and noted of object <paramref name="number"/>, read from a definition the index no
    /// longer serves: it is read again, and noted again, from the one it serves.
    /// </summary>
    /// <remarks>
    /// The expansion of the object streams loads every object the scan placed, to tell which are object streams, before a
    /// later stream may replace its definition. An object stream so replaced lets go of its decoded contents too, and is no
    /// longer one a guard hid (#348).
    /// </remarks>
    private void ForgetObject(int number)
    {
        _loadsThrown?.Remove(number);
        _decodingsThrown?.Remove(number);
        _objectStreamsHiddenByGuard.Remove(number);
        _cache.Remove(number);
        _carriedGenerations.Remove(number);
        _cutCache.RemoveAll(number);

        // No load is in flight as the expansion replaces a definition, and what the last read noted of its cut reads was let
        // go as it ended: let go of here all the same, so that a later caller cannot leave a note that reads the replaced
        // object as null once loaded again from the same place.
        _cutKeptForRead = null;
        _cutKeysForRead = null;

        // The expansion runs after the rebuild let go of what the walk kept (ForgetWhatWasRead), so both sets hold nothing
        // here today: the number is removed all the same, so that a later caller cannot leave it stale in them.
        _walkLoads?.Remove(number);
        _walkLoadsThrown?.Remove(number);
        _unproduced.Remove(number);
        _cutAtLimit.Remove(number);
        _endObjMissing.Remove(number);
        _streamLengthFaults.Remove(number);
        _nullWhileDecoding.Remove(number);

        _objectStreams.RemoveAll(number);
    }

    /// <summary>
    /// Lets go of every object the reader kept and noted, and of the object streams it decoded, for an index whose
    /// expansion replaced a definition after objects were read through it: each is read again from the final index. The
    /// object streams a guard hid stay noted, as the expansion left them.
    /// </summary>
    private void ForgetObjectsRead()
    {
        ForgetThrows();
        _cache.Clear();
        _cacheOrder.Clear();
        _carriedGenerations.Clear();
        _walkLoads = null;
        ForgetCutReads();
        _objectStreams.Clear();
        _nullWhileDecoding.Clear();
        _unproduced.Clear();
        _cutAtLimit.Clear();
        _endObjMissing.Clear();
        _streamLengthFaults.Clear();
    }

    /// <summary>
    /// Looks for an object of <c>/Type /Catalog</c> among the indexed ones, and makes the first it finds the
    /// trailer's <c>/Root</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It runs on the index the chain gave, and on a rebuilt one. Loading a candidate from the chain's index can
    /// rebuild it — the candidate's entry being broken —, and the rebuild runs a search of its own, once the load in flight
    /// returns, over the rebuilt index, the candidate among it: the search it interrupted stops there, over the numbers it
    /// copied before it began (#229). A candidate one of the reader's limits cut is noted (<see cref="CatalogCandidateCut"/>):
    /// a catalog may lie past the cut, and one taken from what lies before it is not read whole either.
    /// </para>
    /// <para>
    /// The search is one of the library's walks (<see cref="BeginWalk"/>): the candidates it reads in the index's order may
    /// lie in turn in object streams the reader cannot keep together, which it decodes again within
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, a candidate past it being one a limit cut. A search that
    /// finds no catalog among what it read reads again the candidates that guard cut — those an object stream holds
    /// stream by stream, in the order of their places in it, then the others —, in a walk that decodes each stream once at
    /// most (<see cref="BeginWalkDecodingOnce"/>), and takes the first of them in the index's order that reads as a catalog,
    /// rather than rebuild the index for want of one (<see cref="RecoverCatalog"/>): one that reading cuts too is taken as
    /// the first search takes one, and noted as cut. Where that reading takes none — a candidate's <c>/Type</c> in a stream
    /// it may not decode again —, the index is rebuilt as before. Not within another walk, whose budget it counts with, nor
    /// once a load rebuilt the index, whose own search took over.
    /// </para>
    /// </remarks>
    private ExceptionDispatchInfo? FindCatalog()
    {
        ExceptionDispatchInfo? reached = null;
        List<(int Stream, int Place, int Order, int Number)>? cut = null;
        var rebuilt = _repaired;
        bool found;

        BeginWalk(CatalogSearch);

        try
        {
            found = SearchForCatalog(ref reached, ref cut);
        }
        finally
        {
            EndWalk();
        }

        if (found || cut is null || _repaired != rebuilt)
        {
            return reached;
        }

        if (_walkDepth > 0)
        {
            _catalogCandidateCut = true;
            return reached;
        }

        BeginWalkDecodingOnce(CatalogSearch);

        try
        {
            SearchAgain(cut, ref reached);
        }
        finally
        {
            EndWalk();
        }

        return reached;
    }

    /// <summary>What the search for a catalog is, as the report of the walks' guard names it.</summary>
    private const string CatalogSearch = "search for a catalog";

    /// <summary>
    /// The search <see cref="FindCatalog"/> makes, one of the library's walks: determines whether it took a catalog, and
    /// gives the candidates the walks' guard cut, where an object stream places each and their order in the index, which it
    /// notes only once the guard cuts one.
    /// </summary>
    private bool SearchForCatalog(ref ExceptionDispatchInfo? reached, ref List<(int Stream, int Place, int Order, int Number)>? cut)
    {
        var rebuilt = _repaired;
        var numbers = _xref.CopyNumbers();
        _catalogCandidateCut = false;
        _openingCatalogNotServed = false;

        for (var order = 0; order < numbers.Length; order++)
        {
            var number = numbers[order];
            var walkCuts = _walkCuts;
            bool isCatalog;

            // A /Type written as a reference is read as the candidate is, and may reach a guard as its read may: the search
            // goes on, and the first guard reached is the one thrown once it ends.
            try
            {
                isCatalog = IsCatalogCandidate(number);
            }
            catch (PdfLimitExceededException exception)
            {
                reached ??= ExceptionDispatchInfo.Capture(exception);

                if (IsWalkGuard(exception))
                {
                    NoteCutByWalk(number, order, ref cut);
                }
                else
                {
                    _catalogCandidateCut = true;
                }

                continue;
            }

            if (_repaired != rebuilt)
            {
                return false;
            }

            // A dictionary a guard cut may give /Type /Catalog past the cut, or be a stream whose dictionary does; one taken for
            // giving it before the cut is read only in part all the same.
            var cutAtLimit = _cutAtLimit.Contains(number);
            _catalogCandidateCut |= cutAtLimit;

            if (isCatalog)
            {
                // The walks' guard cut candidates before it, which a search within the guard may have taken instead.
                _catalogCandidateCut |= cut is not null || walkCuts != _walkCuts;
                TakeCatalog(number);
                return true;
            }

            // What the walks' guard read as null on the way — the candidate, or its /Type — may hide a catalog.
            if (walkCuts != _walkCuts)
            {
                NoteCutByWalk(number, order, ref cut);
            }
            else if (!cutAtLimit && IsOpeningCatalog(number))
            {
                _openingCatalogNotServed = true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether <paramref name="number"/>, a candidate a search read whole as no catalog, is the object the reader took
    /// for the catalog as the document opened, the search running over an index rebuilt since (#381).
    /// </summary>
    private bool IsOpeningCatalog(int number) => _repaired && number != 0 && number == _structure.CatalogFoundAs;

    /// <summary>
    /// Notes candidate <paramref name="number"/>, the <paramref name="order"/>th of the search's, as one the walks' guard cut,
    /// with where an object stream places it, for <see cref="SearchAgain"/> to read it again with the others of its stream.
    /// </summary>
    private void NoteCutByWalk(int number, int order, ref List<(int Stream, int Place, int Order, int Number)>? cut)
    {
        // Written directly, it is read after those object streams hold, in the search's order.
        var (stream, place) = _xref.TryGet(number, out var entry) && entry.Kind == XRefEntryKind.Compressed
            ? (entry.ObjectStreamNumber, entry.IndexInObjectStream)
            : (int.MaxValue, order);
        (cut ??= []).Add((stream, place, order, number));
    }

    /// <summary>
    /// Reads again the candidates the walks' guard cut in a search that found no catalog, stream by stream, and takes the
    /// first of them in the search's order that is a catalog; a candidate past one found is not read, as the search stops
    /// at the catalog it takes.
    /// </summary>
    private void SearchAgain(List<(int Stream, int Place, int Order, int Number)> cut, ref ExceptionDispatchInfo? reached)
    {
        var rebuilt = _repaired;
        var catalog = -1;
        var catalogOrder = int.MaxValue;
        var firstCut = int.MaxValue;
        cut.Sort();

        foreach (var (_, _, order, number) in cut)
        {
            if (order > catalogOrder)
            {
                continue;
            }

            var walkCuts = _walkCuts;
            bool isCatalog;

            try
            {
                isCatalog = IsCatalogCandidate(number);
            }
            catch (PdfLimitExceededException exception)
            {
                reached ??= ExceptionDispatchInfo.Capture(exception);
                firstCut = Math.Min(firstCut, order);
                continue;
            }

            if (_repaired != rebuilt)
            {
                return;
            }

            if (walkCuts != _walkCuts || IsCutAtLimit(number))
            {
                firstCut = Math.Min(firstCut, order);
            }

            if (isCatalog)
            {
                (catalog, catalogOrder) = (number, order);
            }
        }

        _catalogCandidateCut |= firstCut <= catalogOrder;

        if (catalog >= 0)
        {
            TakeCatalog(catalog);
        }
    }

    /// <summary>
    /// Reads candidate <paramref name="number"/>, and determines whether it is a dictionary of <c>/Type /Catalog</c>: its own
    /// value, not the one a chain of references from it leads to, which the search meets as an object of its own (#173).
    /// </summary>
    private bool IsCatalogCandidate(int number) =>
        GetIndexedObject(number) is { } value and not PdfReference && value.AsDictionary() is { } dictionary && dictionary.IsOfType(PdfName.Catalog);

    /// <summary>Makes object <paramref name="number"/>, a catalog the search found, the trailer's <c>/Root</c>.</summary>
    private void TakeCatalog(int number)
    {
        // The reference names the catalog under the generation it carries, read once the catalog is: a header of 1 1 makes
        // 1 1 R, not 1 0 R, whatever generation its entry gives (#118, #185).
        var generation = _carriedGenerations.TryGetValue(number, out var carried) ? carried : 0;
        Trailer.Set(PdfName.Root, new PdfReference(new PdfObjectId(number, generation), this));
        _catalogFoundAs = number;

        // The file's structure is what the document opened with: the catalog a rebuild run since took is the reader's.
        if (!_opened)
        {
            _structure.CatalogFoundAs = number;
        }

        // A rebuild after opening sets aside the catalog a search took, and finds the same object again: said once. One that
        // takes another object says so.
        if (number != _catalogReportedAs)
        {
            _catalogReportedAs = number;
            _diagnostics.Repair(
                PdfDiagnosticCodes.TrailerRootRecovered,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The trailer's /Root does not lead to a document catalog; the catalog was found as object {number}."));
        }
    }

    /// <summary>
    /// Copies the index the chain gave before the reader changes it, so that the validation rules still judge the
    /// file's own, and the searches for <c>endstream</c> are still bounded by it. Once is enough: the copy is taken
    /// before the first change.
    /// </summary>
    private void PreserveChainIndex()
    {
        if (_structure.ChainRead && _chainIndex is null)
        {
            _chainIndex = _xref.CopyEntries();

            // The copy bounds the searches from now on, and sorts its own offsets when one asks.
            _xref.ForgetSortedOffsets();
        }
    }

    /// <summary>A rebuild left unfinished, which the next read or validation finishes (#167).</summary>
    /// <param name="Kept">The entries a chain a guard cut gave, kept through the rebuild; null when no guard cut it.</param>
    private abstract record UnfinishedRebuild(PdfXRefTable? Kept);

    /// <summary>
    /// What a rebuild a load set off needs to be finished from the index its scan made, once no load is in flight, and
    /// finished again when the source fails that finish.
    /// </summary>
    /// <param name="Scanned">The entries the scan made, before the object streams were expanded.</param>
    /// <param name="Redefinitions">The definitions the scan met again.</param>
    /// <param name="Kept">The entries a chain a guard cut gave, kept through the rebuild; null when no guard cut it.</param>
    /// <param name="IndexFull">Whether the scan filled the index.</param>
    /// <param name="IndexFullAt">Where the index first had no room for a number, or -1.</param>
    /// <param name="Reports">
    /// What the document had reported once the scan was done, which the finish brings its reports back to; null once a
    /// finish has.
    /// </param>
    private sealed record RebuildAwaitingFinish(
        PdfXRefTable Scanned,
        Redefinitions Redefinitions,
        PdfXRefTable? Kept,
        bool IndexFull,
        long IndexFullAt,
        ReportsMark? Reports) : UnfinishedRebuild(Kept);

    /// <summary>
    /// A rebuild the source failed in its scan, or in a finish run with no load in flight, which is run again from the
    /// scan's start.
    /// </summary>
    /// <param name="Kept">The entries a chain a guard cut gave, kept through the rebuild; null when no guard cut it.</param>
    private sealed record RebuildAwaitingScan(PdfXRefTable? Kept) : UnfinishedRebuild(Kept);

    /// <summary>
    /// Where the document's reports stood, and what it held as reported once — a guard, a fault of the syntax, a stream's
    /// length, an object stream's fault, a reference to another generation, a chain of references cut —, so that what was
    /// reported since can be withdrawn and reported again.
    /// </summary>
    /// <param name="Diagnostics">Where the diagnostics stood, with which of their entries decodings moved in.</param>
    /// <param name="LengthFaults">The streams whose length fault was reported, by where their data starts.</param>
    /// <param name="KeptShort">The streams reported to keep their data short of a length taken unread, likewise.</param>
    /// <param name="Syntax">The faults of the syntax reported.</param>
    /// <param name="Limits">The guards reported, and where.</param>
    /// <param name="MemberLimits">The object stream members whose cut was reported.</param>
    /// <param name="NeedingThemselves">The object streams reported as needing an object they hold.</param>
    /// <param name="ObjectStreams">What the object streams' reports said.</param>
    /// <param name="OtherGenerations">The references reported as naming a generation their object does not carry.</param>
    /// <param name="ChainsCut">The objects reported as starting a chain of references a resolution cut.</param>
    private sealed record ReportsMark(
        PdfDiagnosticsMark Diagnostics,
        HashSet<long> LengthFaults,
        HashSet<long> KeptShort,
        HashSet<PdfDiagnostic> Syntax,
        HashSet<(PdfLimit Limit, long Position)> Limits,
        HashSet<(long DataStart, int Number)> MemberLimits,
        HashSet<int> NeedingThemselves,
        ObjectStreamReports ObjectStreams,
        HashSet<PdfObjectId> OtherGenerations,
        HashSet<PdfObjectId> ChainsCut);

    /// <summary>
    /// The definitions a rebuild met of object numbers it had already found: how many, and the first few numbers, kept
    /// without allocating for each.
    /// </summary>
    private sealed class Redefinitions
    {
        /// <summary>How many numbers the report lists at most: enough to look a few up in the file, few enough to read.</summary>
        private const int Listed = 10;

        private readonly int[] _numbers = new int[Listed];
        private int _listed;
        private bool _unlisted;

        /// <summary>The first numbers whose definition met again holds no value, kept apart: the definition before is kept.</summary>
        private readonly int[] _empty = new int[Listed];
        private int _emptyListed;
        private bool _emptyUnlisted;

        /// <summary>
        /// Gets how many definitions met a number already found: a long, since the object streams a rebuild expands can
        /// list more members than an int counts.
        /// </summary>
        public long Count { get; private set; }

        /// <summary>Gets how many of those definitions hold no value, each leaving the definition before it kept (#351).</summary>
        public long EmptyCount { get; private set; }

        /// <summary>
        /// Records a definition of <paramref name="number"/>, which was already found, and whether it holds no value, which
        /// leaves the definition before it kept.
        /// </summary>
        public void Add(int number, bool empty = false)
        {
            Count++;
            List(number, _numbers, ref _listed, ref _unlisted);

            if (empty)
            {
                EmptyCount++;
                List(number, _empty, ref _emptyListed, ref _emptyUnlisted);
            }
        }

        private static void List(int number, int[] numbers, ref int listed, ref bool unlisted)
        {
            if (numbers.AsSpan(0, listed).Contains(number))
            {
                return;
            }

            if (listed < Listed)
            {
                numbers[listed++] = number;
            }
            else
            {
                unlisted = true;
            }
        }

        /// <summary>
        /// Gives a copy of what was met, which a finish adds to: a finish the source fails is run again from what the scan
        /// met, not from what it added.
        /// </summary>
        public Redefinitions Copy()
        {
            var copy = new Redefinitions
            {
                Count = Count,
                _listed = _listed,
                _unlisted = _unlisted,
                EmptyCount = EmptyCount,
                _emptyListed = _emptyListed,
                _emptyUnlisted = _emptyUnlisted,
            };
            _numbers.CopyTo(copy._numbers, 0);
            _empty.CopyTo(copy._empty, 0);
            return copy;
        }

        /// <summary>Says how many definitions were met, of which numbers, and which definition was kept.</summary>
        public string Describe()
        {
            var numbers = Join(_numbers.AsSpan(0, _listed));
            var met = Count == 1
                ? string.Create(CultureInfo.InvariantCulture, $"Rebuilding the index met a second definition of object {numbers}.")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"Rebuilding the index met {Count} definitions of object numbers it had already found, {(_unlisted ? "among them those of objects" : _listed == 1 ? "of object" : "of objects")} {numbers}.");
            var kept = " Of each number, the definition kept is the one the file writes last, an object stream's members counting where the stream lies";

            if (EmptyCount == 0)
            {
                return met + kept + ".";
            }

            var empty = Join(_empty.AsSpan(0, _emptyListed));
            var held = EmptyCount == 1
                ? string.Create(CultureInfo.InvariantCulture, $"as one of object {empty} does")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"as {EmptyCount} of them do, {(_emptyUnlisted ? "among them those of objects" : _emptyListed == 1 ? "of object" : "of objects")} {empty}");
            return met + kept + string.Create(CultureInfo.InvariantCulture, $", but for one that holds no value, which leaves the definition before it kept, {held}.");
        }

        private static StringBuilder Join(ReadOnlySpan<int> listed)
        {
            var numbers = new StringBuilder();

            foreach (var number in listed)
            {
                numbers.Append(numbers.Length == 0 ? string.Empty : ", ").Append(number.ToString(CultureInfo.InvariantCulture));
            }

            return numbers;
        }
    }
}
