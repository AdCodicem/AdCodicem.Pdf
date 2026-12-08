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
/// comments, the <c>endstream</c>, <c>endobj</c> and <c>startxref</c> keywords and integers may stand, in
/// <see cref="TailWindow"/> bytes: anything else, or nothing found, leaves the end unknown, reported. Nothing is searched
/// for by keyword elsewhere in the file: node-signpdf's <c>/Reason</c> holds <c>trailer</c>.
/// </para>
/// <para>
/// Each read is a window the chain's records place; the number of revisions is bounded as the sections are, by
/// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, and so is a history reconstructed from a rebuilt index's trailers.
/// </para>
/// </remarks>
internal static class RevisionHistoryReader
{
    /// <summary>
    /// The bytes read past a section's end for the <c>%%EOF</c> that ends its revision. A writer puts a few dozen there —
    /// <c>endstream</c>, <c>endobj</c>, <c>startxref</c>, an offset of at most 20 digits, line ends —: 1,024 leaves room for
    /// comments and padding, and what lies past it is no revision end the specification describes.
    /// </summary>
    internal const int TailWindow = 1024;

    /// <summary>The first window a table's trailer is read again in, doubled while the dictionary runs past it.</summary>
    private const int TrailerWindow = 4096;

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
    /// <param name="reader">The reader, under the operation's monitor.</param>
    /// <param name="reports">Where the history's reports are collected, recorded by the caller once the call completes.</param>
    public static PdfRevisionHistory Read(PdfFileReader reader, List<PdfDiagnostic> reports)
    {
        var structure = reader.Structure;
        var groups = structure.ChainRead ? GroupChain(structure, out var reliable) : GroupScanned(reader, out reliable);
        ref var monitor = ref reader.Monitor;
        monitor.Start(PdfProgressStage.Enumerating, -1);
        var sections = 0L;
        var revisions = new PdfRevision[groups.Count];

        for (var index = 0; index < groups.Count; index++)
        {
            var group = groups[index];
            monitor.Advance(sections);
            sections += group.Sections.Count;
            var end = FindEnd(reader, group.Last, out var startXRef, out var searchedFrom);

            if (end is null && searchedFrom >= 0)
            {
                reports.Add(new PdfDiagnostic(
                    PdfDiagnosticSeverity.Warning,
                    PdfDiagnosticCodes.RevisionEndNotFound,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Revision {index} has no end: no %%EOF marker follows its last cross-reference section, read from offset {searchedFrom}."),
                    searchedFrom));
            }

            revisions[index] = new PdfRevision(index, end, startXRef, group.Sections, group.Trailer);
        }

        monitor.End(sections);
        var trailing = 0L;

        if (revisions.Length > 0 && revisions[^1].End is { } last && last < reader.Source.Length)
        {
            trailing = reader.Source.Length - last;
            reports.Add(new PdfDiagnostic(
                PdfDiagnosticSeverity.Information,
                PdfDiagnosticCodes.RevisionTrailingBytes,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{CountText.Bytes(trailing)} past the end of the newest revision belong to none."),
                last));
        }

        return new PdfRevisionHistory(revisions, reliable, trailing);
    }

    /// <summary>
    /// Groups the sections the chain read into revisions, oldest first, and tells whether the chain was read whole: no loop, no
    /// section missing, nothing past <see cref="PdfReaderLimits.MaxXRefSectionCount"/>.
    /// </summary>
    private static List<Group> GroupChain(FileStructure structure, out bool reliable)
    {
        var newestFirst = new List<Group>();
        var owners = new Dictionary<XRefSectionRecord, Group>(ReferenceEqualityComparer.Instance);
        reliable = structure.LoopOffset < 0 && structure.ChainCutAt < 0;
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

                    current.NameStream(record.ReadAs is { IsHybridStream: true } named ? named : null);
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
                    current.NameStream(null);
                }

                continue;
            }

            var found = record.State is XRefSectionState.Read or XRefSectionState.Relocated ||
                (record.State == XRefSectionState.Malformed && record.Kind != XRefSectionKind.Unknown && record.Trailer is not null);
            reliable &= found;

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
    /// newest <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them: the history is no file's own, and not reliable.
    /// </summary>
    private static List<Group> GroupScanned(PdfFileReader reader, out bool reliable)
    {
        reliable = false;
        var keywords = reader.ScannedTrailerKeywords;
        var streams = reader.ScannedCrossReferenceStreams;
        var all = new List<Group>(keywords.Count + streams.Count);
        var (k, s) = (0, 0);

        while (k < keywords.Count || s < streams.Count)
        {
            var group = new Group();

            if (s >= streams.Count || (k < keywords.Count && keywords[k] < streams[s]))
            {
                var dictionary = keywords[k++];
                group.AddScanned(new XRefSectionRecord("scan", dictionary - TrailerKeyword.Length, -1)
                {
                    State = XRefSectionState.Read,
                    Kind = XRefSectionKind.Table,
                    TrailerPosition = dictionary - TrailerKeyword.Length,
                });
            }
            else
            {
                group.AddScanned(new XRefSectionRecord("scan", streams[s++], -1) { State = XRefSectionState.Read, Kind = XRefSectionKind.Stream });
            }

            all.Add(group);
        }

        var bound = reader.Guard.Bound(PdfLimit.XRefSectionCount);
        return all.Count > bound ? all.GetRange(all.Count - bound, bound) : all;
    }

    /// <summary>
    /// Finds where the revision whose last-written section is <paramref name="last"/> ends: just past the <c>%%EOF</c> that
    /// follows that section, with its line end; null when none does, or when the section is missing.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="last">The section that lies farthest in the file; null when every section of the revision is missing.</param>
    /// <param name="startXRef">The offset the <c>startxref</c> before the marker gives; null when none was read.</param>
    /// <param name="searchedFrom">Where the search started, in the file; −1 when there was nothing to search from.</param>
    private static long? FindEnd(PdfFileReader reader, XRefSectionRecord? last, out long? startXRef, out long searchedFrom)
    {
        startXRef = null;
        searchedFrom = -1;

        if (last is null)
        {
            return null;
        }

        if (last.Kind == XRefSectionKind.Table)
        {
            if (last.TrailerPosition < 0 || last.Trailer is null && last.NamedBy != "scan")
            {
                return null;
            }

            searchedFrom = last.TrailerPosition;
            var past = PastTrailer(reader, last.TrailerPosition);
            return past < 0 ? null : FindMarker(reader, past, out startXRef);
        }

        if (last.DataEnd < 0)
        {
            // A stream the scan found was never read: where its data ends is unknown, and so is the revision's end.
            searchedFrom = last.Offset;
            return null;
        }

        searchedFrom = last.DataEnd;
        return FindMarker(reader, last.DataEnd, out startXRef);
    }

    /// <summary>
    /// Reads a table's trailer again from <paramref name="position"/> — its <c>trailer</c> keyword, or the dictionary its rows
    /// run into — and gives where its dictionary ends, past its <c>&gt;&gt;</c>; −1 when no dictionary closes within
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> bytes of it.
    /// </summary>
    private static long PastTrailer(PdfFileReader reader, long position)
    {
        var bound = (long)reader.Guard.Bound(PdfLimit.Trailer) + TrailerKeyword.Length + 64;
        var length = (long)TrailerWindow;
        var source = reader.Source;

        while (true)
        {
            var asked = (int)Math.Min(Math.Min(length, bound), source.Length - position);

            if (asked <= 0)
            {
                return -1;
            }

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

            length *= 2;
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
            cutByWindow = token.Kind == PdfTokenKind.EndOfInput;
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
    /// Looks, in the <see cref="TailWindow"/> bytes from <paramref name="from"/>, for the <c>%%EOF</c> marker that ends a
    /// revision, past nothing but white space, comments, the keywords a section's tail holds and integers, and gives where the
    /// revision ends: past the marker and its line end — a carriage return, a line feed, or both —; null when none is there.
    /// </summary>
    private static long? FindMarker(PdfFileReader reader, long from, out long? startXRef)
    {
        startXRef = null;
        var source = reader.Source;
        var asked = (int)Math.Min(TailWindow, source.Length - from);

        if (asked <= 0)
        {
            return null;
        }

        using var window = source.GetWindow(from, asked);
        var span = window.Memory.Span;
        var position = 0;
        var tokens = 0;
        var afterStartXRef = false;

        while (position < span.Length && tokens <= TailTokens)
        {
            var current = span[position];

            if (PdfCharacters.IsWhitespace(current))
            {
                position++;
                continue;
            }

            if (current == (byte)'%')
            {
                if (span[position..].StartsWith(EofMarker))
                {
                    var end = position + EofMarker.Length;
                    end += end < span.Length && span[end] == (byte)'\r' ? 1 : 0;
                    end += end < span.Length && span[end] == (byte)'\n' ? 1 : 0;
                    return from + end;
                }

                while (position < span.Length && span[position] is not ((byte)'\r' or (byte)'\n'))
                {
                    position++;
                }

                continue;
            }

            var lexer = new PdfLexer(span, position);
            var token = lexer.Read();
            tokens++;

            if (token.End >= span.Length && from + span.Length < source.Length)
            {
                // A token the window cuts: whatever it is, the marker is not within the window.
                return null;
            }

            // Another save's first bytes — a section's xref keyword, an object's header — end the revision where they start,
            // no marker between: Word writes an update's table, then an empty one that names it, the marker after the second
            // alone; and a section the chain leaves out follows the newest revision's own as bytes past its end.
            if (token.IsKeyword(XRefKeyword) || (token.Kind == PdfTokenKind.Integer && !afterStartXRef && StartsHeader(ref lexer)))
            {
                return from + token.Start;
            }

            if (token.Kind == PdfTokenKind.Integer && afterStartXRef)
            {
                startXRef = token.Integer;
            }
            else if (token.Kind != PdfTokenKind.Keyword ||
                !(token.Text.SequenceEqual(StartXRefKeyword) || token.Text.SequenceEqual(EndStreamKeyword) || token.Text.SequenceEqual(EndObjKeyword)))
            {
                return null;
            }

            afterStartXRef = token.Kind == PdfTokenKind.Keyword && token.Text.SequenceEqual(StartXRefKeyword);
            position = token.End;
        }

        return null;
    }

    /// <summary>Tells whether the integer just read starts an object's header: a generation and the <c>obj</c> keyword follow.</summary>
    private static bool StartsHeader(ref PdfLexer lexer)
    {
        var generation = lexer.Read();
        return generation.Kind == PdfTokenKind.Integer && lexer.Read().IsKeyword(ObjKeyword);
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

        /// <summary>Makes the newest table added a hybrid one, naming <paramref name="stream"/>, or a stream not read.</summary>
        public void NameStream(XRefSectionRecord? stream)
        {
            if (_sections.Count == 0 || _sections[^1].Kind is not (PdfXRefSectionKind.Table or PdfXRefSectionKind.HybridTable))
            {
                return;
            }

            var table = _sections[^1];
            _sections[^1] = table with { Kind = PdfXRefSectionKind.HybridTable, StreamOffset = stream is null ? table.StreamOffset : stream.Offset + stream.Padding };
        }
    }
}
