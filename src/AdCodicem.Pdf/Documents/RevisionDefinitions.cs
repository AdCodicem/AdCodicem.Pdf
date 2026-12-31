using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Finds where a revision placed objects: the entry the revision's own cross-reference sections give each, newest first,
/// then the sections of each revision before it — the entry the revision's view would read, without opening one (#713).
/// </summary>
/// <remarks>
/// <para>
/// A listing asks first (<see cref="Want"/>), then <see cref="Resolve"/> reads the sections once, newest revision first,
/// each at most once and only as far back as an object asked for is not settled: rows are read one by one and only those
/// of an object asked for are kept, one entry each, so that what the search keeps is the objects asked for, whatever the
/// sections hold. A classic table is lexed in a window growing eightfold up to
/// <see cref="PdfReaderLimits.MaxXRefSectionLength"/>; a cross-reference stream is the object read at the section's offset,
/// its header lexed as the chain lexes it, decoded under the reader's guards, its rows as long as its data — a decoding a
/// guard cut as far as it holds, one a guard left encoded not at all —; one window or one decoded stream is held at a time,
/// and the token is checked once a section and once every 65,536 rows or subsections. Rows a stream's data lacks are lost,
/// as the chain reads them.
/// </para>
/// <para>
/// As the reader does, a hybrid table's own row — in use or free — stands, its stream giving only the numbers the table
/// leaves out, and a table whose stream was not found reads as one with none. A section that cannot be read so — missing,
/// a window the bound cuts, rows that break off, numbering the chain refuses, a stream that is no stream or whose data a
/// filter the library cannot decode — keeps the rows it gave before it broke off, as the chain does, and settles every other object it
/// might have defined as not found, as a free row or another generation does: the newest definition is then kept. Nothing
/// here is reported.
/// </para>
/// </remarks>
/// <param name="reader">The reader of the file.</param>
/// <param name="revisions">The revisions, with their sections.</param>
internal sealed class RevisionDefinitions(PdfFileReader reader, RevisionBoundaries revisions)
{
    private static readonly PdfName IndexKey = PdfName.Get("Index");

    /// <summary>The rows between two checks of the token as a section is read.</summary>
    private const int RowsPerCheck = 64 * 1024;

    /// <summary>The objects asked for, by number: the first lookup of each, the others chained to it.</summary>
    private readonly Dictionary<int, Lookup> _wanted = new(SeededComparer.Instance);

    /// <summary>The streams <see cref="FirstPlacedFrom"/> read, by where they start: each is read once, whatever revisions ask.</summary>
    private readonly HashSet<long> _placed = new(SeededComparer.Instance);

    /// <summary>Every lookup, in the order asked.</summary>
    private readonly List<Lookup> _lookups = [];

    /// <summary>
    /// The lookups the sections read so far may settle — those asked for in the revision being read or a later one —, so that
    /// a section that cannot be read settles them without passing over the others.
    /// </summary>
    private readonly List<Lookup> _active = [];

    /// <summary>Asks where revision <paramref name="revision"/> placed <paramref name="id"/>; asked again, nothing changes.</summary>
    public void Want(PdfObjectId id, int revision)
    {
        if (!_wanted.TryGetValue(id.Number, out var first))
        {
            var lookup = new Lookup(id.Number, id.Generation, revision);
            _wanted.Add(id.Number, lookup);
            _lookups.Add(lookup);
            return;
        }

        for (var at = first; ; at = at.Next)
        {
            if (at.Generation == id.Generation && at.Revision == revision)
            {
                return;
            }

            if (at.Next is null)
            {
                at.Next = new Lookup(id.Number, id.Generation, revision);
                _lookups.Add(at.Next);
                return;
            }
        }
    }

    /// <summary>
    /// Gives the entry revision <paramref name="revision"/> gives <paramref name="id"/>, once <see cref="Resolve"/> ran: false
    /// where none does, where the newest that does frees it or gives it another generation, and where the section that would
    /// have given its row could not be read.
    /// </summary>
    public bool TryGet(PdfObjectId id, int revision, out XRefEntry entry)
    {
        entry = default;

        for (var at = _wanted.GetValueOrDefault(id.Number); at is not null; at = at.Next)
        {
            if (at.Generation == id.Generation && at.Revision == revision)
            {
                entry = at.Entry;
                return at.State == LookupState.Found;
            }
        }

        return false;
    }

    /// <summary>Reads the sections the objects asked for need, newest revision first, each once.</summary>
    public void Resolve()
    {
        // Newest revision first: the lookups of a revision join those the sections may settle as its sections come.
        _lookups.Sort(static (a, b) => b.Revision.CompareTo(a.Revision));
        var next = 0;
        var pending = _lookups.Count;

        for (var revision = _lookups.Count == 0 ? -1 : _lookups[0].Revision; revision >= 0 && pending > 0; revision--)
        {
            for (; next < _lookups.Count && _lookups[next].Revision >= revision; next++)
            {
                _active.Add(_lookups[next]);
            }

            var sections = revisions.SectionsOf(revision);

            for (var s = 0; s < sections.Count && pending > 0; s++)
            {
                reader.Monitor.Check();
                pending -= ReadSection(sections[s], revision);
            }
        }
    }

    /// <summary>
    /// Gives where the first byte revision <paramref name="revision"/> wrote at or past <paramref name="from"/> lies: the lowest
    /// place its own sections, or an object their in-use rows place, start at; −1 where none does. Its sections are read
    /// as <see cref="Resolve"/> reads one, a table in windows that stop at <paramref name="until"/>, the revision's end, and a
    /// stream only where it lies at or past <paramref name="from"/> and no earlier call read it; a section that cannot be read
    /// gives the rows it gave before it broke off.
    /// </summary>
    public long FirstPlacedFrom(int revision, long from, long until)
    {
        var sink = new Lowest(reader, from);

        // A missing section ends the chain, so that it is revision 0's, which is never asked: every section here was found.
        foreach (var section in revisions.SectionsOf(revision))
        {
            reader.Monitor.Check();

            // A table is one revision's alone, asked once; one past the revision's end, of a revision whose /Prev names a
            // section past the newer one's, gives nothing.
            if (section.Kind != PdfXRefSectionKind.Stream)
            {
                sink.Consider(section.Offset);
                _ = ReadTable(section.Offset, sink, until);
            }

            // A stream several hybrid tables name is read once, by the first revision asked: one an earlier revision's bytes
            // hold, Word's, which only the next revision's /XRefStm names, gives the rows of what that revision wrote, and is
            // not read.
            if ((section.Kind == PdfXRefSectionKind.Stream ? section.Offset : section.StreamOffset) is { } stream && stream >= from && _placed.Add(stream))
            {
                sink.Consider(stream);
                _ = ReadStream(stream, sink);
            }
        }

        return sink.Place;
    }

    /// <summary>
    /// Tells, for each of <paramref name="places"/> — gaps between revisions, each its first written byte, where it starts
    /// and the oldest revision whose rows may name it —, whether an in-use row of that revision or a later one places
    /// an object from the gap's start to within <paramref name="near"/> bytes past its first byte, or that many before it.
    /// Each section of those revisions is read once, under the newest revision that names it — a stream several hybrid
    /// tables name included —, every gap judged against each row. Of gaps that overlap, which only revisions whose ends run
    /// out of file order give, the first by first byte that reaches a row alone is judged against it.
    /// </summary>
    public bool[] NamedNear(IReadOnlyList<(long Place, long Start, int Revision)> places, long near)
    {
        var named = new bool[places.Count];
        var oldest = int.MaxValue;
        var spans = new Span[places.Count];

        for (var i = 0; i < places.Count; i++)
        {
            var (place, start, revision) = places[i];
            oldest = Math.Min(oldest, revision);
            spans[i] = new Span(place, Math.Min(start, place - near), place + near, revision, i);
        }

        // Sorted by first byte, the spans' ends ascend, and a row is judged by the first span that reaches it alone: a valid
        // file's gaps are disjoint, but revisions whose ends run out of file order may give gaps that overlap, of which the
        // first by first byte takes the row.
        Array.Sort(spans, static (a, b) => a.Place.CompareTo(b.Place));

        // Each section once, the newest revision that names it kept: a row a later revision gives names what an earlier one may.
        var newest = new Dictionary<long, (bool Stream, int Revision)>(SeededComparer.Instance);

        for (var revision = oldest; revision < revisions.Ends.Count; revision++)
        {
            foreach (var section in revisions.SectionsOf(revision))
            {
                if (section.Kind != PdfXRefSectionKind.Stream)
                {
                    newest[section.Offset] = (false, revision);
                }

                if ((section.Kind == PdfXRefSectionKind.Stream ? section.Offset : section.StreamOffset) is { } stream)
                {
                    newest[stream] = (true, revision);
                }
            }
        }

        foreach (var (offset, (stream, revision)) in newest)
        {
            reader.Monitor.Check();
            var sink = new Nearness(reader, spans, revision, named);

            if (stream)
            {
                _ = ReadStream(offset, sink);
            }
            else
            {
                _ = ReadTable(offset, sink, revisions.Ends[revision] is >= 0 and var end ? end : long.MaxValue);
            }
        }

        return named;
    }

    /// <summary>
    /// Gives the newest revision whose own sections give one of <paramref name="numbers"/> a row, whatever it says: the
    /// revision that wrote the last of them, each section read as <see cref="Resolve"/> reads one, newest first and no further
    /// back, a stream several hybrid tables name once, under the newest. Null where none does, and where a section that cannot
    /// be read may be the one.
    /// </summary>
    public int? NewestNaming(HashSet<int> numbers)
    {
        var streams = new HashSet<long>(SeededComparer.Instance);

        for (var revision = revisions.Ends.Count - 1; revision >= 0; revision--)
        {
            foreach (var section in revisions.SectionsOf(revision))
            {
                reader.Monitor.Check();
                var sink = new Naming(numbers);
                var read = section.Kind switch
                {
                    PdfXRefSectionKind.Table => ReadTable(section.Offset, sink),
                    PdfXRefSectionKind.Stream => ReadStream(section.Offset, sink),
                    PdfXRefSectionKind.HybridTable => ReadTable(section.Offset, sink) && (section.StreamOffset is not { } at || !streams.Add(at) || ReadStream(at, sink)),
                    _ => false,
                };

                if (!read)
                {
                    return null;
                }

                if (sink.Named)
                {
                    return revision;
                }
            }
        }

        return null;
    }

    /// <summary>Reads one section for the objects asked for in <paramref name="revision"/> or later; the number it settles.</summary>
    private int ReadSection(PdfXRefSection section, int revision)
    {
        var sink = new Settling(this, revision);

        switch (section.Kind)
        {
            case PdfXRefSectionKind.Table:
                return ReadTable(section.Offset, sink) ? sink.Settled : sink.Fail();
            case PdfXRefSectionKind.Stream:
                return ReadStream(section.Offset, sink) ? sink.Settled : sink.Fail();
            case PdfXRefSectionKind.HybridTable:
                // The table's rows stand; its stream gives only the numbers the table leaves out, which stay pending.
                if (!ReadTable(section.Offset, sink))
                {
                    return sink.Fail();
                }

                var hidden = new Settling(this, revision);
                var read = section.StreamOffset is not { } at || ReadStream(at, hidden);
                return sink.Settled + (read ? hidden.Settled : hidden.Fail());
            default:
                return sink.Fail();
        }
    }

    /// <summary>
    /// Lexes the classic table whose <c>xref</c> keyword is at <paramref name="at"/> into <paramref name="sink"/>, reading
    /// nothing past <paramref name="until"/>, or the file's end where it is not given: false where it cannot be read up to
    /// its trailer.
    /// </summary>
    private bool ReadTable(long at, RowSink sink, long until = long.MaxValue)
    {
        using var window = ReadTableRows(at, sink, out var read, out _, until);
        return read == TableRead.Whole;
    }

    /// <summary>
    /// Reads into <paramref name="sink"/> the rows of the classic table whose <c>xref</c> keyword lies at <paramref name="at"/>
    /// in the file, as <see cref="Resolve"/> reads one, in a window grown eightfold from <see cref="PdfFileReader.XRefWindow"/>
    /// bytes while it cuts the table, up to <see cref="PdfReaderLimits.MaxXRefSectionLength"/>; and gives the window that
    /// holds a table read whole, from its keyword on, for the caller to dispose of — an empty one otherwise.
    /// </summary>
    /// <param name="at">Where the table's <c>xref</c> keyword lies.</param>
    /// <param name="sink">Takes the rows.</param>
    /// <param name="read">
    /// How the table read: <see cref="TableRead.Whole"/> up to its trailer, <see cref="TableRead.Cut"/> where the guard cut
    /// it, <see cref="TableRead.NoTable"/> where a word follows its keyword, <see cref="TableRead.Unreadable"/>
    /// otherwise.
    /// </param>
    /// <param name="trailerEnd">Where in the window the table's <c>trailer</c> keyword ends; -1 for a table not read whole.</param>
    /// <param name="until">Where the bytes read end at the latest; the file's end where it is not given.</param>
    internal PdfWindow ReadTableRows(long at, RowSink sink, out TableRead read, out int trailerEnd, long until = long.MaxValue)
    {
        var end = Math.Min(until, reader.Source.Length);
        trailerEnd = -1;
        read = TableRead.Unreadable;

        if (at < 0 || at >= end)
        {
            return PdfWindow.Empty;
        }

        var bound = (int)Math.Min(reader.Guard.Bound(PdfLimit.XRefSectionLength), end - at);
        var size = Math.Min(PdfFileReader.XRefWindow, bound);

        while (true)
        {
            var window = reader.Source.GetWindow(at, size);
            var cut = window.Length == size && at + window.Length < end;
            var kept = false;

            // The window goes back to its pool unless the caller takes it, the reading canceled or a sink's guard reached too.
            try
            {
                read = ParseTable(window.Memory.Span, cut, reader.HeaderOffset, sink, ref reader.Monitor, out trailerEnd);
                kept = read == TableRead.Whole;
            }
            finally
            {
                if (!kept)
                {
                    window.Dispose();
                }
            }

            if (kept)
            {
                return window;
            }

            if (read == TableRead.Cut && size < bound)
            {
                sink.Undo();
                size = (int)Math.Min((long)size * 8, bound);
                continue;
            }

            return PdfWindow.Empty;
        }
    }

    /// <summary>What lexing a table in one window gave.</summary>
    internal enum TableRead
    {
        /// <summary>The table, up to its <c>trailer</c> keyword.</summary>
        Whole,

        /// <summary>The window's end cut the table.</summary>
        Cut,

        /// <summary>No table: no <c>xref</c> keyword, or rows that break off.</summary>
        Unreadable,

        /// <summary>
        /// No table: the <c>xref</c> keyword is followed neither by a subsection's first number and count nor by
        /// <c>trailer</c> — a word that some text holds, which gives no row.
        /// </summary>
        NoTable,
    }

    /// <summary>
    /// Lexes a classic table from its <c>xref</c> keyword to its <c>trailer</c> into <paramref name="sink"/>: each
    /// subsection's first number and count, then its rows, an offset, a generation and <c>n</c> or <c>f</c> each, however many
    /// bytes a row takes. Offsets are counted from the header, <paramref name="headerOffset"/> added. A row in use whose
    /// generation the chain refuses, past <see cref="PdfObjectId.MaxGeneration"/>, is <see cref="RowSink.Refused"/> once
    /// offered, and so is any row out of its 20 bytes for a sink that judges them (<see cref="RowSink.JudgesRowForm"/>).
    /// </summary>
    /// <param name="span">The bytes from the table's keyword on.</param>
    /// <param name="cut">Whether the file goes on past <paramref name="span"/>.</param>
    /// <param name="headerOffset">Where the file's header lies, which offsets are counted from.</param>
    /// <param name="sink">Takes the rows.</param>
    /// <param name="monitor">The operation's monitor, checked every <see cref="RowsPerCheck"/> rows.</param>
    /// <param name="trailerEnd">Where in <paramref name="span"/> the <c>trailer</c> keyword ends, for a table read whole; -1 otherwise.</param>
    internal static TableRead ParseTable(
        ReadOnlySpan<byte> span, bool cut, long headerOffset, RowSink sink, ref OperationMonitor monitor, out int trailerEnd)
    {
        trailerEnd = -1;
        var judges = sink.JudgesRowForm;
        var lexer = new PdfLexer(span);

        if (!lexer.Read().IsKeyword("xref"u8))
        {
            return TableRead.Unreadable;
        }

        var rows = 0;

        while (true)
        {
            var first = lexer.Read();

            if (first.IsKeyword("trailer"u8))
            {
                trailerEnd = first.End;
                return TableRead.Whole;
            }

            if (rows == 0 && IsNoNumber(first, span.Length, cut))
            {
                return TableRead.NoTable;
            }

            var count = lexer.Read();

            if (first.Kind == PdfTokenKind.EndOfInput || count.Kind == PdfTokenKind.EndOfInput)
            {
                return cut ? TableRead.Cut : TableRead.Unreadable;
            }

            // A count the window's edge ends may go on past it: a sign alone lexes as a keyword (#747).
            if (cut && count.End >= span.Length)
            {
                return TableRead.Cut;
            }

            if (rows == 0 && IsNoNumber(count, span.Length, cut))
            {
                return TableRead.NoTable;
            }

            if (first.Kind != PdfTokenKind.Integer || count.Kind != PdfTokenKind.Integer
                || first.Integer < 0 || count.Integer < 0 || first.Integer + count.Integer > int.MaxValue)
            {
                return TableRead.Unreadable;
            }

            // A subsection counts as a row toward the checks of the token, so that empty ones are no free run.
            if (++rows % RowsPerCheck == 0)
            {
                monitor.Check();
            }

            // The rows a count declares are lexed one by one, so that a count the window cannot hold ends at the window.
            for (var number = (int)first.Integer; number < first.Integer + count.Integer; number++)
            {
                var offset = lexer.Read();
                var generation = lexer.Read();
                var state = lexer.Read();

                if (state.Kind == PdfTokenKind.EndOfInput || (cut && state.End >= span.Length))
                {
                    return cut ? TableRead.Cut : TableRead.Unreadable;
                }

                if (offset.Kind != PdfTokenKind.Integer || generation.Kind != PdfTokenKind.Integer
                    || offset.Integer < 0 || generation.Integer is < 0 or > int.MaxValue
                    || !(state.IsKeyword("n"u8) || state.IsKeyword("f"u8)))
                {
                    return TableRead.Unreadable;
                }

                if (state.IsKeyword("f"u8))
                {
                    sink.OfferFree(number, generation.Integer);
                }
                else
                {
                    sink.Offer(
                        number,
                        offset.Integer <= long.MaxValue - headerOffset ? XRefEntry.Regular(offset.Integer + headerOffset, (int)generation.Integer) : XRefEntry.Free);

                    if (generation.Integer > PdfObjectId.MaxGeneration)
                    {
                        sink.Refused(number);
                    }
                }

                if (judges && !PdfFileReader.IsRowInTwentyBytes(span, offset, generation, state, number + 1 < first.Integer + count.Integer))
                {
                    sink.Refused(number);
                }

                if (++rows % RowsPerCheck == 0)
                {
                    monitor.Check();
                }
            }
        }
    }

    /// <summary>
    /// Determines whether <paramref name="token"/>, the first or the second of a table's first subsection, is no number and
    /// ends before the window's edge, which a token may run on past where the file goes on: a word that some text holds after
    /// <c>xref</c>, read as no table.
    /// </summary>
    private static bool IsNoNumber(in PdfToken token, int length, bool cut) =>
        token.Kind is not (PdfTokenKind.Integer or PdfTokenKind.EndOfInput) && !(cut && token.End >= length);

    /// <summary>
    /// Reads the cross-reference stream at <paramref name="at"/> into <paramref name="sink"/>: the object whose header is there,
    /// read where the section is, decoded as far as the guards let it. False when it cannot be read so.
    /// </summary>
    private bool ReadStream(long at, RowSink sink)
    {
        return StreamAt(reader, at) is { } stream && ReadStreamRows(reader, stream, sink, apart: false);
    }

    /// <summary>
    /// Reads into <paramref name="sink"/> the rows of cross-reference stream <paramref name="stream"/>, decoded as far as the
    /// guards let it, as <see cref="Resolve"/> reads one: false where its data cannot be decoded, or its widths or numbering
    /// read, the rows its data lacks given to <see cref="RowSink.Lost"/>. Decoded <paramref name="apart"/>, it reports nothing
    /// and throws at no guard (<see cref="PdfFilterPipeline.DecodeApart"/>).
    /// </summary>
    internal static bool ReadStreamRows(PdfFileReader reader, PdfStream stream, RowSink sink, bool apart)
    {
        bool leftEncoded;
        bool undecoded;
        var data = apart
            ? PdfFilterPipeline.DecodeApart(stream, out leftEncoded, out undecoded)
            : PdfFilterPipeline.Decode(stream, stream.Data.LimitGuard.DocumentDiagnostics, endHidden: false, reachedBefore: false, out leftEncoded, out _, out undecoded);
        // Data a guard cut is read as far as it holds, as the chain reads it: the rows it lacks are lost. Data a guard left
        // encoded holds no row the chain reads: every row the stream declares is lost, and one that declares none gives none.
        return !undecoded && ParseStream(stream.Dictionary, leftEncoded ? default : data.Span, reader.HeaderOffset, sink, ref reader.Monitor);
    }

    /// <summary>
    /// Reads the stream whose header is at <paramref name="at"/>, where the section is, as the chain read it, whatever a later
    /// revision or a rebuild made of the number since; null where no header of an object the chain can number is there
    /// (<see cref="HeaderAt"/>), or no stream.
    /// </summary>
    internal static PdfStream? StreamAt(PdfFileReader reader, long at)
    {
        if (at < 0 || at >= reader.Source.Length || HeaderAt(reader, at) is not var (number, generation))
        {
            return null;
        }

        return reader.ReadWhereChainPlaces(number, XRefEntry.Regular(at - reader.HeaderOffset, generation)) as PdfStream;
    }

    /// <summary>
    /// The number and generation of the object whose header is at <paramref name="at"/>, lexed as the chain lexes a
    /// cross-reference stream's: past white space and comments that start no further than
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> bytes in, in a window growing eightfold up to that bound and as many
    /// bytes past it as hold a header. Null where no header of an object the chain can number is there.
    /// </summary>
    private static (int Number, int Generation)? HeaderAt(PdfFileReader reader, long at)
    {
        var bound = reader.Guard.Bound(PdfLimit.Trailer);
        var reach = (int)Math.Min((long)bound + PdfFileReader.HeaderNumberReach, Array.MaxLength);
        var size = PdfFileReader.HeaderNumberReach;

        while (true)
        {
            using var window = reader.Source.GetWindow(at, size);
            var edge = window.Length == size && at + window.Length < reader.Source.Length;
            var lexer = new PdfLexer(window.Memory.Span);
            var first = lexer.Read();
            var second = lexer.Read();
            var keyword = lexer.Read();

            // A header the window's edge may have cut is lexed again in a larger window, as far as the guard allows.
            if (edge && keyword.End >= window.Length && size < reach)
            {
                size = (int)Math.Min((long)size * 8, reach);
                continue;
            }

            // A first token past the guard's run of white space is the guard's, as the chain's probe takes it.
            return first.Start <= bound && first.Kind == PdfTokenKind.Integer && second.Kind == PdfTokenKind.Integer && keyword.IsKeyword("obj"u8)
                && first.Integer is >= 1 and <= int.MaxValue && second.Integer is >= 0 and <= ushort.MaxValue
                ? ((int)first.Integer, (int)second.Integer)
                : null;
        }
    }

    /// <summary>
    /// Reads into <paramref name="sink"/> the rows of a cross-reference stream whose dictionary is
    /// <paramref name="dictionary"/> and whose decoded data is <paramref name="data"/>: its <c>/W</c>, each width at most
    /// eight bytes, its <c>/Index</c> — pairs of non-negative integers — or <c>[0 /Size]</c>; the rows the data holds. False
    /// when the widths or the numbering cannot be read, which the opening chain refuses too.
    /// </summary>
    internal static bool ParseStream(PdfDictionary dictionary, ReadOnlySpan<byte> data, long headerOffset, RowSink sink, ref OperationMonitor monitor)
    {
        if (dictionary.GetArray(PdfName.W) is not { Count: >= 3 } w)
        {
            return false;
        }

        Span<int> widths = stackalloc int[3];

        for (var i = 0; i < 3; i++)
        {
            if (w.Resolved(i).AsInteger() is not { } width || width is < 0 or > 8)
            {
                return false;
            }

            widths[i] = (int)width;
        }

        var row = widths[0] + widths[1] + widths[2];
        var written = dictionary.Get(IndexKey);
        var index = written as PdfArray;

        if (row == 0 || (written is not null && written is not PdfNull && index is null) || (index is not null && (index.Count == 0 || index.Count % 2 != 0)))
        {
            return false;
        }

        var size = dictionary.Get(PdfName.Size).AsInteger();
        var pairs = index is null ? 1 : index.Count / 2;

        // The numbering is checked whole before a row is taken: the chain refuses a section that numbers its rows wrong.
        for (var p = 0; p < pairs; p++)
        {
            if (Pair(index, size, p) is not var (first, declared) || first < 0 || declared < 0 || first + declared > int.MaxValue)
            {
                return false;
            }
        }

        var cursor = 0;
        var rows = 0;

        for (var p = 0; p < pairs; p++)
        {
            var (first, declared) = Pair(index, size, p)!.Value;

            // Rows the data lacks are lost, as the chain reads them: no older section stands for those numbers.
            var held = Math.Min(declared, (data.Length - cursor) / row);

            if (held < declared)
            {
                sink.Lost(first + held, declared - held);
            }

            for (var number = first; number < first + held; number++)
            {
                var type = widths[0] == 0 ? 1 : Field(data, ref cursor, widths[0]);
                var second = Field(data, ref cursor, widths[1]);
                var third = Field(data, ref cursor, widths[2]);

                if (type == 0)
                {
                    sink.OfferFree((int)number, third);
                }
                else
                {
                    sink.Offer((int)number, type switch
                    {
                        1 when second >= 0 && second <= long.MaxValue - headerOffset && third is >= 0 and <= int.MaxValue
                            => XRefEntry.Regular(second + headerOffset, (int)third),
                        2 when second is >= 0 and <= int.MaxValue && third is >= 0 and <= int.MaxValue => XRefEntry.Compressed((int)second, (int)third),
                        _ => XRefEntry.Free,
                    });

                    if (!ChainTakes(type, second, third))
                    {
                        sink.Refused((int)number);
                    }
                }

                if (++rows % RowsPerCheck == 0)
                {
                    monitor.Check();
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Determines whether the opening chain takes a cross-reference stream's row of <paramref name="type"/> 1 or 2 as it is
    /// written: an offset and a generation of 0 to <see cref="PdfObjectId.MaxGeneration"/>, or an object stream's number and
    /// an index of 0 to <see cref="int.MaxValue"/>. It refuses any other such row, and reads a row of any other type, which
    /// ISO 32000-1 reserves (7.5.8.3), as a reference to the null object; each field is read as the chain reads it, its
    /// eight bytes at most unsigned, a value past <see cref="long.MaxValue"/> negative here.
    /// </summary>
    private static bool ChainTakes(long type, long second, long third) => type switch
    {
        1 => second >= 0 && third is >= 0 and <= PdfObjectId.MaxGeneration,
        2 => second is >= 1 and <= PdfObjectId.MaxNumber && third is >= 0 and <= int.MaxValue,
        _ => false,
    };

    /// <summary>The first number and count of pair <paramref name="p"/> of <paramref name="index"/>, or of <c>[0 /Size]</c>.</summary>
    private static (long First, long Count)? Pair(PdfArray? index, long? size, int p)
    {
        var first = index is null ? 0 : index.Resolved(2 * p).AsInteger();
        var count = index is null ? size : index.Resolved((2 * p) + 1).AsInteger();
        return first is { } a && count is { } b ? (a, b) : null;
    }

    /// <summary>Reads a big-endian field of <paramref name="width"/> bytes, at most eight, at <paramref name="cursor"/>.</summary>
    private static long Field(ReadOnlySpan<byte> data, ref int cursor, int width)
    {
        var value = 0L;

        for (var i = 0; i < width; i++)
        {
            value = (value << 8) | data[cursor++];
        }

        return value;
    }

    /// <summary>What becomes of an object asked for.</summary>
    private enum LookupState : byte
    {
        /// <summary>No section read has named it yet.</summary>
        Pending,

        /// <summary>A section placed it, in use, with the generation asked for.</summary>
        Found,

        /// <summary>A section freed it, gave it another generation, or could not be read.</summary>
        NotFound,
    }

    /// <summary>An object asked for: its generation, the revision asked for, and what became of it.</summary>
    private sealed class Lookup(int number, int generation, int revision)
    {
        public int Number { get; } = number;

        public int Generation { get; } = generation;

        public int Revision { get; } = revision;

        public LookupState State { get; set; }

        public XRefEntry Entry { get; set; }

        /// <summary>Gets or sets the next lookup of the same number, asked for in another revision or generation.</summary>
        public Lookup? Next { get; set; }
    }

    /// <summary>What takes the rows a section gives, one by one.</summary>
    internal abstract class RowSink
    {
        /// <summary>Takes the row a section gives <paramref name="number"/>.</summary>
        public abstract void Offer(int number, XRefEntry entry);

        /// <summary>
        /// Takes the free row a section gives <paramref name="number"/> — a classic table's <c>f</c> row, a stream's row of
        /// type 0 —, which gives <paramref name="generation"/> as the next generation of the number: as any row that places
        /// nothing, unless a sink tells the two apart.
        /// </summary>
        public virtual void OfferFree(int number, long generation) => Offer(number, XRefEntry.Free);

        /// <summary>
        /// Gets a value indicating whether the sink judges the rows of a classic table by their form: one out of its 20 bytes
        /// is then <see cref="Refused"/>, as the chain's reading of a table marks it (<see cref="PdfFileReader.IsRowInTwentyBytes"/>).
        /// </summary>
        public virtual bool JudgesRowForm => false;

        /// <summary>
        /// Takes note that the row a section gave <paramref name="number"/>, offered already, is one the opening chain refuses
        /// — a stream's row it does not take as written, or of a reserved type (<see cref="ChainTakes"/>), a table's row in use
        /// of a generation past <see cref="PdfObjectId.MaxGeneration"/> —, or a table's row out of its 20 bytes, for a sink
        /// that judges their form (<see cref="JudgesRowForm"/>): the section says what the file means too loosely for a sink
        /// that judges it.
        /// </summary>
        public virtual void Refused(int number)
        {
        }

        /// <summary>Forgets what the rows taken so far settled: a window the table outgrew is read again.</summary>
        public virtual void Undo()
        {
        }

        /// <summary>Takes the <paramref name="count"/> numbers from <paramref name="first"/> a section declares and whose rows its data lacks.</summary>
        public virtual void Lost(long first, long count)
        {
        }
    }

    /// <summary>
    /// A gap's span, where a row names it: from <see cref="Low"/> to <see cref="High"/>, both included, its first written byte
    /// <see cref="Place"/>, the oldest revision whose rows may name it, and its index among those asked.
    /// </summary>
    private readonly record struct Span(long Place, long Low, long High, int Revision, int Index);

    /// <summary>
    /// Marks in <paramref name="named"/> the gap of <paramref name="spans"/> — sorted by first byte — whose oldest revision is
    /// <paramref name="revision"/> or earlier and whose span holds the place an in-use row gives.
    /// </summary>
    private sealed class Nearness(PdfFileReader reader, Span[] spans, int revision, bool[] named) : RowSink
    {
        /// <inheritdoc/>
        public override void Offer(int number, XRefEntry entry)
        {
            if (entry.Kind != XRefEntryKind.Regular)
            {
                return;
            }

            var position = reader.PositionOf(entry);
            var low = 0;
            var high = spans.Length;

            // The first span that does not end before the row: the spans' ends ascend, and it alone is judged.
            while (low < high)
            {
                var middle = low + ((high - low) / 2);

                if (spans[middle].High < position)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            if (low < spans.Length && spans[low].Low <= position && spans[low].Revision <= revision)
            {
                named[spans[low].Index] = true;
            }
        }
    }

    /// <summary>Notes whether a row names one of <paramref name="numbers"/>: a window read again gives its rows again.</summary>
    private sealed class Naming(HashSet<int> numbers) : RowSink
    {
        /// <summary>Gets a value indicating whether a row did.</summary>
        public bool Named { get; private set; }

        /// <inheritdoc/>
        public override void Offer(int number, XRefEntry entry) => Named |= numbers.Contains(number);
    }

    /// <summary>Keeps the lowest place at or past <paramref name="from"/> a section or an in-use row gives.</summary>
    private sealed class Lowest(PdfFileReader reader, long from) : RowSink
    {
        /// <summary>Gets the lowest place found; −1 while none is.</summary>
        public long Place { get; private set; } = -1;

        /// <summary>Takes <paramref name="place"/>, a position in the file, where it lies at or past <c>from</c>.</summary>
        public void Consider(long place)
        {
            if (place >= from && (Place < 0 || place < Place))
            {
                Place = place;
            }
        }

        /// <inheritdoc/>
        public override void Offer(int number, XRefEntry entry)
        {
            if (entry.Kind == XRefEntryKind.Regular)
            {
                Consider(reader.PositionOf(entry));
            }
        }
    }

    /// <summary>
    /// Settles, from one section of <paramref name="revision"/>, the objects asked for in it or a later revision that are still
    /// pending: the first row the section gives a number is its own.
    /// </summary>
    private sealed class Settling(RevisionDefinitions owner, int revision) : RowSink
    {
        private List<Lookup>? _settled;

        public int Settled => _settled?.Count ?? 0;

        public override void Offer(int number, XRefEntry entry)
        {
            for (var lookup = owner._wanted.GetValueOrDefault(number); lookup is not null; lookup = lookup.Next)
            {
                if (lookup.State != LookupState.Pending || lookup.Revision < revision)
                {
                    continue;
                }

                var found = entry.Kind switch
                {
                    XRefEntryKind.Regular => entry.Generation == lookup.Generation,
                    XRefEntryKind.Compressed => lookup.Generation == 0,
                    _ => false,
                };
                lookup.State = found ? LookupState.Found : LookupState.NotFound;
                lookup.Entry = entry;
                (_settled ??= []).Add(lookup);
            }
        }

        public override void Lost(long first, long count)
        {
            foreach (var lookup in owner._active)
            {
                if (lookup.State == LookupState.Pending && lookup.Number >= first && lookup.Number - first < count)
                {
                    lookup.State = LookupState.NotFound;
                    (_settled ??= []).Add(lookup);
                }
            }
        }

        public override void Undo()
        {
            foreach (var lookup in _settled ?? [])
            {
                lookup.State = LookupState.Pending;
            }

            _settled = null;
        }

        /// <summary>
        /// Settles as not found every object this section might have defined and has not given a row — as the chain keeps
        /// the rows a section gave before it broke off —; the number this section settled in all.
        /// </summary>
        public int Fail()
        {
            var failed = 0;

            foreach (var lookup in owner._active)
            {
                if (lookup.State == LookupState.Pending)
                {
                    lookup.State = LookupState.NotFound;
                    failed++;
                }
            }

            // Every lookup the sections may settle is settled now: none is left for an older section to pass over.
            owner._active.Clear();
            return Settled + failed;
        }
    }
}
