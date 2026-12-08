using System.Collections;

namespace AdCodicem.Pdf.Diagnostics;

/// <summary>
/// Collects what the library noticed while working on a document.
/// </summary>
/// <remarks>
/// <para>
/// Diagnostics are returned, not logged: they are part of the result, so they can be inspected,
/// serialized and asserted on in tests. A malformed file that the reader repaired is a normal outcome,
/// not an exception — but it is never a silent one.
/// </para>
/// <para>
/// A document's record grows as the document is read, after opening too: an enumeration gives the entries recorded when
/// it began, and the next one those recorded since, while <see cref="Count"/>, the indexer, <see cref="SuppressedCount"/>,
/// <see cref="HasRepairs"/>, <see cref="HasWarnings"/>, <see cref="HasConformanceLoss"/> and <see cref="Contains(string)"/>
/// answer, each as it says, for what was recorded so far (#167).
/// </para>
/// <para>
/// The record keeps at most <see cref="Capacity"/> entries. What still answers for those it drops is said by each member:
/// <see cref="Contains(string)"/> and the <c>Has</c> properties do, as a validation report's counts do (#169).
/// </para>
/// </remarks>
public sealed class PdfDiagnostics : IReadOnlyList<PdfDiagnostic>
{
    private readonly List<PdfDiagnostic> _entries = [];
    private int _suppressed;
    private int _limits;

    /// <summary>
    /// How many of the entries <see cref="Capacity"/> dropped were guards' <c>limit.*</c> reports, each copy counted as
    /// <see cref="SuppressedCount"/> counts it, so that a rollback that keeps the guards counts these, and no other, as left
    /// out still (<see cref="RollBackBesideLimits"/>).
    /// </summary>
    private int _limitsSuppressed;

    /// <summary>
    /// The reports decoding a stream moved into this instance, each with how many copies of it this instance holds, so that a
    /// stream decoded again adds none it holds already (#144); null until a decoding reports. They are entries held, so
    /// they are at most <see cref="Capacity"/>.
    /// </summary>
    private Dictionary<PdfDiagnostic, int>? _decodingReports;

    /// <summary>Where a decoding of a stream reports before its reports are moved here; null until a stream is decoded.</summary>
    private PdfDiagnostics? _decodings;

    /// <summary>
    /// The severity and code of the entries <see cref="Capacity"/> dropped, so that <see cref="Contains(string)"/> and the
    /// <c>Has</c> properties answer for them too; null until an entry is dropped. A pair is noted when it is not noted already
    /// past <see cref="_droppedFrom"/>. On an instance kept as it is, the note holds a pair per severity and code dropped, the
    /// codes the library reports being constants. On one kept in another, it holds a pair at most once for each mark still
    /// open, and once before the first: a mark closed for good — moved from, or rolled back to and not used again — gives
    /// back the window the enclosing mark looked in (<see cref="PdfDiagnosticsMark.DroppedFrom"/>), so that the pairs an
    /// attempt noted before a nested one are not noted again after it, however many nested ones it makes (#385).
    /// </summary>
    private List<(PdfDiagnosticSeverity Severity, string Code)>? _dropped;

    /// <summary>
    /// Where <see cref="_dropped"/> is looked in before a pair is noted. It stays 0 on an instance kept as it is, whose marks
    /// are not all closed, so that the note does not grow with them; there, a rollback keeps exactly the pairs dropped before
    /// its mark, the first drop of each being noted. On an instance kept in another, every mark is closed by a rollback or a
    /// move, and this is where the note stood when the innermost mark still open was taken: past any mark still open lie the
    /// pairs dropped since it, each of them, which a move takes into the instance it keeps them in (#169). A mark taken moves
    /// it to the note's end, a mark closed for good moves it back to where it stood before that mark, and a retry that rolls
    /// back to its mark and goes on using it puts it at that mark's start (<see cref="RollBackToRetry"/>).
    /// </summary>
    private int _droppedFrom;

    /// <summary>
    /// Gets the largest number of entries kept. A pathological file can produce an unbounded
    /// number of observations; beyond this limit they are counted in <see cref="SuppressedCount"/>, not stored, and still
    /// answer <see cref="Contains(string)"/>. Defaults to 1,000; zero keeps none.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int Capacity
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value, nameof(Capacity));
            field = value;
        }
    } = 1000;

    /// <inheritdoc/>
    public int Count => _entries.Count;

    /// <summary>
    /// Gets the number of entries dropped because <see cref="Capacity"/> was reached. A fault the reader meets again, as it
    /// parses an object again, is counted again once the capacity is reached, whether or not it was kept before.
    /// </summary>
    public int SuppressedCount => _suppressed;

    /// <summary>
    /// Gets the diagnostics what this instance holds is moved into once kept, which can be full before this one is; null
    /// when it is kept as it is.
    /// </summary>
    internal PdfDiagnostics? KeptIn { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Capacity"/> is reached, by this instance's entries or, when it is kept in
    /// another, by that one's: what is added now is counted and dropped, here or once kept, so a message built only for it
    /// need not be. The two are not summed: what is held here may be dropped on its way, as a report already kept is, and a
    /// report must read the same whenever it is made, for a repeat of it to be known.
    /// </summary>
    internal bool IsFull => _entries.Count >= Capacity || KeptIn is { IsFull: true };

    /// <summary>
    /// Gets the number of guards reached (<see cref="ReachLimit"/>), whether their reports were kept or dropped: what a guard
    /// cut is the guard's, not the file's, though the capacity left no room to say so.
    /// </summary>
    internal int LimitsReached => _limits;

    /// <inheritdoc/>
    public PdfDiagnostic this[int index] => _entries[index];

    /// <summary>Gets a value indicating whether the file needed repairing: whether any entry, kept or dropped, is a repair.</summary>
    public bool HasRepairs => Contains(PdfDiagnosticSeverity.Repair);

    /// <summary>
    /// Gets a value indicating whether anything worrying was observed: whether any entry, kept or dropped, is a warning, a
    /// guard's <c>limit.*</c> report among them.
    /// </summary>
    public bool HasWarnings => Contains(PdfDiagnosticSeverity.Warning);

    /// <summary>
    /// Gets a value indicating whether a conformance guarantee was lost: whether any entry, kept or dropped, is a conformance
    /// loss.
    /// </summary>
    public bool HasConformanceLoss => Contains(PdfDiagnosticSeverity.ConformanceLoss);

    /// <summary>
    /// Gets a value indicating whether the record refuses a caller's entry: a document's own <see cref="Documents.PdfDocument.Diagnostics"/>,
    /// which only its reader writes into, and a caller passing it to <see cref="Objects.PdfStreamDecodingExtensions.Decode"/>,
    /// which writes what the decoding reports (#310).
    /// </summary>
    internal bool IsReaderRecord { get; init; }

    /// <summary>Records an observation.</summary>
    /// <remarks>
    /// For a caller collecting its own diagnostics, in an instance it created — one passed to
    /// <see cref="Objects.PdfStreamDecodingExtensions.Decode"/>, say. A document's own record, <see cref="Documents.PdfDocument.Diagnostics"/>,
    /// is its reader's alone, and refuses it (#310); a caller that passes that record to
    /// <see cref="Objects.PdfStreamDecodingExtensions.Decode"/> has what the decoding reports written into it, as a read of
    /// the stream by the document would.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The instance is a document's own record.</exception>
    public void Add(PdfDiagnosticSeverity severity, string code, string message, long position = -1)
    {
        if (IsReaderRecord)
        {
            throw new InvalidOperationException(
                "This record is a document's own, which only its reader writes into: collect your own diagnostics in a new PdfDiagnostics.");
        }

        Record(severity, code, message, position);
    }

    /// <summary>Records a repair.</summary>
    /// <remarks>As <see cref="Add"/>, which it calls.</remarks>
    /// <exception cref="InvalidOperationException">The instance is a document's own record.</exception>
    public void Repair(string code, string message, long position = -1) =>
        Add(PdfDiagnosticSeverity.Repair, code, message, position);

    /// <summary>Records a warning.</summary>
    /// <remarks>As <see cref="Add"/>, which it calls.</remarks>
    /// <exception cref="InvalidOperationException">The instance is a document's own record.</exception>
    public void Warn(string code, string message, long position = -1) =>
        Add(PdfDiagnosticSeverity.Warning, code, message, position);

    /// <summary>Records a repair the library performed, into any record, a document's own included.</summary>
    internal void RecordRepair(string code, string message, long position = -1) =>
        Record(PdfDiagnosticSeverity.Repair, code, message, position);

    /// <summary>Records a warning the library made, into any record, a document's own included.</summary>
    internal void RecordWarning(string code, string message, long position = -1) =>
        Record(PdfDiagnosticSeverity.Warning, code, message, position);

    /// <summary>Records an observation the library made, into any record, a document's own included.</summary>
    internal void Record(PdfDiagnosticSeverity severity, string code, string message, long position = -1)
    {
        if (_entries.Count >= Capacity)
        {
            _suppressed++;

            if (code.StartsWith("limit.", StringComparison.Ordinal))
            {
                _limitsSuppressed++;
            }

            NoteDropped(severity, code);
            return;
        }

        _entries.Add(new PdfDiagnostic(severity, code, message, position));
    }

    /// <summary>Records that a guard was reached, as a warning under its <c>limit.*</c> code, and counts it.</summary>
    internal void ReachLimit(string code, string message, long position)
    {
        _limits++;
        RecordWarning(code, message, position);
    }

    /// <summary>
    /// Records where the entries stand, so that what follows can be kept or dropped as one. Rolled back to, this instance
    /// still holds as moved in the reports decodings moved in since: a mark of an instance decodings report into is taken
    /// by <see cref="GetMarkWithDecodingReports"/>. Marks are closed — rolled back to, or moved from — in the reverse of the
    /// order they were taken: a mark taken after one rolled back to is not used again.
    /// </summary>
    internal PdfDiagnosticsMark GetMark()
    {
        var droppedFrom = _droppedFrom;
        return new(_entries.Count, _suppressed, _limits, _limitsSuppressed, OpenDropped()) { DroppedFrom = droppedFrom };
    }

    /// <summary>
    /// Records where the entries stand, and which of them decodings of streams moved in: rolled back to, this instance
    /// forgets the decodings' reports it drops, so that a decoding that meets one again moves it in again. It copies what
    /// it records, so it is taken where it is rare, not in a loop.
    /// </summary>
    internal PdfDiagnosticsMark GetMarkWithDecodingReports()
    {
        var droppedFrom = _droppedFrom;
        return new(_entries.Count, _suppressed, _limits, _limitsSuppressed, OpenDropped(), new Dictionary<PdfDiagnostic, int>(_decodingReports ?? []))
        {
            DroppedFrom = droppedFrom,
        };
    }

    /// <summary>
    /// Drops every entry recorded since <paramref name="mark"/>, suppressed ones and guards reached included, the mark closed
    /// for good: one taken after it is not used again.
    /// </summary>
    internal void RollBack(PdfDiagnosticsMark mark) => RollBack(mark, retried: false);

    /// <summary>
    /// Drops every entry recorded since <paramref name="mark"/>, as <see cref="RollBack(PdfDiagnosticsMark)"/> does, for an
    /// attempt that goes on using the mark — a reading made again in a larger window —: the mark stays open, and a pair
    /// dropped after it is noted past its start, as before the rollback, though an enclosing attempt noted it before the mark.
    /// </summary>
    internal void RollBackToRetry(PdfDiagnosticsMark mark) => RollBack(mark, retried: true);

    private void RollBack(PdfDiagnosticsMark mark, bool retried)
    {
        _entries.RemoveRange(mark.Count, _entries.Count - mark.Count);
        _suppressed = mark.Suppressed;
        _limits = mark.Limits;
        _limitsSuppressed = mark.LimitsSuppressed;
        _dropped?.RemoveRange(mark.Dropped, _dropped.Count - mark.Dropped);

        if (retried)
        {
            ReopenDropped(mark);
        }
        else
        {
            CloseDropped(mark);
        }

        // Copied: the mark keeps what it recorded, whatever this instance holds next.
        if (mark.DecodingReports is { } held)
        {
            _decodingReports = new Dictionary<PdfDiagnostic, int>(held);
        }
    }

    /// <summary>
    /// Drops every entry recorded since <paramref name="mark"/> but the guards' <c>limit.*</c> reports, every guard reached
    /// staying counted in <see cref="LimitsReached"/>, and the reports of guards the capacity left out counted as left out
    /// still, but no other entry it left out: what a reading met beside a guard it is to make again is met again, and the
    /// guard stands. A guard a decoding reached again, whose report a decoding moved in already, is counted reached with no
    /// report (<see cref="MoveDecodingReportsTo"/>), and not as left out, unless that decoding made as many reports as the
    /// capacity before the guard: a decoding holds no more (<see cref="Decodings"/>), and the guard's report it dropped is
    /// counted left out, as any report is. A guard whose report the capacity left out has no report held: a decoding that
    /// meets it again reports it anew, counted left out again where there is still no room for it. The reports decodings
    /// moved in that the mark recorded are held again, with the guards' kept, so that a decoding that meets one again does
    /// not report it twice.
    /// </summary>
    internal void RollBackBesideLimits(PdfDiagnosticsMark mark)
    {
        var kept = mark.Count;
        var held = mark.DecodingReports is { } recorded ? new Dictionary<PdfDiagnostic, int>(recorded) : null;

        for (var i = mark.Count; i < _entries.Count; i++)
        {
            var entry = _entries[i];

            if (!entry.Code.StartsWith("limit.", StringComparison.Ordinal))
            {
                continue;
            }

            _entries[kept++] = entry;

            if (held is not null && _decodingReports?.ContainsKey(entry) == true)
            {
                held[entry] = held.GetValueOrDefault(entry) + 1;
            }
        }

        // What the capacity left out since the mark stays counted only for the guards' reports, which are counted apart: a
        // guard reached since is counted in _limits whether its report was kept, left out, or held already and not made.
        _entries.RemoveRange(kept, _entries.Count - kept);
        _suppressed = mark.Suppressed + _limitsSuppressed - mark.LimitsSuppressed;

        // The guards' codes the capacity dropped since the mark stay noted, as their count stays.
        if (_dropped is { } dropped)
        {
            var noted = mark.Dropped;

            for (var i = mark.Dropped; i < dropped.Count; i++)
            {
                if (dropped[i].Code.StartsWith("limit.", StringComparison.Ordinal))
                {
                    dropped[noted++] = dropped[i];
                }
            }

            dropped.RemoveRange(noted, dropped.Count - noted);
        }

        CloseDropped(mark);

        if (held is not null)
        {
            _decodingReports = held;
        }
    }

    /// <summary>
    /// Moves every entry recorded since <paramref name="mark"/> into <paramref name="target"/>, which applies
    /// its own capacity, notes there the codes of those this instance dropped, and drops them from this instance.
    /// </summary>
    internal void MoveTo(PdfDiagnostics target, PdfDiagnosticsMark mark)
    {
        for (var i = mark.Count; i < _entries.Count; i++)
        {
            var entry = _entries[i];
            target.Record(entry.Severity, entry.Code, entry.Message, entry.Position);
        }

        target._suppressed += _suppressed - mark.Suppressed;
        target._limits += _limits - mark.Limits;
        target._limitsSuppressed += _limitsSuppressed - mark.LimitsSuppressed;
        MoveDroppedTo(target, mark, 0, static (_, _) => true);
        RollBack(mark);
    }

    /// <summary>
    /// Moves the entries recorded since <paramref name="mark"/> that <paramref name="keep"/> keeps into
    /// <paramref name="target"/>, which applies its own capacity, counts there those this instance dropped, notes there the
    /// codes of those <paramref name="keepDropped"/> keeps, and drops the rest.
    /// </summary>
    /// <param name="target">The diagnostics the entries kept go to.</param>
    /// <param name="mark">Where the entries to move start.</param>
    /// <param name="state">What <paramref name="keep"/> and <paramref name="keepDropped"/> need, so that they capture nothing.</param>
    /// <param name="keep">Whether an entry is kept.</param>
    /// <param name="keepDropped">
    /// Whether a code this instance dropped is noted as met: what <paramref name="keep"/> decides by the code alone, the
    /// entry's message being gone.
    /// </param>
    internal void MoveTo<TState>(
        PdfDiagnostics target, PdfDiagnosticsMark mark, TState state, Func<PdfDiagnostic, TState, bool> keep, Func<string, TState, bool> keepDropped)
    {
        for (var i = mark.Count; i < _entries.Count; i++)
        {
            var entry = _entries[i];

            if (keep(entry, state))
            {
                target.Record(entry.Severity, entry.Code, entry.Message, entry.Position);
            }
        }

        target._suppressed += _suppressed - mark.Suppressed;
        target._limits += _limits - mark.Limits;
        target._limitsSuppressed += _limitsSuppressed - mark.LimitsSuppressed;
        MoveDroppedTo(target, mark, state, keepDropped);
        RollBack(mark);
    }

    /// <summary>
    /// Gets where a decoding of a stream reports first, its reports then moved into this instance by
    /// <see cref="MoveDecodingReportsTo"/>: a report a decoding moved there already takes no room here while it is
    /// dropped. It holds what one decoding reports, within the same capacity.
    /// </summary>
    internal PdfDiagnostics Decodings => _decodings ??= new PdfDiagnostics { Capacity = Capacity, KeptIn = this };

    /// <summary>
    /// Moves the entries a decoding of a stream recorded since <paramref name="mark"/> into <paramref name="target"/>, which
    /// applies its own capacity, but those a decoding moved there already: <paramref name="target"/> holds each once,
    /// however often the stream is decoded, and two filters of one decoding that report alike are each held (#144). A guard
    /// reached stays counted in <see cref="LimitsReached"/>, its report moved or not, so that what it cut is still known as
    /// its; an entry the capacity dropped was counted, and a repeat of it is counted again, as any report is, its code noted
    /// in <paramref name="target"/>.
    /// </summary>
    internal void MoveDecodingReportsTo(PdfDiagnostics target, PdfDiagnosticsMark mark)
    {
        Dictionary<PdfDiagnostic, int>? met = null;

        for (var i = mark.Count; i < _entries.Count; i++)
        {
            // The copies of a report up to as many as the target holds are repeats; one past them is new, held if the target
            // has room for it, and counted among those it left out otherwise, whichever decoding meets it.
            var entry = _entries[i];
            var held = target._decodingReports ??= [];
            met ??= [];
            var copy = met[entry] = met.GetValueOrDefault(entry) + 1;

            if (copy <= held.GetValueOrDefault(entry))
            {
                continue;
            }

            var count = target._entries.Count;
            target.Record(entry.Severity, entry.Code, entry.Message, entry.Position);

            if (target._entries.Count > count)
            {
                held[entry] = held.GetValueOrDefault(entry) + 1;
            }
        }

        target._suppressed += _suppressed - mark.Suppressed;
        target._limits += _limits - mark.Limits;
        target._limitsSuppressed += _limitsSuppressed - mark.LimitsSuppressed;
        MoveDroppedTo(target, mark, 0, static (_, _) => true);
        RollBack(mark);
    }

    /// <summary>
    /// Withdraws one copy of each entry <paramref name="reports"/> holds that a decoding moved into this instance and that
    /// it still holds: the reports of a decoding of a stream's data that a decoding of the same stream at another length
    /// replaces (#288). Called only as a document opens, before its diagnostics are handed out: an entry withdrawn moves
    /// those recorded after it, which no enumeration may see (#167). A report a rollback dropped, which this instance holds
    /// as moved in still by design (<see cref="GetMark"/>), is not there to withdraw, and stays held, a decoding that meets
    /// it again adding none; a report the capacity left out stays counted, and its code noted. A guard's report is not
    /// withdrawn: the guard was reached, and a decoding that reaches it again adds none.
    /// </summary>
    /// <returns>Where the first entry withdrawn stood, for the reports that replace them to take its place; <see cref="Count"/> when none was.</returns>
    internal int WithdrawDecodingReports(PdfDiagnostics reports)
    {
        var first = _entries.Count;

        if (_decodingReports is not { } held)
        {
            return first;
        }

        foreach (var entry in reports._entries)
        {
            // A guard reached stays reached, and its report with it.
            if (entry.Code.StartsWith("limit.", StringComparison.Ordinal))
            {
                continue;
            }

            var at = _entries.LastIndexOf(entry);

            if (at < 0 || !held.TryGetValue(entry, out var copies))
            {
                continue;
            }

            if (copies == 1)
            {
                held.Remove(entry);
            }
            else
            {
                held[entry] = copies - 1;
            }

            _entries.RemoveAt(at);
            first = Math.Min(first, at);
        }

        return first;
    }

    /// <summary>
    /// Moves the entries recorded past the first <paramref name="count"/> to <paramref name="at"/>, in their order: the
    /// reports of a decoding that replace those <see cref="WithdrawDecodingReports"/> withdrew take their place (#402). Called
    /// only as a document opens, before its diagnostics are handed out, as that method is.
    /// </summary>
    internal void MoveRecordedSince(int count, int at)
    {
        if (at >= count)
        {
            return;
        }

        var moved = _entries.GetRange(count, _entries.Count - count);
        _entries.RemoveRange(count, moved.Count);
        _entries.InsertRange(at, moved);
    }

    /// <summary>
    /// Determines whether an entry whose code starts with <paramref name="prefix"/> was dropped since
    /// <paramref name="mark"/>, on an instance kept in another, whose note holds past each open mark every pair dropped since
    /// it (<see cref="_droppedFrom"/>).
    /// </summary>
    internal bool DroppedSince(PdfDiagnosticsMark mark, string prefix)
    {
        if (_dropped is { } dropped)
        {
            for (var i = mark.Dropped; i < dropped.Count; i++)
            {
                if (dropped[i].Code.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Determines whether any entry, kept or dropped, carries the given code, compared ordinally.</summary>
    public bool Contains(string code)
    {
        foreach (var entry in _entries)
        {
            if (string.Equals(entry.Code, code, StringComparison.Ordinal))
            {
                return true;
            }
        }

        if (_dropped is { } dropped)
        {
            foreach (var pair in dropped)
            {
                if (string.Equals(pair.Code, code, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool Contains(PdfDiagnosticSeverity severity)
    {
        foreach (var entry in _entries)
        {
            if (entry.Severity == severity)
            {
                return true;
            }
        }

        if (_dropped is { } dropped)
        {
            foreach (var pair in dropped)
            {
                if (pair.Severity == severity)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Notes that an entry of <paramref name="severity"/> under <paramref name="code"/> was dropped.</summary>
    private void NoteDropped(PdfDiagnosticSeverity severity, string code)
    {
        var dropped = _dropped ??= [];

        for (var i = _droppedFrom; i < dropped.Count; i++)
        {
            if (dropped[i].Severity == severity && string.Equals(dropped[i].Code, code, StringComparison.Ordinal))
            {
                return;
            }
        }

        dropped.Add((severity, code));
    }

    /// <summary>Returns how far the note of what was dropped runs, where a mark taken now starts on it (<see cref="_droppedFrom"/>).</summary>
    private int OpenDropped()
    {
        var noted = _dropped?.Count ?? 0;

        if (KeptIn is not null)
        {
            _droppedFrom = noted;
        }

        return noted;
    }

    /// <summary>
    /// Looks in the note again where the enclosing mark still open looks, <paramref name="mark"/> closed for good
    /// (<see cref="_droppedFrom"/>).
    /// </summary>
    private void CloseDropped(PdfDiagnosticsMark mark)
    {
        if (KeptIn is not null)
        {
            _droppedFrom = mark.DroppedFrom;
        }
    }

    /// <summary>
    /// Looks in the note from where <paramref name="mark"/> started on it, the mark rolled back to and still open
    /// (<see cref="_droppedFrom"/>).
    /// </summary>
    private void ReopenDropped(PdfDiagnosticsMark mark)
    {
        if (KeptIn is not null)
        {
            _droppedFrom = mark.Dropped;
        }
    }

    /// <summary>
    /// Notes in <paramref name="target"/> the severities and codes this instance dropped since <paramref name="mark"/> that
    /// <paramref name="keep"/> keeps.
    /// </summary>
    private void MoveDroppedTo<TState>(PdfDiagnostics target, PdfDiagnosticsMark mark, TState state, Func<string, TState, bool> keep)
    {
        if (_dropped is not { } dropped)
        {
            return;
        }

        for (var i = mark.Dropped; i < dropped.Count; i++)
        {
            if (keep(dropped[i].Code, state))
            {
                target.NoteDropped(dropped[i].Severity, dropped[i].Code);
            }
        }
    }

    /// <summary>
    /// Returns a non-allocating enumerator over the entries recorded when it is made, in the order they were recorded.
    /// </summary>
    /// <remarks>
    /// What is recorded meanwhile — by a read of the document whose record this is, or by a validation of it, which the
    /// enumeration goes on through — is counted by <see cref="Count"/> at once, and given by the next enumeration, not this
    /// one: the enumeration never throws for it (#167).
    /// </remarks>
    public Enumerator GetEnumerator() => new(_entries);

    IEnumerator<PdfDiagnostic> IEnumerable<PdfDiagnostic>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Enumerates the entries a <see cref="PdfDiagnostics"/> held when the enumeration was made.</summary>
    /// <remarks>
    /// It reads them where they are, without a copy: between two calls a caller makes, a document's record only grows, so
    /// that the entries an enumeration began with stay where it reads them, whatever is recorded after them.
    /// </remarks>
    public struct Enumerator : IEnumerator<PdfDiagnostic>
    {
        private readonly List<PdfDiagnostic> _entries;
        private readonly int _count;
        private int _at;

        /// <summary>
        /// The entry the last step advanced to, read as it advanced: the place it was read at may be withdrawn, or hold
        /// another entry, by the time <see cref="Current"/> is asked.
        /// </summary>
        private PdfDiagnostic _current;

        internal Enumerator(List<PdfDiagnostic> entries)
        {
            _entries = entries;
            _count = entries.Count;
            _at = -1;
        }

        /// <summary>Gets the entry the last call to <see cref="MoveNext"/> advanced to.</summary>
        /// <remarks>
        /// It is read as the enumeration advances, as a list's enumerator reads it: what a read withdraws or records at that
        /// place afterward does not change it (#167). Before the first step, and once the enumeration has ended, it is the
        /// default entry.
        /// </remarks>
        public readonly PdfDiagnostic Current => _current;

        readonly object IEnumerator.Current => Current;

        /// <summary>Advances to the next of the entries the enumeration began with.</summary>
        /// <returns>
        /// <see langword="true"/> if it advanced to an entry; <see langword="false"/> if the enumeration has ended, as it
        /// stays until <see cref="Reset"/>.
        /// </returns>
        /// <remarks>
        /// A read may withdraw what it recorded and record again before it returns — a rebuild finished again from its scan
        /// does —, which only a caller's own <see cref="IO.PdfFileSource"/>, stepping an enumeration of the record from
        /// inside the read, can see: such an enumeration reads, up to the count it began with, the entries held at those
        /// places, which may be those recorded again. Once it has ended, it stays ended, whatever is recorded after (#167).
        /// </remarks>
        public bool MoveNext()
        {
            if (_at + 1 < Math.Min(_count, _entries.Count))
            {
                _at++;
                _current = _entries[_at];
                return true;
            }

            // Past every place it can read: a record that a withdrawal shrank and that grows again does not bring it back.
            _at = _count;
            _current = default;
            return false;
        }

        /// <summary>
        /// Starts the enumeration again from its first place, up to the count it began with: it reads the entries held at
        /// those places, as <see cref="MoveNext"/> says.
        /// </summary>
        public void Reset()
        {
            _at = -1;
            _current = default;
        }

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
