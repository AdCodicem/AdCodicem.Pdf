using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads the content of the pages a save adds to: what each leaves open, and the names it holds that the library could give a resource.
/// </summary>
/// <remarks>
/// <para>
/// A page's content is read once, decoded under the reader's limits, and not read again for the page after where that names the
/// same object. What is read is weighed against <see cref="PdfReaderLimits.MaxContentCheckLength"/>: a stream read before, whatever
/// object leads to it, for all it gives; one met for the first time, for what its filters give past a multiple of the data the
/// file holds; and an object loaded again, for what that takes. A stream that pages name beside others of their own is read alone the second time it is
/// met, and what it leaves open and the names it holds are kept, and joined with those of the others (<see cref="Joined"/>). Past the limit no content is read, and what the pages left leave
/// open is said not to be known: a small file could otherwise have gigabytes decoded.
/// </para>
/// <para>
/// Content that leaves open more than <see cref="MostOpen"/> is not known either. An internal bound, no guard (ADR 34): a valid
/// page leaves nothing open. What is written to answer the content of each page is weighed as well, shared or not, where it is more than a few operators.
/// </para>
/// </remarks>
/// <param name="reader">What loads the streams.</param>
/// <param name="diagnostics">Receives the guard, the once it is reached.</param>
internal sealed class PageContentScan(PdfFileReader reader, PdfDiagnostics diagnostics)
{
    /// <summary>The most graphics states and marked-content sequences closed after a page's content, or saved before it.</summary>
    internal const int MostOpen = 65_536;

    /// <summary>How many are answered whatever the limit: no more than the page's own dictionary costs.</summary>
    private const int Few = 64;

    /// <summary>What a state or a sequence of marked content left open weighs, past <see cref="Few"/>, each time a page's content is answered.</summary>
    private const int AnswerCost = 16;

    private readonly PdfFileReader _reader = reader;
    private readonly PdfDiagnostics _diagnostics = diagnostics;
    private readonly HashSet<PdfContentSequence.StreamPlace> _read = [];

    /// <summary>
    /// How many bytes of the pages' own streams may be read twice, past a quarter of all that the pages hold, before a page's streams are read together at once: pages
    /// that must be read so take about that much longer, and those after them are spared what they share again once enough was read.
    /// </summary>
    private const int MostVain = 1 << 20;

    private static readonly Found Unknown = new(default, IsWhole: false, IsDamaged: false, []);

    /// <summary>What the streams met again hold, read alone.</summary>
    private readonly Dictionary<PdfContentSequence.StreamPlace, Piece> _pieces = [];

    /// <summary>How many bytes of the pages' own streams were read twice, as they had to be read with the others, and how many the pages hold.</summary>
    private long _vain;
    private long _held;

    private long _again;
    private bool _spent;

    /// <summary>What the object of each number a page's <c>/Contents</c> named is, but a list: a stream, or nothing that draws. Neither is loaded again to know.</summary>
    private readonly Dictionary<int, bool> _streams = new(SeededComparer.Instance);
    private readonly HashSet<PdfDiagnosticCode> _reached = [];

    private PdfObject? _last;
    private int _lastNumber;
    private Found _found;

    /// <summary>What a page's content was found to hold.</summary>
    /// <param name="Balance">What it leaves open, nothing where that is not known; whether it gives a box is told all the same, as far as it was read.</param>
    /// <param name="IsWhole">Whether it was read whole, so that <paramref name="Balance"/> is what every viewer makes of it.</param>
    /// <param name="IsDamaged">Whether its data is damaged at some point, restored by the library or not, where viewers stop: they do not show what is drawn after it.</param>
    /// <param name="Taken">The names it holds that the library could give (<see cref="PdfResourceScope.Taken"/>).</param>
    public readonly record struct Found(PdfContentBalance Balance, bool IsWhole, bool IsDamaged, long[] Taken);

    /// <summary>Reads the content <paramref name="contents"/> gives: the value of a page's <c>/Contents</c>, as the page has it.</summary>
    /// <exception cref="PdfLimitExceededException">A limit was reached, and the document asked to throw there.</exception>
    public Found Of(PdfObject contents)
    {
        var number = contents is PdfReference reference ? reference.Id.Number : 0;

        if (number != 0 && number == _lastNumber)
        {
            return Answered(_found);
        }

        if (_spent)
        {
            return Unknown;
        }

        var before = _reader.ReloadingCost;
        var value = contents.Resolve();
        var reloaded = _reader.ReloadingCost - before;

        if (ReferenceEquals(value, _last))
        {
            Weigh(reloaded);
            _lastNumber = number;
            return Answered(_found);
        }

        var apart = new PdfDiagnostics();

        var cost = 0L;

        if (_vain <= MostVain + (_held / 4) && value is PdfArray { Count: > 1 } list && Joined(list, apart, out cost) is { } joined)
        {
            Weigh(Math.Max(0, cost + reloaded));
            Forward(apart);
            (_last, _lastNumber, _found) = (value, number, joined);
            return Answered(_found);
        }

        var content = PdfContentSequence.JoinAndMeasure(value, _reader.Guard, _reader, apart, _read, out var extent, out var weight);
        var balance = extent == PdfContentExtent.Cut ? default : PdfContentBalance.Of(content, apart);
        _held += content.Length;
        Weigh(Math.Max(0, cost) + Math.Max(0, weight + reloaded));
        Forward(apart);
        (_last, _lastNumber, _found) = (value, number, FoundOf(balance, extent, TakenBy(content.Span)));
        return Answered(_found);
    }

    /// <summary>
    /// Gives what <paramref name="pieces"/> hold together, where one was read before, from what each does alone: the same, as long as each before the last ends
    /// after an operator, out of a text object. Null where it is not known so: they are to be read together, as if none had been here.
    /// </summary>
    /// <param name="pieces">The page's content streams.</param>
    /// <param name="diagnostics">Receives the limits reached.</param>
    /// <param name="cost">What reading them weighs, or, where they are to be read together, what that will not weigh of what was done here.</param>
    private Found? Joined(PdfArray pieces, PdfDiagnostics diagnostics, out long cost)
    {
        var before = _reader.ReloadingCost;
        var streams = new PdfStream[pieces.Count];
        var isMetAgain = false;
        cost = 0;

        // A list a file repeats may name one a hundred thousand times: past the limit, it is cut as it is read whole.
        for (var i = 0; i < streams.Length; i++)
        {
            if ((i * (long)PdfContentSequence.DecodingCost) + cost + _reader.ReloadingCost - before > Most(_reader.Guard) || pieces[i].Resolve() is not PdfStream stream)
            {
                cost += _reader.ReloadingCost - before;
                return null;
            }

            streams[i] = stream;

            if (!_read.Contains(PdfContentSequence.StreamPlace.Of(stream.Data)))
            {
                continue;
            }

            isMetAgain = true;

            // Before one of the page's own is read, which would be read twice.
            if (!PieceOf(stream, isKept: true, diagnostics, ref cost).Joins && i < streams.Length - 1)
            {
                cost += _reader.ReloadingCost - before;
                return null;
            }
        }

        cost += _reader.ReloadingCost - before;
        return isMetAgain ? Join(streams, diagnostics, ref cost) : null;
    }

    private Found? Join(PdfStream[] streams, PdfDiagnostics diagnostics, ref long cost)
    {
        // What the content of one page may give, however little of it is read now.
        var most = Math.Min(_reader.Guard.Bound(PdfLimit.DecodedStream), Most(_reader.Guard));
        var length = 0L;
        var own = 0L;
        var vain = 0L;
        var met = new List<PdfContentSequence.StreamPlace>();
        var (balance, extent) = (default(PdfContentBalance), PdfContentExtent.Whole);
        var scope = new PdfResourceScope(PageResources.Prefix);

        for (var i = 0; i < streams.Length; i++)
        {
            var place = PdfContentSequence.StreamPlace.Of(streams[i].Data);

            if (!_read.Contains(place))
            {
                met.Add(place);
            }

            var isKnown = _pieces.ContainsKey(place);
            var piece = PieceOf(streams[i], isKept: false, diagnostics, ref own);
            vain += isKnown ? 0 : piece.Length;
            length += piece.Length + 1;

            if (length > most || cost + own > Most(_reader.Guard) || (i < streams.Length - 1 && !piece.Joins))
            {
                // Read again now, for the first time as far as what it weighs goes.
                _read.ExceptWith(met);
                _vain += vain;
                return null;
            }

            balance = balance.Then(piece.Balance);
            extent = piece.Extent > extent ? piece.Extent : extent;
            scope.Skip(piece.Taken);
        }

        _held += length;
        cost += own + (streams.Length * (long)PdfContentSequence.DecodingCost);
        return FoundOf(balance, extent, scope.Taken);
    }

    /// <summary>Gives what <paramref name="stream"/> holds alone, as it was found or read now, and kept where <paramref name="isKept"/>.</summary>
    private Piece PieceOf(PdfStream stream, bool isKept, PdfDiagnostics diagnostics, ref long cost)
    {
        var place = PdfContentSequence.StreamPlace.Of(stream.Data);

        if (_pieces.TryGetValue(place, out var known))
        {
            return known;
        }

        var content = PdfContentSequence.JoinAndMeasure(stream, _reader.Guard, null, diagnostics, _read, out var extent, out var weight);

        // Less than nothing for what the file holds, as where the streams are read together; what naming it weighs is counted already.
        cost += weight - PdfContentSequence.DecodingCost;
        var balance = PdfContentBalance.Of(content, diagnostics);
        var piece = new Piece(balance, extent, content.Length, TakenBy(content.Span));

        if (isKept)
        {
            _pieces.Add(place, piece);
        }

        return piece;
    }

    private static Found FoundOf(PdfContentBalance balance, PdfContentExtent extent, long[] taken)
    {
        var whole = extent == PdfContentExtent.Whole && !balance.EndsInToken;

        if (extent == PdfContentExtent.Cut || OpenIn(balance) > MostOpen)
        {
            (balance, whole) = (OfUnknown(balance), false);
        }

        return new Found(balance, whole, extent == PdfContentExtent.Damaged, taken);
    }

    /// <summary>
    /// Gives the values the page's <c>/Contents</c> names, as they are: none where it names none, or is neither a stream nor an array,
    /// which draws nothing.
    /// </summary>
    /// <param name="contents">The value of the page's <c>/Contents</c>, or null.</param>
    public PdfArray PiecesOf(PdfObject? contents)
    {
        var number = contents is PdfReference reference ? reference.Id.Number : 0;

        if (!_streams.TryGetValue(number, out var isStream))
        {
            var value = contents?.Resolve();

            if (value is PdfArray pieces)
            {
                return pieces;
            }

            isStream = value is PdfStream;

            if (number != 0)
            {
                _streams.Add(number, isStream);
            }
        }

        return isStream ? new PdfArray([contents!]) : new PdfArray();
    }

    /// <summary>Weighs what answers <paramref name="found"/>, which is not known once the limit is passed.</summary>
    private Found Answered(Found found)
    {
        if (OpenIn(found.Balance) is var open and > Few)
        {
            Weigh(open * AnswerCost);
            return _spent ? Unknown with { Balance = OfUnknown(found.Balance), Taken = found.Taken } : found;
        }

        return found;
    }

    private static PdfContentBalance OfUnknown(PdfContentBalance balance) => default(PdfContentBalance) with { HoldsBox = balance.HoldsBox };

    private static long OpenIn(PdfContentBalance balance) => (long)balance.UnansweredRestores + balance.OpenSaves + balance.OpenMarkedContent;

    /// <summary>Gives what may be weighed: a bound at <see cref="int.MaxValue"/> bounds nothing.</summary>
    internal static long Most(PdfLimitGuard guard) => guard.Bound(PdfLimit.ContentCheck) is var bound and < int.MaxValue ? bound : long.MaxValue;

    private void Weigh(long weight)
    {
        _again += weight;

        if (_again > Most(_reader.Guard))
        {
            _spent = true;

            if (!_reached.Add(PdfDiagnosticCode.LimitContentCheck))
            {
                return;
            }

            _reader.Guard.Reach(
                PdfLimit.ContentCheck,
                _diagnostics,
                "The content of the pages marked, which names the same streams again and again, decodes to far more than the file holds, or leaves much open, was not all read.",
                -1);
        }
    }

    /// <summary>Reports each limit a page's content reached on its own, the first time one does: it names what lifts it.</summary>
    private void Forward(PdfDiagnostics apart)
    {
        foreach (var diagnostic in apart)
        {
            if (diagnostic.Code.Value.StartsWith("limit.", StringComparison.Ordinal) && _reached.Add(diagnostic.Code))
            {
                _diagnostics.Add(diagnostic.Severity, diagnostic.Code, diagnostic.Message, diagnostic.Position);
            }
        }
    }

    private static long[] TakenBy(ReadOnlySpan<byte> content)
    {
        var names = new PdfContentNames(content, stackalloc byte[PdfContentNames.Room], stackalloc char[PdfContentNames.Room]);
        var scope = new PdfResourceScope(PageResources.Prefix);

        while (names.MoveNext())
        {
            scope.Skip(names.Current);
        }

        return scope.Taken;
    }

    /// <summary>What a stream of content holds, read alone.</summary>
    /// <param name="Balance">What it leaves open.</param>
    /// <param name="Extent">How much of it was read.</param>
    /// <param name="Length">How many bytes it has, decoded.</param>
    /// <param name="Taken">The names it holds that the library could give.</param>
    private sealed record Piece(PdfContentBalance Balance, PdfContentExtent Extent, int Length, long[] Taken)
    {
        /// <summary>Gets whether what follows it is read as it would be alone.</summary>
        public bool Joins => Balance is { EndsInToken: false, EndsInOperands: false, EndsInText: false, IsGuessed: false };
    }
}
