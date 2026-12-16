using System.Globalization;
using System.Runtime.ExceptionServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

internal sealed partial class PdfFileReader
{
    /// <summary>
    /// Frees in a rebuilt index each object a later update deleted (#813): the newest cross-reference section that gives the
    /// object a row past the definition the rebuild took frees it, read whole, under the next generation of that definition —
    /// ISO 32000-1 has a deletion write it so (7.5.4). The object's header stays in the file, which the scan found; the update
    /// that deleted it is what the file means.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Where the chain gave the index, only the objects its index frees and the rebuild defines are asked about — where there
    /// are none, nothing is read —, and the sections the chain found are read again, newest first as it read them, until each
    /// is decided. Where it did not, every object the rebuild defines is asked about, and the sections the rebuild's scan found
    /// are read — the classic tables by their <c>xref</c> keyword (<see cref="ScannedTables"/>, #815), the cross-reference
    /// streams by their header —, newest first in the order of the file, the newest
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them: where the reading would go on past them, the guard reports
    /// <see cref="PdfDiagnosticCode.LimitXRefSectionCount"/> at the newest section it leaves out. A table is lexed as the
    /// revision history lexes one (<see cref="RevisionDefinitions.ReadTableRows"/>), within
    /// <see cref="PdfReaderLimits.MaxXRefSectionLength"/>, which a table the scan found reports
    /// (<see cref="PdfDiagnosticCode.LimitXRefSectionLength"/>) where it cuts it, read up to the newer section at most
    /// (<see cref="ReadTableAgain"/>); a stream is the object the rebuilt index
    /// serves where the section lies, read as any object is, its data decoded apart, reporting nothing and throwing at no
    /// guard (<see cref="Filters.PdfFilterPipeline.DecodeApart"/>). What a section gives is kept for the objects asked about
    /// alone, one entry each.
    /// </para>
    /// <para>
    /// A row frees only where its section lies past the definition — its header, or its object stream's for an object one
    /// holds — and the section is one the chain read soundly where it was named, outside a hybrid file (<see cref="MayFree"/>),
    /// or one the scan found in a file no trailer of which gives <c>/XRefStm</c> (<see cref="ScannedSections"/>); and, for
    /// an object an object stream holds, only where the section is a stream, which a writer that writes object streams writes.
    /// A hybrid file's table, whose free rows stand for what its stream holds, frees nothing, nor its stream; nor does a section
    /// that gives any row the chain refuses, or of a reserved type, or a table any row out of its 20 bytes, which the chain's
    /// reading marks and a section the scan found is judged by as it is read again (<see cref="RevisionDefinitions.RowSink.Refused"/>);
    /// nor a table the scan found whose <c>trailer</c> keyword no dictionary follows, read within
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> — past it, the guard is reported
    /// (<see cref="PdfDiagnosticCode.LimitTrailer"/>) and the table does not read whole —, or one that gives
    /// <c>/XRefStm</c> (<see cref="ScannedTrailerSound"/>). Any other row the first section past the definition gives — in
    /// use, or freed under another generation — keeps the definition.
    /// A section that does not read whole — a table whose rows break off, a stream the rebuilt index does not serve where it
    /// lies, data that lacks rows — frees nothing, and ends the reading: what it gives, and so what the older sections may
    /// still decide, is not known.
    /// </para>
    /// <para>
    /// The rebuild knows all that the updates deleted (<see cref="FreeingIncomplete"/> false) only where the reading went
    /// through every section — or, where the chain gave no index, the scan found a single revision, which no update follows —,
    /// no row the first section past a definition gives under its next generation was kept from freeing it, and, where the
    /// chain gave no index, every <c>trailer</c> keyword the scan met ends a table read whole: a table the scan could not find
    /// frees nothing.
    /// </para>
    /// </remarks>
    /// <returns>The exception a guard reached reading a section held, for a document opened to throw on one; or null.</returns>
    private ExceptionDispatchInfo? FreeWhatLaterSectionsFreed()
    {
        HashSet<int>? asked = null;
        var hidden = -1L;
        var leftOut = false;
        _freeingIncomplete = false;
        var sections = _structure.ChainRead ? ChainSectionsAsked(out asked) : ScannedSections(out leftOut, out hidden);
        ExceptionDispatchInfo? reached = null;

        // Where the chain gave the index and frees nothing the rebuild defines, nothing is asked about.
        if (_structure.ChainRead && sections.Count == 0)
        {
            return reached;
        }

        var served = ServedStreams(sections);
        var definitions = new RevisionDefinitions(this, RevisionBoundaries.Unknown);
        var sink = new FreedRows(this, asked, asked is null ? _xref.SlotCount : 0);
        var exhausted = true;
        var trailersEnded = 0;

        // A table the scan found is read up to the newer section read before it at most, which a table's rows and trailer
        // precede in any file: the tables the scan takes in data whose length it cannot confirm, or a comment there, may
        // otherwise share their rows and their trailer, each lexing them all again (#815). So no two tables read whole end at
        // one trailer keyword.
        var newer = long.MaxValue;

        foreach (var section in sections)
        {
            if (sink.Undecided == 0)
            {
                break;
            }

            sink.Begin(section.Position, section.Stream, section.MayFree);
            bool whole;

            try
            {
                whole = section.Stream
                    ? served.TryGetValue(section.Position, out var number) && GetIndexedObject(number) is PdfStream stream &&
                        RevisionDefinitions.ReadStreamRows(this, stream, sink, apart: true)
                    : ReadTableAgain(definitions, section, sink, section.Scanned ? newer : long.MaxValue, ref trailersEnded);
            }
            catch (PdfLimitExceededException exception)
            {
                // A guard cut the section, as it does in a document opened not to throw on one: it does not read whole.
                reached ??= ExceptionDispatchInfo.Capture(exception);
                whole = false;
            }

            newer = section.Position;

            // Where the scan found one revision, no update deleted anything a section that does not read whole may hold back.
            if (!sink.Commit(whole))
            {
                exhausted = false;
                _freeingIncomplete = _structure.ChainRead || ScannedPastOneRevision();
                break;
            }
        }

        // The reading would have gone on to the newest section the section count's guard left out — every object the rebuild
        // defines is asked about, which none decides all of, so only a section that does not read whole ends it early: what
        // that section and the older ones free is not applied, which the guard reports where they may free (invariant 12).
        // In a hybrid file they free nothing, but what they delete, which the sections read would have withheld, is unknown.
        if (exhausted && leftOut)
        {
            _freeingIncomplete = true;

            try
            {
                if (hidden >= 0)
                {
                    ReachLimit(
                        PdfLimit.XRefSectionCount,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The rebuild's scan found more than {CountText.Of(Guard.Bound(PdfLimit.XRefSectionCount), "cross-reference section", "cross-reference sections")}; what the older ones free was not applied."),
                        hidden);
                }
            }
            catch (PdfLimitExceededException exception)
            {
                reached ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        // A trailer keyword no table read whole ends at is a table the scan could not find, whose free rows are not known — in a
        // file of more than one revision, where an update may have deleted something.
        if (!_structure.ChainRead && exhausted && !leftOut && trailersEnded < ScannedTrailerKeywords.Count && ScannedPastOneRevision())
        {
            _freeingIncomplete = true;
        }

        _freeingIncomplete |= sink.Withheld;

        // The finish read every object the scan placed, to tell the object streams: what it kept of one freed is let go.
        foreach (var number in sink.Freed)
        {
            _xref.Set(number, XRefEntry.Free);
            ForgetObject(number);
        }

        return reached;
    }

    /// <summary>
    /// Reads again into <paramref name="sink"/> the classic table <paramref name="section"/> names, as
    /// <see cref="FreeWhatLaterSectionsFreed"/> says: false where it does not read whole. A table the scan found is read up
    /// to <paramref name="until"/> at most, judged by the form of its rows, cut by
    /// <see cref="PdfReaderLimits.MaxXRefSectionLength"/> reported, its trailer read (<see cref="ScannedTrailerSound"/>),
    /// and counted in <paramref name="trailersEnded"/> where it ends at a <c>trailer</c> keyword the scan met; an <c>xref</c>
    /// keyword a word follows where a subsection's first number or count would is no table, and gives nothing
    /// (<see cref="RevisionDefinitions.TableRead.NoTable"/>) — a table whose numbering is damaged so still leaves the
    /// trailer keyword it ends at to no table, which the reading counts.
    /// </summary>
    /// <param name="definitions">Lexes the table.</param>
    /// <param name="section">The table.</param>
    /// <param name="sink">Takes its rows.</param>
    /// <param name="until">Where the newer section read before it starts; <see cref="long.MaxValue"/> for the newest, or one the chain found.</param>
    /// <param name="trailersEnded">How many <c>trailer</c> keywords the scan met a table read whole ends at.</param>
    /// <exception cref="PdfLimitExceededException">A guard cut a table the scan found, and the document was opened to throw on one.</exception>
    private bool ReadTableAgain(RevisionDefinitions definitions, SectionToRead section, FreedRows sink, long until, ref int trailersEnded)
    {
        using var window = definitions.ReadTableRows(section.Position, sink, out var read, out var trailerEnd, until);

        if (!section.Scanned)
        {
            return read == RevisionDefinitions.TableRead.Whole;
        }

        switch (read)
        {
            case RevisionDefinitions.TableRead.NoTable:
                return true;
            case RevisionDefinitions.TableRead.Unreadable:
                return false;
            case RevisionDefinitions.TableRead.Cut:
                if (!ChainCutTableAt(section.Position))
                {
                    ReachLimit(
                        PdfLimit.XRefSectionLength,
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"The cross-reference table the rebuild's scan found runs past {PdfLimitGuard.FormatLength(_guard.Bound(PdfLimit.XRefSectionLength))}; what it and the older sections free was not applied."),
                        section.Position);
                }

                return false;
        }

        var keyword = window.Offset + trailerEnd;

        if (_scannedTrailerKeywords?.BinarySearch(keyword) >= 0)
        {
            trailersEnded++;
        }

        // In a hybrid file, the table frees nothing whatever its trailer holds.
        if (!section.MayFree)
        {
            return true;
        }

        switch (ScannedTrailerSound(window, trailerEnd, until))
        {
            case null:
                ReachLimit(
                    PdfLimit.Trailer,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The trailer of the cross-reference table the rebuild's scan found at offset {section.Position} runs past {PdfLimitGuard.FormatLength(_guard.Bound(PdfLimit.Trailer))}; what the table and the older sections free was not applied."),
                    keyword - TrailerKeyword.Length);
                return false;
            case false:
                sink.Unsound();
                break;
        }

        return true;
    }

    /// <summary>
    /// Determines whether the chain read the table whose <c>xref</c> keyword starts at <paramref name="keyword"/>, and a guard
    /// cut it: the chain reported <see cref="PdfReaderLimits.MaxXRefSectionLength"/> where the table was named, reading from
    /// the same keyword under the same bound, and the rebuild reading the table again reports it no more. A table whose
    /// trailer alone a guard cut gives the chain its rows, and an index: the rebuild then reads the chain's sections.
    /// </summary>
    private bool ChainCutTableAt(long keyword)
    {
        foreach (var record in _structure.Sections)
        {
            if (record.Kind == XRefSectionKind.Table && record.CutByLimit &&
                PositionOf(record.Offset) is >= 0 and < long.MaxValue and var at && at + record.Padding == keyword)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether the <c>trailer</c> keyword that ends at <paramref name="trailerEnd"/> in <paramref name="window"/>,
    /// that of a table the scan found, is followed by a dictionary that gives no <c>/XRefStm</c>, as the chain reads a
    /// table's trailer: from the bytes the table's window holds, or, where they cut it short of
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/>, from a window of that length, ending at <paramref name="until"/> at
    /// most. Null where the guard cuts it; false where it runs on to <paramref name="until"/>, into a newer section.
    /// </summary>
    /// <param name="window">The table's window, from its keyword on.</param>
    /// <param name="trailerEnd">Where in <paramref name="window"/> the keyword ends.</param>
    /// <param name="until">Where the newer section read before the table starts; <see cref="long.MaxValue"/> for the newest.</param>
    private bool? ScannedTrailerSound(in PdfWindow window, int trailerEnd, long until)
    {
        var bound = _guard.Bound(PdfLimit.Trailer);
        var position = window.Offset + trailerEnd;
        var end = Math.Min(until, _source.Length);
        var held = window.Memory[trailerEnd..];

        // Only the end of the file's data ends a dictionary the bytes leave open, as the chain reads one there.
        if (Parse(held.Length > bound ? held[..bound] : held, position, held.Length <= bound && position + held.Length >= _source.Length, out var parsed))
        {
            return Judge(parsed);
        }

        // A dictionary the newer section closes off at the bound's last byte runs into it, which a larger bound would not change.
        if (held.Length > bound)
        {
            return null;
        }

        if (position + held.Length >= end)
        {
            return false;
        }

        var asked = (int)Math.Min(bound, end - position);
        using var again = _source.GetWindow(position, asked);

        if (Parse(again.Memory, position, again.Length < asked || position + again.Length >= _source.Length, out parsed))
        {
            return Judge(parsed);
        }

        return asked == bound ? null : false;

        bool Parse(ReadOnlyMemory<byte> bytes, long at, bool endsData, out PdfObject value)
        {
            var parser = new PdfObjectParser(bytes, at, _referenceSource, null, endsData: endsData, fileEdge: this, readsStreams: false, maxDepth: MaxNestingDepth);
            value = parser.ParseObject();
            return !parser.IsTruncated || endsData;
        }

        static bool Judge(PdfObject value) => value is PdfDictionary trailer && trailer.GetRaw(PdfName.XRefStm) is null;
    }

    /// <summary>
    /// Determines whether the last rebuild's scan found more than one revision. A revision writes a classic table and its
    /// trailer, or a cross-reference stream — both in a hybrid file, whose streams are counted with its tables —; a linearized
    /// file's first-page section and its main one are one (<see cref="IsFirstPageSection"/>). In a file of one, no update
    /// deleted anything.
    /// </summary>
    private bool ScannedPastOneRevision()
    {
        var tables = Math.Max(ScannedTrailerKeywords.Count, ScannedTables.Count);
        var streams = ScannedCrossReferenceStreams.Count;
        var sections = _xref.Trailer.GetRaw(PdfName.XRefStm) is null ? tables + streams : Math.Max(tables, streams);

        if (sections != 2)
        {
            return sections > 2;
        }

        var oldest = Math.Min(ScannedTables.Count > 0 ? ScannedTables[0] : long.MaxValue, streams > 0 ? ScannedCrossReferenceStreams[0] : long.MaxValue);
        return !IsFirstPageSection(oldest);
    }

    /// <summary>
    /// How many bytes from its header a linearization dictionary is looked for in: its keys are seven numbers and an array of
    /// two or four (ISO 32000-1, Annex F, Table F.1), which a writer writes in a hundred or two. One written longer is not
    /// told, and its file counted as two revisions, which only keeps the orphaned-page sweep from judging it.
    /// </summary>
    private const int LinearizationLookahead = 1024;

    /// <summary>
    /// Determines whether the section the scan found at <paramref name="oldest"/>, the oldest, is a linearized file's
    /// first-page section: one object alone is defined before it, a dictionary that gives <c>/Linearized</c> a number among
    /// its keys, as a linearized file writes its first object (ISO 32000-1, Annex F), within the
    /// <see cref="LinearizationLookahead"/> bytes from its header.
    /// </summary>
    private bool IsFirstPageSection(long oldest)
    {
        var first = long.MaxValue;

        foreach (var (_, entry) in _xref)
        {
            if (entry.Kind == XRefEntryKind.Regular && PositionOf(entry) is var position && position < oldest)
            {
                if (first != long.MaxValue)
                {
                    return false;
                }

                first = position;
            }
        }

        if (first == long.MaxValue)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[LinearizationLookahead];
        var lexer = new PdfLexer(bytes[.._source.Fill(first, bytes[..(int)Math.Min(bytes.Length, _source.Length - first)])]);

        if (lexer.Read().Kind != PdfTokenKind.Integer || lexer.Read().Kind != PdfTokenKind.Integer || !lexer.Read().IsKeyword(ObjKeyword) ||
            lexer.Read().Kind != PdfTokenKind.DictionaryStart)
        {
            return false;
        }

        // The dictionary's own keys lie at its first depth; the bytes read end the walk. The token after /Linearized, a number
        // or not, takes its turn in the walk, so that a container it opens or closes keeps the depth.
        var depth = 1;
        var linearized = false;

        while (true)
        {
            var token = lexer.Read();

            if (linearized && token.Kind is PdfTokenKind.Integer or PdfTokenKind.Real)
            {
                return true;
            }

            linearized = false;

            switch (token.Kind)
            {
                case PdfTokenKind.EndOfInput:
                    return false;
                case PdfTokenKind.DictionaryStart or PdfTokenKind.ArrayStart:
                    depth++;
                    break;
                case PdfTokenKind.DictionaryEnd or PdfTokenKind.ArrayEnd:
                    if (--depth == 0)
                    {
                        return false;
                    }

                    break;
                case PdfTokenKind.Name when depth == 1 && token.Text.SequenceEqual("Linearized"u8):
                    linearized = true;
                    break;
            }
        }
    }

    /// <summary>
    /// Gives the sections the chain found, newest first, and in <paramref name="asked"/> the numbers the chain's index frees
    /// that the rebuilt index defines; no section where there are none.
    /// </summary>
    private List<SectionToRead> ChainSectionsAsked(out HashSet<int>? asked)
    {
        asked = null;
        var sections = new List<SectionToRead>();

        if (_chainIndex is not { } chain)
        {
            return sections;
        }

        foreach (var (number, entry) in _xref)
        {
            if (entry.Kind != XRefEntryKind.Free && chain.TryGet(number, out var row) && row.Kind == XRefEntryKind.Free)
            {
                (asked ??= new(SeededComparer.Instance)).Add(number);
            }
        }

        if (asked is null)
        {
            return sections;
        }

        foreach (var record in _structure.Sections)
        {
            if (record.State is XRefSectionState.Read or XRefSectionState.Relocated && record.Kind != XRefSectionKind.Unknown &&
                PositionOf(record.Offset) is >= 0 and < long.MaxValue and var at)
            {
                sections.Add(new SectionToRead(at + record.Padding, record.Kind == XRefSectionKind.Stream, MayFree(record), Scanned: false));
            }
        }

        return sections;
    }

    /// <summary>
    /// Gives the sections the scan found, newest first — the classic tables by their <c>xref</c> keyword, the
    /// cross-reference streams by their header, in the order of the file —, within the section count's bound: each may free
    /// unless a trailer the file gives names a stream through <c>/XRefStm</c>.
    /// </summary>
    /// <param name="leftOut">Whether the bound leaves out any section.</param>
    /// <param name="hidden">
    /// Where the newest section the bound leaves out starts; -1 when it leaves none out, or when no section the scan found
    /// may free, and the sections left out would free nothing either.
    /// </param>
    /// <remarks>
    /// A trailer that gives <c>/XRefStm</c> makes the file a hybrid one, whose streams hold what its tables' free rows stand
    /// for: no section the scan found frees in it, since the scan cannot tell which stream a table names — a writer's offset
    /// may name a byte or two before the header — nor a hybrid's stream from one a later update wrote alone. The merged
    /// trailer gives the key where any trailer the rebuild merged does: a cross-reference stream's dictionary gives the rebuild
    /// none of it, and a table's trailer gives every key it holds.
    /// </remarks>
    private List<SectionToRead> ScannedSections(out bool leftOut, out long hidden)
    {
        var streams = ScannedCrossReferenceStreams;
        var tables = ScannedTables;
        var bound = Guard.Bound(PdfLimit.XRefSectionCount);
        var sections = new List<SectionToRead>();
        var mayFree = _xref.Trailer.GetRaw(PdfName.XRefStm) is null;
        var (s, t) = (streams.Count - 1, tables.Count - 1);

        while ((s >= 0 || t >= 0) && sections.Count < bound)
        {
            sections.Add(s >= 0 && (t < 0 || streams[s] > tables[t])
                ? new SectionToRead(streams[s--], Stream: true, mayFree, Scanned: true)
                : new SectionToRead(tables[t--], Stream: false, mayFree, Scanned: true));
        }

        leftOut = s >= 0 || t >= 0;
        hidden = mayFree && leftOut ? Math.Max(s >= 0 ? streams[s] : -1, t >= 0 ? tables[t] : -1) : -1;
        return sections;
    }

    /// <summary>Gives, by where it lies, the number of each stream among <paramref name="sections"/> the rebuilt index serves there.</summary>
    private Dictionary<long, int> ServedStreams(List<SectionToRead> sections)
    {
        var served = new Dictionary<long, int>(SeededComparer.Instance);

        foreach (var section in sections)
        {
            if (section.Stream)
            {
                served[section.Position] = 0;
            }
        }

        if (served.Count == 0)
        {
            return served;
        }

        foreach (var (number, entry) in _xref)
        {
            if (entry.Kind == XRefEntryKind.Regular && PositionOf(entry) is var position && served.ContainsKey(position))
            {
                served[position] = number;
            }
        }

        return served;
    }

    /// <summary>
    /// Determines whether the free rows of <paramref name="record"/>, a section the chain found, may free an object: read
    /// where it was named, not relocated, soundly — no fault, no row refused, reserved, of the wrong width or left to a
    /// guard, no number refused, no subsection unknown, nothing cut, its rows confirmed — and no hybrid file's — neither a
    /// table whose trailer gives <c>/XRefStm</c>, whose free rows stand for what its stream holds, nor that stream —, its
    /// trailer read. A section the reader had to correct says what the file means too loosely to take an object away.
    /// </summary>
    private static bool MayFree(XRefSectionRecord record) =>
        record.State == XRefSectionState.Read && record.Fault is null && record.RefusedRow is null && record.ReservedRow is null
        && !record.Incomplete && !record.SubsectionsUnknown && !record.CutByLimit && !record.CutByValue && !record.RowsLeftToGuard
        && !record.NumbersRefused && !record.RowsRefusedBefore && record.WidthWrongRows == 0 && !record.Unconfirmed
        && record.NamedBy != "/XRefStm" && record.Trailer is { } trailer && trailer.GetRaw(PdfName.XRefStm) is null;

    /// <summary>
    /// Gives where the rebuilt index's definition of <paramref name="number"/> lies — its header, or its object stream's for
    /// one that stream holds, whose generation is 0 —; <see cref="long.MaxValue"/> where it holds none in use, or one placed
    /// nowhere.
    /// </summary>
    private long RebuiltDefinition(int number, out int generation, out bool compressed)
    {
        generation = 0;
        compressed = false;

        if (!_xref.TryGet(number, out var entry))
        {
            return long.MaxValue;
        }

        switch (entry.Kind)
        {
            case XRefEntryKind.Regular:
                generation = entry.Generation;
                return PositionOf(entry);
            case XRefEntryKind.Compressed:
                compressed = true;
                return _xref.TryGet(entry.ObjectStreamNumber, out var holder) && holder.Kind == XRefEntryKind.Regular ? PositionOf(holder) : long.MaxValue;
            default:
                return long.MaxValue;
        }
    }

    /// <summary>A section <see cref="FreeWhatLaterSectionsFreed"/> reads.</summary>
    /// <param name="Position">Where its first token lies in the file: its <c>xref</c> keyword, or its stream's header.</param>
    /// <param name="Stream">Whether it is a cross-reference stream.</param>
    /// <param name="MayFree">Whether its free rows may free an object: read soundly by the chain where named, outside a hybrid file, or a section the scan found outside one.</param>
    /// <param name="Scanned">Whether the scan found it, where the chain gave no index: no reading of the chain's judged it.</param>
    private readonly record struct SectionToRead(long Position, bool Stream, bool MayFree, bool Scanned);

    /// <summary>
    /// Takes the rows of the sections <see cref="FreeWhatLaterSectionsFreed"/> reads, newest first, and keeps the numbers the
    /// first row past their definition frees, and whether such a row, which deletes the definition, was kept from freeing it.
    /// </summary>
    /// <param name="reader">The reader whose rebuilt index holds the definitions.</param>
    /// <param name="asked">The numbers asked about; null for every number the rebuilt index defines.</param>
    /// <param name="slots">How many numbers, from 0, are decided a bit each: those the rebuilt index finds in a slot, where every number is asked about.</param>
    private sealed class FreedRows(PdfFileReader reader, HashSet<int>? asked, int slots) : RevisionDefinitions.RowSink
    {
        /// <summary>The numbers decided past <see cref="_decidedBits"/>.</summary>
        private HashSet<int>? _decidedBeyond;

        /// <summary>
        /// The numbers decided below <c>slots</c>: a bit each, as the rebuilt index's own slots are a dense run of its numbers,
        /// so that a sound file's table read again costs an eighth of a byte a number rather than a set's entry (#815); made
        /// as the first section begins, so that a rebuild that reads none makes nothing.
        /// </summary>
        private ulong[] _decidedBits = [];

        private int _decidedCount;
        private readonly List<(int Number, bool Deletes, bool Frees)> _pending = [];
        private long _position;
        private bool _stream;
        private bool _mayFree;
        private bool _lost;
        private bool _refused;

        /// <summary>Gets the numbers to free.</summary>
        public List<int> Freed { get; } = [];

        /// <summary>
        /// Gets a value indicating whether the first row past a definition a section gave freed it under its next generation, and
        /// the section was kept from freeing it: a deletion the rebuilt index does not apply.
        /// </summary>
        public bool Withheld { get; private set; }

        /// <inheritdoc/>
        /// <remarks>
        /// The chain's own reading of a table marks such a row (<see cref="MayFree"/>); a table the scan found has no reading of
        /// the chain's, and is judged by its rows here.
        /// </remarks>
        public override bool JudgesRowForm => true;

        /// <summary>Gets how many of the numbers asked about are not decided yet; <see cref="int.MaxValue"/> where every one is asked.</summary>
        public int Undecided => asked is null ? int.MaxValue : asked.Count - _decidedCount;

        /// <summary>Starts the section whose first token lies at <paramref name="position"/>.</summary>
        public void Begin(long position, bool stream, bool mayFree)
        {
            _position = position;
            _stream = stream;
            _mayFree = mayFree;
            _lost = false;
            _refused = false;
            _pending.Clear();

            if (_decidedBits.Length == 0 && slots > 0)
            {
                _decidedBits = new ulong[(slots + 63L) >> 6];
            }
        }

        /// <summary>
        /// Ends the section: each number it gave a row is decided, by the first row it gave, and freed where that row frees it,
        /// the section read <paramref name="whole"/>, no row lost, and the section sound — no row refused, of a reserved type or
        /// out of its 20 bytes (<see cref="Refused"/>), no trailer found wanting (<see cref="Unsound"/>). A row that deletes the
        /// definition and does not free it is withheld (<see cref="Withheld"/>).
        /// </summary>
        /// <returns>Whether the section read whole, no row lost: what it gives is known.</returns>
        public bool Commit(bool whole)
        {
            var known = whole && !_lost;

            foreach (var (number, deletes, frees) in _pending)
            {
                if (!Decide(number) || !deletes)
                {
                    continue;
                }

                if (frees && known && !_refused)
                {
                    Freed.Add(number);
                }
                else
                {
                    Withheld = true;
                }
            }

            return known;
        }

        /// <summary>
        /// Takes note that the section says what the file means too loosely to take an object away, as a row
        /// <see cref="Refused"/> does: a table the scan found whose trailer is no dictionary, or names a stream through
        /// <c>/XRefStm</c>.
        /// </summary>
        public void Unsound() => _refused = true;

        /// <inheritdoc/>
        public override void Offer(int number, XRefEntry entry)
        {
            if (Before(number, out _, out _))
            {
                _pending.Add((number, false, false));
            }
        }

        /// <inheritdoc/>
        public override void OfferFree(int number, long generation)
        {
            if (Before(number, out var defined, out var compressed))
            {
                var deletes = generation == defined + 1L;
                _pending.Add((number, deletes, deletes && _mayFree && (_stream || !compressed)));
            }
        }

        /// <inheritdoc/>
        public override void Undo() => _pending.Clear();

        /// <inheritdoc/>
        public override void Lost(long first, long count) => _lost = true;

        /// <inheritdoc/>
        /// <remarks>
        /// The chain's own reading of a section marks such a row too (<see cref="MayFree"/>); a section the scan found has no
        /// reading of the chain's, and is judged by its rows here.
        /// </remarks>
        public override void Refused(int number) => _refused = true;

        /// <summary>Determines whether <paramref name="number"/>, above 0, is decided.</summary>
        private bool IsDecided(int number) =>
            number < (long)_decidedBits.Length << 6
                ? (_decidedBits[number >> 6] & (1UL << number)) != 0
                : _decidedBeyond?.Contains(number) == true;

        /// <summary>Decides <paramref name="number"/>, above 0: false where it was decided already.</summary>
        private bool Decide(int number)
        {
            if (number < (long)_decidedBits.Length << 6)
            {
                ref var word = ref _decidedBits[number >> 6];
                var bit = 1UL << number;

                if ((word & bit) != 0)
                {
                    return false;
                }

                word |= bit;
            }
            else if (!(_decidedBeyond ??= new HashSet<int>(SeededComparer.Instance)).Add(number))
            {
                return false;
            }

            _decidedCount++;
            return true;
        }

        /// <summary>
        /// Determines whether <paramref name="number"/> is asked about, not decided yet, and defined by the rebuilt index before
        /// the section, and gives that definition's generation and whether an object stream holds it.
        /// </summary>
        private bool Before(int number, out int generation, out bool compressed)
        {
            generation = 0;
            compressed = false;
            return number > 0 && (asked?.Contains(number) ?? true) && !IsDecided(number) &&
                reader.RebuiltDefinition(number, out generation, out compressed) < _position;
        }
    }
}
