using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// Groups the cross-reference sections the reader recorded at opening into revisions, and finds where each ends
/// (<see cref="PdfDocument.GetRevisions"/>, M04).
/// </summary>
/// <remarks>
/// <para>
/// The sections are those the chain read (<see cref="FileStructure.Sections"/>), newest first: each section
/// <c>startxref</c> or a <c>/Prev</c> names starts a revision, but for one written past the newer section whose
/// <c>/Prev</c> names it — a save appends, so only the save that wrote that newer section can have written it: a linearized
/// file's main section, which its first-page section names —, which belongs to the newer one's revision. A hybrid file's
/// stream is part of the table whose <c>/XRefStm</c> names it; one several tables name, a writer copying the
/// <c>/XRefStm</c> into the next trailer, is the oldest one's, which wrote it. One an older section's <c>/Prev</c> reads
/// again (#330) is that older revision's own section, and none of the table that names it.
/// </para>
/// <para>
/// A revision ends past the <c>%%EOF</c> that follows its last-written section — the one that lies farthest in the file —,
/// found by reading from that section's end: past a table's trailer dictionary, read again with the lexer so that what its
/// strings hold is never taken for a marker; past a stream's data, as the chain read it. Between the two, only white space,
/// comments, the <c>endstream</c>, <c>endobj</c> and <c>startxref</c> keywords and integers may stand — any amount of white
/// space and comments, which ISO 32000 allows wherever white space is, read a window of <see cref="TailWindow"/> bytes at a
/// time —: anything else, or nothing found, leaves the end unknown, reported. Nothing is searched for by keyword elsewhere
/// in the file: node-signpdf's <c>/Reason</c> holds <c>trailer</c>.
/// </para>
/// <para>
/// Each read is a window the chain's records place; the number of revisions is bounded as the sections are, by
/// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, and so is a history reconstructed from a rebuilt index's trailers,
/// whose cut the guard reports.
/// </para>
/// </remarks>
internal static class RevisionHistoryReader
{
    /// <summary>
    /// The window a section's tail is read in, a window at a time until the <c>%%EOF</c> that ends its revision. A writer
    /// puts a few dozen bytes there — <c>endstream</c>, <c>endobj</c>, <c>startxref</c>, an offset, line ends —, but white
    /// space and comments may run on past any window: the read goes on past them, a token a window's edge cuts read again
    /// from its start in the next.
    /// </summary>
    /// <remarks>
    /// What the tails read in all is bounded by the file's length, not by a window: a revision's tail lies between its last
    /// section and its marker, before the next revision's first byte, so a valid file's tails are disjoint and read the file
    /// once at most. Only a file whose chain names sections inside another's tail reads more, and its last tails are left
    /// with no end (invariant 12: no valid file reaches the bound).
    /// </remarks>
    internal const int TailWindow = 1024;

    /// <summary>The first window a table's trailer is read again in, doubled while the dictionary runs past it.</summary>
    private const int TrailerWindow = 4096;

    /// <summary>The white space and comments allowed between a <c>trailer</c> keyword and its dictionary, past the trailer's bound.</summary>
    private const int TrailerLead = 64;

    /// <summary>
    /// How far a row may place an object from where its header starts and still name it, past it or before the gap's start:
    /// a writer's row a byte or two off, into the marker before it or past the header's first digits, as the reader finds an
    /// object near its entry. Two objects' headers lie farther apart: the shortest object, <c>9 0 obj()endobj</c>, takes 15
    /// bytes. A row farther past the header, which the reader still relocates, leaves the gap reported.
    /// </summary>
    private const int NearRow = 8;

    /// <summary>The most tokens read in a tail: the keywords and the offset a writer puts there, with room to spare.</summary>
    private const int TailTokens = 16;

    private static readonly byte[] EofMarker = "%%EOF"u8.ToArray();
    private static readonly byte[] TrailerKeyword = "trailer"u8.ToArray();
    private static readonly byte[] StartXRefKeyword = "startxref"u8.ToArray();
    private static readonly byte[] EndStreamKeyword = "endstream"u8.ToArray();
    private static readonly byte[] EndObjKeyword = "endobj"u8.ToArray();
    private static readonly byte[] XRefKeyword = "xref"u8.ToArray();
    private static readonly byte[] ObjKeyword = "obj"u8.ToArray();

    /// <summary>Reads the history of the document <paramref name="reader"/> reads, its token checked before each revision, its progress counted a section a unit.</summary>
    /// <param name="document">The document, which each revision opens a view of.</param>
    /// <param name="reader">The reader, under the operation's monitor.</param>
    /// <param name="reports">Where the history's reports are collected, recorded by the caller once the call completes.</param>
    public static PdfRevisionHistory Read(PdfDocument document, PdfFileReader reader, List<PdfDiagnostic> reports)
    {
        var structure = reader.Structure;
        var groups = structure.ChainRead ? GroupChain(reader, out var reliable) : GroupScanned(reader, reports, out reliable);
        ref var monitor = ref reader.Monitor;
        monitor.Start(PdfProgressStage.Enumerating, -1);
        var sections = 0L;
        var revisions = new PdfRevision[groups.Count];
        var tailBudget = reader.Source.Length;

        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            monitor.Advance(sections);
            sections += group.Sections.Count;
            var end = FindEnd(reader, group.Last, ref tailBudget, out var startXRef, out var markerEnd, out var searchedFrom);

            if (end is null && searchedFrom >= 0)
            {
                reports.Add(new PdfDiagnostic(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCode.RevisionEndNotFound,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Revision {index} has no end: no %%EOF marker follows its last cross-reference section, read from offset {searchedFrom}."),
                    searchedFrom));
            }

            revisions[index] = new PdfRevision(
                document, index, end, markerEnd, startXRef, group.Sections.AsReadOnly(), group.Trailer, group.NewestOffset(reader));
        }

        monitor.End(sections);

        if (structure.ChainRead)
        {
            ReportUnattributed(reader, revisions, reliable, reports);
        }

        var trailing = 0L;

        if (revisions.Length > 0 && revisions[^1].End is { } last && last < reader.Source.Length)
        {
            trailing = reader.Source.Length - last;
            reports.Add(new PdfDiagnostic(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCode.RevisionTrailingBytes,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{CountText.Bytes(trailing)} past the end of the newest revision belong to none."),
                last));
        }

        return new PdfRevisionHistory(Array.AsReadOnly(revisions), reliable, trailing);
    }

    /// <summary>
    /// Reports the bytes between a revision's end and the first byte the next one wrote that are neither white space nor
    /// comments: an update the chain skips — a later save whose <c>/Prev</c> names an older section than the one before it —,
    /// which belongs to no revision. Each gap is read once, up to its first such byte, the gaps together at most the file's
    /// length: a valid file's are disjoint (invariant 12: none reaches the bound). A gap that starts
    /// where a section of the history does is no skipped update: Word writes the cross-reference stream a later revision's
    /// <c>/XRefStm</c> names before the next revision's own objects; nor is one whose first byte a row of the history names.
    /// Each section is read twice at most: once for the first byte its revision wrote, where its revision's bytes hold it, and
    /// once more for every gap together, under the newest revision that names it.
    /// </summary>
    private static void ReportUnattributed(PdfFileReader reader, PdfRevision[] revisions, bool reliable, List<PdfDiagnostic> reports)
    {
        var ends = new long[revisions.Length];
        var markers = new long[revisions.Length];
        var sections = new IReadOnlyList<PdfXRefSection>[revisions.Length];
        var starts = new HashSet<long>(SeededComparer.Instance);

        for (var i = 0; i < revisions.Length; i++)
        {
            ends[i] = revisions[i].End ?? -1;
            markers[i] = revisions[i].MarkerEnd ?? -1;
            sections[i] = revisions[i].Sections;

            foreach (var section in revisions[i].Sections)
            {
                starts.Add(section.Offset);

                if (section.StreamOffset is { } stream)
                {
                    starts.Add(stream);
                }
            }
        }

        var definitions = new RevisionDefinitions(reader, new RevisionBoundaries(ends, reliable, markers, sections));
        List<(long Place, long Start, int Revision)>? candidates = null;
        List<long>? firsts = null;

        // Each revision's own sections give the first byte it wrote; the gap before it is read up to its first written byte.
        // The gaps together are read up to the file's length: a valid file's are disjoint, and only revisions whose ends run
        // out of file order, a /Prev naming a section past the newer one, make them overlap.
        var gapBudget = reader.Source.Length;

        for (var i = 1; i < revisions.Length; i++)
        {
            if (revisions[i - 1].End is not { } end ||
                definitions.FirstPlacedFrom(i, end, revisions[i].End ?? reader.Source.Length) is not (> 0 and var first) || first <= end)
            {
                continue;
            }

            var written = FirstWritten(reader.Source, end, first, ref gapBudget);

            if (written < first && !starts.Contains(written))
            {
                // A row may name any byte of the white space before the header, the previous revision's after its marker included.
                (candidates ??= []).Add((written, revisions[i - 1].MarkerEnd ?? end, i));
                (firsts ??= []).Add(first);
            }
        }

        if (candidates is null)
        {
            return;
        }

        // Every section from the oldest revision a candidate may be named by is read once more, for all of them together: a
        // row of that revision or a later one in the gap up to a candidate, or a few bytes off it, names what starts there —
        // PDFMaker writes, before an update's own objects, an object stream only the cross-reference stream a later revision's
        // /XRefStm names indexes, and a writer's row may name the white space before a header, or be a byte or two off.
        var named = definitions.NamedNear(candidates, NearRow);

        for (var c = 0; c < candidates.Count; c++)
        {
            if (named[c])
            {
                continue;
            }

            var (place, _, revision) = candidates[c];
            reports.Add(new PdfDiagnostic(
                PdfDiagnosticSeverity.Warning,
                PdfDiagnosticCode.RevisionUnattributedBytes,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{CountText.Bytes(firsts![c] - place)} between the end of revision {revision - 1} and the first byte revision {revision} wrote belong to no revision: no section of the history indexes the first of them, as for an update the cross-reference chain skips."),
                place));
        }
    }

    /// <summary>
    /// Gives the first byte from <paramref name="from"/> that is neither white space nor in a comment, read a window at a time
    /// up to <paramref name="limit"/>; <paramref name="limit"/> where there is none, or where <paramref name="budget"/> — what
    /// the gaps may still read, less what this one read — is spent first, so that nothing is reported.
    /// </summary>
    internal static long FirstWritten(PdfFileSource source, long from, long limit, ref long budget)
    {
        var bound = from + Math.Min(Math.Max(budget, 0), limit - from);
        var found = Scan(source, from, bound);
        budget -= Math.Min(found, bound) - from;
        return found < bound ? found : limit;
    }

    /// <summary>Gives the first byte from <paramref name="from"/> up to <paramref name="limit"/> that is neither white space nor in a comment; <paramref name="limit"/> where there is none.</summary>
    private static long Scan(PdfFileSource source, long from, long limit)
    {
        var position = from;
        var inComment = false;

        while (position < limit)
        {
            using var window = source.GetWindow(position, (int)Math.Min(TailWindow, limit - position));
            var span = window.Memory.Span;

            if (span.Length == 0)
            {
                break;
            }

            for (var at = 0; at < span.Length; at++)
            {
                var current = span[at];

                if (inComment)
                {
                    inComment = current is not ((byte)'\r' or (byte)'\n');
                }
                else if (current == (byte)'%')
                {
                    inComment = true;
                }
                else if (!PdfCharacters.IsWhitespace(current))
                {
                    return position + at;
                }
            }

            position += span.Length;
        }

        return limit;
    }

    /// <summary>
    /// Groups the sections the chain read into revisions, oldest first, and tells whether the chain was read whole: no loop, no
    /// section missing, nothing past <see cref="PdfReaderLimits.MaxXRefSectionCount"/>.
    /// </summary>
    private static List<Group> GroupChain(PdfFileReader reader, out bool reliable)
    {
        var structure = reader.Structure;
        var newestFirst = new List<Group>();
        var owners = new Dictionary<XRefSectionRecord, Group>(ReferenceEqualityComparer.Instance);
        // Any guard that ended the chain — the section count, a trailer or a table it cut, the index it filled — hides the older
        // revisions, as a loop does.
        reliable = structure.LoopOffset < 0 && structure.ChainCutAt < 0 && !reader.ChainStoppedByGuard;
        Group? current = null;
        XRefSectionRecord? newer = null;

        foreach (var record in structure.Sections)
        {
            if (record.NamedBy == "/XRefStm")
            {
                if (current is null)
                {
                    continue;
                }

                if (record.State == XRefSectionState.NamedAgain)
                {
                    // A stream several tables name is the oldest one's, which wrote it: the naming again moves it there.
                    if (record.ReadAs is { IsHybridStream: true } stream && owners.TryGetValue(stream, out var owner) && owner != current)
                    {
                        owner.Streams.Remove(stream);
                        current.Streams.Add(stream);
                        owners[stream] = current;
                    }

                    if (record.ReadAs is { IsHybridStream: true } named)
                    {
                        current.NameStream(named);
                    }
                    else
                    {
                        current.NameUnreadStream();
                    }

                    continue;
                }

                // An older section's /Prev that reads the stream again makes it that revision's own section (#330); a lost
                // one, or a table read in the stream's place, leaves the table a hybrid one whose stream was not read.
                if (record.IsHybridStream && record.State is XRefSectionState.Read or XRefSectionState.Relocated)
                {
                    if (!record.ReadAgain)
                    {
                        current.Streams.Add(record);
                        owners[record] = current;
                    }

                    current.NameStream(record);
                }
                else
                {
                    current.NameUnreadStream();
                }

                continue;
            }

            var found = record.State is XRefSectionState.Read or XRefSectionState.Relocated ||
                (record.State == XRefSectionState.Malformed && record.Kind != XRefSectionKind.Unknown && record.Trailer is not null);
            // A section read without its trailer lost its /Prev, and with it whatever older revisions it named.
            reliable &= found && record.Trailer is not null;

            // A section written past the newer one whose /Prev names it was written by the same save.
            if (current is not null && found && newer is not null && record.Offset > newer.Offset)
            {
                current.Add(record, found);
            }
            else
            {
                current = new Group();
                current.Add(record, found);
                newestFirst.Add(current);
            }

            newer = found ? record : null;
        }

        newestFirst.Reverse();
        return newestFirst;
    }

    /// <summary>
    /// Reconstructs the revisions of a document whose index was rebuilt at opening from the trailers the rebuild's scan
    /// found — each <c>trailer</c> keyword and cross-reference stream a revision of its own, in the order of the file —, the
    /// newest <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them: the history is no file's own, and not reliable. Past
    /// that bound, the guard reports <see cref="PdfDiagnosticCode.LimitXRefSectionCount"/> at the newest trailer or stream
    /// it leaves out, whose revision and the older ones the history lacks. Each stream is read where the scan found it, as the
    /// chain reads one, for where its data ends: the revision's end is searched from there, as from a table's trailer.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="reports">Where the guard's report is collected.</param>
    /// <param name="reliable">False: a reconstructed history is never reliable.</param>
    /// <exception cref="PdfLimitExceededException">The bound was reached and the document opened to throw on one.</exception>
    private static List<Group> GroupScanned(PdfFileReader reader, List<PdfDiagnostic> reports, out bool reliable)
    {
        reliable = false;
        var keywords = reader.ScannedTrailerKeywords;
        var streams = reader.ScannedCrossReferenceStreams;

        // Taken from the end of the file, so that no more than the bound's groups are ever built, whatever the scan met.
        var bound = reader.Guard.Bound(PdfLimit.XRefSectionCount);
        var newestFirst = new List<Group>((int)Math.Min(bound, (long)keywords.Count + streams.Count));
        var (k, s) = (keywords.Count - 1, streams.Count - 1);

        while ((k >= 0 || s >= 0) && newestFirst.Count < bound)
        {
            var group = new Group();

            if (NewerIsKeyword(keywords, k, streams, s))
            {
                var dictionary = keywords[k--];
                group.AddScanned(new XRefSectionRecord("scan", dictionary - TrailerKeyword.Length, -1)
                {
                    State = XRefSectionState.Read,
                    Kind = XRefSectionKind.Table,
                    TrailerPosition = dictionary - TrailerKeyword.Length,
                });
            }
            else
            {
                // A stream the scan found is read where it lies, as the chain reads one, for where its data ends (#812).
                var at = streams[s--];
                group.AddScanned(new XRefSectionRecord("scan", at, -1)
                {
                    State = XRefSectionState.Read,
                    Kind = XRefSectionKind.Stream,
                    DataEnd = RevisionDefinitions.StreamAt(reader, at) is { Data.Position: >= 0 and var data } stream ? data + stream.Data.Length : -1,
                });
            }

            newestFirst.Add(group);
        }

        // The bound left older trailers or streams out, the revisions of a file saved incrementally more often than it allows,
        // whose chain could not be followed: a guard (invariant 12), reported at the newest it leaves out.
        // The report is the history's, made once by the call that completes: the exception the document asked for is thrown
        // here, before anything is read.
        if (k >= 0 || s >= 0)
        {
            var message = reader.Guard.Describe(
                PdfLimit.XRefSectionCount,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The rebuild's scan found more than {CountText.Of(bound, "trailer or cross-reference stream", "trailers and cross-reference streams")}; the revision history holds the newest, and the older revisions were left out."));
            var left = NewerIsKeyword(keywords, k, streams, s) ? keywords[k] - TrailerKeyword.Length : streams[s];
            reader.Guard.ThrowIfAsked(PdfLimit.XRefSectionCount, message, left);
            reports.Add(new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitXRefSectionCount, message, left));
        }

        newestFirst.Reverse();
        return newestFirst;
    }

    /// <summary>
    /// Tells whether the newer of the trailer keyword at <paramref name="k"/> and the cross-reference stream at
    /// <paramref name="s"/>, which the scan found, is the keyword; an index below zero stands for none left.
    /// </summary>
    private static bool NewerIsKeyword(IReadOnlyList<long> keywords, int k, IReadOnlyList<long> streams, int s) =>
        s < 0 || (k >= 0 && keywords[k] > streams[s]);

    /// <summary>
    /// Finds where the revision whose last-written section is <paramref name="last"/> ends: just past the <c>%%EOF</c> that
    /// follows that section, with the white space after it; null when none does, or when the section is missing.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="last">The section that lies farthest in the file; null when every section of the revision is missing.</param>
    /// <param name="budget">What the tails may still read, in bytes, less what this one read (<see cref="TailWindow"/>).</param>
    /// <param name="startXRef">The offset the <c>startxref</c> before the marker gives; null when none was read.</param>
    /// <param name="markerEnd">Where the marker itself ends, or the next save starts; null with the end.</param>
    /// <param name="searchedFrom">Where the search started, in the file; −1 when there was nothing to search from.</param>
    private static long? FindEnd(PdfFileReader reader, XRefSectionRecord? last, ref long budget, out long? startXRef, out long? markerEnd, out long searchedFrom)
    {
        startXRef = null;
        markerEnd = null;
        searchedFrom = -1;

        if (last is null)
        {
            return null;
        }

        if (last.Kind == XRefSectionKind.Table)
        {
            // A trailer a guard cut is the guard's, whose report names the limit that lifts it: nothing is searched past it.
            if (last.TrailerPosition < 0 || (last.Trailer is null && last.NamedBy != "scan") || last.TrailerCutByLimit)
            {
                return null;
            }

            searchedFrom = last.TrailerPosition;
            var past = PastTrailer(reader, last.TrailerPosition);
            return past < 0 ? null : FindMarker(reader, past, ref budget, out startXRef, out markerEnd);
        }

        if (last.DataEnd < 0)
        {
            // A stream whose data was not read, by the chain or where the scan found it: where it ends is unknown, and so is the
            // revision's end.
            searchedFrom = last.Offset;
            return null;
        }

        searchedFrom = last.DataEnd;
        return FindMarker(reader, last.DataEnd, ref budget, out startXRef, out markerEnd);
    }

    /// <summary>
    /// Reads a table's trailer again from <paramref name="position"/> — its <c>trailer</c> keyword, or the dictionary its rows
    /// run into — and gives where its dictionary ends, past its <c>&gt;&gt;</c>; −1 when no dictionary closes within
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> bytes of it.
    /// </summary>
    private static long PastTrailer(PdfFileReader reader, long position)
    {
        var bound = Math.Min((long)reader.Guard.Bound(PdfLimit.Trailer) + TrailerKeyword.Length + TrailerLead, Array.MaxLength);
        var length = (long)TrailerWindow;
        var source = reader.Source;

        while (true)
        {
            // A trailer lies in the file — the chain's records and the scan's place none past it —: the window holds a byte.
            var asked = (int)Math.Min(Math.Min(length, bound), source.Length - position);

            using var window = source.GetWindow(position, asked);
            var span = window.Memory.Span;
            var ended = span.Length < asked || position + span.Length >= source.Length || asked >= bound;
            var end = DictionaryEnd(span, out var cutByWindow);

            if (end >= 0)
            {
                return position + end;
            }

            if (!cutByWindow || ended)
            {
                return -1;
            }

            length = Math.Min(length * 2, bound);
        }
    }

    /// <summary>
    /// Lexes, from the start of <paramref name="span"/>, an optional <c>trailer</c> keyword and the dictionary after it, and
    /// gives where that dictionary ends; −1 when something else stands there, or when the span ends first, which
    /// <paramref name="cutByWindow"/> tells.
    /// </summary>
    private static int DictionaryEnd(ReadOnlySpan<byte> span, out bool cutByWindow)
    {
        cutByWindow = false;
        var lexer = new PdfLexer(span);
        var token = lexer.Read();

        if (token.Kind == PdfTokenKind.Keyword && token.Text.SequenceEqual(TrailerKeyword))
        {
            token = lexer.Read();
        }

        if (token.Kind != PdfTokenKind.DictionaryStart)
        {
            // A << the window's edge parts lexes as something else: read again in a larger window.
            cutByWindow = token.Kind == PdfTokenKind.EndOfInput || token.End >= span.Length;
            return -1;
        }

        var depth = 1L;

        while (depth > 0)
        {
            token = lexer.Read();

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    cutByWindow = true;
                    return -1;
                case PdfTokenKind.DictionaryStart:
                    depth++;
                    break;
                case PdfTokenKind.DictionaryEnd:
                    depth--;
                    break;
                default:
                    // A string or a name that runs to the span's end may be cut by it: read again in a larger window.
                    if (token.End >= span.Length)
                    {
                        cutByWindow = true;
                        return -1;
                    }

                    break;
            }
        }

        return token.End;
    }

    /// <summary>
    /// Looks, from <paramref name="from"/>, for the <c>%%EOF</c> marker that ends a revision, past nothing but white space,
    /// comments, the keywords a section's tail holds and integers, and gives where the revision ends: past the marker and the
    /// white space after it; null when none is there, or when <paramref name="budget"/> is spent first.
    /// </summary>
    internal static long? FindMarker(PdfFileReader reader, long from, ref long budget, out long? startXRef, out long? markerEnd)
    {
        var limit = from + Math.Min(budget, Math.Max(reader.Source.Length - from, 0));
        var end = ReadTail(reader.Source, from, limit, out startXRef, out markerEnd, out var reached);
        budget -= reached - from;
        return end;
    }

    /// <summary>
    /// Reads a tail from <paramref name="from"/> up to <paramref name="limit"/>, a window at a time, as
    /// <see cref="FindMarker"/> says, and gives in <paramref name="reached"/> how far it read.
    /// </summary>
    private static long? ReadTail(PdfFileSource source, long from, long limit, out long? startXRef, out long? markerEnd, out long reached)
    {
        startXRef = null;
        markerEnd = null;
        var length = source.Length;
        var position = from;
        var tokens = 0;
        var afterStartXRef = false;
        var inComment = false;
        long? written = null;

        while (position < limit && tokens <= TailTokens)
        {
            using var window = source.GetWindow(position, (int)Math.Min(TailWindow, length - position));
            var span = window.Memory.Span;
            var endsFile = position + span.Length >= length;
            var at = 0;
            var readAgain = false;

            while (at < span.Length && position + at < limit && tokens <= TailTokens)
            {
                var current = span[at];

                if (inComment)
                {
                    // A comment runs to the end of its line, whatever window holds it.
                    inComment = current is not ((byte)'\r' or (byte)'\n');
                    at++;
                    continue;
                }

                if (PdfCharacters.IsWhitespace(current))
                {
                    at++;
                    continue;
                }

                if (current == (byte)'%')
                {
                    if (span.Length - at < EofMarker.Length && !endsFile)
                    {
                        // A marker the window's edge may cut: read again from its first byte.
                        readAgain = true;
                        break;
                    }

                    if (span[at..].StartsWith(EofMarker))
                    {
                        // The white space after the marker — its line end, and whatever blank lines, spaces or NUL padding a
                        // writer left — is the revision's: a signature may cover it or stop at the marker, and both cover
                        // the revision.
                        markerEnd = position + at + EofMarker.Length;
                        startXRef = written;
                        reached = PastWhitespace(source, markerEnd.Value, limit);
                        return reached;
                    }

                    inComment = true;
                    at++;
                    continue;
                }

                var lexer = new PdfLexer(span, at);
                var token = lexer.Read();
                var header = token.Kind == PdfTokenKind.Integer && !afterStartXRef ? StartsHeader(ref lexer, span.Length, endsFile) : Header.No;

                if ((token.End >= span.Length || header == Header.Cut) && !endsFile)
                {
                    // A token the window's edge may cut, or a header it may cut: read again from its start in the next window.
                    // One a whole window holds no end of is no token a tail holds.
                    readAgain = true;
                    break;
                }

                tokens++;

                // Another save's first bytes — a section's xref keyword, an object's header — end the revision where they start,
                // no marker between: Word writes an update's table, then an empty one that names it, the marker after the second
                // alone; and a section the chain leaves out follows the newest revision's own as bytes past its end.
                if (token.IsKeyword(XRefKeyword) || header == Header.Yes)
                {
                    startXRef = written;
                    markerEnd = position + token.Start;
                    reached = markerEnd.Value;
                    return markerEnd;
                }

                if (afterStartXRef && token.Kind is PdfTokenKind.Integer or PdfTokenKind.Real)
                {
                    // An offset no long holds lexes as a real: it names nothing, but still stands where an offset does.
                    written = token.Kind == PdfTokenKind.Integer ? token.Integer : null;
                }
                else if (token.Kind != PdfTokenKind.Keyword ||
                    !(token.Text.SequenceEqual(StartXRefKeyword) || token.Text.SequenceEqual(EndStreamKeyword) || token.Text.SequenceEqual(EndObjKeyword)))
                {
                    reached = position + token.End;
                    return null;
                }

                afterStartXRef = token.Kind == PdfTokenKind.Keyword && token.Text.SequenceEqual(StartXRefKeyword);
                at = token.End;
            }

            if (readAgain && at == 0)
            {
                reached = position + span.Length;
                return null;
            }

            if (span.Length == 0)
            {
                break;
            }

            position += at;
        }

        reached = Math.Min(position, limit);
        return null;
    }

    /// <summary>Gives where the white space from <paramref name="from"/> ends, read a window at a time up to <paramref name="limit"/>.</summary>
    private static long PastWhitespace(PdfFileSource source, long from, long limit)
    {
        var position = from;

        while (position < limit)
        {
            using var window = source.GetWindow(position, (int)Math.Min(TailWindow, limit - position));
            var span = window.Memory.Span;
            var at = 0;

            while (at < span.Length && PdfCharacters.IsWhitespace(span[at]))
            {
                at++;
            }

            position += at;

            if (at < span.Length || span.Length == 0)
            {
                break;
            }
        }

        return position;
    }

    /// <summary>
    /// Tells whether the integer just read starts an object's header — a generation and the <c>obj</c> keyword follow —, or
    /// whether the window's edge may cut what follows it.
    /// </summary>
    /// <param name="lexer">The lexer, past the integer.</param>
    /// <param name="length">The window's length: a token that reaches it may be cut — <c>objX</c> read as <c>obj</c>.</param>
    /// <param name="endsFile">Whether the window ends the file, where nothing is cut.</param>
    private static Header StartsHeader(ref PdfLexer lexer, int length, bool endsFile)
    {
        var generation = lexer.Read();

        if (generation.End >= length && !endsFile)
        {
            return Header.Cut;
        }

        if (generation.Kind != PdfTokenKind.Integer)
        {
            return Header.No;
        }

        var keyword = lexer.Read();

        if (keyword.End >= length && !endsFile)
        {
            return Header.Cut;
        }

        return keyword.IsKeyword(ObjKeyword) ? Header.Yes : Header.No;
    }

    /// <summary>What follows an integer in a tail: an object's header, none, or what the window's edge may cut.</summary>
    private enum Header
    {
        /// <summary>No header: something else follows the integer.</summary>
        No,

        /// <summary>A generation and the <c>obj</c> keyword follow the integer.</summary>
        Yes,

        /// <summary>The window ends before what follows the integer is read whole.</summary>
        Cut,
    }

    /// <summary>The sections of one revision, as they are grouped.</summary>
    private sealed class Group
    {
        private readonly List<PdfXRefSection> _sections = [];
        private XRefSectionRecord? _newest;

        /// <summary>Gets the hybrid streams the revision wrote.</summary>
        public List<XRefSectionRecord> Streams { get; } = [];

        /// <summary>Gets the revision's sections, newest first.</summary>
        public List<PdfXRefSection> Sections => _sections;

        /// <summary>
        /// Gives where the revision's newest section starts, as an offset the file would write — counted from the header —;
        /// −1 when it is missing: what a view of the revision reads its chain from where its tail holds no <c>startxref</c>.
        /// </summary>
        public long NewestOffset(PdfFileReader reader) =>
            _newest is { } newest && _found.Contains(newest) ? newest.Offset + newest.Padding - reader.HeaderOffset : -1;

        /// <summary>Gets the trailer of the revision's newest section.</summary>
        public PdfDictionary? Trailer => _newest?.Trailer;

        /// <summary>Gets the section that lies farthest in the file, a hybrid stream the revision wrote included; null when none was found.</summary>
        public XRefSectionRecord? Last
        {
            get
            {
                XRefSectionRecord? last = null;

                foreach (var section in _found)
                {
                    last = last is null || section.Offset > last.Offset ? section : last;
                }

                foreach (var stream in Streams)
                {
                    last = last is null || stream.Offset > last.Offset ? stream : last;
                }

                return last;
            }
        }

        private readonly List<XRefSectionRecord> _found = [];

        /// <summary>Adds a section <c>startxref</c> or a <c>/Prev</c> names, found or not.</summary>
        public void Add(XRefSectionRecord record, bool found)
        {
            _newest ??= record;

            if (!found)
            {
                _sections.Add(new PdfXRefSection(record.NamedOffset, PdfXRefSectionKind.Missing));
                return;
            }

            _found.Add(record);
            _sections.Add(new PdfXRefSection(record.Offset + record.Padding, record.Kind == XRefSectionKind.Stream ? PdfXRefSectionKind.Stream : PdfXRefSectionKind.Table));
        }

        /// <summary>Adds a section a rebuild's scan found.</summary>
        public void AddScanned(XRefSectionRecord record)
        {
            _found.Add(record);
            _sections.Add(new PdfXRefSection(record.Offset + record.Padding, record.Kind == XRefSectionKind.Stream ? PdfXRefSectionKind.Stream : PdfXRefSectionKind.Table));
        }

        /// <summary>Makes the newest table added a hybrid one, naming <paramref name="stream"/>.</summary>
        /// <remarks>
        /// The chain records an <c>/XRefStm</c> right after the table whose trailer gives it — never after a stream, nor after a
        /// section missing, which has no trailer —: the newest section added is that table.
        /// </remarks>
        public void NameStream(XRefSectionRecord stream)
        {
            var table = _sections[^1];
            _sections[^1] = table with { Kind = PdfXRefSectionKind.HybridTable, StreamOffset = stream.Offset + stream.Padding };
        }

        /// <summary>Makes the newest table added a hybrid one, as <see cref="NameStream"/> does, naming a stream not read.</summary>
        public void NameUnreadStream() => _sections[^1] = _sections[^1] with { Kind = PdfXRefSectionKind.HybridTable };
    }
}
