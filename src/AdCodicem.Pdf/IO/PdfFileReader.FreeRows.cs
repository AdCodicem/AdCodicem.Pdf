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
    /// is decided. Where it did not, every object the rebuild defines is asked about, and the cross-reference streams the
    /// rebuild's scan found are read, newest first in the order of the file, the newest
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them — where the reading would go on past them, the guard reports
    /// <see cref="PdfDiagnosticCodes.LimitXRefSectionCount"/> at the newest stream it leaves out —; a classic table the scan found has no start it records,
    /// and frees nothing. A table is lexed as the revision history lexes one (<see cref="RevisionDefinitions.ReadTableRows"/>),
    /// within <see cref="PdfReaderLimits.MaxXRefSectionLength"/>; a stream is the object the rebuilt index serves where the
    /// section lies, read as any object is, its data decoded apart, reporting nothing and throwing at no guard
    /// (<see cref="Filters.PdfFilterPipeline.DecodeApart"/>). What a section gives is kept for the objects asked about alone,
    /// one entry each.
    /// </para>
    /// <para>
    /// A row frees only where its section lies past the definition — its header, or its object stream's for an object one
    /// holds — and the section is one the chain read soundly where it was named, outside a hybrid file (<see cref="MayFree"/>),
    /// or a stream the scan found in a file no trailer of which gives <c>/XRefStm</c> (<see cref="ScannedStreams"/>); and, for
    /// an object an object stream holds, only where the section is a stream, which a writer that writes object streams writes.
    /// A hybrid file's table, whose free rows stand for what its stream holds, frees nothing, nor its stream; nor does a stream
    /// that gives any row the chain refuses, or of a reserved type, which the chain's reading marks and a stream the scan
    /// found is judged by as it is read again. Any other row the first section past the definition gives — in use, or freed
    /// under another generation — keeps the definition.
    /// A section that does not read whole — a table whose rows break off, a stream the rebuilt index does not serve where it
    /// lies, data that lacks rows — frees nothing, and ends the reading: what it gives, and so what the older sections may
    /// still decide, is not known.
    /// </para>
    /// </remarks>
    /// <returns>The exception a guard reached reading a section held, for a document opened to throw on one; or null.</returns>
    private ExceptionDispatchInfo? FreeWhatLaterSectionsFreed()
    {
        HashSet<int>? asked = null;
        var hidden = -1L;
        _freeingIncomplete = false;
        var sections = _structure.ChainRead ? ChainSectionsAsked(out asked) : ScannedStreams(out hidden);
        ExceptionDispatchInfo? reached = null;

        if (sections.Count == 0)
        {
            return reached;
        }

        var served = ServedStreams(sections);
        var definitions = new RevisionDefinitions(this, RevisionBoundaries.Unknown);
        var sink = new FreedRows(this, asked);
        var exhausted = true;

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
                    : definitions.ReadTableRows(section.Position, sink);
            }
            catch (PdfLimitExceededException exception)
            {
                // A guard cut the section, as it does in a document opened not to throw on one: it does not read whole.
                reached ??= ExceptionDispatchInfo.Capture(exception);
                whole = false;
            }

            if (!sink.Commit(whole))
            {
                exhausted = false;
                _freeingIncomplete = true;
                break;
            }
        }

        // The reading would have gone on to the newest stream the section count's guard left out — every object the rebuild
        // defines is asked about, which none decides all of, so only a stream that does not read whole ends it early: what
        // that stream and the older ones free is not applied, which the guard reports (invariant 12).
        if (exhausted && hidden >= 0)
        {
            _freeingIncomplete = true;

            try
            {
                ReachLimit(
                    PdfLimit.XRefSectionCount,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"The rebuild's scan found more than {CountText.Of(Guard.Bound(PdfLimit.XRefSectionCount), "cross-reference stream", "cross-reference streams")}; what the older ones free was not applied."),
                    hidden);
            }
            catch (PdfLimitExceededException exception)
            {
                reached ??= ExceptionDispatchInfo.Capture(exception);
            }
        }

        // The finish read every object the scan placed, to tell the object streams: what it kept of one freed is let go.
        foreach (var number in sink.Freed)
        {
            _xref.Set(number, XRefEntry.Free);
            ForgetObject(number);
        }

        return reached;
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
                sections.Add(new SectionToRead(at + record.Padding, record.Kind == XRefSectionKind.Stream, MayFree(record)));
            }
        }

        return sections;
    }

    /// <summary>
    /// Gives the cross-reference streams the scan found, newest first, within the section count's bound: each may free unless
    /// a trailer the file gives names a stream through <c>/XRefStm</c>.
    /// </summary>
    /// <param name="hidden">
    /// Where the newest stream the bound leaves out starts; -1 when it leaves none out, or when no stream the scan found may
    /// free, and the streams left out would free nothing either.
    /// </param>
    /// <remarks>
    /// A trailer that gives <c>/XRefStm</c> makes the file a hybrid one, whose streams hold what its tables' free rows stand
    /// for: no stream the scan found frees in it, since the scan cannot tell which stream a table names — a writer's offset
    /// may name a byte or two before the header — nor a hybrid's stream from one a later update wrote alone. The merged
    /// trailer gives the key where any trailer the rebuild merged does: a cross-reference stream's dictionary gives the rebuild
    /// none of it, and a table's trailer gives every key it holds.
    /// </remarks>
    private List<SectionToRead> ScannedStreams(out long hidden)
    {
        var streams = ScannedCrossReferenceStreams;
        var bound = Guard.Bound(PdfLimit.XRefSectionCount);
        var sections = new List<SectionToRead>();
        var mayFree = _xref.Trailer.GetRaw(PdfName.XRefStm) is null;

        for (var s = streams.Count - 1; s >= 0 && streams.Count - s <= bound; s--)
        {
            sections.Add(new SectionToRead(streams[s], Stream: true, mayFree));
        }

        hidden = mayFree && streams.Count > bound ? streams[streams.Count - 1 - bound] : -1;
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
    /// <param name="MayFree">Whether its free rows may free an object: read soundly by the chain where named, outside a hybrid file, or a stream the scan found outside one.</param>
    private readonly record struct SectionToRead(long Position, bool Stream, bool MayFree);

    /// <summary>
    /// Takes the rows of the sections <see cref="FreeWhatLaterSectionsFreed"/> reads, newest first, and keeps the numbers the
    /// first row past their definition frees.
    /// </summary>
    /// <param name="reader">The reader whose rebuilt index holds the definitions.</param>
    /// <param name="asked">The numbers asked about; null for every number the rebuilt index defines.</param>
    private sealed class FreedRows(PdfFileReader reader, HashSet<int>? asked) : RevisionDefinitions.RowSink
    {
        private readonly HashSet<int> _decided = new(SeededComparer.Instance);
        private readonly List<(int Number, bool Frees)> _pending = [];
        private long _position;
        private bool _stream;
        private bool _mayFree;
        private bool _lost;
        private bool _refused;

        /// <summary>Gets the numbers to free.</summary>
        public List<int> Freed { get; } = [];

        /// <summary>Gets how many of the numbers asked about are not decided yet; <see cref="int.MaxValue"/> where every one is asked.</summary>
        public int Undecided => asked is null ? int.MaxValue : asked.Count - _decided.Count;

        /// <summary>Starts the section whose first token lies at <paramref name="position"/>.</summary>
        public void Begin(long position, bool stream, bool mayFree)
        {
            _position = position;
            _stream = stream;
            _mayFree = mayFree;
            _lost = false;
            _refused = false;
            _pending.Clear();
        }

        /// <summary>
        /// Ends the section: each number it gave a row is decided, by the first row it gave, and freed where that row frees it,
        /// the section read <paramref name="whole"/>, no row lost, and no row refused or of a reserved type
        /// (<see cref="Refused"/>).
        /// </summary>
        /// <returns>Whether the section read whole, no row lost: what it gives is known.</returns>
        public bool Commit(bool whole)
        {
            var known = whole && !_lost;

            foreach (var (number, free) in _pending)
            {
                if (_decided.Add(number) && free && known && !_refused)
                {
                    Freed.Add(number);
                }
            }

            return known;
        }

        /// <inheritdoc/>
        public override void Offer(int number, XRefEntry entry)
        {
            if (Before(number, out _, out _))
            {
                _pending.Add((number, false));
            }
        }

        /// <inheritdoc/>
        public override void OfferFree(int number, long generation)
        {
            if (Before(number, out var defined, out var compressed))
            {
                _pending.Add((number, _mayFree && generation == defined + 1L && (_stream || !compressed)));
            }
        }

        /// <inheritdoc/>
        public override void Undo() => _pending.Clear();

        /// <inheritdoc/>
        public override void Lost(long first, long count) => _lost = true;

        /// <inheritdoc/>
        /// <remarks>
        /// The chain's own reading of a section marks such a row too (<see cref="MayFree"/>); a stream the scan found has no
        /// reading of the chain's, and is judged by its rows here.
        /// </remarks>
        public override void Refused(int number) => _refused = true;

        /// <summary>
        /// Determines whether <paramref name="number"/> is asked about, not decided yet, and defined by the rebuilt index before
        /// the section, and gives that definition's generation and whether an object stream holds it.
        /// </summary>
        private bool Before(int number, out int generation, out bool compressed)
        {
            generation = 0;
            compressed = false;
            return number > 0 && (asked?.Contains(number) ?? true) && !_decided.Contains(number) &&
                reader.RebuiltDefinition(number, out generation, out compressed) < _position;
        }
    }
}
