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
    /// (<see cref="PdfDiagnosticCode.ObjectRedefined"/>), and then looking for a trailer and for anything that can act as
    /// one.
    /// </summary>
    private void Repair()
    {
        if (_repaired)
        {
            return;
        }

        _repaired = true;
        _diagnostics.RecordRepair(PdfDiagnosticCode.XRefRebuilt, "The cross-reference index was rebuilt by scanning the file.");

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
                Trailer.SetEntry(PdfName.Root, written);
            }
            else
            {
                Trailer.RemoveEntry(PdfName.Root);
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
        // run again to report it again; brought past the scan, it marks what the loads in flight report, and their finish,
        // whose expansion of the object streams withdraws its rounds' reports to it. What was reported is so copied once a
        // rebuild a load sets off (#273), and once more by the expansion of one run with no load in flight.
        var reports = MarkReports();
        var indexFullAt = _indexFullAt;
        _indexFull = false;
        _trailerCutInRebuild = false;
        _rebuildReadsBoundedAt = _rebuildReadsReportedAt = _headerLeftOutAt = -1;
        _xref.Clear();
        ForgetWhatWasRead();
        var redefinitions = new Redefinitions();

        try
        {
            // Indexing and loading objects can reach a guard, and so can merging the trailers, which loads nothing, where a
            // cross-reference stream's dictionary runs past MaxTrailerLength. A document opened to throw on one throws once
            // the index is whole, not half-way through rebuilding it: one abandoned mid-way would leave the document unable to
            // find the objects it had not reached. The first guard reached is the one thrown.
            var reached = IndexScannedObjects(redefinitions, out var trailers);
            MergeScannedTrailers(trailers, ref reached);
            _scannedCrossReferenceStreams = trailers.Streams;
            _scannedTables = trailers.Tables;
            _scannedTables.TrimExcess();
            _scannedTrailerKeywords = trailers.Keywords;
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
            // Only the operation's own cancellation, not one a caller's source throws, which is a failing source's (#167).
            _rebuildCanceled = exception is OperationCanceledException && _monitor.Canceled;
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
        _movedMembers.Clear();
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
        _headerCutAtLoad = null;
        _endObjMissing.Clear();
        _streamLengthFaults.Clear();

        // What the rebuilt index makes of the trailer's /Encrypt is decided again once it is finished.
        _encryptResolvedLate = false;
    }

    /// <summary>
    /// Finishes a rebuild from the index its scan made: takes in what the object streams hold, keeps the entries a chain a
    /// guard cut gave that the scan did not find, frees what a later update deleted (<see cref="FreeWhatLaterSectionsFreed"/>),
    /// reports the definitions met again, looks for a catalog when
    /// <c>/Root</c> leads to none, and, after opening, resolves again an <c>/Encrypt</c> that left the document unencrypted
    /// (<see cref="ResolveEncryptAfterRebuild"/>).
    /// </summary>
    /// <param name="redefinitions">The definitions the scan met again.</param>
    /// <param name="kept">The entries a chain a guard cut gave, kept through the rebuild; null when no guard cut it.</param>
    /// <param name="reached">The exception a guard the scan reached held, for a document opened to throw on one; or null.</param>
    /// <param name="finishing">
    /// Where the document's reports stand as the finish begins, which a round of the expansion of the object streams
    /// withdraws its reports to (<see cref="ExpandEachObjectStream"/>); null for the expansion to record it.
    /// </param>
    /// <exception cref="PdfLimitExceededException">
    /// A guard was reached, by the scan or here, and the document was opened to throw on one: the first reached.
    /// </exception>
    private void FinishRebuild(Redefinitions redefinitions, PdfXRefTable? kept, ExceptionDispatchInfo? reached, ReportsMark? finishing = null)
    {
        var expanding = ExpandObjectStreams(ref redefinitions, finishing);
        reached ??= expanding;

        if (kept is not null)
        {
            var merging = MergeChainIndex(kept);
            reached ??= merging;
        }

        var hiding = KeepMembersHiddenByGuard();
        reached ??= hiding;
        var freeing = FreeWhatLaterSectionsFreed();
        reached ??= freeing;

        if (redefinitions.Count > 0)
        {
            // An updated file defines its changed objects again, so this is what most rebuilds meet: worth knowing,
            // once, rather than a report for each number.
            _diagnostics.Record(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.ObjectRedefined, redefinitions.Describe());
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

        // A /Root a guard cut, or left out of the rebuilt index, is taken as read, and no other is looked for; nor where the
        // trailer lacks one past the guard's cut of a trailer merged. Searched even when the expansion reached a guard; the
        // first guard reached is the one thrown.
        if (!usable && !RootCutByGuard() && !RootLeftOutByGuard() && !RootHiddenInRebuild)
        {
            var searching = FindCatalog();
            reached ??= searching;
        }

        ResolveEncryptAfterRebuild(ref reached);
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
        _finishingRebuilds++;

        try
        {
            FinishUnfinishedRebuildCore();
        }
        finally
        {
            _finishingRebuilds--;
            _loadingChainValues = chainValues;
        }
    }

    /// <summary>Finishes the rebuild a load set off, as <see cref="FinishUnfinishedRebuild"/> does.</summary>
    private void FinishUnfinishedRebuildCore()
    {
        var unfinished = _unfinishedRebuild!;
        _unfinishedRebuild = null;
        _rebuildCanceled = false;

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
            FinishRebuild(finish.Redefinitions.Copy(), finish.Kept, reached: null, attempt);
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
    /// the scan to mark the loads in flight and their finish (<see cref="BringForward"/>) —, as the expansion of the object
    /// streams of a rebuild run with no load in flight begins (<see cref="ExpandEachObjectStream"/>), and as each finish after
    /// one the source failed begins: twice a document at most, and once more for each rebuild or finish the source fails;
    /// and as the chain reads a place the search near a hybrid table's <c>/Prev</c> tries that may give way to the table that
    /// tells it, within <see cref="MaxRelocationCandidates"/>, while the chain's reports are few (#472).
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
    /// again reports it again. The mark is closed, unless <paramref name="again"/> keeps it open for a withdrawal to come.
    /// </summary>
    private void WithdrawReportsSince(ReportsMark mark, bool again = false)
    {
        if (again)
        {
            _diagnostics.RollBackToRetry(mark.Diagnostics);
        }
        else
        {
            _diagnostics.RollBack(mark.Diagnostics);
        }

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
    private bool HasRoomInRebuild(long position, ref ExceptionDispatchInfo? reached) => HasRoomInRebuild(IndexHasRoom, position, ref reached);

    /// <summary>
    /// Determines whether a rebuilt index has room for one more object number, as <paramref name="room"/> says, met at
    /// <paramref name="position"/>, as <see cref="HasRoomInRebuild(long, ref ExceptionDispatchInfo?)"/> does.
    /// </summary>
    private bool HasRoomInRebuild(bool room, long position, ref ExceptionDispatchInfo? reached)
    {
        if (room)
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
    /// scan takes — none inside a stream's data, a string or a comment, nor at the end of a name (#171). Nor any the scan takes
    /// in the data of an attached file whose length it could not confirm, which it reads as the bytes give it: they are that
    /// file's own, up to where the file's bytes say its data ends (<see cref="AttachedDataEnd"/>, #354).
    /// </para>
    /// <para>
    /// What follows a keyword is parsed as the dictionary alone, and nothing is loaded (#171): a stream it introduces gives
    /// its dictionary as it was read, neither its data nor what its <c>/Length</c> names being read; a stream nested in the
    /// dictionary, which no file may write there, ends the parse at its <c>stream</c> keyword, the key that holds it and the
    /// keys after it not merged, and this is noted; a reference in the dictionary's place is none, is not followed, and is
    /// noted; any other value there is none too, and what the parse met of it is all that is noted; and the references the
    /// dictionary holds are read only as the trailer's keys that hold them are. A cross-reference stream's dictionary is
    /// parsed so too, after its header, and what its parse meets is not noted: the stream is an object, read when asked for.
    /// What follows a keyword is read through a window of 64 KB, a longer trailer cut at its edge unreported (#49); a
    /// cross-reference stream's header and dictionary up to <see cref="PdfReaderLimits.MaxTrailerLength"/>, as the chain
    /// reads them, the guard reported where it cuts them (<see cref="MergeCrossReferenceStreamTrailer"/>, #355). The merge
    /// so reaches no other guard but the nesting of a dictionary's containers (<see cref="MergeTrailerAfterKeyword"/>), and
    /// merges the same trailers whatever reads are in flight as it runs — the object one is loading reads as null meanwhile —
    /// and whether the document was opened to throw on a guard or not.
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
    /// <param name="trailers">Where the trailers the scan met lie.</param>
    /// <param name="reached">
    /// The exception a guard reached held, for a document opened to throw on one: one a cross-reference stream's
    /// dictionary reaches (<see cref="MergeCrossReferenceStreamTrailer"/>), or a nesting cut in the dictionary after a
    /// keyword (<see cref="MergeTrailerAfterKeyword"/>), is held unless one is held already.
    /// </param>
    private void MergeScannedTrailers(ScannedTrailers trailers, ref ExceptionDispatchInfo? reached)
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
                MergeCrossReferenceStreamTrailer(streams[stream--], ref reached);
            }
            else
            {
                MergeTrailerAfterKeyword(keywords[keyword--], ref reached);
            }
        }
    }

    /// <summary>
    /// Merges into the trailer the dictionary after the <c>trailer</c> keyword that ends at <paramref name="position"/>
    /// (<see cref="MergeScannedTrailers"/>).
    /// </summary>
    /// <remarks>
    /// A container nested past <see cref="PdfReaderLimits.MaxNestingDepth"/>, or past what the thread's stack holds, reads as
    /// null and the rest of the dictionary is merged; the cut is reported, or, for a document opened to throw on a guard,
    /// held in <paramref name="reached"/>, unless one is held already, and thrown once the index is whole, as every guard a
    /// rebuild reaches is.
    /// </remarks>
    /// <param name="position">Where the keyword ends.</param>
    /// <param name="reached">The exception a guard reached held, for a document opened to throw on one.</param>
    private void MergeTrailerAfterKeyword(long position, ref ExceptionDispatchInfo? reached)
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
                window.Memory, position, _referenceSource, _pending, endsData: !cut, fileEdge: this, readsStreams: false, maxDepth: MaxNestingDepth, guard: _guard);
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
                    _pending.RecordWarning(
                        PdfDiagnosticCode.SyntaxUnexpectedToken,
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
                _pending.RecordWarning(
                    PdfDiagnosticCode.SyntaxUnexpectedToken,
                    _pending.IsFull
                        ? "A trailer keyword is followed by a reference, not by a dictionary; the rebuild does not follow it."
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"The trailer keyword at offset {keyword} is followed by a reference to object {reference.Id.Number}, not by a dictionary; the rebuild does not follow it."),
                    position + valueStart);
            }

            KeepPending(mark);
            HoldNestingCutInRebuild(NestingCut.Of(parser), ref reached);
        }
        finally
        {
            _pending.RollBack(mark);
        }
    }

    /// <summary>
    /// Holds in <paramref name="reached"/>, unless one is held already, the exception a document opened to throw on a guard
    /// asks for of a nesting cut the rebuild keeps (<see cref="MergeTrailerAfterKeyword"/>), for the rebuild to throw once the
    /// index is whole; does nothing for a parse no container's nesting cut, or a document that reports guards.
    /// </summary>
    private void HoldNestingCutInRebuild(NestingCut nesting, ref ExceptionDispatchInfo? reached)
    {
        if (!nesting.Cut)
        {
            return;
        }

        try
        {
            _guard.ThrowIfAsked(PdfLimit.NestingDepth, nesting.Message!, nesting.At);
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
        }
    }

    /// <summary>
    /// Merges into the trailer the trailer keys of the cross-reference stream whose header starts at
    /// <paramref name="position"/> (<see cref="MergeScannedTrailers"/>), its header and dictionary read as the chain reads a
    /// cross-reference stream's: through a window of 64 KB from the header, grown while they run past it, up to
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/>.
    /// </summary>
    /// <remarks>
    /// A header or a dictionary that runs past the guard is kept as far as it was read, a token the guard's edge parts
    /// dropped, and the guard is reported at the header, as the chain reports it (<see cref="PdfDiagnosticCode.LimitTrailer"/>,
    /// #355): once for each stream, a cut the chain reported at the same byte not reported again, and counted among no
    /// read's guards (<see cref="_guardsReached"/>), as the scan's own reports are (<see cref="ReachObjectGuardAtHeader"/>).
    /// The keys before the cut are merged, and the older trailers stand for what the guard hid; where none gives
    /// <c>/Root</c>, it may lie past the cut, and no catalog is looked for (<see cref="RootHiddenInRebuild"/>).
    /// </remarks>
    /// <param name="position">Where the stream's header starts.</param>
    /// <param name="reached">
    /// The exception a guard reached held, for a document opened to throw on one: the guard reached here is held unless one
    /// is held already, and the rebuild finishes first.
    /// </param>
    private void MergeCrossReferenceStreamTrailer(long position, ref ExceptionDispatchInfo? reached)
    {
        var maxWindow = _guard.Bound(PdfLimit.Trailer);
        var windowSize = Math.Min(XRefWindow, maxWindow);
        PdfObjectParser parser;
        bool read;
        PdfObject value;

        while (true)
        {
            using var window = _source.GetWindow(position, windowSize);
            var cut = window.Length == windowSize && position + window.Length < _source.Length;
            parser = new PdfObjectParser(
                window.Memory, position, _referenceSource, null, endsData: !cut, fileEdge: this, readsStreams: false, maxDepth: MaxNestingDepth, guard: _guard,
                guardEdge: windowSize >= maxWindow);
            read = parser.TryReadIndirectObject(out _, out value);

            if (!parser.IsTruncated || !cut)
            {
                break;
            }

            if (windowSize < maxWindow)
            {
                windowSize = (int)Math.Min((long)windowSize * 8, maxWindow);
                continue;
            }

            _trailerCutInRebuild = true;
            ReachTrailerGuardInRebuild(position, read && !parser.ValueKindCut ? value : null, ref reached);
            break;
        }

        if (!read || value is not PdfDictionary dictionary)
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

    /// <summary>
    /// Reports that <see cref="PdfReaderLimits.MaxTrailerLength"/> cut the header or the dictionary of the cross-reference
    /// stream whose header starts at <paramref name="position"/>, as the merge read it (<see cref="MergeCrossReferenceStreamTrailer"/>),
    /// and holds the exception a document opened to throw asked for in <paramref name="reached"/>, unless one is held already.
    /// </summary>
    /// <param name="position">Where the stream's header starts.</param>
    /// <param name="read">What the reading made of the value before the cut; null where nothing said what the object is.</param>
    /// <param name="reached">The exception a guard reached held, for a document opened to throw on one.</param>
    private void ReachTrailerGuardInRebuild(long position, PdfObject? read, ref ExceptionDispatchInfo? reached)
    {
        if (_limitsReached.Contains((PdfLimit.Trailer, position)))
        {
            return;
        }

        try
        {
            _guard.Reach(PdfLimit.Trailer, _diagnostics, LimitSubject(AnyObject, _guard.Bound(PdfLimit.Trailer), read), position);
            _limitsReached.Add((PdfLimit.Trailer, position));
        }
        catch (PdfLimitExceededException exception)
        {
            reached ??= ExceptionDispatchInfo.Capture(exception);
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

    /// <summary>
    /// Takes into the rebuilt index what its object streams hold (<see cref="ExpandEachObjectStream"/>), a load reading as null,
    /// and not keeping, an object the index does not hold yet.
    /// </summary>
    /// <param name="redefinitions">The definitions the scan met again, given back with those the expansion met.</param>
    /// <param name="finishing">Where the document's reports stand as the expansion begins; null for it to record that.</param>
    private ExceptionDispatchInfo? ExpandObjectStreams(ref Redefinitions redefinitions, ReportsMark? finishing)
    {
        _expandingObjectStreams = true;

        // What a round takes in past the numbers the scan found can be dropped, for the next round to take it in again in its
        // own order (GiveBackWhatTheRoundBeforeTook).
        _xref.StartTentative();

        try
        {
            return ExpandEachObjectStream(ref redefinitions, finishing);
        }
        finally
        {
            _expandingObjectStreams = false;
            _expansion = null;
            _xref.KeepTentative();
        }
    }

    /// <summary>
    /// Takes into the rebuilt index the members of each object stream the scan placed, the stream the file writes last first:
    /// a member counts where its stream's definition lies, as an object written there directly would, and the definition the
    /// file writes last wins (<see cref="PdfDiagnosticCode.ObjectRedefined"/>). Each object stream is decoded, and each
    /// object read, as the index it leaves gives them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A round (<see cref="TakeInObjectStreams"/>) loads every object the index places in the file, to tell the object
    /// streams, then takes the streams in from the last written to the first, each decoded as the index stands at its turn:
    /// a later stream's member that replaces an earlier stream's own number leaves that number no object stream, and its
    /// members are not taken in, whatever order the numbers were met in (#348).
    /// </para>
    /// <para>
    /// What a round reads besides the object it tells or decodes is noted: a stream's <c>/Length</c>, an object stream's
    /// <c>/Type</c>, <c>/N</c>, <c>/First</c>, <c>/Filter</c> and <c>/DecodeParms</c>, and what the objects they name lead
    /// to, through objects written directly too, as reading them follows it. A stream whose decoding read a number that a
    /// stream taken in after it then gives another entry is decoded again in the round, once, the streams so met taken in
    /// again in their order, so that the members they give reach the index for the next round: a chain of object streams
    /// each decoded through a member of the stream written before it is so taken in whole in one round. A round that changes
    /// the entry of a number it read — a member of a stream written before the one that read it, or one no stream had taken
    /// in yet, a definition a member replaces —, or gives back to the scan's definition a number the round before took in
    /// that loads as an object stream, read what the index it leaves does not give: what it read and reported is withdrawn,
    /// where it filled the index with it, and the next round reads every object again from that index, and every definition
    /// a member replaced (#356). A stream's <c>/Length</c> or an object stream's <c>/Type</c> that a member gives, and a
    /// member of a stream written before it that an object stream's dictionary names, so take a second round. What the last
    /// round read and reported stands, the guard it reached first is the one a document opened to throw on one throws once
    /// the index is whole, and the definitions it met again are the ones reported.
    /// </para>
    /// <para>
    /// The rounds stop at <see cref="ExpansionRounds"/>: the last decodes no stream again, and the index it leaves stands.
    /// What it read is let go, to be read again from that index (<see cref="ForgetObjectsRead"/>), and so it is where a
    /// member replaced a definition, or where its loads decoded an object stream as often as
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> lets them in a round (<see cref="GetObjectStream"/>).
    /// </para>
    /// </remarks>
    /// <param name="redefinitions">
    /// The definitions the scan met again, given back with those the last round met: each round starts from a copy of them.
    /// </param>
    /// <param name="finishing">
    /// Where the document's reports stand as the expansion begins, which a finish recorded already; null for the expansion
    /// to record it, which copies what was reported (<see cref="MarkReports"/>).
    /// </param>
    /// <returns>The exception a document opened to throw asked for, held until the index is whole; or null.</returns>
    private ExceptionDispatchInfo? ExpandEachObjectStream(ref Redefinitions redefinitions, ReportsMark? finishing)
    {
        var reports = finishing ?? MarkReports();
        var scanned = redefinitions;
        var (indexFull, indexFullAt, structureFullAt) = (_indexFull, _indexFullAt, _structure.IndexFullAt);
        var room = IndexRoomLeft;
        var expansion = new Expansion();

        for (var round = 1; ; round++)
        {
            ExceptionDispatchInfo? reached = null;
            redefinitions = scanned.Copy();

            // The round that stands says whether an object stream could not be decoded, not a stale one before it (#359).
            _objectStreamUndecoded = false;

            var last = round == ExpansionRounds;
            var stale = TakeInObjectStreams(expansion, redefinitions, room, last, ref reached);

            if (!stale || last)
            {
                // What the last round read through an entry it changed afterward, before a member replaced a definition, or
                // through an object stream its loads could not decode again, is let go, the exceptions loads kept among it, to
                // be read again from the index the expansion leaves.
                if (stale || expansion.Replaced || expansion.Cut)
                {
                    ForgetObjectsRead();
                }

                return reached;
            }

            // The round read through entries it changed afterward: what it reported is withdrawn, where it filled the index
            // forgotten, and what it read let go, for the next round to read and report it from the index this one leaves.
            WithdrawReportsSince(reports, again: true);
            ForgetWhatWasRead();
            _indexFull = indexFull;
            _indexFullAt = indexFullAt;
            _structure.IndexFullAt = structureFullAt;
        }
    }

    /// <summary>How many rounds the expansion of a rebuilt index's object streams runs at most (<see cref="ExpandEachObjectStream"/>).</summary>
    /// <remarks>
    /// A round reads what the round before took in, and each costs what the first does: it loads each object the index
    /// places in the file once, the definitions members replaced among them, and decodes each object stream once, and once
    /// more where a stream it takes in afterward changes what that decoding read. The loads decode the object streams they
    /// read from too, each once in a round and again as often as <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>
    /// lets them (<see cref="GetObjectStream"/>): the expansion reads the file's objects four times at most, and decodes each
    /// object stream a bounded number of times, whatever they hold. ISO 32000-1 (7.5.7) keeps the object of an object
    /// stream's <c>/Length</c> out of every object stream: what a stream's length, or an object stream's other entries, take
    /// from a member takes a second round, a chain of object streams each decoded through a member of the stream written
    /// before it included; a third, an object stream whose <c>/Type</c> is a member of a stream the second round alone
    /// tells; a fourth, one step further. No writer chains object streams so, and a rebuild reads a file whose index is
    /// damaged. A file whose rounds never settle — an object stream that lists the number of the stream whose member its own
    /// entries name — runs them all, and its last round stands.
    /// </remarks>
    private const int ExpansionRounds = 4;

    /// <summary>
    /// Runs a round of the expansion (<see cref="ExpandEachObjectStream"/>): tells the object streams among the objects the
    /// index places in the file, takes in their members from the stream written last to the first, decodes again, unless
    /// <paramref name="last"/>, the streams whose decoding read a number a stream taken in after them changed, and gives back
    /// to the scan's definitions what the round before took in that this one does not.
    /// </summary>
    /// <returns>
    /// Whether the round read a number whose entry it then changed, or gave back to the scan's definition a number that loads
    /// as an object stream.
    /// </returns>
    private bool TakeInObjectStreams(Expansion expansion, Redefinitions redefinitions, int room, bool last, ref ExceptionDispatchInfo? reached)
    {
        expansion.Begin(decodesAgain: !last);
        _expansion = expansion;

        try
        {
            List<(long Position, int Number)>? streams = null;

            foreach (var number in _xref.CopyNumbers())
            {
                if (!_xref.TryGet(number, out var entry))
                {
                    continue;
                }

                if (entry.Kind == XRefEntryKind.Regular)
                {
                    if (IsObjectStream(number, ref reached))
                    {
                        (streams ??= []).Add((PositionOf(entry), number));
                    }
                }
                else if (expansion.TryGetScanned(_xref, number, out var scanned) && scanned.Kind == XRefEntryKind.Regular)
                {
                    ReadReplacedDefinition(number, scanned, ref reached);
                }
            }

            if (streams is not null)
            {
                streams.Sort(static (a, b) => b.Position.CompareTo(a.Position));

                for (var place = 0; place < streams.Count; place++)
                {
                    TakeInMembers(streams, place, expansion, redefinitions, room, ref reached);
                }

                // Each stream once at most: the round is stale, having read what it changed, and the next reads every stream
                // again through what these took in.
                while (expansion.TryTakeNextAgain(out var place))
                {
                    TakeInMembers(streams, place, expansion, redefinitions, room, ref reached);
                }
            }

            GiveBackWhatTheRoundBeforeTook(expansion, ref reached);
        }
        finally
        {
            _expansion = null;
        }

        return expansion.Stale;
    }

    /// <summary>
    /// Reads, in a round after the first, the definition of <paramref name="number"/> the scan found, which a member the round
    /// before took in replaced, as the first round read it to tell whether it is an object stream — the number among the loads
    /// in flight, so that a reference back to it reads as null, whatever the index now places there —: what reading it meets
    /// is reported, whatever round the expansion ends with, and nothing of it is kept or noted by the number, which the index
    /// no longer places there.
    /// </summary>
    private void ReadReplacedDefinition(int number, XRefEntry definition, ref ExceptionDispatchInfo? reached)
    {
        var top = _expansionTop;
        _expansionTop = number;
        var loading = _loading.Add(number);
        var outerDeepest = _deepest;
        _deepest = _loading.Count;

        try
        {
            _ = TryParseObjectAt(number, PositionOf(definition), out _, out _, recordedAt: RecordedNowhere);
        }
        catch (PdfLimitExceededException exception)
        {
            // A guard reached reading it is held, as one reached telling an object is.
            reached ??= ExceptionDispatchInfo.Capture(exception);
        }
        finally
        {
            if (loading)
            {
                _loading.Remove(number);
            }

            _deepest = Math.Max(outerDeepest, _deepest);
            _expansionTop = top;

            // What the read kept for itself alone is let go as it ends, as a load's frame lets it go (Resolve).
            if (_loading.Count == 0 && _keptForRead is not null)
            {
                ForgetKeptForRead();
            }

            if (_loading.Count == 0 && _cutKeptForRead is not null)
            {
                KeepLastCutReads();
            }
        }
    }

    /// <summary>
    /// Decodes the object stream at <paramref name="place"/> among <paramref name="streams"/>, unless a stream written after
    /// it listed its number, and takes its members into the rebuilt index where they outrank what the scan gave: a member
    /// counts where its stream lies, and replaces a definition written before it; a number a stream written after it took
    /// in, or that it listed before, keeps that place.
    /// </summary>
    /// <param name="streams">Where the round's object streams lie, and their numbers, the stream written last first.</param>
    /// <param name="place">Where the stream is among <paramref name="streams"/>.</param>
    /// <param name="expansion">What the round under way took in.</param>
    /// <param name="redefinitions">Receives the definitions met again.</param>
    /// <param name="room">How many numbers the scan did not find the index has room for.</param>
    /// <param name="reached">Receives the exception a document opened to throw asked for, unless one is held already.</param>
    private void TakeInMembers(
        List<(long Position, int Number)> streams, int place, Expansion expansion, Redefinitions redefinitions, int room, ref ExceptionDispatchInfo? reached)
    {
        var stream = streams[place];

        // A stream written after this one that lists its number leaves it no object stream.
        if (expansion.Taken.ContainsKey(stream.Number))
        {
            return;
        }

        expansion.Decoding = place;
        var contents = DecodeObjectStream(stream.Number, ref reached);
        expansion.Decoding = -1;

        if (contents is null)
        {
            return;
        }

        for (var index = 0; index < contents.Count; index++)
        {
            var member = contents.NumberAt(index);

            // Replacing an entry takes no room.
            if (expansion.Taken.ContainsKey(member))
            {
                redefinitions.Add(member);
            }
            else if (expansion.TryGetScanned(_xref, member, out var held))
            {
                // The stream's own number lies where the stream does, and keeps its place. A definition written directly after
                // the stream that holds no value — an update cut right after a header — is no newer object than the member,
                // which is kept as a definition before it is (#351). Only such a number is asked, for the header the scan
                // indexed, which its memo may already know, and at its first listing: a later one keeps that place whatever
                // the answer, and asking again would read the definition again for each.
                var heldAt = held.Kind == XRefEntryKind.Regular ? PositionOf(held) : long.MaxValue;
                var empty = held.Kind == XRefEntryKind.Regular && stream.Position < heldAt && contents.IndexOf(member) == index &&
                    DefinitionHoldsNoValue(heldAt);
                redefinitions.Add(member, empty);

                if (stream.Position > heldAt || empty)
                {
                    Take(expansion, member, XRefEntry.Compressed(stream.Number, index));
                    expansion.Replaced = true;
                }
            }
            else if (HasRoomInRebuild(room > expansion.Added, stream.Position, ref reached))
            {
                // The numbers the round before took in past the scan's stay in the index until the round gives them back:
                // where they leave no room for one it does not hold, those this round has not taken are given back now, so
                // that no round holds more numbers than the bound.
                if (!IndexHasRoom && !_xref.TryGet(member, out _))
                {
                    GiveBackAddedBefore(expansion);
                }

                Take(expansion, member, XRefEntry.Compressed(stream.Number, index));
                expansion.Added++;
            }
        }
    }

    /// <summary>
    /// Takes <paramref name="entry"/> into the rebuilt index for <paramref name="number"/>, in the round under way: what was
    /// read of the number is let go where its entry changes, the round is stale where it read the number before, and the
    /// streams whose decoding read it are decoded again (<see cref="Expansion.Changed"/>).
    /// </summary>
    private void Take(Expansion expansion, int number, XRefEntry entry)
    {
        expansion.NoteScanned(_xref, number);

        if (!_xref.TryGet(number, out var held) || held != entry)
        {
            expansion.Changed(number);
            ForgetObject(number);
            _xref.Set(number, entry);
        }

        expansion.Taken[number] = entry;
        expansion.Layer.Add(number);
    }

    /// <summary>
    /// Gives back to the scan's definitions the numbers the round before took in that the round under way does not, and
    /// records the numbers the scan did not find in the order the round under way took them in, those it did not left out.
    /// </summary>
    private void GiveBackWhatTheRoundBeforeTook(Expansion expansion, ref ExceptionDispatchInfo? reached)
    {
        List<int>? givenBack = null;

        if (expansion.Previous is { } previous)
        {
            foreach (var number in previous)
            {
                if (expansion.Taken.ContainsKey(number))
                {
                    continue;
                }

                expansion.Stale |= expansion.Reads.Contains(number);
                ForgetObject(number);

                if (expansion.Scanned(number) is { } scanned)
                {
                    _xref.Set(number, scanned);
                    (givenBack ??= []).Add(number);
                }
            }

            RecordAddedInOrder(expansion);
        }

        expansion.Previous = expansion.Layer;

        // A definition given back is one no round told since a member took its number: one that loads as an object stream
        // takes another round.
        if (givenBack is not null)
        {
            foreach (var number in givenBack)
            {
                expansion.Stale |= IsObjectStream(number, ref reached);
            }
        }
    }

    /// <summary>
    /// Gives back, mid-round, the numbers past the scan's the round before took in that the round under way has not taken in
    /// yet, which leave the index no room for one more: the round is stale where it read one, which it may take in again
    /// afterward, room counted for it again. Once a round: the index then holds the scan's numbers and the round's own.
    /// </summary>
    private void GiveBackAddedBefore(Expansion expansion)
    {
        if (expansion.Previous is not { } previous || expansion.GaveBackAdded)
        {
            return;
        }

        expansion.GaveBackAdded = true;

        foreach (var number in previous)
        {
            if (!expansion.Taken.ContainsKey(number) && expansion.Scanned(number) is null)
            {
                expansion.Stale |= expansion.Reads.Contains(number);
                ForgetObject(number);
            }
        }

        RecordAddedInOrder(expansion);
    }

    /// <summary>
    /// Records anew, tentatively, the numbers past the scan's the round under way took in, in the order it took them, and
    /// drops the others recorded so (<see cref="PdfXRefTable.DropTentative"/>).
    /// </summary>
    private void RecordAddedInOrder(Expansion expansion)
    {
        _xref.DropTentative();
        _xref.StartTentative();

        foreach (var number in expansion.Layer)
        {
            if (expansion.Scanned(number) is null)
            {
                _xref.Set(number, expansion.Taken[number]);
            }
        }
    }

    /// <summary>
    /// What the rounds of the expansion of a rebuilt index's object streams hold (<see cref="ExpandEachObjectStream"/>): the
    /// scan's entry of each number a round took in, the numbers the round before took in, and what the round under way took
    /// in, read, added, decodes again and decoded.
    /// </summary>
    private sealed class Expansion
    {
        /// <summary>The entry the scan gave each number a round took in, or null for a number it did not find.</summary>
        private readonly Dictionary<int, XRefEntry?> _scanned = new(SeededComparer.Instance);

        /// <summary>
        /// The places among the round's object streams of those whose decoding read each number, by the number read; null
        /// until one is noted, and in a round that decodes no stream again.
        /// </summary>
        private Dictionary<int, List<int>>? _readBy;

        /// <summary>The places of the streams the round decodes again, the first place first; null until one is queued.</summary>
        private PriorityQueue<int, int>? _again;

        /// <summary>The places of the streams the round queued to decode again, each queued once in a round.</summary>
        private HashSet<int>? _queued;

        /// <summary>How many times the round's loads decoded each object stream, by its number; null until one did.</summary>
        private Dictionary<int, long>? _decodings;

        /// <summary>Whether the round decodes again the streams whose decoding read a number a later take-in changed.</summary>
        private bool _decodesAgain;

        /// <summary>Gets or sets the numbers the round before took in, in the order it took them; null in the first round.</summary>
        public List<int>? Previous { get; set; }

        /// <summary>Gets what the round under way took in, by number.</summary>
        public Dictionary<int, XRefEntry> Taken { get; private set; } = new(SeededComparer.Instance);

        /// <summary>Gets the numbers the round under way took in, in the order it took them.</summary>
        public List<int> Layer { get; private set; } = [];

        /// <summary>Gets the numbers the round under way read (<see cref="NoteRead"/>).</summary>
        public HashSet<int> Reads { get; private set; } = new(SeededComparer.Instance);

        /// <summary>Gets or sets how many numbers the scan did not find the round under way took in.</summary>
        public int Added { get; set; }

        /// <summary>Gets or sets whether the round under way read what the index it leaves does not give.</summary>
        public bool Stale { get; set; }

        /// <summary>Gets or sets whether a member the round under way took in replaced a definition the scan found.</summary>
        public bool Replaced { get; set; }

        /// <summary>
        /// Gets or sets whether the round under way gave back already the numbers past the scan's the round before took in
        /// that it had not taken (<see cref="GiveBackAddedBefore"/>).
        /// </summary>
        public bool GaveBackAdded { get; set; }

        /// <summary>
        /// Gets or sets whether a load of the round under way read an object as null for want of decoding its object stream
        /// again (<see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>).
        /// </summary>
        public bool Cut { get; set; }

        /// <summary>
        /// Gets or sets the place among the round's object streams of the one whose members the round is taking in, while it
        /// is decoded; -1 otherwise.
        /// </summary>
        public int Decoding { get; set; } = -1;

        /// <summary>Starts a round, which holds nothing yet, and decodes streams again where <paramref name="decodesAgain"/> says so.</summary>
        public void Begin(bool decodesAgain)
        {
            Taken = new(SeededComparer.Instance);
            Layer = [];
            Reads = new(SeededComparer.Instance);
            Added = 0;
            Stale = false;
            Replaced = false;
            GaveBackAdded = false;
            Cut = false;
            Decoding = -1;
            _decodesAgain = decodesAgain;
            _readBy = null;
            _again = null;
            _queued = null;
            _decodings = null;
        }

        /// <summary>
        /// Notes that the round read object <paramref name="number"/>, besides the object it tells or decodes: a load or a
        /// decoding it makes, or one they make in turn, resolved it; and, while it takes a stream's members in, that the
        /// stream's decoding did.
        /// </summary>
        public void NoteRead(int number)
        {
            Reads.Add(number);

            if (Decoding < 0 || !_decodesAgain)
            {
                return;
            }

            _readBy ??= new(SeededComparer.Instance);

            if (!_readBy.TryGetValue(number, out var places))
            {
                places = [];
                _readBy[number] = places;
            }

            // A decoding reads a number as often as its dictionary names it: noted once.
            if (places.Count == 0 || places[^1] != Decoding)
            {
                places.Add(Decoding);
            }
        }

        /// <summary>
        /// Notes that the round gave <paramref name="number"/> another entry: the round is stale where it read the number,
        /// and the streams whose decoding read it are queued to decode again, each once in a round.
        /// </summary>
        public void Changed(int number)
        {
            Stale |= Reads.Contains(number);

            if (_readBy is null || !_readBy.TryGetValue(number, out var places))
            {
                return;
            }

            foreach (var place in places)
            {
                if ((_queued ??= new HashSet<int>(SeededComparer.Instance)).Add(place))
                {
                    (_again ??= new()).Enqueue(place, place);
                }
            }
        }

        /// <summary>Takes the place of the next stream the round decodes again, the first among its streams first.</summary>
        public bool TryTakeNextAgain(out int place)
        {
            place = -1;
            return _again is not null && _again.TryDequeue(out place, out _);
        }

        /// <summary>
        /// Determines whether the round's loads decoded object stream <paramref name="number"/> once and
        /// <paramref name="passes"/> times again already, and may not decode it again.
        /// </summary>
        public bool Spent(int number, int passes) => _decodings is not null && _decodings.TryGetValue(number, out var decoded) && decoded > passes;

        /// <summary>Counts a decoding of object stream <paramref name="number"/> a load of the round makes.</summary>
        public void CountDecoding(int number)
        {
            _decodings ??= new(SeededComparer.Instance);
            _decodings[number] = _decodings.GetValueOrDefault(number) + 1;
        }

        /// <summary>Records the entry <paramref name="index"/> holds for <paramref name="number"/> as the scan's, unless one is recorded.</summary>
        public void NoteScanned(PdfXRefTable index, int number)
        {
            if (!_scanned.ContainsKey(number))
            {
                _scanned[number] = index.TryGet(number, out var entry) ? entry : null;
            }
        }

        /// <summary>
        /// Gets the entry the scan gave <paramref name="number"/>: the one recorded, or, for a number no round took in, the one
        /// <paramref name="index"/> holds.
        /// </summary>
        public bool TryGetScanned(PdfXRefTable index, int number, out XRefEntry entry)
        {
            if (_scanned.TryGetValue(number, out var recorded))
            {
                entry = recorded.GetValueOrDefault();
                return recorded.HasValue;
            }

            return index.TryGet(number, out entry);
        }

        /// <summary>Gets the entry the scan gave <paramref name="number"/>, which a round took in, or null for one it did not find.</summary>
        public XRefEntry? Scanned(int number) => _scanned[number];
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
    /// Determines whether object <paramref name="number"/>, which the index places in the file, is an object stream: loads
    /// it, and notes it hidden by a guard where one cut it short of a stream, or where its <c>/Type</c> names no
    /// <c>/ObjStm</c> through a reference to an object a guard cut or left out of the index — the round's own cut among them
    /// (<see cref="GetObjectStream"/>) —, as <see cref="ObjectStreamContents.TryCreate"/> takes such a <c>/Type</c>: the
    /// stream's members are then left out for the guard's reasons, and the chain's index may place them in it.
    /// </summary>
    private bool IsObjectStream(int number, ref ExceptionDispatchInfo? reached)
    {
        var top = _expansionTop;
        _expansionTop = number;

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

            if (stream.Dictionary.IsOfType(PdfName.ObjStm))
            {
                return true;
            }

            if (HeaderValueHidden(stream.Dictionary, PdfName.Type))
            {
                _objectStreamsHiddenByGuard.Add(number);
            }

            return false;
        }
        catch (PdfLimitExceededException exception)
        {
            // A guard reached loading the object hides it, as one reached without throwing would.
            reached ??= ExceptionDispatchInfo.Capture(exception);
            _objectStreamsHiddenByGuard.Add(number);
            return false;
        }
        finally
        {
            _expansionTop = top;
        }
    }

    /// <summary>
    /// Decodes the object stream <paramref name="number"/>, which <see cref="IsObjectStream"/> told, and keeps what it holds;
    /// null when it cannot be read, a guard that hid it noted.
    /// </summary>
    private ObjectStreamContents? DecodeObjectStream(int number, ref ExceptionDispatchInfo? reached)
    {
        ObjectStreamContents? contents;
        ReadDepth depth;
        var reentries = _reentries;
        var depthBase = _loading.Count;
        var outerDeepest = _deepest;
        _deepest = depthBase;
        var nestingCuts = _nestingCuts;
        var transientCuts = _transientCuts;
        var holderNulls = _holderNulls;
        var top = _expansionTop;
        _expansionTop = number;

        try
        {
            // Told an object stream as the round began, and read again where the cache let it go since: a read the round
            // changed since leaves the round stale, the next one telling it again.
            if (GetIndexedObject(number) is not PdfStream stream)
            {
                return null;
            }

            contents = ObjectStreamContents.TryCreate(
                this, number, stream, _diagnostics, _objectStreamReports, new TransientCutMark(nestingCuts, transientCuts, holderNulls), out var hidden);

            if (contents is null && hidden)
            {
                _objectStreamsHiddenByGuard.Add(number);
            }
            else if (contents is null && stream.Dictionary.GetRaw(PdfName.N)?.Resolve() is not PdfInteger { Value: 0 })
            {
                // A stream that lists no member holds none the index could lack.
                _objectStreamUndecoded = true;
            }

            // How deep the decoding went, taken before the deepest load of the reads before it is restored below: kept with
            // that, the contents would serve only reads made from as shallow as those reads went.
            depth = DepthSince(depthBase, nestingCuts, transientCuts);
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
            _expansionTop = top;
        }

        // Contents decoded without an object the index did not hold yet are decoded again when first asked for.
        if (contents is not null && reentries == _reentries)
        {
            KeepObjectStream(number, contents, depth);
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
        _movedMembers.Remove(number);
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
        _headerCutAtLoad?.Remove(number);
        _endObjMissing.Remove(number);
        _streamLengthFaults.Remove(number);
        _nullWhileDecoding.Remove(number);

        _objectStreams.RemoveAll(number);
    }

    /// <summary>
    /// Lets go of every object the reader kept and noted, and of the object streams it decoded, for an index the last round
    /// of the expansion changed after objects were read through it: each is read again from the final index. The object
    /// streams a guard hid stay noted, as the expansion left them.
    /// </summary>
    private void ForgetObjectsRead()
    {
        ForgetThrows();
        _cache.Clear();
        _cacheOrder.Clear();
        _carriedGenerations.Clear();
        _movedMembers.Clear();
        _walkLoads = null;
        ForgetCutReads();
        _objectStreams.Clear();
        _nullWhileDecoding.Clear();
        _unproduced.Clear();
        _cutAtLimit.Clear();
        _headerCutAtLoad = null;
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
        _catalogFoundAs = number;

        // The file's structure is what the document opened with: the catalog a rebuild run since took is the reader's.
        if (!_opened)
        {
            _structure.CatalogFoundAs = number;
        }

        // A rebuild after opening sets aside the catalog a search took, and finds the same object again: said once. One that
        // takes another object says so. A /Root a guard hid — one the trailer lacks where a guard cut a trailer, or names an
        // object a guard left out of the index — is the guard's, whose report stands for it (ADR 34, #423).
        var rootHidden = RootHiddenByGuard();
        Trailer.SetEntry(PdfName.Root, new PdfReference(new PdfObjectId(number, generation), _referenceSource));

        if (number == _catalogReportedAs)
        {
            return;
        }

        _catalogReportedAs = number;

        if (!rootHidden)
        {
            _diagnostics.RecordRepair(
                PdfDiagnosticCode.TrailerRootRecovered,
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
