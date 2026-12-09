using System.Buffers;
using System.Globalization;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    /// <summary>
    /// Reads the chain of cross-reference sections from the newest, following each <c>/Prev</c> and the
    /// <c>/XRefStm</c> of a hybrid file.
    /// </summary>
    /// <remarks>
    /// A section the chain names must be read, or the objects only it indexes are lost. One that is not where
    /// it is named is looked for nearby, as an object is — but for one that is there and cannot be read, the
    /// <c>xref</c> keyword or a stream whose dictionary gives <c>/Type /XRef</c>, which is reported where it is: the
    /// offset names it, and any section near it is another (#281). Looked for nearby, the nearest place that declares itself
    /// a section so is the section found moved, though it cannot be read: it is reported where it was found, as where it is
    /// named, rather than passed over for an older section farther off. One that cannot be found or read is reported and
    /// leaves the index incomplete: the chain stops at a lost <c>/Prev</c> and goes on past a lost <c>/XRefStm</c>,
    /// and an object the index then lacks is looked for by rebuilding it, when it is asked for. A cross-reference stream
    /// whose dictionary gives <c>/Type /XRef</c> and a <c>/Prev</c>, read whole, is lost for its rows alone: the chain goes
    /// on through that <c>/Prev</c>, and no older section's row stands for a number the stream declares, which is looked
    /// for by rebuilding the index too (#208) — but where <c>startxref</c> names it, the whole file is rebuilt, as for any
    /// first section that cannot be read. So does a classic table a <c>/Prev</c> names whose fault lies among its rows,
    /// read on from its first fault to its trailer, which is merged: the chain goes on through that trailer's <c>/Prev</c>,
    /// under the checks any <c>/Prev</c> is read under, and no older section's row stands for a number below its
    /// <c>/Size</c>, nor in the rest of a subsection its faults ended (#324); one whose trailer a guard cut has its
    /// <c>/Prev</c> judged as a whole read of the table judges it, an offset in the file the chain has not reached the
    /// guard's, as below.
    /// A section read only in part — a row that is no row ends a subsection, a stream
    /// holds fewer rows than it declares, the end of the file cuts a table before its trailer once it read a row, a row is
    /// refused — is kept, the section <c>startxref</c> names among them: its rows are read and its trailer followed where it
    /// has one, it is reported once, the index is left incomplete, and no section read after it stands for a number whose
    /// row it lost (#207, #210). Nothing is rebuilt at opening that nobody asks for. A section the chain has already
    /// reached — by the offset that names it, or where it starts, read there, or reached there and lost though it declares
    /// itself one —, is not read again, whatever white space or comments the offset that names it again falls short by, nor
    /// whatever byte of a stream's header's object number it names, the section told by its data (#332): named by a
    /// <c>/Prev</c>, it ends the chain in a loop (#188) — but a hybrid file's stream the chain read only through a newer
    /// table's <c>/XRefStm</c> that starts before the section whose <c>/Prev</c> it is, an older revision's under updates
    /// appended to the file, which the <c>/Prev</c> reads again, that <c>/XRefStm</c> reported (#330), and the stream a
    /// table's own <c>/XRefStm</c> read, which that table's <c>/Prev</c> reaches through where its number ends, and reads,
    /// as where the two name one offset (#156) — past a guard that keeps that <c>/Prev</c> from being read, reading nothing,
    /// the <c>/XRefStm</c> reported as naming what its <c>/Prev</c> reaches too, as where that <c>/Prev</c> names the
    /// header's first byte (#469) —; named by an <c>/XRefStm</c>, it is recorded as
    /// named again, a hybrid file's stream counting for each table that names it (#156). Where a table's <c>/Prev</c> names
    /// a classic table, read there or found moved near there, that the stream the first table's <c>/XRefStm</c> read starts
    /// before, and whose rows give a row for the object number that stream's reading read — free, or in use at the offset
    /// that reading started at, past white space —, the stream is that classic table's own revision's, as Acrobat's
    /// PDFMaker, Word, Excel, InDesign and Aspose write an update: its stream, its objects, a table with rows, then a table
    /// that names that one through <c>/Prev</c> and the stream through <c>/XRefStm</c>. Where the classic table's own
    /// <c>/Prev</c> reaches the stream, at the top of the loop or in the search near the offset it names, the stream is
    /// never its previous section, and the <c>/Prev</c> is stale: the stream is neither read again nor looped on, the
    /// search near the offset looks for the section the <c>/Prev</c> means, passing the stream over, and no
    /// <c>/XRefStm</c> is reported; past a guard that keeps that <c>/Prev</c> from being read, the section it means is the
    /// guard's (#466). Only that table's rows are watched, for that one stream: a table that copies the <c>/XRefStm</c>,
    /// which has the stream read through a newer table, a stream read from inside its object number, a <c>/Prev</c> that
    /// reaches the stream through more than 64 signs, and Word's copy layout with a row still read as #330 reads them, and
    /// a stream a table gives an in-use row and names through <c>/Prev</c> as its previous section, as #330's layout may,
    /// reads as the table's own (#471). A table that gives the stream no row is read as #330 reads it, whatever writer made
    /// it: an update whose table indexes no object of the stream's, and the copy Word leaves, whose table's <c>/Prev</c>
    /// names the stream its own <c>/XRefStm</c> names and a newer table's <c>/XRefStm</c> copies, look to the chain as an
    /// older revision's stream does. An <c>/XRefStm</c> that names no
    /// cross-reference stream of its table's revision — a classic table, the table itself among them, or a section the chain
    /// reads through <c>/Prev</c> or <c>startxref</c> — is reported, and leaves the index incomplete: the stream the table
    /// meant is unknown, as the section past a loop is. One that reaches the section its own table's <c>/Prev</c> reaches —
    /// by the same offset, through the white space before it, or found near the offset it names — is not followed: the
    /// <c>/Prev</c> reads that section whole, its own links with it. A classic table an <c>/XRefStm</c> names is read in the
    /// stream's place all the same, its rows taken and its own links left unread (#263). A section whose rows a guard
    /// stopped — cut them, or filled the index at them —, or a hybrid table whose stream a guard so stopped, ends the chain:
    /// an older section's rows would stand for those the guard left unread. So does a table whose trailer
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> cut, whose keys past the cut the older trailers would stand for, and a
    /// cross-reference stream a guard's cut of a value its rows are read with keeps from being read, its dictionary read
    /// whole. What it names is judged all the same, as far as the guard lets it be, and nothing past the guard is read (#264,
    /// #328, #329): a <c>/Prev</c> or an <c>/XRefStm</c> that can name no section whatever the guard hid — no offset, an
    /// offset outside the file, a section the chain has reached, what the table's <c>/Prev</c> reaches too — is reported as
    /// a whole read reports it, and leaves the index incomplete as a whole read does; one that may name a sound section — an
    /// offset in the file the chain has not reached, a reference to a row the guard left unread — is the guard's. A key a cut
    /// trailer gives whole before the cut is the trailer's, though a repeat of it past the cut would win read whole, as
    /// only an invalid file repeats a key; and the <c>/XRefStm</c> it so gives, its table's rows read whole, is followed: the
    /// stream's rows are the table's own revision's, and no row of the table was lost for an older one to stand for. What
    /// became of each section is recorded in <see cref="Structure"/>, for the validation rules.
    /// </remarks>
    /// <param name="startOffset">The offset <c>startxref</c> gives.</param>
    private bool TryReadXRefChain(long startOffset)
    {
        var guards = _guardsReached;
        var visited = new HashSet<long>(SeededComparer.Instance);

        // The record of what the chain named, or read, first at each position it reached: where each section was named,
        // and where it starts once read. An /XRefStm that names a position again is recorded as naming what is there
        // (#156), keyed as the positions the chain read at are (_sectionsReadAt).
        var sectionsAt = new Dictionary<long, XRefSectionRecord>(SeededComparer.Instance);

        // The record of an /XRefStm that names what its table's /Prev names, which that /Prev reads next.
        XRefSectionRecord? namedWithPrevious = null;

        // The record of what the table's /XRefStm read in the stream's place, its links left unread, which that table's /Prev,
        // read next, may come to through the search near the offset it names (#156).
        XRefSectionRecord? readInStreamsPlace = null;

        // The record of the cross-reference stream a newer table's /XRefStm read in the stream's place, which the table's own
        // /XRefStm names again: the search near the offset the table's /Prev, read next, names tells by it which streams there
        // may be the table's own, as by a stream the /XRefStm read (#156); and the record of that naming again, which names
        // what that /Prev reads where its search takes the stream (#330).
        XRefSectionRecord? streamNamedAgain = null;
        XRefSectionRecord? namingAgain = null;

        // The record of the stream a newer table's /XRefStm read in the stream's place that the table read next gives a row
        // for, its own revision's, which that table's /Prev, read next, cannot mean (#466).
        XRefSectionRecord? ownRevisionsStream = null;
        var offset = startOffset;
        var sections = 0;
        var naming = "startxref";
        var namedFrom = _structure.ChainReadFrom >= 0 ? -1 : _structure.StartXRefPosition;

        // Whether the offset was named by a section a guard ended the chain at — its rows stopped, its trailer cut, a value its
        // rows are read with cut —: judged, never read (#264, #328, #329).
        var pastGuard = false;

        // What that guard did, in the words of a report on an /XRefStm the /Prev it ends the chain at reaches too (#469).
        string? guardPassed = null;

        while (offset >= 0)
        {
            // What the /XRefStm of the table that names this offset read, if the offset is that table's /Prev.
            var streamsPlace = readInStreamsPlace;
            readInStreamsPlace = null;
            var namedAgainStream = streamNamedAgain;
            var namedAgain = namingAgain;
            streamNamedAgain = null;
            namingAgain = null;
            var tablesOwn = ownRevisionsStream;
            ownRevisionsStream = null;
            var passedGuard = guardPassed ?? "ended the chain there";
            guardPassed = null;

            // An offset in the file that a section a guard ended the chain at names, where the chain has not been, is where
            // the guard hides the older sections, which its report says: a section there would be read only past the guard.
            // One the chain has reached, or one outside the file, names no section there whatever the guard hid, and is judged
            // as a whole read judges it.
            var reached = ReachedAt(offset, visited, out var reachedStart);

            if (pastGuard && reached < 0 && IsInFile(PositionOf(offset)))
            {
                break;
            }

            // What the table's own /XRefStm read in the stream's place, which its /Prev reaches through where the header's object
            // number ends — at another byte of that number, or a byte of its token from which a load reads no header, a - of a
            // run a + starts —, is no loop: the table's two links reach one section, which the /Prev reads, whole, as where
            // they name one offset (#156, #332). Its reading there, or the search near the offset it names, comes to that
            // section — past a guard that keeps the /Prev from being read, nothing is read, below (#469). A /Prev that names an
            // offset the chain named before, or where a section it reached starts, loops.
            var reachesStreamsPlace = reachedStart >= 0 && reached != reachedStart &&
                streamsPlace is { Kind: XRefSectionKind.Stream } readInPlace && reached == readInPlace.Offset + readInPlace.Padding;

            // Under updates appended to the file, such a stream that starts past the section whose /Prev this is, newer than
            // it, is no older revision's, whatever writer's arithmetic left the /Prev there — the end of the file its update
            // closes, where the next update's stream starts, as Acrobat's PDFMaker leaves it —: that /Prev loops back to what
            // the chain read, as any /Prev that names a section it read does.
            var reachedRecord = reached >= 0 ? sectionsAt.GetValueOrDefault(reached) : null;

            // Such a stream before the classic table whose /Prev this is, which that table gives a row for — free, or in
            // use where the stream's reading started —, is the table's own revision's, an update writing its stream before
            // its tables, and never its previous section: the /Prev is stale, and the search near the offset looks for the
            // section it means (#466).
            var staleAtOwn = tablesOwn is { ReadOnlyThroughXRefStm: true } && ReferenceEquals(reachedRecord, tablesOwn) &&
                StartsBefore(tablesOwn, namedFrom);
            var readOnlyThere = !staleAtOwn && reachedRecord is { ReadOnlyThroughXRefStm: true } &&
                !ReferenceEquals(reachedRecord, streamsPlace) && StartsBefore(reachedRecord, namedFrom)
                ? reachedRecord
                : null;

            if (staleAtOwn)
            {
                // Past a guard that keeps the /Prev from being read, the section it means, which the search would look for, is the
                // guard's to hide, as at an offset in the file the chain has not reached.
                if (pastGuard)
                {
                    break;
                }
            }
            else if (readOnlyThere is not null)
            {
                // A hybrid file's stream the chain read only through a newer table's /XRefStm, which an older section's /Prev
                // reaches and which starts before it, is an older revision's: that /XRefStm is at fault, not the /Prev, and
                // there is no loop. The /Prev
                // reads the stream again, where it names it or where its search near that offset finds it, and the newer
                // table's /XRefStm is reported once it has (ReportReadAgain) — or here, past a guard that keeps the /Prev from
                // being read, and below, where the section count guard does, as a whole read reports it (#330).
                if (pastGuard)
                {
                    ReportReadAgain(readOnlyThere, namedFrom);
                    break;
                }
            }
            else if (reachesStreamsPlace && pastGuard)
            {
                // The /XRefStm names what its /Prev reaches too, as where that /Prev names the header's first byte and the
                // /XRefStm is left to it: reported, the rows it read standing, and nothing past the guard read (#469).
                ReportNoStream(streamsPlace!, $"the section its /Prev reaches too, past the guard that {passedGuard}");
                break;
            }
            else if (reached >= 0 && !reachesStreamsPlace)
            {
                // The section the chain should have gone on to is unknown: what only it indexed is the index's to
                // find, as a missing section's is.
                // Placed at the section looped back to, a position in the file — where it starts, when the offset names the
                // white space before it, whether the chain named that offset before or not (#188) —; one named outside the
                // file, as an /XRefStm and a /Prev naming the same offset past its end are, is placed at what named it. An
                // offset the chain named and found no section at, nor any reached past the white space there, is where it
                // loops: one where it found the section moved among them.
                _indexIncomplete = true;
                var looped = reached;

                if (IsInFile(looped) && !_sectionsReadAt.Contains(looped))
                {
                    // Where the chain read, or looked for, a section at the offset, it knows where the first token there
                    // starts; a section found moved from it keeps the loop where it was named, known without a look. Only an
                    // offset that leads to what another link's record holds is looked at again.
                    var start = sectionsAt.GetValueOrDefault(looped) switch
                    {
                        { } there when there.Offset == looped => looped + there.Padding,
                        { } moved when moved.NamedOffset == looped => looped,
                        _ => StartOf(looped, out _),
                    };
                    looped = _sectionsReadAt.Contains(start) ? start : looped;
                }

                // A section the chain named there may have been read, or not: one read where it was found moved is read all
                // the same, though the chain named another offset for it, and one that is there and could not be read,
                // though it declares itself one, was reached, where it starts, or where the chain found it moved. Anything
                // else is an offset the chain only named: an /XRefStm that names nothing, named again by a /Prev, among them.
                // What was first named, or read, at a position the chain reached is recorded there, and changes its state
                // when it is read where it was named, or found moved.
                var target = sectionsAt.GetValueOrDefault(looped) switch
                {
                    { State: XRefSectionState.Read or XRefSectionState.Relocated } => XRefLoopTarget.Read,
                    { State: XRefSectionState.Malformed } lost when _sectionsReadAt.Contains(lost.Offset + lost.Padding) => XRefLoopTarget.Reached,
                    _ => XRefLoopTarget.Named,
                };
                _structure.LoopOffset = looped;
                _structure.LoopWrittenOffset = offset;

                // The white space and comments the offset falls short of that section by are those its start crossed, where it
                // reached it so — a stream reached by where its header's number ends among them, whatever byte of that number
                // its reading started at (#332) —; otherwise those between the offset and where the section the chain looped
                // back to starts.
                _structure.LoopPadding = reachedStart >= 0
                    ? reachedStart - PositionOf(offset)
                    : Math.Max(0, looped - PositionOf(offset));
                _structure.LoopTarget = target;
                _structure.LoopNamedBy = naming;
                _structure.LoopNamedFrom = namedFrom;
                var inFile = IsInFile(looped);
                var what = target switch
                {
                    XRefLoopTarget.Read => "which the chain has already read",
                    XRefLoopTarget.Reached => "where the chain has already reached a section it could not read",
                    _ => inFile ? "which the chain has already named" : "outside the file, which the chain has already named",
                };
                _diagnostics.RecordWarning(
                    PdfDiagnosticCodes.XRefChainCycle,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The cross-reference chain loops back on itself: the {naming} of the section at offset {namedFrom} names offset {DescribeOffset(offset)}, {what}."),
                    inFile ? looped : namedFrom);
                break;
            }

            visited.Add(offset);

            // A section is a unit of the opening's work: the token is checked before it is read, and the sections recorded so
            // far — a hybrid table and its stream two of them — are the units completed (ADR 61).
            _monitor.Advance(_structure.Sections.Count);

            if (++sections > _guard.Bound(PdfLimit.XRefSectionCount))
            {
                // Each incremental save adds a section, so a long chain is a sound file saved often; the newest
                // sections, read first, are the ones that win, and what only the older ones index reads as null until the
                // guard is lifted.
                // Placed where the chain goes on, a position in the file; one named outside the file is placed at what
                // named it, the offset in the message, as a section that is missing is (#125).
                _cutByGuard = true;

                // An /XRefStm of the table before that names what this /Prev names too was reported as naming what the chain
                // looks for there, which the guard keeps it from reading: the guard hides what is there, as past a guard
                // that stopped the table (#156, #264).
                if (namedWithPrevious is { NamesWhatPreviousReads: true } leftToGuard)
                {
                    leftToGuard.NamesWhatPreviousReads = false;
                    leftToGuard.NamesNoStream = leftToGuard.PreviousReachesByAnotherOffset
                        ? "what its /Prev reaches too, past the guard that ended the chain there"
                        : "what its /Prev names too, past the guard that ended the chain there";
                }

                // A hybrid file's stream the chain read only through a newer table's /XRefStm, which this /Prev reaches and
                // which starts before the section whose /Prev it is, is an older revision's whatever the guard hides past it:
                // that /XRefStm is reported, as past a guard that stopped the table, before the guard's own report (#330).
                if (readOnlyThere is not null)
                {
                    ReportReadAgain(readOnlyThere, namedFrom);
                }

                var cut = PositionOf(offset);
                var inFile = IsInFile(cut);

                // An older section the file can hold may give what the trailers read lack; one outside the file gives
                // nothing.
                _structure.TrailersHiddenByGuard |= inFile;
                _structure.ChainCutAt = cut;
                _structure.ChainCutWrittenOffset = offset;
                _structure.ChainCutNamedFrom = namedFrom;
                ReachLimit(
                    PdfLimit.XRefSectionCount,
                    inFile
                        ? string.Create(
                            CultureInfo.InvariantCulture,
                            $"The cross-reference chain has more than {CountText.Of(_guard.Bound(PdfLimit.XRefSectionCount), "section", "sections")}; the older ones were not read.")
                        : string.Create(
                            CultureInfo.InvariantCulture,
                            $"The cross-reference chain has more than {CountText.Of(_guard.Bound(PdfLimit.XRefSectionCount), "section", "sections")}; the older ones were not read: the chain goes on at offset {DescribeOffset(offset)}, outside the file."),
                    inFile ? cut : namedFrom);
                break;
            }

            // Whether the sections read so far refused every number is noted before this one refuses what it loses, so that its
            // report, made once it refused it, tells the two apart (#210).
            var section = new XRefSectionRecord(naming, PositionOf(offset), namedFrom)
            {
                WrittenOffset = offset,
                EveryNumberRefusedBefore = _everyNumberRefused,
            };
            _structure.Add(section);
            sectionsAt.TryAdd(section.NamedOffset, section);

            if (namedWithPrevious is not null)
            {
                // The /XRefStm of the table before named this section too: the /Prev reads it, and it is what the offset that
                // /XRefStm names leads to, should an older table name that offset again.
                namedWithPrevious.ReadAs = section;
                sectionsAt.TryAdd(namedWithPrevious.NamedOffset, section);
                namedWithPrevious = null;
            }


            // A row the section gives for the stream the table before it read through /XRefStm, read where it is named or where
            // its search finds it, tells that stream the section's own revision's, should its /Prev reach it; that search passes
            // over the stream the table before it gives a row for (#466). So does a row for the stream that table's /XRefStm
            // named again, a newer table having copied it and read it first (#471).
            _watchedStream = streamsPlace is { Kind: XRefSectionKind.Stream } ? streamsPlace
                : namedAgainStream is { Kind: XRefSectionKind.Stream } ? namedAgainStream : null;
            _watchedStreamIndexedBy = null;
            _tablesOwnStream = tablesOwn;
            long previous, hybrid;
            var state = staleAtOwn
                ? PassOverTablesOwnStream(section, tablesOwn!, out previous, out hybrid)
                : TryReadXRefSection(section.Offset, section, out previous, out hybrid);

            if (state != XRefSectionState.Read)
            {
                // The first section is where startxref says, and one that is not there leaves no index to
                // complete: the file is scanned whole, which is reported. A later one is named by the section
                // before it.
                if (sections == 1)
                {
                    // What gives a /W and says it is another type holds no section, as where a /Prev names it (#281).
                    NoSectionWhereAnotherType(section);
                    ReportFirstSectionLost(section);
                    return false;
                }

                // A section a guard cut is where it was named, and is not looked for elsewhere: what lies near it would
                // stand for it. So is one that is there and cannot be read: the offset names it, and any section near it
                // is another (#281). Looked for nearby, it may be found moved where it cannot be read, the nearest place
                // declaring itself a section (TryRelocateXRefSection): it is reported there, as where it is named. The search
                // may come to what the table's /XRefStm read in the stream's place, which it takes, reading it whole.
                if (section.CutByLimit || DeclaresItselfASection(section) ||
                    !TryRelocateXRefSection(
                        offset,
                        section,
                        leaveAt: -1,
                        leaveIsTable: false,
                        streamsPlace,
                        namedAgainStream,
                        visited,
                        sectionsAt,
                        readOnlyThere,
                        out previous,
                        out hybrid,
                        out _))
                {
                    ownRevisionsStream = OwnRevisionsStream(section);

                    // A cross-reference stream whose dictionary was read, and whose rows cannot be, names the older sections
                    // through its /Prev as a whole read names them: the chain goes on through it, the section reported, its
                    // rows lost and the numbers it declares refused to the older sections' rows (#208), where it was named
                    // or where it was found moved. So does a classic table read on past a fault among its rows to a
                    // trailer no guard cut, every number below that trailer's /Size refused (#324). It is not looked for
                    // elsewhere, and where it starts is reached: a /Prev that names it again, at that offset or through the
                    // white space before it, ends the chain in a loop, and an /XRefStm records its naming again.
                    if (PreviousToHandOn(section) is { } dictionary)
                    {
                        RecordSectionReached(section, sectionsAt);
                        offset = HandOnPrevious(section, dictionary, naming, offset, namedFrom);
                        naming = "/Prev";
                        namedFrom = section.Offset;
                        continue;
                    }

                    ReportLostSection(section, naming, offset, namedFrom);

                    // A stream a guard's cut of a value its rows are read with keeps from being read gives its /Prev apart,
                    // its dictionary read whole, judged as one a section whose rows a guard stopped gives, never read (#264,
                    // #329). A classic table read on past a fault among its rows to a trailer a guard cut gives the /Prev
                    // written whole before the cut apart too (#324), but its fault stopped its rows, not a guard: that /Prev
                    // is judged as a whole read of the table judges it, once the table is reported, as that read reports it
                    // first, and its /XRefStm, which a whole read does not follow, is not judged. Where it starts is
                    // reached, as for a stream the chain goes on past (#208): a /Prev that names it again loops. A /Prev that
                    // leads to what a guard hides is the section's to say, as a whole read's would be (#434).
                    var judged = _previousPastGuard;

                    if (section is { TrailerCutByLimit: true, Trailer: { } cutTrailer })
                    {
                        judged = SectionOffset(cutTrailer, PdfName.Prev, section.Offset, out var hidden);
                        section.ChainHiddenByGuard = hidden;
                    }

                    if (judged >= 0)
                    {
                        RecordSectionReached(section, sectionsAt);
                        offset = judged;
                        naming = "/Prev";
                        namedFrom = section.Offset;
                        pastGuard = true;
                        continue;
                    }

                    break;
                }
            }

            ownRevisionsStream = OwnRevisionsStream(section);

            // Found where the table's /XRefStm read a section in the stream's place, the /Prev read it again, whole, its links
            // with it: the two links of the table reach one section, which the /Prev reads, as where the /XRefStm reaches what
            // the /Prev names (#156). The /XRefStm's reading becomes the naming of what the /Prev read, and what that reading
            // reported of the section, read in part or giving rows of a reserved type, is not reported again. The search near
            // the offset the /Prev names comes there, or the /Prev's own reading, where it names another byte of the stream's
            // header's object number than the /XRefStm did, the stream told by where that number ends, whatever byte each
            // reading started at (#332): an offset that names where the section starts, or the white space before it, leaves
            // the /XRefStm to the /Prev before either is read.
            var readAgain = streamsPlace is { } place &&
                (section.Offset == place.Offset + place.Padding || (place.NumberEnd >= 0 && section.NumberEnd == place.NumberEnd));

            // A hybrid file's stream the chain read only through a newer table's /XRefStm, which this /Prev read again where it
            // names it or where its search near that offset found it, told by its data (#330, #332): the newer table's
            // /XRefStm, which names an older revision's stream, is reported, and so is this table's /XRefStm that named it
            // again, which names what its /Prev read, as where its own /XRefStm read it (#156). The rows that first reading
            // took stand, the first row for each number, as the newer table's.
            var readOnly = readAgain ? null : StreamReadAgain(section, streamsPlace);

            if (readOnly is not null)
            {
                if (namedAgain is not null && ReferenceEquals(namedAgain.ReadAs, readOnly))
                {
                    namedAgain.ReadAs = section;
                    namedAgain.NamesWhatPreviousReads = true;
                    namedAgain.PreviousReachesByAnotherOffset = true;
                    ReportNoStream(namedAgain, "the section its /Prev reaches too, which the chain read through that /Prev");
                }

                ReportReadAgain(readOnly, namedFrom);
                readOnly.ReadAgainBy = section;
            }

            if (readAgain)
            {
                LeaveReadingToPrevious(streamsPlace!, section, sectionsAt);
            }

            // Read again, the rows are those the first reading read, and the reader reported them from that reading. What it
            // refused itself — a row for a number it gives twice, the numbers a stream it read in part declares, every number
            // where they cannot be kept apart —, which the second reading meets as refused before it, is no refusal by a
            // section read before: a row of a reserved type it read as the null object is not said to stand for nothing, nor a
            // row it refused said to be a newer section's refusal, nor every number said refused before the chain came to the
            // section (#156, #221).
            var firstReading = readAgain ? streamsPlace : readOnly;

            if (firstReading is not null)
            {
                section.ReservedRowsRefused = firstReading.ReservedRowsRefused;
                section.RowsRefusedBefore = firstReading.RowsRefusedBefore;
                section.EveryNumberRefusedBefore = firstReading.EveryNumberRefusedBefore;
            }

            RecordSectionReached(section, sectionsAt);
            _olderNumberedPast |= sections > 1 && section.HighestNumber > _highestRead;
            _highestRead = Math.Max(_highestRead, section.HighestNumber);

            // A guard kept a trailer from being read whole: one it cut; or, where rows it cut or an index it filled end the
            // chain at this section, the older ones its trailer names, or its own where it was read at a place it may have
            // been moved to, whose trailer is not looked for past the guard. Rows that run to the end of the file, or into
            // anything but a trailer, are the file's to lack one, and a trailer that names no section in the file names no
            // trailer to hide; a cut that leaves every row read, the chain going on, hides none.
            var endedByGuard = _indexFullAt >= 0 || (section.CutByLimit && previous < 0);

            if (section.TrailerCutByLimit ||
                (endedByGuard &&
                    (section.Trailer is { } trailer
                        ? NamesOlderSection(trailer, section.Kind == XRefSectionKind.Stream, visited)
                        : section.State == XRefSectionState.Relocated)))
            {
                _structure.TrailersHiddenByGuard = true;
            }

            // The numbers whose rows the section lost are refused to the older sections' rows once what its trailer names is
            // judged: a reference there to a number it lost may name what its rows past a guard hold, the rows read whole
            // giving it (#264); what newer sections refused, no row of this one places.
            if (section.Incomplete)
            {
                RefuseRowsLost(section);
            }

            // The section is reported once it has refused what it lost, so that its report says what that refusal leaves to a
            // rebuild — every object, where it refused every number (#210) —, in the order its reading met them: nothing
            // between its reading and here reports on it.
            if (firstReading is null)
            {
                ReportSectionReadInPart(section, naming, streamFollows: hybrid >= 0, emptySaid: false);
                ReportReservedRows(section, naming);
            }
            else if (section.Incomplete && !firstReading.Incomplete)
            {
                // An /XRefStm's reading of a classic table follows none of its trailer's links, and loses none to a trailer
                // keyword no dictionary follows (#263, #322); the /Prev's reading follows them, and loses them so: the section
                // is reported read in part then, once, what the first reading said of it not said again (#377).
                ReportSectionReadInPart(section, naming, streamFollows: hybrid >= 0, emptySaid: true);
            }

            if (section.TrailerCutByLimit)
            {
                // A trailer a limit cut may have given keys the older trailers give otherwise: the chain ends here, and what
                // only the older sections index is the guard's to hide, not the file's to lack.
                _cutByGuard = true;
            }

            // Rows a guard stopped — cut, or past an index it filled — end the chain at this section: an older section's rows
            // would stand for those the guard left unread, or find no room, being for numbers the index lacks. So does a trailer
            // a guard cut. What the section names is judged all the same, as far as the guard lets it be, and nothing past the
            // guard is read (#264): an /XRefStm that names what the chain has reached, or what the /Prev names too, or that lies
            // outside the file, as a whole read judges it; then the /Prev, at the top of the loop. Where a guard stopped the
            // rows, the section's reading gives its links apart (_previousPastGuard), and none to follow. A trailer cut over
            // rows read whole gives its links as read: its /Prev, written whole before the cut, is judged so too, and its
            // /XRefStm followed (#328).
            var streamPastGuard = _streamPastGuard >= 0;
            pastGuard = section.TrailerCutByLimit || _previousPastGuard >= 0 || streamPastGuard;

            if (_previousPastGuard >= 0 || streamPastGuard)
            {
                previous = _previousPastGuard;
                hybrid = _streamPastGuard;
            }

            // The guard past which the /Prev reads nothing, which an /XRefStm left to it names: the one that stopped the rows,
            // where they give the /XRefStm apart, or else the one that cut the trailer; none where no guard ends the chain here.
            var pastWhat = streamPastGuard ? "stopped the table" : section.TrailerCutByLimit ? "cut the table's trailer" : null;
            guardPassed = pastWhat;

            // What the /XRefStm reaches, and where the section the /Prev names starts: the two links reach one section by the
            // same offset, or by two that name the white space before it or two places of one header's object number, or where
            // the search near the offset the /XRefStm names finds what the /Prev names — but for a /Prev that names what the
            // chain has reached, which reads nothing, and for a hybrid file's stream the chain read only through a newer
            // table's /XRefStm, which a /Prev no guard keeps from being read reads again (#330).
            var hybridStart = -1L;
            var hybridReached = hybrid >= 0 ? ReachedAt(hybrid, visited, out hybridStart) : -1;
            var previousTable = false;
            var previousStart = hybrid >= 0 && hybridReached < 0 ? StartOfNamed(previous, visited, out previousTable) : -1;

            // The /Prev reaches that stream where it reaches the record the /XRefStm reaches, whatever offset each names: the
            // stream's header, or a byte of its number, or the offset a newer table's /XRefStm named and found the stream moved
            // from. Past a guard that keeps the /Prev from being read, it is judged so all the same. Only a stream that starts
            // before the table is read again so; one past it is newer, and the /Prev loops, this /XRefStm naming it again as a
            // copy of the newer one does.
            var readAgainByPrevious = hybridReached >= 0 && previous >= 0 &&
                sectionsAt.GetValueOrDefault(hybridReached) is { ReadOnlyThroughXRefStm: true } namedTwice &&
                StartsBefore(namedTwice, section.Offset) &&
                ReachedAt(previous, visited, out _) is var previousReached && previousReached >= 0 &&
                ReferenceEquals(sectionsAt.GetValueOrDefault(previousReached), namedTwice);

            // The white space and comments between where the /XRefStm names and the first token of the section it reaches,
            // which its start crossed: none where it names that token, a byte of the stream's header's number past it among
            // them, whatever byte the stream's reading started at, or the offset the chain reached it by.
            var shortBy = hybridStart >= 0 ? (int)(hybridStart - PositionOf(hybrid)) : 0;

            // Where the two links name one offset, or one section's first token through the white space before it, the
            // /XRefStm names what the /Prev names too; told one section by its data — the record the chain reached, or two
            // places of one stream's header's object number —, it names what the /Prev reaches too, by another offset.
            var unreached = hybrid >= 0 && hybridReached < 0;
            var oneSection = unreached && (hybrid == previous || (previousStart >= 0 && hybridStart == previousStart));
            var oneNumber = unreached && !oneSection && previousStart >= 0 && InOneNumber(hybridStart, previousStart);

            if (readAgainByPrevious || oneSection || oneNumber)
            {
                // The /XRefStm names what the /Prev names: read as the table's stream, that section would have its own links
                // left unread, and the /Prev would loop back to it. The /Prev reads it, whole, and the table's own stream is
                // unknown (#156) — or, past a guard that stopped the table or cut its trailer, reads nothing in the file, which
                // the guard hides. Named through the white space before that section, the /XRefStm falls short of it as a /Prev
                // read there would; named inside its header's object number, or where both name one offset, by nothing, the
                // /Prev's record saying so once.
                namedWithPrevious = LeaveToPrevious(
                    hybrid, section, pastWhat, hybrid != previous ? shortBy : 0, reaches: hybrid != previous && !oneSection);
            }
            else if (hybridReached >= 0)
            {
                // Named again: what is there was read, or looked for, once, where the chain first reached it, and the naming
                // is recorded, so that a hybrid file's stream a newer table names too counts for each (#156). What the chain
                // read there and is no hybrid file's stream stands for none: the table's own stream is unknown.
                // Reached through the white space before where that section starts, the naming falls short of it as a
                // section read there does; reached inside its header's object number, by nothing.
                var again = NameAgain(hybrid, section, sectionsAt.GetValueOrDefault(hybridReached), shortBy);

                if (again.ReadAs is { State: XRefSectionState.Read or XRefSectionState.Relocated, IsHybridStream: false } read)
                {
                    ReportNoStream(
                        again,
                        ReferenceEquals(read, section)
                            ? "the table itself"
                            : string.Create(
                                CultureInfo.InvariantCulture,
                                $"the cross-reference {(read.Kind == XRefSectionKind.Stream ? "stream" : "table")} at offset {read.Offset}, which the chain read through {read.NamedBy}"));
                }
                else if (again.ReadAs is { Kind: XRefSectionKind.Table, State: XRefSectionState.Malformed } table)
                {
                    // A classic table that cannot be read is no stream either, whatever its rows hold: each naming of it is
                    // reported, as each of one that reads is. One a guard cut is none of them: the chain ends where it was
                    // named, and no older table names it again.
                    ReportNoStream(
                        again,
                        string.Create(CultureInfo.InvariantCulture, $"the cross-reference table at offset {table.Offset}, which cannot be read"));
                }
                else if (again.ReadAs is { State: XRefSectionState.Read or XRefSectionState.Relocated, IsHybridStream: true } namedStream)
                {
                    // A hybrid file's stream a newer table read, its /XRefStm copied into this table's trailer, as a writer
                    // that copies it leaves it: the table's own stream, which nothing may name, lies past it, if anywhere.
                    // The table's /Prev, read next, tells by it which streams near the offset it names may be that one, and
                    // may take it, a stream read only through a newer table's /XRefStm, the naming then naming what that
                    // /Prev read (#330).
                    streamNamedAgain = namedStream;
                    namingAgain = again;
                }
            }
            else if (hybrid >= 0 && !(streamPastGuard && IsInFile(PositionOf(hybrid))))
            {
                // A hybrid-reference file keeps a classic table for old readers and a stream for the rest: without
                // the stream, the objects it indexes are missing, and the chain goes on through /Prev. Past a guard that
                // stopped the table, one outside the file is missing as read whole, nothing there being read; one in the
                // file is the guard's to hide. One a cut trailer gives over rows read whole is read as written.
                visited.Add(hybrid);
                var cut = _cutByGuard;
                var stream = new XRefSectionRecord("/XRefStm", PositionOf(hybrid), section.Offset)
                {
                    WrittenOffset = hybrid,
                    NamingTrailer = section.Trailer,
                    EveryNumberRefusedBefore = _everyNumberRefused,
                };

                // Where nothing the /XRefStm names can be read, the search near it stops where the section the /Prev names
                // starts, which it would find there before any section farther off: what the /Prev names, read through it
                // alone. Only where the /Prev keeps its place there, as its own reading does: a /Prev that names no section —
                // an object of another type, a string, an object that gives a /W and does not read as a section — looks for
                // its own nearby, and the /XRefStm's search goes on past what it names, a place like any other. Told only when
                // the search comes there (KeepsItsPlace).
                var left = KeptPlace.None;
                var lost = TryReadXRefSection(stream.Offset, stream, out _, out _) != XRefSectionState.Read &&
                    (stream.CutByLimit || DeclaresItselfASection(stream) ||
                        !TryRelocateXRefSection(hybrid, stream, previousStart, previousTable, null, null, null, null, null, out _, out _, out left));

                if (left == KeptPlace.Section)
                {
                    // The /XRefStm names, a few bytes off, what the /Prev names: left to that /Prev, as where it names the same
                    // offset, the offset named all the same, so that an older table naming it again, as a writer that copies
                    // /XRefStm into the next trailer leaves it, names what the /Prev read. Only a table no guard stopped has
                    // its /XRefStm looked for near the offset it names; one whose trailer a guard cut has its /Prev read
                    // nothing there, past that guard.
                    namedWithPrevious = LeaveToPrevious(hybrid, section, pastWhat, shortBy: 0, reaches: false);
                }
                else if (left == KeptPlace.Guard)
                {
                    // The search stopped where a guard cut what the /Prev names before it said what it is — its header
                    // or its dictionary —, or cut a value its rows are read with: whether the /Prev keeps its place
                    // there, and the /XRefStm's search would go on past it to the table's stream, is the guard's to
                    // hide, and the /Prev's reading reports the guard there. The naming is recorded, leading to what
                    // the /Prev reads, and is the guard's, not the file's: nothing is reported of it, and the index is
                    // not left incomplete for it, as for an /XRefStm that names an offset in the file past a guard that
                    // stopped the table (#156, #264, ADR 34).
                    namedWithPrevious = NameAgain(hybrid, section, readAs: null, shortBy: 0);
                }
                else
                {
                    _structure.Add(stream);
                    sectionsAt.TryAdd(stream.NamedOffset, stream);

                    if (lost)
                    {
                        // A stream that declares itself one, its dictionary read whole, lost its rows alone: they may give a
                        // newer revision of any number it declares, which no section read after it stands for, as for a
                        // stream the chain goes on past through its /Prev (#210).
                        if (DeclaredByLostStream(stream) is { } declared)
                        {
                            RefuseDeclared(declared);
                            stream.NumbersRefused = true;
                        }
                        else if (stream.Incomplete || stream.SubsectionsUnknown)
                        {
                            // So does a classic table that cannot be read, the chain going on past it through the table that
                            // names it — a stream that lost rows so is read, never lost —: the rest of the subsection its fault
                            // ended is lost, and, where what follows the fault cannot be known — a subsection header, a stray
                            // token, the end of the file —, any number may have had a row there, and every number is refused,
                            // as for a stream whose numbering cannot be read (#156, #210). A table a guard cut is kept, the
                            // guard's.
                            RefuseRowsLost(stream);
                            stream.NumbersRefused = true;
                        }

                        ReportLostSection(stream, "/XRefStm", hybrid, section.Offset);

                        // One that is there and declares itself a section is reached where it starts, reported once: a
                        // table that names it again, at that offset or through the white space before it, records its
                        // naming again (#156).
                        if (!stream.CutByLimit && DeclaresItselfASection(stream))
                        {
                            RecordSectionReached(stream, sectionsAt);

                            if (stream.Kind == XRefSectionKind.Table)
                            {
                                // Its keyword says it is a classic table, whatever its rows hold: the /XRefStm names no stream
                                // of the table's revision, which is reported beside the table's own fault (#156).
                                ReportNoStream(stream, "a cross-reference table, which cannot be read");
                            }
                        }
                    }
                    else
                    {
                        RecordSectionReached(stream, sectionsAt);

                        // Read in the stream's place, its links left unread: the table's /Prev, read next, may come to it.
                        readInStreamsPlace = stream;

                        if (stream.Kind == XRefSectionKind.Table)
                        {
                            // A classic table stands in the stream's place, its rows read and its own links left unread
                            // (#263): whether it holds what the table's stream would have is unknown (#156). One a guard cut
                            // before its first row read none, which the naming says, the guard's own report beside it; one
                            // whose first row is no row reached that row before the cut, and its fault is reported beside the
                            // naming, which keeps the whole read's words.
                            ReportNoStream(
                                stream,
                                stream.CutByLimit && stream.HighestNumber < 0 && !stream.Incomplete
                                    ? "a cross-reference table, which one of the reader's limits cut before its first row"
                                    : "a cross-reference table, whose rows were read in the stream's place");
                        }

                        if (stream.Incomplete)
                        {
                            RefuseRowsLost(stream);
                        }

                        // Reported once it refused what it lost, as the chain's sections are (#210).
                        ReportSectionReadInPart(stream, "/XRefStm", streamFollows: false, emptySaid: false);
                        ReportReservedRows(stream, "/XRefStm");
                    }
                }

                _olderNumberedPast |= sections > 1 && stream.HighestNumber > _highestRead;
                _highestRead = Math.Max(_highestRead, stream.HighestNumber);

                if (_indexFullAt >= 0 || _cutByGuard != cut)
                {
                    // Filled by the stream, an older section could add nothing; the stream's rows, or the stream, cut by a
                    // limit, an older section's rows would stand for the objects the rows left unread define. Its trailer,
                    // unread, may give what the read ones lack, where the file can hold it and the chain has not reached it.
                    // The chain ends at the stream, and the table's /Prev is judged as one a section a guard stopped gives
                    // (#264).
                    _structure.TrailersHiddenByGuard |= previous >= 0 && IsInFile(PositionOf(previous)) && !ReachedBefore(previous, visited);
                    pastGuard = true;
                }
            }

            offset = previous;
            naming = "/Prev";
            namedFrom = section.Offset;
        }

        // A chain that indexed nothing leaves the whole file to a rebuild, which reads every object: no stream passed over is
        // left unread then. One read to its end, each section whole and no guard met — one may hide where a section lies, as
        // white space past MaxTrailerLength at an offset does —, gave nothing a section's fault explains, which the validator
        // says (#218).
        if (_xref.Count == 0)
        {
            _structure.ChainEmpty = !_indexIncomplete && !_cutByGuard && _guardsReached == guards;
            return false;
        }

        ReportStreamsPassedOver();
        return true;
    }

    /// <summary>
    /// Reports each cross-reference stream the search near the offset a hybrid table's <c>/Prev</c> names passed over as
    /// possibly that table's own, another section taken first, that declares itself one — its dictionary gives
    /// <c>/Type /XRef</c> — and that the chain has not reached, at its header or inside its object number
    /// (<see cref="_streamsPassedOver"/>): it may hold that table's rows, which the index then lacks (#156). None is
    /// reported where one of the reader's limits left part of the chain unread — white space and comments that run on past
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> where the chain names a section among them, which make that section
    /// the guard's (#289) —, nor anywhere in the document where that guard may have hidden a link the chain would have
    /// followed, or cut what would end it (<see cref="_guardMayHideLink"/>): wherever it cut the reading at an offset the
    /// chain names, whatever it cut, that the reading does not take for a section the guard cut — a dictionary read whole
    /// before the cut, which hides whether a stream follows, a value that starts as no dictionary, or a token where no
    /// header starts, which leaves no object read (ADR 34); where the reading takes it for the guard's section — a
    /// dictionary the cut leaves open among it, whatever <c>/Type</c> it gave (#429) —, the chain's own cut withholds the
    /// reports already. Nor is it asked where the chain indexed
    /// nothing, the whole file then rebuilt.
    /// </summary>
    /// <remarks>
    /// Told here, once the chain is read, and nowhere sooner: a link of an older section that reaches the stream, where it
    /// is named or found moved, reads it or reports it as it finds it — read, read in part, or there and unreadable, a
    /// guard's cut among it —; one the search came back to was read, taken or dropped as holding no section. The stream is
    /// told by its data, not by the byte a reading of it started at, as the search tells the stream an <c>/XRefStm</c> read
    /// (<see cref="PlaceNumberEnd"/>): a link that names a place inside its header's object number past its first byte —
    /// the first sign of the run of signs the number is written with, where that run starts with a <c>+</c>, as the
    /// header's token does (<see cref="HeaderTokenStart"/>), or its first digit — and reads a header there reads the same
    /// dictionary and the same data, and reaches that stream as one that names its header does; one that reads none there —
    /// digits that read 0, as the 0 of a number 20, or a <c>-</c> of that run — reads no object, and the search near that
    /// place finds the stream moved, its record starting at its first digit, or at its first sign where the line its number
    /// is on, which an end of line ends before <c>obj</c>, holds a <c>%</c> — a comment that ends that line, or one a
    /// string holds —, the walk back from <c>obj</c> then lexing that line (<see cref="TryReadHeaderBackwards"/>): the
    /// stream is reached all the same. A limit that left part of the chain unread — the number of its sections, a section
    /// it cut before the section said what it is, rows it cut or an index it filled, a trailer it cut, an object it cut
    /// that a value the rows or a link are read with leads to — may hide the link that names the stream, as an older
    /// table's <c>/XRefStm</c> or <c>/Prev</c> may name any offset: what lies past the guard is the guard's, unknown rather
    /// than missing (#264). So may a trailer's window that cuts the reading at an offset a <c>/Prev</c> or <c>startxref</c>
    /// names, whatever it cuts: a dictionary read whole before the cut, which may be a stream's — any <c>/W</c> makes a
    /// stream of any <c>/Type</c> the section there (#263), a CIDFont's among them —, its <c>/Prev</c> not followed; a value
    /// that starts as no dictionary; or a token where no header starts, which leaves no object read, the section looked
    /// for as one not there. A dictionary the cut leaves open, whatever <c>/Type</c> it gave before the cut, may hide a
    /// <c>/W</c> or a later <c>/Type /XRef</c>, and is the guard's section (#429), as is one whose <c>/Type</c> the cut
    /// parted, which the parser drops (#279), and a cut of the object's header — its number, its generation or its
    /// <c>obj</c> keyword running on past the window, or white space or a comment between its tokens — (#289), the chain's
    /// own cut then withholding the reports. Where an <c>/XRefStm</c> names the offset, the chain never follows that stream's
    /// <c>/Prev</c>, and the cut hides no link the chain follows, but it is what would end the chain there, as the guard's
    /// cut of that stream does (#264): the reports are withheld alike. The reader cannot tell what the cut hid without
    /// reading past the guard, and withholds them even where it hid nothing, a dictionary of another type read whole that
    /// gives no <c>/W</c>, or a token no header starts, among them. A cut that leaves nothing unread — data past a stream's last
    /// row, an object past a whole reference it holds — hides no
    /// link, and leaves the report made, and so does the cut of the trailer of a classic table an <c>/XRefStm</c> names,
    /// whose links the chain never follows (#263): it hides no link the chain follows and ends nothing, the chain going on
    /// through the table that names it. What it costs is a look at the records of the sections the chain reached, and at
    /// as many positions as the header's object number has bytes for each stream: nothing is read here, and no stream is
    /// read to report it, its dictionary having been parsed in the search's window when it was passed over, and its
    /// number's signs and digits scanned there when the search took another section. Reported once for each stream, at
    /// the stream, however many searches passed over it; the index is not left incomplete for it, nor is anything
    /// looked for in its place: whether it is the table's own is unknown, and no link the chain read reaches it.
    /// </remarks>
    private void ReportStreamsPassedOver()
    {
        if (_streamsPassedOver is not { } passedOver)
        {
            return;
        }

        // A limit that left part of the chain unread may hide the link that names a stream passed over, and leaves what lies
        // past it to its own report: each marks the chain cut by a guard, or filling the index — white space past a
        // trailer's window where the chain names a section among them (#289). A trailer's window may hide it too where the
        // chain is not taken for one a guard cut, which is marked apart: its cut of the reading at an offset the chain names,
        // whatever it cut, which may hide a /Prev the chain would follow, or, where an /XRefStm names it, is what would end
        // the chain there (#264, #279). Either withholds every report of the document. A cut that left nothing unread marks
        // neither — data past a stream's last row, an object past a whole reference it holds —, and the report is made
        // (ADR 34).
        if (ChainStoppedByGuard || _guardMayHideLink)
        {
            return;
        }

        // Not reported: a stream where a section the chain reached starts — read there, found moved there, or there and not
        // read, for a fault or a guard's cut, whether a link named it there or a search found it —, at its header or inside
        // its object number, which the chain reported as it found it; and a stream reported already.
        var told = new HashSet<long>(SeededComparer.Instance);

        foreach (var section in _structure.Sections)
        {
            if (section.State is XRefSectionState.Read or XRefSectionState.Relocated or XRefSectionState.Malformed)
            {
                told.Add(section.Offset + section.Padding);
            }
        }

        foreach (var (at, numberEnd, named, table) in passedOver)
        {
            if (StartsWithin(told, at, numberEnd))
            {
                continue;
            }

            told.Add(at);
            _diagnostics.RecordWarning(
                PdfDiagnosticCodes.XRefStreamPassedOver,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The cross-reference stream at offset {at}, near offset {named}, which the /Prev of the cross-reference table at offset {table} names, gives no /Prev, or one that names that offset too, as that table's own stream may: the search near that offset took another section first, and the chain did not read the stream. If it is that table's own stream, the index the chain read lacks the objects only it indexes, which only a rebuild of the index for another cause finds."),
                at);
        }
    }

    /// <summary>
    /// Determines whether one of <paramref name="starts"/> lies at <paramref name="from"/> or past it, before
    /// <paramref name="to"/>: where a section the chain reached starts at the header of a stream the search near an offset
    /// passed over or inside its object number (<see cref="ReportStreamsPassedOver"/>).
    /// </summary>
    /// <remarks>
    /// A look at each position between the two, which lie within the bytes the search found the header in: the bytes of
    /// its object number, the run of signs it is written with among them. Nothing is read for it, nor allocated.
    /// </remarks>
    /// <param name="starts">Where each section the chain reached starts.</param>
    /// <param name="from">Where the header's token starts (<see cref="HeaderTokenStart"/>).</param>
    /// <param name="to">Where the header's object number ends (<see cref="NumberEnd"/>).</param>
    private static bool StartsWithin(HashSet<long> starts, long from, long to)
    {
        for (var position = from; position < to; position++)
        {
            if (starts.Contains(position))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether the chain has already reached what <paramref name="offset"/>, an offset the file gives, names
    /// (<see cref="ReachedAt"/>).
    /// </summary>
    /// <param name="offset">The offset a <c>/Prev</c> or an <c>/XRefStm</c> gives, not negative.</param>
    /// <param name="named">The offsets the chain has named so far, as the file writes them.</param>
    private bool ReachedBefore(long offset, HashSet<long> named) => ReachedAt(offset, named, out _) >= 0;

    /// <summary>
    /// Gives where the chain has already reached what <paramref name="offset"/>, an offset the file gives, names, or -1 when
    /// it has not: it named that offset before, as written — among <paramref name="named"/>, whether it read a section there
    /// or not —, or a section it reached starts at the position the offset names, or at the first token past the white space
    /// and comments there (<see cref="StartOf"/>) — where that section was named, where it was found moved, or where it was
    /// reached and lost though it declares itself one (<see cref="_sectionsReadAt"/>) —, or that token lies in the header of
    /// a cross-reference stream the chain reached, anywhere from the header's token start to the end of its object number,
    /// whatever byte of that number the stream's reading started at (<see cref="NumberEndHolding"/>,
    /// <see cref="_sectionsByNumberEnd"/>), where that stream starts being given. The one notion of "already reached" the
    /// chain's checks share, which a section's data decides — the first token past the white space, and, for a stream, the
    /// end of its header's object number —, not the offset written for it nor the byte its reading started at (#332): a
    /// <c>/Prev</c> that names what the chain has reached ends the chain in a loop, rather than reading a section twice, but
    /// for a hybrid file's stream the chain read only through a newer table's <c>/XRefStm</c> that starts before the section
    /// whose <c>/Prev</c> it is, which it reads again
    /// (<see cref="XRefSectionRecord.ReadOnlyThroughXRefStm"/>, #330); an <c>/XRefStm</c> that names it is recorded as
    /// naming what is there, read once (#156); and a relocation, which tries positions, passes over those where a section the
    /// chain reached starts, and a header whose object number ends where that of a stream the chain reached does, but for
    /// what a hybrid table's <c>/XRefStm</c> read in the stream's place, which that table's <c>/Prev</c> takes (#156), and,
    /// near the offset a <c>/Prev</c> names, a stream read only through a newer table's <c>/XRefStm</c> (#330).
    /// </summary>
    /// <remarks>
    /// The offsets named are kept as written: one the chain named and found nothing at, or found its section moved from,
    /// leads nowhere new when named again — a loop, not a place to look for a section again. Where the offset names neither,
    /// and lies in the file, the bytes there are read as far as a section's own probe reads them: one window, grown no
    /// further than a trailer's and the few bytes past it that tell what starts at its end, for each offset the chain names,
    /// which <see cref="PdfReaderLimits.MaxXRefSectionCount"/> bounds — the probe the section's own reading there then
    /// answers from, rather than crossing the white space again (<see cref="_paddingProbes"/>) —, and, once the chain has
    /// reached a stream, one more of at most twice <see cref="HeaderNumberReach"/> bytes around the first token.
    /// </remarks>
    /// <param name="offset">The offset a <c>/Prev</c> or an <c>/XRefStm</c> gives, not negative.</param>
    /// <param name="named">The offsets the chain has named so far, as the file writes them.</param>
    /// <param name="start">
    /// Where the first token past the white space and comments at the position the offset names starts, where that was read
    /// — the offset named neither, and lies in the file —; -1 otherwise, and where the white space and comments there run on
    /// past a trailer's window, the guard's, through which the chain reaches nothing (<see cref="PaddingAt"/>).
    /// </param>
    /// <returns>
    /// The position the offset names, where the chain named it or a section starts there; where the section it reaches
    /// starts, past the white space before it, or the stream whose header's object number holds that first token; or -1.
    /// </returns>
    private long ReachedAt(long offset, HashSet<long> named, out long start)
    {
        start = -1;
        var position = PositionOf(offset);

        if (named.Contains(offset) || _sectionsReadAt.Contains(position))
        {
            return position;
        }

        if (!IsInFile(position))
        {
            return -1;
        }

        start = StartOf(position, out _);

        if (start < 0 || _sectionsReadAt.Contains(start))
        {
            return start;
        }

        return _sectionsByNumberEnd.Count > 0 && _sectionsByNumberEnd.TryGetValue(NumberEndHolding(start), out var stream)
            ? stream.Offset + stream.Padding
            : -1;
    }

    /// <summary>
    /// Gives where the object number ends whose bytes hold <paramref name="position"/>, a position in the file, where the
    /// position lies in the header's token, from its start to the number's end: a digit of the number; a sign of the run of
    /// signs it is written with, where that run starts with a <c>+</c>, from whose first sign a load reads the number
    /// (<see cref="HeaderTokenStart"/>); or a <c>+</c> past a <c>-</c> that starts the run, from which a load reads the same
    /// number, the first sign deciding, as a reading of the header from there does. -1 for any other byte — a <c>-</c> that
    /// starts the run or follows the one that does, from which a load reads a negative number, no object's —, and where
    /// the number, or the run of signs before the place, runs on past <see cref="HeaderNumberReach"/> bytes, which only a
    /// link that names a place inside an object number reaches (#332).
    /// </summary>
    /// <remarks>
    /// Nothing tells here that a header follows: two places whose number ends at one byte lie in one run of signs and
    /// digits, and the chain tells a stream by where its header's number ends, as its reading lexed it
    /// (<see cref="XRefSectionRecord.NumberEnd"/>), and the search a header it finds by where its number ends in the bytes
    /// searched (<see cref="PlaceNumberEnd"/>). The position is mostly where the first token at a place a link names starts,
    /// which a probe of the white space there found (<see cref="PaddingAt"/>): that probe answers it from the bytes it read,
    /// where they tell (<see cref="ProbedNumberEnd"/>), and nothing is read for it — a classic table's keyword, which holds no
    /// number, among them. Otherwise one window of at most twice <see cref="HeaderNumberReach"/> bytes, around the position:
    /// nothing else is read, nor allocated.
    /// </remarks>
    /// <param name="position">The position, in the file.</param>
    private long NumberEndHolding(long position)
    {
        var (last, before) = _paddingProbes;

        if (last.NumberEndAt(position) is var probed && probed != UnknownNumberEnd)
        {
            return probed;
        }

        if (before.NumberEndAt(position) is var earlier && earlier != UnknownNumberEnd)
        {
            return earlier;
        }

        var from = Math.Max(0, position - HeaderNumberReach);
        using var window = _source.GetWindow(from, (int)(position - from) + HeaderNumberReach);
        var span = window.Memory.Span;
        var at = (int)(position - from);

        // The signs from the place, then the digits past them: digits that run on to the window's edge may run on past it,
        // and a number the file's end ends is followed by no header.
        var signs = at < span.Length ? span[at..].IndexOfAnyExcept((byte)'+', (byte)'-') : -1;
        var digits = signs < 0 ? -1 : span[(at + signs)..].IndexOfAnyExceptInRange((byte)'0', (byte)'9');

        if (digits <= 0)
        {
            return -1;
        }

        // A - lies in the header's token only where the run of signs that holds it starts with a +, as a load reads it.
        if (span[at] == (byte)'-')
        {
            var first = at;

            while (first > 0 && span[first - 1] is (byte)'+' or (byte)'-')
            {
                first--;
            }

            if ((first == 0 && from > 0) || span[first] != (byte)'+')
            {
                return -1;
            }
        }

        return position + signs + digits;
    }

    /// <summary>
    /// Gives where the first token at <paramref name="position"/>, a position in the file, starts: past the white space and
    /// comments there, as a section read there starts (<see cref="PaddingAt"/>), the keyword of a table or the header of a
    /// stream's object; -1 where they run on past a trailer's window, which a section read there reads nothing past, and
    /// the chain reaches nothing through.
    /// </summary>
    /// <param name="position">The position, in the file.</param>
    /// <param name="table">Receives whether the first token is the <c>xref</c> keyword, a classic table's.</param>
    private long StartOf(long position, out bool table)
    {
        var padding = PaddingAt(position, out table);
        return padding < 0 ? -1 : position + padding;
    }

    /// <summary>
    /// Gives where the section <paramref name="offset"/>, a <c>/Prev</c> the file gives, names starts, past the white space
    /// and comments there (<see cref="StartOf"/>), where the <c>/Prev</c>'s own reading, next, comes to it; -1 where it
    /// comes to none — no offset, -1, whose position is -1 too; an offset outside the file; what the chain has reached
    /// (<see cref="ReachedBefore"/>), where the <c>/Prev</c> ends the chain in a loop, the reached only growing until then;
    /// or white space and comments that run on past a trailer's window, past which its reading from the offset comes to no
    /// start (<see cref="PaddingAt"/>), the section past them the guard's (<see cref="TryReadXRefSection"/>).
    /// </summary>
    /// <param name="offset">The offset the <c>/Prev</c> gives, as written, or -1.</param>
    /// <param name="named">The offsets the chain has named so far, as the file writes them.</param>
    /// <param name="table">Receives whether what starts there is the <c>xref</c> keyword, a classic table's.</param>
    private long StartOfNamed(long offset, HashSet<long> named, out bool table)
    {
        table = false;
        var position = PositionOf(offset);
        return IsInFile(position) && !ReachedBefore(offset, named) ? StartOf(position, out table) : -1;
    }

    /// <summary>
    /// Tells whether, and why, a <c>/Prev</c> keeps its place at <paramref name="start"/>, where the first token at the offset
    /// it names starts, rather than looking for its section nearby, as the chain reading it there does (#156, #281): it
    /// declares itself a section there — a table's <c>xref</c> keyword (<paramref name="table"/>), or an object whose
    /// dictionary gives <c>/Type /XRef</c>, read or not —, or the object reads there as a section, whole or in part —
    /// whatever it is, so long as it gives a <c>/W</c> —: <see cref="KeptPlace.Section"/>. A guard cut it there — its
    /// object's header, which leaves no object read (#289), the object before its value said what it is
    /// (<see cref="PdfObjectParser.ValueKindCut"/>), its dictionary, which it left open, whatever <c>/Type</c> it gave
    /// before the cut (#429), or a value its rows are read with —: <see cref="KeptPlace.Guard"/>, the guard's to hide.
    /// Anything else — an object that gives a <c>/W</c> and does not read as a section, a CIDFont among them, cut or not, a
    /// font whose dictionary was read whole, a string, no object — keeps no place: <see cref="KeptPlace.None"/>, the <c>/Prev</c> looking for
    /// its section nearby. Asked only of a <c>/Prev</c> the chain reads next: one that names what the chain has reached
    /// ends the chain in a loop, reading nothing, and keeps no place, nor does one that names white space and comments
    /// running on past a trailer's window, whose reading from the offset comes to no start past them, the section past them
    /// the guard's.
    /// </summary>
    /// <remarks>
    /// Told without indexing anything, as a hybrid table's <c>/XRefStm</c>, whose search near the offset it names comes to
    /// that place, asks it before the <c>/Prev</c> is read: the object is read as the chain reads one it names as a
    /// cross-reference stream, its rows aside, and its data decoded where it gives no <c>/Type /XRef</c>, a stream of that
    /// type keeping its place whatever its data holds — from its header, through the windows the <c>/Prev</c>'s own reading
    /// opens there, past the white space it falls short by, which a trailer's window bounds apart (<see cref="PaddingAt"/>),
    /// so that the two meet one cut, or none —, and nothing of the reading is kept or reported, but for a guard its decoding
    /// reached, which no later reading reports (<see cref="TryReadXRefStream"/>'s check alone), the <c>/Prev</c>'s own
    /// reading, next, reading it again as itself. At most once for each hybrid table whose <c>/XRefStm</c> cannot be read where it
    /// names, which <see cref="PdfReaderLimits.MaxXRefSectionCount"/> bounds: one decoding more of the stream, within
    /// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>, where the object gives no <c>/Type /XRef</c> and reads that
    /// far.
    /// </remarks>
    /// <param name="start">Where the first token at the offset the <c>/Prev</c> names starts, in the file.</param>
    /// <param name="table">Whether that token is the <c>xref</c> keyword.</param>
    private KeptPlace KeepsItsPlace(long start, bool table)
    {
        if (table)
        {
            return KeptPlace.Section;
        }

        // What a value of the object leads to through a guard's cut is forgotten with the check, as with a place a section may
        // have been moved to that is dropped: the /Prev's reading reads it anew.
        var check = new XRefSectionRecord("/Prev", start, start);
        var readThrough = _chainValuesCut?.Count ?? 0;
        var state = TryReadXRefStream(start, check, out _, candidate: false, checkOnly: true);
        ForgetReadThrough(readThrough);

        return state == XRefSectionState.Read || check.TypedXRef ? KeptPlace.Section
            : check.CutByLimit ? KeptPlace.Guard
            : KeptPlace.None;
    }

    /// <summary>Whether, and why, a <c>/Prev</c> keeps its place where it names (<see cref="KeepsItsPlace"/>).</summary>
    private enum KeptPlace
    {
        /// <summary>It keeps none: it looks for its section nearby, and what it names is a place like any other.</summary>
        None,

        /// <summary>It reads a section there, or one there declares itself a section.</summary>
        Section,

        /// <summary>A guard cut what is there before the reading could tell: the guard's to hide.</summary>
        Guard,
    }

    /// <summary>Where a guard's window cut an object read by its header (<see cref="CutOfValue"/>).</summary>
    private enum ValueCut : byte
    {
        /// <summary>
        /// It cut nothing of the value: no guard was reached, or one cut only what the parse looks at past a value it read
        /// whole — the token after it, a dictionary's <c>stream</c> keyword.
        /// </summary>
        None,

        /// <summary>It cut the object before its value said what it is (<see cref="PdfObjectParser.ValueKindCut"/>).</summary>
        BeforeKind,

        /// <summary>It cut the value itself, which it left open: a dictionary whose keys past the cut are unknown.</summary>
        Inside,
    }

    /// <summary>
    /// Says where the guard's window, which <paramref name="parser"/> read an object through by its header, cut it: before
    /// its value said what it is, inside its value, or past a value read whole (<see cref="ValueCut"/>). Asked only of a
    /// parse the window's edge cut.
    /// </summary>
    private static ValueCut CutOfValue(in PdfObjectParser parser) =>
        parser.ValueKindCut ? ValueCut.BeforeKind
        : parser.WholeValueEnd < 0 ? ValueCut.Inside
        : ValueCut.None;

    /// <summary>
    /// Parses what starts at <paramref name="offset"/> as <see cref="TryParseNumberedAt"/> reads an object the chain names as
    /// a cross-reference stream — any object, through the windows a trailer's is read through, grown eightfold no further
    /// than <see cref="PdfReaderLimits.MaxTrailerLength"/>, its stream's data, which counts toward none, served from the
    /// file —, but keeps nothing of the reading: what the parser notices is dropped, no end of an object or length is noted,
    /// and the guard its window reaches is neither reported nor counted, which <paramref name="cut"/> says. The search for a
    /// stream's <c>endstream</c> is kept, as every search is (<see cref="IPdfStreamDataProvider.FindEndStream"/>).
    /// </summary>
    /// <param name="offset">Where the object starts in the file.</param>
    /// <param name="value">The object read, as far as the window let it be.</param>
    /// <param name="foundNumber">The number of the object found.</param>
    /// <param name="headerAt">Where in the file the object read starts, past the white space and comments before it.</param>
    /// <param name="numberEnd">
    /// Where in the file the object's number ends, past its last digit (<see cref="PdfObjectParser.HeaderNumberEnd"/>);
    /// <paramref name="headerAt"/> where nothing was read.
    /// </param>
    /// <param name="cut">
    /// Whether the guard's window cut what was read, where <see cref="TryParseNumberedAt"/> reaches the guard: the object, or
    /// its header, which leaves none read.
    /// </param>
    /// <param name="valueCut">Where that cut fell, as <see cref="TryParseNumberedAt"/> tells it (<see cref="CutOfValue"/>).</param>
    /// <returns>Whether an object starts there, whole or cut.</returns>
    private bool TryParseUnrecordedAt(
        long offset, out PdfObject value, out int foundNumber, out long headerAt, out long numberEnd, out bool cut, out ValueCut valueCut)
    {
        value = PdfNull.Instance;
        foundNumber = 0;
        headerAt = offset;
        numberEnd = offset;
        cut = false;
        valueCut = ValueCut.None;

        if (offset < 0 || offset >= _source.Length)
        {
            return false;
        }

        var maxWindow = _guard.Bound(PdfLimit.Trailer);
        var windowSize = Math.Min(XRefWindow, maxWindow);
        var mark = _pending.GetMark();

        try
        {
            while (true)
            {
                using var window = _source.GetWindow(offset, windowSize);
                var edge = window.Length == windowSize && offset + window.Length < _source.Length;
                var parser = new PdfObjectParser(
                    window.Memory, offset, _referenceSource, _pending, this, endsData: !edge, maxDepth: MaxNestingDepth, guard: _guard, guardEdge: windowSize >= maxWindow);
                var read = parser.TryReadIndirectObject(out var found, out var parsed);

                // What a window's edge may have cut is read again in a larger one, as far as the guard allows: past it, a
                // header it cut is no object, and an object it cut is kept as far as it was read, as TryParseNumberedAt
                // keeps it.
                if (parser.IsTruncated && edge && windowSize < maxWindow)
                {
                    _pending.RollBackToRetry(mark);
                    windowSize = (int)Math.Min((long)windowSize * 8, maxWindow);
                    continue;
                }

                // A header the guard cut leaves no object read, and is the guard's, as the reading of the section there takes
                // it (TryReadXRefStream): the two meet one cut.
                cut = parser.IsTruncated && edge;

                if (!read)
                {
                    return false;
                }

                if (cut)
                {
                    MarkCutByGuard(parsed, offset + window.Length);
                    valueCut = CutOfValue(parser);
                }

                value = parsed;
                foundNumber = found.Number;
                headerAt = offset + parser.HeaderStart;
                numberEnd = offset + parser.HeaderNumberEnd;
                return true;
            }
        }
        finally
        {
            _pending.RollBack(mark);
        }
    }

    /// <summary>
    /// Records where <paramref name="section"/> starts: its <c>xref</c> keyword or its stream's object header, past the white
    /// space the offset that names it fell short by (<see cref="_sectionsReadAt"/>), and, for a stream, where its header's
    /// object number ends (<see cref="_sectionsByNumberEnd"/>) — and, in <paramref name="sectionsAt"/>, that the section is
    /// what is there, unless what was first named there is (#156). A section the chain read, where it was named or where it
    /// was found moved; or one it reached and could not read, which declares itself a section, and is reported once where
    /// it is: a cross-reference stream whose <c>/Prev</c> the chain goes on through (#208), or a section an
    /// <c>/XRefStm</c> names.
    /// </summary>
    /// <remarks>
    /// Each such section is a classic table, which starts at its keyword, or a stream whose header was read, its object
    /// number lexed (<see cref="XRefSectionRecord.NumberEnd"/>): a section lost before its header was read declares nothing,
    /// and is not recorded. A stream read again at another byte of its number keeps the record of its first reading there
    /// (#327, #332).
    /// </remarks>
    private void RecordSectionReached(XRefSectionRecord section, Dictionary<long, XRefSectionRecord> sectionsAt)
    {
        var start = section.Offset + section.Padding;
        _sectionsReadAt.Add(start);
        sectionsAt.TryAdd(start, section);

        if (section.NumberEnd >= 0)
        {
            _sectionsByNumberEnd.TryAdd(section.NumberEnd, section);
        }
    }

    /// <summary>
    /// Records that <paramref name="table"/>'s <c>/XRefStm</c>, which names <paramref name="offset"/>, reaches the section the
    /// table's <c>/Prev</c> names too, and reports it (#156): read as the table's stream, that section would have its own
    /// links left unread, and the <c>/Prev</c> would loop back to it. The <c>/Prev</c> reads it next, whole, and the table's
    /// own stream is unknown — or, past a guard that stopped the table (#264) or cut its trailer (#328), reads nothing in the
    /// file, which the guard hides.
    /// </summary>
    /// <remarks>
    /// The report comes before the <c>/Prev</c> reads what is there, and says no more than is known: an offset outside the
    /// file, which holds no section; one past the guard; or what the <c>/Prev</c> names, which the chain looks for, and which
    /// may hold no section, or one that cannot be read. The validation rules say what the <c>/Prev</c> read there, once the
    /// chain is read (<see cref="XRefSectionRecord.NamesWhatPreviousReads"/>).
    /// </remarks>
    /// <param name="offset">The offset the <c>/XRefStm</c> gives, as written.</param>
    /// <param name="table">The record of the table whose trailer gives it.</param>
    /// <param name="pastGuard">
    /// What the guard that ends the chain at the table did, its <c>/Prev</c> judged and not read, in the report's words:
    /// "stopped the table", its rows, or "cut the table's trailer", over rows read whole; null where none ends it there.
    /// </param>
    /// <param name="shortBy">
    /// The bytes of white space and comments between where the <c>/XRefStm</c> names and that section's first token, where
    /// it names another offset than the <c>/Prev</c> does (<see cref="XRefSectionRecord.Padding"/>): none where it names
    /// that token, or another byte of a stream's header's object number, whatever byte the <c>/Prev</c> reads it from.
    /// </param>
    /// <param name="reaches">
    /// Whether the two links reach one section by two offsets the section's data tells apart from naming it — the record of a
    /// section the chain reached, which the <c>/Prev</c> reaches by another offset than the <c>/XRefStm</c>, or two places
    /// of one stream's header's object number (#330, #332) —: the report says what the <c>/Prev</c> reaches too
    /// (<see cref="XRefSectionRecord.PreviousReachesByAnotherOffset"/>). False where they name one offset, or one section
    /// through the white space before it, or where the search near the offset the <c>/XRefStm</c> names stops where the
    /// <c>/Prev</c> keeps its place: what the <c>/Prev</c> names too.
    /// </param>
    /// <returns>The record of the naming, whose <see cref="XRefSectionRecord.ReadAs"/> the <c>/Prev</c>'s reading sets.</returns>
    private XRefSectionRecord LeaveToPrevious(long offset, XRefSectionRecord table, string? pastGuard, int shortBy, bool reaches)
    {
        var named = NameAgain(offset, table, readAs: null, shortBy);

        // What the /Prev names is not read yet: an offset outside the file holds nothing, one past a guard that ends the chain
        // at the table is the guard's to hide, and what any other holds is known once the /Prev reads it, which the validation
        // rules say (XRefSectionRecord.NamesWhatPreviousReads).
        var inFile = IsInFile(named.NamedOffset);
        var verb = reaches ? "reaches" : "names";
        named.NamesWhatPreviousReads = inFile && pastGuard is null;
        named.PreviousReachesByAnotherOffset = reaches;
        ReportNoStream(
            named,
            !inFile ? "outside the file, which its /Prev names too"
            : pastGuard is not null ? $"the section its /Prev {verb} too, past the guard that {pastGuard}"
            : $"what its /Prev {verb} too, which the chain looks for through that /Prev");
        return named;
    }

    /// <summary>
    /// Records that the <c>/XRefStm</c> whose reading in the stream's place <paramref name="place"/> records reached the
    /// section its own table's <c>/Prev</c> read next, <paramref name="previous"/>, whose search near the offset it names came
    /// to that section (#156): as where the <c>/XRefStm</c> reaches what the <c>/Prev</c> names, the <c>/Prev</c> reads it
    /// whole, its links with it, and the <c>/XRefStm</c> names no stream of the table's revision. Its record becomes the
    /// naming of what the <c>/Prev</c> read, in the chain's order, and what the chain reached there leads to that
    /// <c>/Prev</c>'s record.
    /// </summary>
    /// <remarks>
    /// A classic table so read was reported as one whose rows were read in the stream's place, which stays true; a
    /// cross-reference stream was reported as nothing, and is reported now, once the <c>/Prev</c> has read it. The validation
    /// rules say what the <c>/Prev</c> read (<see cref="XRefSectionRecord.NamesWhatPreviousReads"/>).
    /// </remarks>
    /// <param name="place">The record of the <c>/XRefStm</c>'s reading, a table or a stream read where it named, or found moved.</param>
    /// <param name="previous">The record of the <c>/Prev</c>, which read the section where it found it.</param>
    /// <param name="sectionsAt">What the chain first named, or read, at each position it reached.</param>
    private void LeaveReadingToPrevious(XRefSectionRecord place, XRefSectionRecord previous, Dictionary<long, XRefSectionRecord> sectionsAt)
    {
        // The white space the /XRefStm crossed to the section falls short of it, as a section read there does; a section it
        // found moved lies past what it crossed.
        var named = new XRefSectionRecord("/XRefStm", place.NamedOffset, place.NamedFrom)
        {
            WrittenOffset = place.WrittenOffset,
            NamingTrailer = place.NamingTrailer,
            State = XRefSectionState.NamedAgain,
            ReadAs = previous,
            Padding = place.WasRelocated ? 0 : place.Padding,
            NamesWhatPreviousReads = true,
            NamesNoStream = place.NamesNoStream,
        };
        _structure.Replace(place, named);
        sectionsAt[place.NamedOffset] = previous;
        sectionsAt[place.Offset + place.Padding] = previous;

        if (place.NumberEnd >= 0)
        {
            _sectionsByNumberEnd[place.NumberEnd] = previous;
        }

        if (place.Kind == XRefSectionKind.Stream)
        {
            ReportNoStream(named, "the section its /Prev names too, which the chain read through that /Prev");
        }
    }

    /// <summary>
    /// Records that <paramref name="table"/>'s <c>/XRefStm</c> names <paramref name="offset"/>, which the chain has reached
    /// before, where it read, or looked for, <paramref name="readAs"/> — a hybrid file's stream a newer table named too, as a
    /// writer that copies <c>/XRefStm</c> into the next trailer leaves it, or what no such stream is —, or that the table's
    /// <c>/Prev</c> names too, which reads it next, but past a guard that stopped the table (#156, #264). Nothing is read:
    /// what is there was read once, where it was first reached.
    /// </summary>
    /// <remarks>One record for each table the chain reads, at most: as many as the sections the chain may read.</remarks>
    /// <param name="offset">The offset the <c>/XRefStm</c> gives, as written.</param>
    /// <param name="table">The record of the table whose trailer gives it.</param>
    /// <param name="readAs">The record of what the chain read, or looked for, there; null while that is unknown.</param>
    /// <param name="shortBy">
    /// The bytes of white space and comments between where the offset names and the first token of the section it reaches
    /// (<see cref="XRefSectionRecord.Padding"/>): none where it names that token — a byte of a stream's header's object
    /// number past the token's start among them, whatever byte of that number the stream's reading started at —, or the
    /// offset the chain reached it by.
    /// </param>
    private XRefSectionRecord NameAgain(long offset, XRefSectionRecord table, XRefSectionRecord? readAs, int shortBy)
    {
        var again = new XRefSectionRecord("/XRefStm", PositionOf(offset), table.Offset)
        {
            WrittenOffset = offset,
            NamingTrailer = table.Trailer,
            State = XRefSectionState.NamedAgain,
            ReadAs = readAs,
            Padding = shortBy,
        };
        _structure.Add(again);
        return again;
    }

    /// <summary>
    /// Gives the record of the hybrid file's stream that <paramref name="section"/>, read where a <c>/Prev</c> names it or
    /// found moved near there, reads again, which the chain read only through the <c>/XRefStm</c> of a newer table
    /// (<see cref="XRefSectionRecord.ReadOnlyThroughXRefStm"/>, #330): a stream whose header's object number ends where the
    /// section's does, the stream told by its data, whatever byte of that number each reading started at (#332). Null for
    /// any other section, and for the stream the table's own <c>/XRefStm</c> read in the stream's place,
    /// <paramref name="streamsPlace"/>, which that <c>/Prev</c> takes as its table's two links reaching one section (#156),
    /// and for one that starts past the section whose <c>/Prev</c> names the offset, newer than it, which a reading there
    /// reads as any section, a <c>/Prev</c> that names a sign of a run of more than <see cref="HeaderNumberReach"/> before
    /// its header among them, the place told by the byte (#467).
    /// </summary>
    private XRefSectionRecord? StreamReadAgain(XRefSectionRecord section, XRefSectionRecord? streamsPlace) =>
        section.State is XRefSectionState.Read or XRefSectionState.Relocated && section.NumberEnd >= 0 &&
        _sectionsByNumberEnd.GetValueOrDefault(section.NumberEnd) is { ReadOnlyThroughXRefStm: true } stream &&
        !ReferenceEquals(stream, streamsPlace) && StartsBefore(stream, section.NamedFrom)
            ? stream
            : null;

    /// <summary>
    /// Determines whether the search near the offset a <c>/Prev</c> names passes over <paramref name="stream"/>, a hybrid
    /// file's stream the chain read only through a newer table's <c>/XRefStm</c>
    /// (<see cref="XRefSectionRecord.ReadOnlyThroughXRefStm"/>), which that <c>/Prev</c> may take and read again, as one it
    /// names (#330), as a newer revision's, no section that <c>/Prev</c> means: one that starts past the section whose
    /// <c>/Prev</c> names the offset, which under updates appended to the file is newer than that section, whatever its own
    /// <c>/Prev</c>; one that gives no <c>/Prev</c>, read from the dictionary its first reading kept as the chain reads it
    /// (<see cref="StreamPrevious"/>), as the stream of a newer revision gives none that an update writes past the older
    /// sections, right past the table whose <c>/Prev</c> falls short of its own section; and one whose <c>/Prev</c> reaches
    /// what the chain has reached (<see cref="ReachedAt"/>), whose reading would end the chain in a loop at that
    /// <c>/Prev</c> — but another stream read only through a newer table's <c>/XRefStm</c> that starts before this one,
    /// which that <c>/Prev</c> would read again in its turn, as an older revision's; one past it, that <c>/Prev</c> would
    /// loop back to (#467). Passed over as any section the chain reached is, it leaves the section that <c>/Prev</c>
    /// names missing, as where nothing else is near, rather than the newer table's <c>/XRefStm</c> blamed for what the
    /// <c>/Prev</c> got wrong. Any other — its <c>/Prev</c> leading to a section the chain has not reached, or giving no
    /// offset in the file, which the chain reports as it finds it where it takes the stream — is an older revision's, tried
    /// where it comes nearest. The stream a table's own <c>/XRefStm</c> names again is told first as one that may be that
    /// table's own (<see cref="MayBeTablesOwn"/>), and the stream the <c>/Prev</c> reaches where it names it is not told
    /// here (<see cref="TryRelocateXRefSection"/>).
    /// </summary>
    /// <remarks>
    /// Asked where the search first comes to the stream, once for each search that does. Where it starts is known from its
    /// record, nothing read, and tells for the search asked alone, the section whose <c>/Prev</c> is searched another at each
    /// search. What its own <c>/Prev</c> tells is the same for any search: what a <c>/Prev</c> written as a reference leads to
    /// is read as the chain reads it, nothing loaded or reported, and forgotten where the search does not take the stream
    /// (<see cref="ForgetReadThrough"/>), and where it reaches, the bytes there are read as any link's are
    /// (<see cref="ReachedAt"/>) — a probe of the place it names, up to <see cref="PdfReaderLimits.MaxTrailerLength"/> of
    /// white space. A stream that gives no <c>/Prev</c>, or one that reaches what the chain reached, is passed over by every
    /// later search unasked (<see cref="XRefSectionRecord.PassedOverAsNewer"/>): what the chain has reached only grows. Any
    /// other is tried where the search comes to it, and, read again there, is asked no more.
    /// </remarks>
    /// <param name="stream">The record of the stream, as the newer table's <c>/XRefStm</c> read it.</param>
    /// <param name="namedFrom">Where the section whose <c>/Prev</c> names the offset was read.</param>
    /// <param name="named">The offsets the chain has named so far, as the file writes them.</param>
    /// <param name="sectionsAt">What the chain first named, or read, at each position it reached.</param>
    private bool PassesOverAsNewer(
        XRefSectionRecord stream, long namedFrom, HashSet<long> named, Dictionary<long, XRefSectionRecord> sectionsAt)
    {
        // Where it starts tells first, nothing read, against the section whose /Prev is searched, another at each search;
        // then its /Prev, read from the dictionary its first reading kept, and what that /Prev reaches, the bytes there read
        // as any link's are, which any search would find alike: a verdict that passes the stream over so is kept, none that
        // can change as the chain reads on, what it has reached only growing.
        if (stream.PassedOverAsNewer || !StartsBefore(stream, namedFrom))
        {
            return true;
        }

        var given = StreamPrevious(stream.Trailer);
        var reached = given >= 0 ? ReachedAt(given, named, out _) : -1;
        stream.PassedOverAsNewer = given == NoStreamPrevious || (reached >= 0 &&
            !(sectionsAt.GetValueOrDefault(reached) is { ReadOnlyThroughXRefStm: true } other && !ReferenceEquals(other, stream) &&
                StartsBefore(other, stream.Offset + stream.Padding)));
        return stream.PassedOverAsNewer;
    }

    /// <summary>
    /// Determines whether <paramref name="stream"/>, a hybrid file's stream the chain read only through a newer table's
    /// <c>/XRefStm</c>, starts before <paramref name="table"/>, where the section whose <c>/Prev</c> reaches it, or whose
    /// <c>/Prev</c> names the offset a search near which comes to it, was read: under updates appended to the file, an older
    /// revision's (#330).
    /// </summary>
    private static bool StartsBefore(XRefSectionRecord stream, long table) => stream.Offset + stream.Padding < table;

    /// <summary>
    /// Gives the hybrid file's stream a newer table's <c>/XRefStm</c> read that <paramref name="table"/>, read where a
    /// <c>/Prev</c> names it or found moved near there, gives a row for — free, or in use where the stream's reading
    /// started (<see cref="_watchedStream"/>) —, the stream of the table's own revision, which its <c>/Prev</c> cannot
    /// mean (#466); null where it gives none. The rows are watched no further.
    /// </summary>
    /// <param name="table">The record of the section the chain read, or looked for, at the offset that <c>/Prev</c> names.</param>
    private XRefSectionRecord? OwnRevisionsStream(XRefSectionRecord table)
    {
        var own = ReferenceEquals(_watchedStreamIndexedBy, table) ? _watchedStream : null;
        _watchedStream = null;
        _watchedStreamIndexedBy = null;
        return own;
    }

    /// <summary>
    /// Records that <paramref name="section"/>, which the <c>/Prev</c> of a classic table names where it reaches
    /// <paramref name="stream"/> — at its offset, through the white space before it, or at a byte of its header's object
    /// number —, is not read there: the stream is that table's own revision's (<see cref="OwnRevisionsStream"/>), never its
    /// previous section, and the search near the offset looks for the section the <c>/Prev</c> means, passing the stream
    /// over (#466). Not found there, as a section that is not where it is named.
    /// </summary>
    /// <param name="section">The record of the section the <c>/Prev</c> names.</param>
    /// <param name="stream">The record of the table's own revision's stream, as the newer table's <c>/XRefStm</c> read it.</param>
    /// <param name="previous">Receives -1: nothing is read.</param>
    /// <param name="hybrid">Receives -1: nothing is read.</param>
    private XRefSectionState PassOverTablesOwnStream(XRefSectionRecord section, XRefSectionRecord stream, out long previous, out long hybrid)
    {
        StartReading(section, out previous, out hybrid);
        section.Fault = string.Create(
            CultureInfo.InvariantCulture,
            $"reaches the cross-reference stream at offset {stream.Offset + stream.Padding}, which the table at offset {section.NamedFrom} gives a row for, its own revision's stream and not the section before it");
        section.State = XRefSectionState.NotFound;
        return section.State;
    }

    /// <summary>
    /// Records that the older section at <paramref name="olderFrom"/>, whose <c>/Prev</c> reaches <paramref name="stream"/>,
    /// a hybrid file's stream the chain read only through the <c>/XRefStm</c> of a newer table, which starts before that
    /// section, reads it again, and reports that <c>/XRefStm</c> (#330): the stream is an older revision's under updates
    /// appended to the file, which ISO 32000-1 has a later revision's <c>/Prev</c>
    /// name (7.5.6), and not the stream of the newer table's revision (Table 19), which is unknown, the objects only it
    /// indexes looked for by rebuilding the index. The <c>/Prev</c> is sound, and the chain goes on through the stream's own
    /// <c>/Prev</c>, as from any section; the rows its reading as the newer table's stream took stand, the first row for
    /// each number. Reported where the <c>/XRefStm</c> names, once: a <c>/Prev</c> that reaches the stream again loops. So
    /// is it where a guard keeps that <c>/Prev</c> from being read — one that stopped the older section, or cut its
    /// trailer, or <see cref="PdfReaderLimits.MaxXRefSectionCount"/> —: the stream is an older revision's whatever the guard
    /// hides past it.
    /// </summary>
    /// <remarks>
    /// The <c>/Prev</c> reaches the stream at the offset the <c>/XRefStm</c> names, or at another — its header, a byte of its
    /// object number, the white space before it —, or where the search near the offset it names finds it moved: the report
    /// says that it reaches the stream, not that the two name one offset.
    /// </remarks>
    /// <param name="stream">The record of the stream, as the newer table's <c>/XRefStm</c> read it.</param>
    /// <param name="olderFrom">Where the older section whose <c>/Prev</c> reaches the stream starts.</param>
    private void ReportReadAgain(XRefSectionRecord stream, long olderFrom)
    {
        stream.ReadAgain = true;
        ReportNoStream(
            stream,
            string.Create(
                CultureInfo.InvariantCulture,
                $"a cross-reference stream of an older revision, which the /Prev of the section at offset {olderFrom} reaches too"));
    }

    /// <summary>
    /// Determines whether <paramref name="first"/> and <paramref name="second"/>, two positions in the file — or -1, where a
    /// link reaches no first token, which lies in no number —, lie in the object number of one header, each from the
    /// header's token start to the end of that number (<see cref="NumberEndHolding"/>):
    /// a link that names either reads the same dictionary and the same data, as two links that name one offset do (#332).
    /// </summary>
    /// <remarks>
    /// Two positions farther apart than <see cref="HeaderNumberReach"/> bytes are not looked at: one of them would lie past
    /// what the look reads around the other. At most two windows of twice that reach, for each hybrid table whose two links
    /// name two places near each other.
    /// </remarks>
    private bool InOneNumber(long first, long second)
    {
        if (first < 0 || second < 0 || Math.Abs(first - second) >= HeaderNumberReach)
        {
            return false;
        }

        var end = NumberEndHolding(first);
        return end >= 0 && NumberEndHolding(second) == end;
    }

    /// <summary>
    /// Reports that the <c>/XRefStm</c> <paramref name="naming"/> records names <paramref name="what"/>, no cross-reference
    /// stream of its table's revision, and marks the index incomplete: the objects only that stream indexes are looked for by
    /// rebuilding the index when they are asked for, as a missing section's are (#156).
    /// </summary>
    /// <remarks>
    /// Reported at the offset the <c>/XRefStm</c> names, or at its table when that offset lies outside the file, as a missing
    /// section is.
    /// </remarks>
    /// <param name="naming">The record of the <c>/XRefStm</c>, its table at <see cref="XRefSectionRecord.NamedFrom"/>.</param>
    /// <param name="what">What the offset holds, in words: "the table itself".</param>
    private void ReportNoStream(XRefSectionRecord naming, string what)
    {
        naming.NamesNoStream = what;
        _indexIncomplete = true;
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefHybridStreamLost,
            string.Create(
                CultureInfo.InvariantCulture,
                $"The /XRefStm of the cross-reference table at offset {naming.NamedFrom} names offset {DescribeOffset(naming.WrittenOffset)}, {what}: ISO 32000-1 has it name the cross-reference stream of the table's revision (Table 19). The objects only that stream indexes are looked for by rebuilding the index."),
            IsInFile(naming.NamedOffset) ? naming.NamedOffset : naming.NamedFrom);
    }

    /// <summary>
    /// Determines whether a section the chain could not read declares itself one all the same: a classic table's
    /// <c>xref</c> keyword, or a stream whose dictionary gives <c>/Type /XRef</c>. Such a section is reported where it is,
    /// and not looked for nearby: the offset names it, and any section near it is another — a newer one the chain has
    /// read, or an older one whose rows would stand for the lost ones (#281). An object that only gives a <c>/W</c> may be
    /// anything — a CIDFont's <c>/W</c> gives its glyphs' widths — and leaves the section a guess, looked for nearby
    /// (#263).
    /// </summary>
    /// <remarks>
    /// Asked only of a section the chain could not read, whose state is then <see cref="XRefSectionState.Malformed"/>: a
    /// table is one from its keyword on, and a stream gives <c>/Type /XRef</c> only once its object reads as one.
    /// </remarks>
    private static bool DeclaresItselfASection(XRefSectionRecord section) =>
        section.Kind == XRefSectionKind.Table || section.TypedXRef;

    /// <summary>
    /// Gives the dictionary that names, through its <c>/Prev</c>, an older section past a section the chain could not read:
    /// that of a cross-reference stream whose dictionary declares the numbers its rows give
    /// (<see cref="DeclaredByLostStream"/>, #208), or the trailer of a classic table read on past a fault among its rows
    /// (<see cref="ReadOnPastFault"/>, #324), which no guard cut — a <c>/Prev</c> written before a guard's cut is judged,
    /// never followed (#328). Null for any other, and for one that gives no <c>/Prev</c>.
    /// </summary>
    /// <remarks>
    /// Asked only of a section the chain named through <c>/Prev</c> and could not read: <c>startxref</c>'s is the whole
    /// file's to rebuild, and a hybrid file's stream gives a <c>/Prev</c> no reader follows. A classic table that cannot be
    /// read has a trailer only where it was read on past its fault.
    /// </remarks>
    private static PdfDictionary? PreviousToHandOn(XRefSectionRecord section)
    {
        var dictionary = section.Kind == XRefSectionKind.Table
            ? section is { TrailerCutByLimit: false, Trailer: { } trailer } ? trailer : null
            : DeclaredByLostStream(section);
        return dictionary?.GetRaw(PdfName.Prev) is not null ? dictionary : null;
    }

    /// <summary>
    /// Gives the dictionary of a cross-reference stream the chain could not read, whose rows alone are lost: one that
    /// declares itself a section, <c>/Type /XRef</c> (<see cref="DeclaresItselfASection"/>), whose dictionary was read whole,
    /// where the fault is in its rows or in a value they are read with — the numbers it declares, which its rows would have
    /// given, are then known (#208, #210). Null for any other: a table, whose subsections are unknown past a fault among
    /// them; a stream no guard let be read whole, which is the guard's (ADR 34); an object that gives only a <c>/W</c>, which
    /// may be anything (#263); and a dictionary no stream data follows, which is no stream's.
    /// </summary>
    private static PdfDictionary? DeclaredByLostStream(XRefSectionRecord section) =>
        section is { TypedXRef: true, CutByLimit: false, Trailer: { } dictionary } ? dictionary : null;

    /// <summary>
    /// Goes on past cross-reference stream <paramref name="section"/>, which the chain could not read, through the
    /// <c>/Prev</c> its <paramref name="dictionary"/> gives (#208), or past a classic table read on past a fault among its
    /// rows through its trailer's (#324), and gives the offset that <c>/Prev</c> names, or -1 when it names none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The numbers the stream declares are refused to the older sections' rows first (<see cref="RefuseDeclared"/>), and
    /// those below the table's trailer's <c>/Size</c> with the rest of each subsection its faults ended, every number where
    /// that <c>/Size</c> gives no count or its rows contradict it (<see cref="RefuseBelowSize"/>): its rows, lost, may give
    /// a newer revision of any of them, which an older row would stand for in silence, and the object is looked for by
    /// rebuilding the index instead, which finds the last definition the file writes. Its <c>/Prev</c> is
    /// read as a whole read reads it (<see cref="ReadSectionOffset"/>), and the section is then reported once, as one that is
    /// there and cannot be read, the index left incomplete: where the chain goes on through that <c>/Prev</c> — it names an
    /// offset, or leads to what a guard hides —, the report says so; where it is no offset, the report after it says so
    /// (<see cref="ReportNotAnOffset"/>), and the chain ends there. The section the <c>/Prev</c> names is read under the
    /// checks any other is: what the chain has already reached (<see cref="ReachedBefore"/>),
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, and the search near an offset that holds no section.
    /// </para>
    /// <para>
    /// The <c>/Prev</c> is all that is read of a stream's dictionary: it is not merged into the document's trailer, whose
    /// keys the sections read give, and no other of its values names a section. A table's trailer was merged as it was
    /// read; its <c>/XRefStm</c> is not followed, the numbers its stream would give, a valid file's below <c>/Size</c>,
    /// refused with the table's.
    /// </para>
    /// </remarks>
    /// <param name="section">
    /// The record of the stream, or the table, which the chain named at <paramref name="offset"/>, or found moved near it.
    /// </param>
    /// <param name="dictionary">The stream's dictionary, read whole, or the table's trailer.</param>
    /// <param name="naming">What named the stream: <c>/Prev</c>.</param>
    /// <param name="offset">The offset that named the stream, as written.</param>
    /// <param name="namedFrom">Where what named the stream is written.</param>
    private long HandOnPrevious(XRefSectionRecord section, PdfDictionary dictionary, string naming, long offset, long namedFrom)
    {
        if (section.Kind == XRefSectionKind.Table)
        {
            RefuseBelowSize(dictionary, section);
        }
        else
        {
            RefuseDeclared(dictionary);
        }

        section.NumbersRefused = true;
        section.PreviousHandedOn = true;
        var previous = ReadSectionOffset(dictionary, PdfName.Prev, out var hidden, out var notAnOffset);
        section.ChainHiddenByGuard = hidden;
        ReportLostSection(section, naming, offset, namedFrom, goesOn: notAnOffset is null);

        if (notAnOffset is not null)
        {
            ReportNotAnOffset(PdfName.Prev, notAnOffset, section.Offset);
        }

        return previous;
    }

    /// <summary>
    /// Refuses to the rows of every section the chain reads from here on, older revisions, the object numbers cross-reference
    /// stream <paramref name="dictionary"/> declares, whose rows were lost, all or some: the subsections its <c>/Index</c>
    /// gives, or 0 up to its <c>/Size</c> without one, as its rows would number them — a stream the chain goes on past
    /// through its <c>/Prev</c> (#208), an unreadable hybrid file's stream, or one read only in part (#210), whose rows read
    /// are indexed already. What an older row gives for such a number is an older revision of the object than the stream's
    /// row would have given, and the object is left for a rebuild to find, as one a row refused is (<see cref="Refuse"/>).
    /// </summary>
    /// <remarks>
    /// Where the numbering cannot be read, every number is refused, and what the sections the chain read before do not index
    /// is looked for by rebuilding the index: an <c>/Index</c> or a <c>/Size</c> <see cref="NumberingFault"/> finds wrong, or
    /// one written as a reference, or holding one. ISO 32000-1 makes those values direct (7.5.8.2); the reader follows such
    /// a reference where it lets a section's rows be read, as other readers do, but here rows were lost, and which older
    /// rows stand is not left to what an object a section placed holds.
    /// </remarks>
    private void RefuseDeclared(PdfDictionary dictionary)
    {
        if (_everyNumberRefused)
        {
            return;
        }

        // An /Index that is null is one the dictionary does not have (7.3.7): the parse leaves the key out.
        var index = dictionary.GetRaw(PdfName.Index);
        var size = index is null ? dictionary.GetRaw(PdfName.Size) : null;

        // An /Index written as a reference is no array to NumberingFault.
        if (size is PdfReference || HoldsReference(index) || NumberingFault(index, index, size?.AsInteger(), out var subsections) is not null)
        {
            RefuseEveryNumber();
            return;
        }

        // Without an /Index, the stream numbers its rows from 0 to its /Size less one, as one subsection.
        if (index is null)
        {
            subsections = [0, size!.AsInteger().GetValueOrDefault()];
        }

        var declared = ArrayPool<(long First, long End)>.Shared.Rent(subsections.Length / 2);

        try
        {
            // Each first number and count is within the object numbers, as NumberingFault checked, and so is their sum. A
            // subsection of no rows declares no number.
            var added = 0;

            for (var i = 0; i < subsections.Length; i += 2)
            {
                if (subsections[i + 1] > 0)
                {
                    declared[added++] = (subsections[i], subsections[i] + subsections[i + 1]);
                }
            }

            RefuseRanges(declared.AsSpan(0, added));
        }
        finally
        {
            ArrayPool<(long First, long End)>.Shared.Return(declared);
        }
    }

    /// <summary>
    /// Refuses to the rows of every section the chain reads from here on, older revisions, every object number below the
    /// <c>/Size</c> the trailer of classic table <paramref name="section"/> gives, which the chain goes on past through that
    /// trailer's <c>/Prev</c>, its rows past a fault unread (#324): any of them may have had a row there, as every row of a
    /// valid table numbers an object below its <c>/Size</c>, a newer revision of the object than an older row gives. So is
    /// the rest of each subsection its faults ended, as for a table read only in part (<see cref="RefuseRowsLost"/>), which
    /// its header declared whatever the <c>/Size</c>. Every number, where the <c>/Size</c> gives no count of objects —
    /// none, one written as a reference, which ISO 32000-1 makes direct (Table 15), one that is no integer of 0 or more, or
    /// one a row the table read contradicts, numbering an object at or above it —, or where the lost rows were more ranges
    /// than <see cref="MaxRefusedRanges"/>.
    /// </summary>
    /// <remarks>
    /// The subsection headers the search for the trailer crosses are not parsed for the numbers they give: they lie in
    /// damaged bytes, past the rows a whole read would have checked. Those the reading of the rows met before it stopped —
    /// past a row that is no row, the rows after it misread — are taken as they read, as for a table read only in part:
    /// the rows they lost are refused too, which costs at most a rebuild for an object an older row places.
    /// </remarks>
    private void RefuseBelowSize(PdfDictionary trailer, XRefSectionRecord section)
    {
        var size = trailer.GetRaw(PdfName.Size);

        if (size is PdfReference || size.AsInteger() is not { } count || count < 0 || section.HighestNumber >= count || _rowsLostPast)
        {
            RefuseEveryNumber();
            return;
        }

        if (count > 0)
        {
            Span<(long First, long End)> below = [(0, count)];
            RefuseRanges(below);
        }

        if (_rowsLost is { } lost)
        {
            RefuseRanges(CollectionsMarshal.AsSpan(lost));
        }
    }

    /// <summary>
    /// Refuses to the rows of every section the chain reads from here on, older revisions, the numbers of
    /// <paramref name="ranges"/>, each from a first number up to the one past the last, which a section lost (#208, #210).
    /// </summary>
    /// <remarks>
    /// The ranges are kept sorted, those that meet joined, and an older row's number is looked for among them by halves
    /// (<see cref="RefusedToOlderRows"/>). Each section's are sorted alone, in place, then merged with those kept in one pass
    /// over both, so that a refusal costs the section's own ranges and at most <see cref="MaxRefusedRanges"/> more; past that
    /// many ranges, every number is refused, and nothing is merged again. The arrays come from the shared pool, and go back
    /// to it once read.
    /// </remarks>
    private void RefuseRanges(Span<(long First, long End)> ranges)
    {
        if (_everyNumberRefused)
        {
            return;
        }

        ranges.Sort();
        var merged = ArrayPool<(long First, long End)>.Shared.Rent(Math.Min(_refusedRangeCount + ranges.Length, MaxRefusedRanges));
        var refused = _refusedRanges.AsSpan(0, _refusedRangeCount);
        var count = 0;
        var kept = 0;
        var added = 0;
        var past = false;

        // One pass over both, in the order of their first numbers: a range that meets the last one merged joins it.
        while (kept < refused.Length || added < ranges.Length)
        {
            var next = added == ranges.Length || (kept < refused.Length && refused[kept].First <= ranges[added].First)
                ? refused[kept++]
                : ranges[added++];

            if (count > 0 && next.First <= merged[count - 1].End)
            {
                merged[count - 1].End = Math.Max(merged[count - 1].End, next.End);
            }
            else if (count < MaxRefusedRanges)
            {
                merged[count++] = next;
            }
            else
            {
                past = true;
                break;
            }
        }

        ReleaseRefusedRanges();
        _refusedRanges = merged;
        _refusedRangeCount = count;

        if (past)
        {
            RefuseEveryNumber();
        }
    }

    /// <summary>
    /// Refuses every object number to the rows of the sections the chain reads from here on, and lets go of the ranges
    /// refused so far, which every number includes (<see cref="RefuseDeclared"/>).
    /// </summary>
    private void RefuseEveryNumber()
    {
        _everyNumberRefused = true;
        ReleaseRefusedRanges();
    }

    /// <summary>Gives the ranges of refused numbers back to the shared pool, and refuses none of them any more.</summary>
    private void ReleaseRefusedRanges()
    {
        if (_refusedRanges is { } ranges)
        {
            ArrayPool<(long First, long End)>.Shared.Return(ranges);
            _refusedRanges = null;
        }

        _refusedRangeCount = 0;
    }

    /// <summary>
    /// Determines whether a row of a section the chain reads now, older than every cross-reference stream it went on past,
    /// may not stand for object <paramref name="number"/>: a stream it went on past, its rows lost, declares it, or numbers
    /// its rows in a way that cannot be read (<see cref="RefuseDeclared"/>). A lookup by halves among the ranges refused,
    /// allocating nothing: it is asked of every row the chain reads.
    /// </summary>
    private bool RefusedToOlderRows(int number)
    {
        if (_everyNumberRefused)
        {
            return true;
        }

        var ranges = _refusedRanges;
        var low = 0;
        var high = _refusedRangeCount - 1;

        while (low <= high)
        {
            var middle = (low + high) >>> 1;

            if (number < ranges![middle].First)
            {
                high = middle - 1;
            }
            else if (number >= ranges[middle].End)
            {
                low = middle + 1;
            }
            else
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Determines whether <paramref name="value"/> is an array one element of which is written as a reference.</summary>
    private static bool HoldsReference(PdfObject? value)
    {
        if (value is PdfArray array)
        {
            for (var i = 0; i < array.Count; i++)
            {
                if (array[i] is PdfReference)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Reports a section of the chain that could not be read where it was named, nor found near it, and marks the
    /// index incomplete: as one that is there and cannot be read when the named offset holds a section, as a missing
    /// one otherwise.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A section one of the reader's guards cut is already reported, under the guard's own code, which names the limit
    /// that lifts it: what the reader met past the cut is not the file's fault (ADR 34). A classic table read on past a
    /// fault among its rows to a trailer a guard cut is reported all the same: its fault, met before the cut, is the file's
    /// (#324).
    /// </para>
    /// <para>
    /// An object whose dictionary gives a <c>/W</c> and a <c>/Type</c> that names another type holds no section, and the
    /// section is missing (<see cref="NoSectionWhereAnotherType"/>).
    /// </para>
    /// <para>
    /// A stream whose numbers were refused (<see cref="RefuseDeclared"/>) says what becomes of the objects it numbers,
    /// which no older section's row stands for: they are looked for by rebuilding the index, where no section read before it
    /// indexes them — every object, where the numbers it declares could not be kept apart. One the chain goes on past through
    /// its <c>/Prev</c> (<see cref="HandOnPrevious"/>) says so too, where that <c>/Prev</c> names an offset, or leads to what
    /// a guard hides (#208); a hybrid file's stream leaves the chain to its table's (#210). So does a classic table read on
    /// past a fault among its rows, past which the chain goes on through its trailer's <c>/Prev</c>, every number below that
    /// trailer's <c>/Size</c> refused, and the rest of each subsection its faults ended (<see cref="RefuseBelowSize"/>, #324).
    /// So does a classic table an <c>/XRefStm</c> names, whose lost rows were refused (<see cref="RefuseRowsLost"/>): the
    /// rest of the subsection its fault ended, or every number but those its rows read before the fault give (#156).
    /// </para>
    /// <para>
    /// The rows read before the fault are said kept but for those the section refused itself and those whose numbers a newer
    /// section refused, which stand for nothing (<see cref="KeptButFor"/>); where a newer section refused every number before
    /// the chain came to the section, none of them stands, and every object the sections read before do not index is looked
    /// for by rebuilding the index (<see cref="XRefSectionRecord.EveryNumberRefusedBefore"/>). What the section refuses once
    /// its rows are read, before it is reported, is told apart (#210).
    /// </para>
    /// <para>
    /// A section found moved is named by both offsets: the one that names it and where it was found
    /// (<see cref="SectionNamed"/>).
    /// </para>
    /// </remarks>
    /// <param name="section">The record of the section, read where it was named or found moved.</param>
    /// <param name="naming">What named the section: <c>/Prev</c> or <c>/XRefStm</c>.</param>
    /// <param name="offset">The offset that named the section, as written.</param>
    /// <param name="namedFrom">Where what named the section is written.</param>
    /// <param name="goesOn">
    /// Whether the chain goes on past the section through the <c>/Prev</c> its dictionary, or its trailer, gives, which
    /// names an offset (<see cref="HandOnPrevious"/>).
    /// </param>
    private void ReportLostSection(XRefSectionRecord section, string naming, long offset, long namedFrom, bool goesOn = false)
    {
        NoSectionWhereAnotherType(section);

        if (section.State != XRefSectionState.Malformed)
        {
            ReportMissingSection(naming, offset, namedFrom);
            return;
        }

        if (section.CutByLimit)
        {
            _cutByGuard = true;
            _structure.TrailersHiddenByGuard = true;

            // A classic table cannot be read for a fault of its own, which the reading met before any guard: one cut the
            // trailer it was read on to past that fault (#324), which is the file's all the same.
            if (section.Kind != XRefSectionKind.Table)
            {
                return;
            }
        }

        _indexIncomplete = true;

        var fault = UnreadableFault(section);

        // A stream whose numbers were refused says what becomes of them, and one whose /Prev the chain goes on through says
        // so (#208, #210), as a table does past which it goes on through its trailer's (#324). The rows read before the
        // fault stand but for those the section refused and the numbers a newer section refused: none, where it refused
        // every one before the chain came to the section; a stream whose numbers were refused keeps none anyway.
        var kept = "The rows read before the fault, if any, were kept" + KeptButFor(section);
        string lost;

        if (section.PreviousHandedOn && section.Kind == XRefSectionKind.Table)
        {
            var stand = section.EveryNumberRefusedBefore
                ? "None of the rows read before the fault, if any, stands, a newer section having refused every number to the older sections' rows"
                : kept;
            var rebuilt = _everyNumberRefused
                ? "every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows"
                : "the objects numbered below its trailer's /Size, or in the rest of a subsection its faults ended, that no section read before it indexes are looked for by rebuilding the index, rather than taken from an older section's rows";
            lost = stand + (goesOn ? "; the chain goes on through its trailer's /Prev, and " : "; ") + rebuilt + ".";
        }
        else if (section.EveryNumberRefusedBefore && (!section.NumbersRefused || section.Kind == XRefSectionKind.Table))
        {
            lost = "None of the rows read before the fault, if any, stands, a newer section having refused every number to the older sections' rows; every object no section read before it indexes is looked for by rebuilding the index.";
        }
        else if (!section.NumbersRefused)
        {
            lost = kept + "; the objects only the rest indexes are looked for by rebuilding the index.";
        }
        else if (section.Kind == XRefSectionKind.Table)
        {
            // Every number refused is the table's own here, what follows its fault unknown (#156).
            lost = kept + (_everyNumberRefused
                ? "; every other object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows."
                : "; the objects the rest of that subsection numbers are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows.");
        }
        else if (goesOn)
        {
            lost = _everyNumberRefused
                ? "The chain goes on through its /Prev; every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows."
                : "The chain goes on through its /Prev; the objects it numbers that no section read before it indexes are looked for by rebuilding the index, rather than taken from an older section's rows.";
        }
        else
        {
            lost = _everyNumberRefused
                ? "Every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows."
                : "The objects it numbers that no section read before it indexes are looked for by rebuilding the index, rather than taken from an older section's rows.";
        }

        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefSectionUnreadable,
            string.Create(CultureInfo.InvariantCulture, $"{SectionNamed(section, naming)} is there but cannot be read: {fault}. {lost}"),
            section.Offset);
    }

    /// <summary>
    /// Takes <paramref name="section"/>, which the chain could not read, for no section where what is there gives a
    /// <c>/W</c> and a <c>/Type</c> that names another type — a CIDFont, whose <c>/W</c> gives its glyphs' widths — and no
    /// guard cut it: the section is not found, its fault that the offset holds an object that is not a cross-reference
    /// stream, and what it held is no trailer either, which the validation rules judge none of (#281).
    /// </summary>
    /// <remarks>
    /// Such an object is read as the section where the chain names it, as #263 settled, and is the section when it reads as
    /// one. When it does not, it holds no section, as at a place the section may have been moved to, where such an object is
    /// no section at all, rather than a cross-reference stream that cannot be read: where <c>startxref</c> names it too, which
    /// <see cref="Validation.PdfValidationRuleIds.FileStartXRefWrong"/> then judges. One that gives no <c>/Type</c> stays a
    /// cross-reference stream that cannot be read, as untyped streams are read as sections; one a guard cut a value of is the
    /// guard's (ADR 34).
    /// </remarks>
    private static void NoSectionWhereAnotherType(XRefSectionRecord section)
    {
        if (section.TypedOther && !section.CutByLimit)
        {
            section.State = XRefSectionState.NotFound;
            section.Fault = string.Create(
                CultureInfo.InvariantCulture, $"holds object {section.StreamObjectNumber}, which is not a cross-reference stream");
            section.Trailer = null;
            section.TrailerFault = XRefTrailerFault.None;
        }
    }

    /// <summary>
    /// Gives the words the reports on <paramref name="section"/>, a section of the chain the chain kept or lost, open with:
    /// the cross-reference table or stream <paramref name="naming"/> names at an offset, and, for one found moved, where it
    /// was found, so that a report agrees with the <see cref="PdfDiagnosticCodes.XRefOffsetAdjusted"/> before it, which names
    /// both offsets too.
    /// </summary>
    /// <param name="section">The record of the section.</param>
    /// <param name="naming">What named the section: <c>startxref</c>, <c>/Prev</c> or <c>/XRefStm</c>.</param>
    private static string SectionNamed(XRefSectionRecord section, string naming)
    {
        var kind = section.Kind == XRefSectionKind.Stream ? "stream" : "table";
        return section.WasRelocated
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"The cross-reference {kind} {naming} names at offset {section.NamedOffset}, found at offset {section.Offset},")
            : string.Create(CultureInfo.InvariantCulture, $"The cross-reference {kind} {naming} names at offset {section.Offset}");
    }

    /// <summary>
    /// Reports a section of the chain kept though read only in part — a row that is no row ended a subsection of a table,
    /// a stream holds fewer rows than it declares, the end of the file cuts a table before its trailer, a table's trailer
    /// keyword is followed by no dictionary (#322), a row was refused —,
    /// and marks the index incomplete; or reports a classic table that holds no subsection, read as indexing nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A section read only in part is reported once, at the section, under
    /// <see cref="PdfDiagnosticCodes.XRefSectionUnreadable"/> — it cannot be read whole —, one fault in the message: the
    /// first that lost rows, else the end of the file before its trailer, else the first row it refused (#207, #210). The
    /// section <c>startxref</c> names is reported so too, and what it lost is looked for by rebuilding the index when it is
    /// asked for, not at opening. What the reading met before a guard's cut is the file's, whatever the guard also did; a
    /// section a guard cut that lost no row is the guard's alone, which says so (ADR 34), and the message says how far a
    /// guard let the rows after a refused one be read, and that a stream whose rows a guard left unread kept none.
    /// </para>
    /// <para>
    /// The numbers whose rows were lost are refused as a lost stream's are, once what the section names is judged
    /// (<see cref="RefuseRowsLost"/>): a newer revision of an object may lie in a lost row, which an older section's row
    /// would stand for in silence. The section is reported once they are, and the message says what that refusal leaves to a
    /// rebuild: every object the sections read before do not index, where it refused every number — a stream whose numbering
    /// is written with references, which ISO 32000-1 makes direct, or ranges lost past <see cref="MaxRefusedRanges"/>, the
    /// section's own or once joined with those refused before (#210) —; but a table <c>startxref</c> or a <c>/Prev</c> names
    /// whose rest cannot be known, at which the chain ends, says, however many ranges it lost, that what only the rest of
    /// the table, or the sections its trailer would name, index is looked for: the same objects, no section past it being
    /// read — unless a newer section refused every number before the chain came to it, which only a <c>/Prev</c> can name
    /// and whose message says so instead (<see cref="XRefSectionRecord.EveryNumberRefusedBefore"/>, below). A table the end
    /// of the file cuts loses its trailer too, and with it the older sections that trailer would name: the chain ends there,
    /// where <c>startxref</c> or a <c>/Prev</c> names it. One an <c>/XRefStm</c> names, whose trailer's links are not
    /// followed either (#263), leaves the chain going on through the table that names it, and what the rest of it held
    /// cannot be known: every number but those its rows give is refused (#156). The message agrees with the count of rows a
    /// stream holds: the row it holds, or none (#241). A table whose fault is followed by the end of the file loses its
    /// trailer as one the end of the file cuts does, which the message says.
    /// </para>
    /// <para>
    /// The rows read are said kept but for those the section refused itself and those whose numbers a newer section refused,
    /// which stand for nothing (<see cref="KeptButFor"/>): a row the section refused is not named beside a fault that lost
    /// rows, but is not said to be kept either, and a stream's one row it refused is said to be refused. A table that read no
    /// row is said to have read none (#377). Where a newer
    /// section refused every number before the chain came to the section, none of them stands, and every object the sections
    /// read before do not index is looked for by rebuilding the index
    /// (<see cref="XRefSectionRecord.EveryNumberRefusedBefore"/>), whatever the section lost (#208, #210). A row the section
    /// refused itself is then not said to be the one row that does not stand. A row the section refused alone, its other rows
    /// read, leaves its object to a rebuild where no row read before it indexes it: a newer section's, or the section's own
    /// for the same number, which gives it twice.
    /// </para>
    /// <para>
    /// A classic table whose <c>trailer</c> keyword follows its <c>xref</c> keyword indexes nothing, as one whose one
    /// subsection is <c>0 0</c> does, which ISO 32000-1 allows: it is read as written and reported, the index left whole, and
    /// nothing rebuilt for it (#222) — unless its trailer is lost too, which reads it in part (#322). One whose <c>xref</c>
    /// keyword a dictionary follows, with no <c>trailer</c> keyword before it, holds no subsection either, and is said so in
    /// words that name no <c>trailer</c> keyword, the table read in part (#377).
    /// </para>
    /// <para>
    /// A hybrid table's own stream, which its <c>/XRefStm</c> names, is read after it: a number the table refused is refused
    /// to that stream's rows as to an older section's, which the message says (#378). A table read again by a <c>/Prev</c>
    /// once an <c>/XRefStm</c> read it is reported by the second reading only where that reading alone found it read in part,
    /// what the first said of it not said again (#377).
    /// </para>
    /// <para>
    /// A section found moved is named by both offsets, the one that names it and where it was found
    /// (<see cref="SectionNamed"/>).
    /// </para>
    /// </remarks>
    /// <param name="section">The section the chain kept, read where it was named or found moved.</param>
    /// <param name="naming">What named the section: <c>startxref</c>, <c>/Prev</c> or <c>/XRefStm</c>.</param>
    /// <param name="streamFollows">Whether the section is a classic table whose <c>/XRefStm</c> names an offset.</param>
    /// <param name="emptySaid">
    /// Whether the section is a table read again, whose first reading said already that it holds no subsection.
    /// </param>
    private void ReportSectionReadInPart(XRefSectionRecord section, string naming, bool streamFollows, bool emptySaid)
    {
        // A table that holds no subsection is said so whatever else became of it: its trailer keyword followed by no
        // dictionary too, which reads it in part (#322), or no trailer keyword before the dictionary that follows its xref
        // keyword, which does too (#377).
        if (section.NoSubsection && !emptySaid)
        {
            _diagnostics.RecordRepair(
                PdfDiagnosticCodes.XRefSectionEmpty,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{SectionNamed(section, naming)} holds no subsection: {(section.TrailerFault == XRefTrailerFault.Missing ? "a dictionary" : "its trailer keyword")} follows its xref keyword. It was read as indexing nothing."),
                section.Offset);
        }

        string said;

        // Where a newer section refused every number before the chain came to the section, none of its rows stands, and
        // every object the sections read before do not index is the rebuild's; where it refused some, the rows read stand but
        // for those (#208, #210).
        const string EveryNumberRefused =
            "a newer section having refused every number to the older sections' rows, and every object no section read before it indexes is looked for by rebuilding the index";
        var noneStands = section.EveryNumberRefusedBefore;
        var someRefused = section.RowsRefusedBefore;

        // The section is reported once it refused what it lost, and every number may be refused then: by a newer section
        // before the chain came to it, which the arms below tell first, or by the section's own refusal — a stream whose
        // numbering is written with references, which ISO 32000-1 makes direct; more ranges lost than are kept apart, its own
        // or once joined with those refused before; a table whose rest cannot be known. Every object the sections read before
        // do not index is then the rebuild's, not only those whose rows it lost: every other one, beside the rows it kept
        // (#210).
        var everyRefused = _everyNumberRefused;
        const string EveryObject =
            "every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows";
        const string EveryOtherObject =
            ", and every other object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows";

        if (section.Incomplete && section.Kind == XRefSectionKind.Stream)
        {
            // Rows a guard left unread are none the stream kept, whoever refused every number; of those it holds, the clause
            // agrees with their count, and one it refused itself, whose object no older section's row stands for either, is
            // not said to be kept.
            const string Lacking =
                ", and the objects whose rows it lacks are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows";
            const string Numbered =
                "the objects it numbers are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows";
            var keptAndLacking = everyRefused ? EveryOtherObject : Lacking;
            said = section.Fault + (section.RowsLeftToGuard
                ? "; the rows its data may hold were not read, a value they are read with having been cut by one of the reader's limits, and " + (everyRefused ? EveryObject : Numbered)
                : section.RowsHeld switch
                {
                    0 when noneStands => "; every object no section read before it indexes is looked for by rebuilding the index, a newer section having refused every number to the older sections' rows",
                    0 when everyRefused => "; " + EveryObject,
                    0 => "; the objects whose rows it lacks are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows",
                    1 when noneStands => "; the row it holds does not stand, " + EveryNumberRefused,
                    1 when section.RefusedRow is not null => "; the row it holds was refused, and " + (everyRefused ? EveryObject : Numbered),
                    1 when someRefused => "; the row it holds does not stand, a newer section having refused its number" + (everyRefused ? ", and " + EveryObject : Lacking),
                    1 => "; the row it holds was kept" + keptAndLacking,
                    _ when noneStands => "; none of the rows it holds stands, " + EveryNumberRefused,
                    _ => "; the rows it holds were kept" + KeptButFor(section) + keptAndLacking,
                });
        }
        else if (section.Incomplete)
        {
            // Every number is refused where what the table lost cannot be told — the rest of one an /XRefStm names, past which
            // the chain goes on, or more ranges than are kept apart, its own or once joined with those refused before. A table
            // read in part lost rows to a row that is no row, or to the end of the file: the rest of the subsection the fault
            // ended is all the first loses where the next subsection or the trailer follows; where the end of the file cuts the
            // table, after a fault too, the trailer is lost, and with it the sections it would name. One whose rest cannot be
            // known and whose trailer is lost ends the chain where startxref or a /Prev names it, however many ranges it lost:
            // what only that rest, or the sections its trailer would name, index is the rebuild's, which the message says unless
            // a newer section refused every number before the chain came to the table, which it says instead. One whose rows
            // run into a dictionary with no keyword goes on through that dictionary's links, every number refused (#322).
            // A trailer keyword followed by no dictionary loses the trailer, and the older sections it would name, as the end
            // of the file does; a dictionary the rows run into with no keyword is read as the trailer, though rows may have been
            // lost before it. Either is said after whatever row fault came first (#322). A trailer a guard cut is the guard's.
            // A table that holds no subsection has no rows to run into the dictionary: it follows the xref keyword (#377).
            var trailerLost = section.TrailerFault == XRefTrailerFault.NotADictionary && !section.TrailerCutByLimit;
            var keywordLost = section.TrailerFault == XRefTrailerFault.Missing && section.TrailerPosition < _source.Length;
            var trailerSaid = trailerLost
                ? "its trailer keyword is followed by no dictionary"
                : keywordLost
                    ? (section.NoSubsection
                        ? "a dictionary follows its xref keyword with no trailer keyword, and "
                        : "its rows run into a dictionary with no trailer keyword before it, which ") +
                        (section.Trailer is null ? "could not be read as its trailer" : "was read as its trailer")
                    : null;
            var fault = (section.Fault, trailerSaid) switch
            {
                ({ } rowFault, { } trailerFault) => rowFault + ", and " + trailerFault,
                (null, { } trailerFault) => trailerFault,
                _ => section.Fault ?? "the file ends before its trailer",
            };

            // A table that read no row is said to have read none, whatever a newer section refused, and every object, not
            // every other, is the rebuild's where it refused every number (#377). A hybrid table's stream is read after it, and
            // stands for no number it refused (#378).
            var noRow = section.HighestNumber < 0;
            var older = streamFollows ? "the rows of the stream its /XRefStm names or of an older section" : "an older section's rows";
            var everyOther = (noRow ? ", and every object" : ", and every other object") +
                " no section read before it indexes is looked for by rebuilding the index, rather than taken from " + older;
            said = fault + (noneStands
                ? (noRow ? "; it read no row, " : "; none of the rows read stands, ") + EveryNumberRefused
                : (noRow ? "; it read no row" : "; the rows read were kept" + KeptButFor(section)) + (section.SubsectionsUnknown
                    ? (naming == "/XRefStm" || keywordLost
                        ? everyOther
                        : ", and what only the rest of the table, or the sections its trailer would name, index is looked for by rebuilding the index")
                    : (everyRefused
                        ? everyOther
                        : trailerLost
                            ? (section.Fault is null
                                ? ", and what only the sections its trailer would name index is looked for by rebuilding the index"
                                : ", and what only the rest of that subsection, or the sections its trailer would name, index is looked for by rebuilding the index")
                            : ", and the objects the rest of that subsection numbers are looked for by rebuilding the index where no section read before it indexes them, rather than taken from " + older)));
        }
        else if (section.RefusedRow is { } refused)
        {
            // A guard that stopped the section past the row stopped the rows after it too, which its own report says. Beside
            // the rows a newer section refused, those the section refused itself after the one named — another row refused,
            // a row for a number it gives again — are not said to be kept either. A hybrid table's stream, read after it, stands
            // for the number no more than an older section does (#378).
            var olderRow = streamFollows ? "a row of the stream its /XRefStm names or of an older section" : "an older section's row";
            said = refused + (noneStands
                ? (section.CutByLimit
                    ? "; none of the rows read, as far as one of the reader's limits let the section be read, stands, "
                    : "; none of the rows read stands, ") + EveryNumberRefused
                : (someRefused ? "; that row was refused" : "; that row alone was refused") +
                    (section.CutByLimit
                        ? ", the rows after it read as far as one of the reader's limits let the section be read"
                        : ", the rows after it read") +
                    (someRefused
                        ? ", and the other rows read kept" + KeptButFor(section) + "; its object is looked for by rebuilding the index where no row read before it indexes it, rather than taken from " + olderRow
                        : ", and its object is looked for by rebuilding the index where no row read before it indexes it, rather than taken from " + olderRow));
        }
        else
        {
            return;
        }

        _indexIncomplete = true;
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefSectionUnreadable,
            string.Create(CultureInfo.InvariantCulture, $"{SectionNamed(section, naming)} was read only in part: {said}."),
            section.Offset);
    }

    /// <summary>
    /// Gives the words that follow "were kept" in a report on <paramref name="section"/>, a section read in part or that
    /// cannot be read, for the rows read that do not stand: those the section refused itself
    /// (<see cref="XRefSectionRecord.RefusedRow"/>), not named beside the fault the message names, and those whose numbers a
    /// newer section refused (<see cref="XRefSectionRecord.RowsRefusedBefore"/>); nothing where every row read stands (#210).
    /// </summary>
    /// <param name="section">The record of the section, its rows read.</param>
    private static string KeptButFor(XRefSectionRecord section) => (section.RefusedRow is not null, section.RowsRefusedBefore) switch
    {
        (true, true) => " but for those it refused and those whose numbers a newer section refused",
        (true, false) => " but for those it refused",
        (false, true) => " but for those whose numbers a newer section refused",
        _ => string.Empty,
    };

    /// <summary>
    /// Reports the rows of a reserved type a cross-reference stream the chain kept gives, once for the section, the first of
    /// them in the message and the others counted (#221): each was read as ISO 32000-1 reads it, a reference to the null
    /// object, its object indexed as a free one's is, so that no older section's row stands for it
    /// (<see cref="ReadXRefStreamRows"/>), but for one whose number was refused before it was read, which stands for nothing,
    /// its object looked for by rebuilding the index (<see cref="XRefSectionRecord.ReservedRowsRefused"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Reported after what <see cref="ReportSectionReadInPart"/> says of the section, whatever became of it once its rows were
    /// read: read whole or in part, found moved, or stopped by a guard, which leaves the rows read before it the file's. A
    /// section whose rows were never read gives none, and the section <c>startxref</c> names, when it cannot be read, leads to
    /// a rebuild of the whole index, which none of its rows is in. A section found moved is named by both offsets
    /// (<see cref="SectionNamed"/>).
    /// </para>
    /// <para>
    /// A row whose number a newer section refused — a row refused alone, a range a stream whose rows were lost declares, every
    /// number —, or a row of the stream's own for the same number refused, is not read as the null object: it stands for
    /// nothing, as every row whose number was refused does, and the message says so rather than that it was read so: of the
    /// row, of all the rows it counts, or, where only some of them are such, of those whose numbers were refused, which it
    /// neither names nor counts (#208, #210, #221). A row a newer section's row for the same number supersedes
    /// is read so, and stands for nothing older, as every superseded row does.
    /// </para>
    /// </remarks>
    /// <param name="section">The section the chain kept, read where it was named or found moved.</param>
    /// <param name="naming">What named the section: <c>startxref</c>, <c>/Prev</c> or <c>/XRefStm</c>.</param>
    private void ReportReservedRows(XRefSectionRecord section, string naming)
    {
        if (section.ReservedRow is not { } first)
        {
            return;
        }

        var many = section.ReservedRows > 1;
        var refused = section.ReservedRowsRefused;
        var said = (many, refused) switch
        {
            (false, 0) => ": the row was read so, and no older section's row stands for its object",
            (false, _) => ", but its number was refused before the row was read: it stands for nothing, and its object is looked for by rebuilding the index",
            (true, 0) => ": the rows were read so, and no older section's row stands for their objects",
            _ when refused == section.ReservedRows => ", but their numbers were refused before the rows were read: they stand for nothing, and their objects are looked for by rebuilding the index",
            _ => ": the rows were read so but for those whose numbers were refused before they were read, which stand for nothing and whose objects are looked for by rebuilding the index; no older section's row stands for the objects of the others",
        };

        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefEntryReserved,
            string.Create(
                CultureInfo.InvariantCulture,
                $"{SectionNamed(section, naming)} gives {CountText.Of(section.ReservedRows, "row", "rows")} a reserved type: {first}{(many ? ", the first of them" : string.Empty)}. ISO 32000-1 defines types 0, 1 and 2, and reads any other as a reference to the null object (7.5.8.3){said}."),
            section.Offset);
    }

    /// <summary>
    /// Refuses to the rows of every section the chain reads from here on the object numbers whose rows
    /// <paramref name="section"/>, kept though read only in part, or a classic table an <c>/XRefStm</c> names that cannot be
    /// read, lost (#156, #210): every number a cross-reference stream declares — those it holds rows for are indexed already,
    /// and no later row stands for them anyway —, or the rest of each subsection a classic table's faults ended
    /// (<see cref="_rowsLost"/>), every number where they were more ranges than <see cref="MaxRefusedRanges"/>, or where what
    /// the table holds past where its reading stopped cannot be known (<see cref="XRefSectionRecord.SubsectionsUnknown"/>).
    /// </summary>
    /// <remarks>
    /// A table <c>startxref</c> or a <c>/Prev</c> names whose rest cannot be known, its trailer lost or unread, ends the chain:
    /// no older section's row is read after it, whatever it refuses. One whose rows run into a dictionary with no keyword,
    /// read as its trailer, goes on through that dictionary's links, every older row refused (#322).
    /// </remarks>
    private void RefuseRowsLost(XRefSectionRecord section)
    {
        if (section.Kind == XRefSectionKind.Stream)
        {
            // A stream's rows are read from its dictionary on, which is its trailer.
            RefuseDeclared(section.Trailer!);
        }
        else if (_rowsLostPast || section.SubsectionsUnknown)
        {
            RefuseEveryNumber();
        }
        else if (_rowsLost is { } lost)
        {
            RefuseRanges(CollectionsMarshal.AsSpan(lost));
        }
    }

    /// <summary>
    /// Notes that the classic table being read lost the rows of object numbers <paramref name="first"/> up to
    /// <paramref name="end"/>, which is not among them (<see cref="_rowsLost"/>).
    /// </summary>
    private void LoseRows(long first, long end)
    {
        // Past the bound, the list holds as many ranges as it may, and every number will be refused.
        var lost = _rowsLost ??= [];

        // A range that meets the last one lost — from within it, just past it or just below it, as the subsections a table
        // writes in the order of their numbers, or in the reverse order, lose them — joins it before the bound counts it, as
        // the refused ranges are counted once those that meet are joined (RefuseRanges). One apart from the last is kept
        // apart, though it may meet one lost before: the list is not searched, each range lost costing one comparison.
        if (lost.Count > 0 && first <= lost[^1].End && end >= lost[^1].First)
        {
            lost[^1] = (Math.Min(lost[^1].First, first), Math.Max(lost[^1].End, end));
        }
        else if (lost.Count < MaxRefusedRanges)
        {
            lost.Add((first, end));
        }
        else
        {
            _rowsLostPast = true;
        }
    }

    /// <summary>
    /// Reports the section <c>startxref</c> names that the chain could not read, the whole index to be rebuilt for it: one
    /// that is there and cannot be read, as <see cref="PdfDiagnosticCodes.XRefSectionUnreadable"/>, and an offset that holds
    /// no section, as <see cref="PdfDiagnosticCodes.XRefSectionMissing"/> (#323). A section a guard cut is the guard's, whose
    /// report names it (<see cref="XRefSectionRecord.CutByLimit"/>). Where a guard was met but its cut lost no section — a
    /// value of another type written whole before it, a token no header starts —, what lies at the offset is the file's, and
    /// is reported as a whole read reports it, beside the guard (#435).
    /// </summary>
    /// <remarks>
    /// The section is not looked for near the offset, as one a <c>/Prev</c> names is: the rebuild that follows finds every
    /// section the file holds. What became of it is the validator's to judge (<see cref="FileStructure.Sections"/>).
    /// </remarks>
    /// <param name="section">The record of the section <c>startxref</c> names.</param>
    private void ReportFirstSectionLost(XRefSectionRecord section)
    {
        if (section.CutByLimit)
        {
            return;
        }

        if (section.State == XRefSectionState.Malformed)
        {
            _diagnostics.RecordWarning(
                PdfDiagnosticCodes.XRefSectionUnreadable,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{SectionNamed(section, "startxref")} is there but cannot be read: {UnreadableFault(section)}. The whole index is rebuilt by scanning the file."),
                section.Offset);
            return;
        }

        var inFile = IsInFile(section.Offset);
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefSectionMissing,
            inFile
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"The cross-reference section startxref names at offset {section.Offset} is not there; the whole index is rebuilt by scanning the file.")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"The cross-reference section startxref names at offset {DescribeOffset(section.WrittenOffset)} lies outside the file, which is {CountText.Bytes(_source.Length)} long; the whole index is rebuilt by scanning the file."),
            inFile ? section.Offset : section.NamedFrom);
    }

    /// <summary>
    /// Gives what keeps <paramref name="section"/>, which the chain names and could not read, from being read, in words: its
    /// own fault, or, a classic table the end of the file cuts before its first row, the trailer it lacks.
    /// </summary>
    /// <remarks>
    /// A table's own faults are described where they are met. One that read no row and lacks its trailer has none of its
    /// own: the trailer's fault is its record's (<see cref="XRefSectionRecord.TrailerFault"/>), which the validator reports
    /// once (#325). A table whose rows run into a dictionary is read, the dictionary taken for its trailer (#322).
    /// </remarks>
    private static string UnreadableFault(XRefSectionRecord section) => section.Fault ?? "the file ends before its trailer";

    /// <summary>
    /// Reports a section of the chain that could not be found, and marks the index incomplete: at the offset it was
    /// named at, or, when that lies outside the file, at <paramref name="namedFrom"/>, the section whose trailer named
    /// it.
    /// </summary>
    private void ReportMissingSection(string naming, long offset, long namedFrom)
    {
        _indexIncomplete = true;
        var absolute = PositionOf(offset);
        _diagnostics.RecordWarning(
            PdfDiagnosticCodes.XRefSectionMissing,
            IsInFile(absolute)
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"The cross-reference section {naming} names at offset {absolute} is not there, nor near it; the objects only it indexes are looked for by rebuilding the index.")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"The cross-reference section {naming} names at offset {DescribeOffset(offset)} lies outside the file, which is {CountText.Bytes(_source.Length)} long; the objects only it indexes are looked for by rebuilding the index."),
            IsInFile(absolute) ? absolute : namedFrom);
    }

    /// <summary>
    /// Indexes what a row of <paramref name="section"/> says of object <paramref name="number"/>, unless a newer section
    /// said it already or refused its row, a newer cross-reference stream whose rows were lost declares it
    /// (<see cref="RefusedToOlderRows"/>), the section refused a row of its own for the number before, or the index has no
    /// room left for a number it lacks. A row a newer section refused so is noted on the section, whose report says it does
    /// not stand (<see cref="XRefSectionRecord.RowsRefusedBefore"/>); one whose number the section refused itself, which
    /// gives it twice — the reading that refused it the section's own (<see cref="XRefSectionRecord.Ordinal"/>) —, is not,
    /// its report saying the section refused rows of its own.
    /// </summary>
    /// <returns>False where the row does not stand, its number refused before it was read; true otherwise.</returns>
    private bool AddFromChain(int number, XRefEntry entry, XRefSectionRecord section)
    {
        if (_refusedNumbers is not null && _refusedNumbers.TryGetValue(number, out var refuser))
        {
            section.RowsRefusedBefore |= refuser != section.Ordinal;
            NoteRowNotTaken(number, entry);
            return false;
        }

        if (RefusedToOlderRows(number))
        {
            section.RowsRefusedBefore = true;
            NoteRowNotTaken(number, entry);
            return false;
        }

        // While the index has room, a number it holds is simply not taken again: one lookup a row.
        if (IndexHasRoom)
        {
            if (!_xref.TryAdd(number, entry))
            {
                NoteRowNotTaken(number, entry);
            }
        }
        else if (!_xref.TryGet(number, out _))
        {
            ReachIndexBound(section.Offset);
            section.CutByLimit = true;
        }
        else
        {
            NoteRowNotTaken(number, entry);
        }

        return true;
    }

    /// <summary>
    /// Notes where a row the chain did not take places object <paramref name="number"/>, when it places one in the file
    /// directly, elsewhere than the entry the index holds for the number (<see cref="_rowsNotTaken"/>, #287): a row read
    /// again, whose entry the index took from the same row, gives no new place, nor does a section read again where it
    /// starts (<see cref="_rowsNotedAt"/>). Past
    /// <see cref="PdfReaderLimits.MaxIndexEntries"/> rows noted, none is, and the guard is reported once, where the first
    /// left out places its object.
    /// </summary>
    private void NoteRowNotTaken(int number, XRefEntry entry)
    {
        if (entry.Kind != XRefEntryKind.Regular || _rowsNotedAgain)
        {
            return;
        }

        var at = PositionOf(entry.Offset);

        if (!IsInFile(at) || (_xref.TryGet(number, out var held) && held.Kind == XRefEntryKind.Regular && PositionOf(held) == at))
        {
            return;
        }

        if (_rowsNotTakenCount >= _guard.Bound(PdfLimit.IndexEntries))
        {
            if (!_rowsNotTakenFull)
            {
                // Reported once by its own flag, through the guard directly: kept among the places a guard was reported at,
                // it would hide the index's own report where the first row left out places its object at the section's
                // offset — a cross-reference stream's row of itself — and the index fills there (#437).
                _rowsNotTakenFull = true;
                _guardsReached++;
                _guard.Reach(
                    PdfLimit.IndexEntries,
                    _diagnostics,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The cross-reference sections hold more than {CountText.Of(_guard.Bound(PdfLimit.IndexEntries), "row", "rows")} the index does not take; where those past them place objects is not kept, and an endstream they alone would prove the stream's own is not."),
                    at);
            }

            return;
        }

        _rowsNotTakenCount++;
        (_rowsNotTakenHeld ??= []).Add(at);
    }

    /// <summary>
    /// Gives back the rows not taken noted since <see cref="_rowsNotTakenHeld"/> held <paramref name="mark"/> places: what a
    /// reading read again, or a place dropped, noted.
    /// </summary>
    private void GiveBackRowsNotTaken(int mark)
    {
        if (_rowsNotTakenHeld is { } held && held.Count > mark)
        {
            _rowsNotTakenCount -= held.Count - mark;
            held.RemoveRange(mark, held.Count - mark);
        }
    }

    /// <summary>
    /// Refuses a row of <paramref name="section"/> for object <paramref name="number"/>: the object is left for a rebuild to
    /// find, and no older section's row stands for it. A row for a number a newer section gave already describes an older
    /// revision, and refusing it changes nothing.
    /// </summary>
    private void Refuse(int number, XRefSectionRecord section)
    {
        _indexIncomplete = true;

        if (_xref.TryGet(number, out _) || _refusedNumbers?.ContainsKey(number) == true)
        {
            return;
        }

        if (IndexHasRoom)
        {
            (_refusedNumbers ??= new(SeededComparer.Instance)).Add(number, section.Ordinal);
            _refusedOrder?.Add(number);
        }
        else
        {
            ReachIndexBound(section.Offset);
            section.CutByLimit = true;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the index has room for one more object number, the numbers the chain refused counted
    /// with it: no number is in both. A row or a header for a number the index holds already takes no room.
    /// </summary>
    private bool IndexHasRoom => IndexRoomLeft > 0;

    /// <summary>Gets how many object numbers more the index has room for, the numbers the chain refused counted with it.</summary>
    private int IndexRoomLeft => _guard.Bound(PdfLimit.IndexEntries) - _xref.Count - (_refusedNumbers?.Count ?? 0);

    /// <summary>
    /// Gets how many rows a classic table's <paramref name="rows"/> hold at most, as the index sizes itself: a line each,
    /// each line of <see cref="ShortRowLength"/> bytes at least. Lines are counted by their ends, a line feed or a carriage
    /// return alone ending one as both together do; a subsection's header is a line too, and is counted as a row.
    /// </summary>
    private static int RowsHeld(ReadOnlySpan<byte> rows) =>
        Math.Min(Math.Max(rows.Count((byte)'\n'), rows.Count((byte)'\r')), rows.Length / ShortRowLength);

    /// <summary>
    /// Makes room in the index for the <paramref name="rows"/> a section is about to give, so that the index is sized once
    /// rather than grown by doubling, and for no more numbers than <see cref="PdfReaderLimits.MaxIndexEntries"/> lets it
    /// take from here on, nor than the newest section's <c>/Size</c> numbers, written direct, once it is read: one more than the document's
    /// highest object number (ISO 32000-1, 7.5.5), which an older section's rows, superseded, add nothing to. A size the
    /// sections read so far number past is stale: one past the highest number read stands for it, until an older section
    /// numbers past the newer ones too, and from then on it bounds nothing. The caller bounds the rows by those the section
    /// holds: a count the file declares is a claim.
    /// </summary>
    /// <remarks>
    /// A chain of many like sections makes room section after section, the index doubling at least each time it must grow.
    /// Once a doubling would bring it within a doubling of what the <c>/Size</c> numbers, room is made for that at once:
    /// the last step lands on the size, rather than past it, and makes room for no more than four times what the index
    /// held, which the rows read paid for.
    /// </remarks>
    private void ReserveIndex(long rows)
    {
        var most = _guard.Bound(PdfLimit.IndexEntries);
        var room = (int)Math.Min(rows, int.MaxValue);

        // The /Size as written, which ISO 32000-1 makes direct (Table 15, 7.5.8.2), an integral real read as the integer it
        // is: a reference is not read through to make room by, as the newest cross-reference stream's beside an /Index, which
        // numbers no row, would be while the chain is.
        // A size the sections read so far number past is stale, as when an update did not raise it, and one past the highest
        // number read stands for it while the older sections number below the newer ones, as they do in such a chain. Once
        // one has numbered past them, the size bounds nothing: capped at one past the highest number read, the room would
        // grow by one entry at each older section numbering one further, and the index be copied whole each time (#155).
        // A hybrid file's newest table is merged before its /XRefStm stream is read, so that the stream's room is bounded by
        // the table's size, or one past the table's highest number where that size is stale, and its rows grow by doubling
        // past it.
        if (_xref.Trailer.GetRaw(PdfName.Size) is { } written and not PdfReference && written.AsInteger() is { } size
            && (size > _highestRead || !_olderNumberedPast))
        {
            // Worked out as a long, the bound lies between zero and the guard, so that narrowing it wraps nothing: a size
            // below zero, stale like any the sections number past, gives way to one past the highest number read. A bound
            // the index holds as many entries as already asks for no room.
            most = (int)Math.Min(most, Math.Max(size, _highestRead + 1L));

            if ((long)_xref.Count + room > _xref.Capacity && 4L * _xref.Capacity >= most)
            {
                room = most - _xref.Count;
            }
        }

        _xref.Reserve(room, most);
    }

    /// <summary>
    /// Reports that the index had no room for a number it lacks, met at <paramref name="position"/>: the first time, under
    /// <see cref="PdfReaderLimits.MaxIndexEntries"/>. The index stays full from then on, and is reported once whatever is
    /// met afterward.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">
    /// The guard is reached for the first time, and the document was opened to throw on one.
    /// </exception>
    private void ReachIndexBound(long position)
    {
        _indexFull = true;
        _chainFilledIndex |= !_repaired;

        if (_indexFullAt >= 0)
        {
            return;
        }

        _indexFullAt = position;

        // The file's structure is what the document opened with: where a rebuild run since filled the index is the reader's.
        if (!_opened)
        {
            _structure.IndexFullAt = position;
        }

        ReachLimit(PdfLimit.IndexEntries, IndexFullMessage(), position);
    }

    /// <summary>Says that the index reached <see cref="PdfReaderLimits.MaxIndexEntries"/>.</summary>
    private string IndexFullMessage()
    {
        var bound = _guard.Bound(PdfLimit.IndexEntries);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"The index reached {CountText.Of(bound, "entry", "entries")}; the objects past them were not indexed.");
    }
}
