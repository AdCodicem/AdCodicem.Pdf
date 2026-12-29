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
/// file holds; and an object loaded again, for what that takes. Past the limit no content is read, and what the pages left leave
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
    private static readonly Found Unknown = new(default, IsWhole: false, IsDamaged: false, []);

    private long _again;
    private bool _spent;

    /// <summary>What the object of each number a page's <c>/Contents</c> named is, but a list: a stream, or nothing that draws. Neither is loaded again to know.</summary>
    private readonly Dictionary<int, bool> _streams = new(SeededComparer.Instance);
    private readonly HashSet<PdfDiagnosticCode> _reached = [];

    private PdfObject? _last;
    private int _lastNumber;
    private Found _found;

    /// <summary>What a page's content was found to hold.</summary>
    /// <param name="Balance">What it leaves open; nothing where that is not known.</param>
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
        var content = PdfContentSequence.JoinAndMeasure(value, _reader.Guard, _reader, apart, _read, out var extent, out var weight);
        var balance = extent == PdfContentExtent.Cut ? default : PdfContentBalance.Of(content, apart);
        var whole = extent == PdfContentExtent.Whole && !balance.EndsInToken;

        if (OpenIn(balance) > MostOpen)
        {
            (balance, whole) = (default, false);
        }

        Weigh(Math.Max(0, weight + reloaded));
        Forward(apart);
        (_last, _lastNumber, _found) = (value, number, new Found(balance, whole, extent == PdfContentExtent.Damaged, TakenBy(content.Span)));
        return Answered(_found);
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
            return _spent ? Unknown with { Taken = found.Taken } : found;
        }

        return found;
    }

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
}
