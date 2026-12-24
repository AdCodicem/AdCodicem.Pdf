using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// The token and the reporter of one long operation, checked once a unit of work and reported to at a bounded rate
/// (ADR 61).
/// </summary>
/// <remarks>
/// A mutable value held in a field of whoever runs the operation and called through that field: a check is the token's
/// own <see cref="CancellationToken.ThrowIfCancellationRequested"/>, and a report one interface call on a value, so that
/// neither registers, captures nor allocates anything. It reports at the rate <see cref="PdfProgress"/> documents. The
/// default value has neither token nor reporter: it checks and reports nothing.
/// </remarks>
internal struct OperationMonitor
{
    /// <summary>The units between two reports of a stage whose total is unknown.</summary>
    public const int UnitsPerReport = 1000;

    private readonly IProgress<PdfProgress>? _progress;
    private readonly CancellationToken _cancellationToken;
    private readonly long _cancelAtCheck;
    private PdfProgressStage _stage;
    private long _total;
    private long _nextReport;

    /// <summary>Initializes a monitor over a caller's reporter and token.</summary>
    /// <param name="progress">Where progress is reported; null for nowhere.</param>
    /// <param name="cancellationToken">The token checked once a unit of work.</param>
    /// <param name="cancelAtCheck">
    /// The check, counted from 1, at which the operation is canceled whatever the token says; 0 for none. The tests cancel
    /// an operation so at each of its checks in turn.
    /// </param>
    public OperationMonitor(IProgress<PdfProgress>? progress, CancellationToken cancellationToken, long cancelAtCheck = 0)
        : this(cancelAtCheck, cancellationToken) => _progress = progress;

    /// <summary>Initializes a monitor over a caller's token, which reports no progress.</summary>
    /// <param name="cancellationToken">The token checked once a unit of work.</param>
    public OperationMonitor(CancellationToken cancellationToken)
        : this(0, cancellationToken)
    {
    }

    /// <summary>Initializes a monitor that reports no progress.</summary>
    private OperationMonitor(long cancelAtCheck, CancellationToken cancellationToken)
    {
        _cancellationToken = cancellationToken;
        _cancelAtCheck = cancelAtCheck;
    }

    /// <summary>Gets the checks made so far, those <see cref="Start"/> and <see cref="Advance"/> make included.</summary>
    public long Checks { get; private set; }

    /// <summary>
    /// Gives a copy that checks the same token, and cancels at the same check, but reports no progress: work an operation does
    /// inside another's stage — a validation's rule that classifies changes — reports none of its own.
    /// </summary>
    public readonly OperationMonitor WithoutProgress() => new(_cancelAtCheck, _cancellationToken) { Checks = Checks };

    /// <summary>
    /// Takes up the count of checks a stage run under a copy of this monitor reached — a revision's view opened within a
    /// comparison —, so that the checks after it are counted on from there.
    /// </summary>
    /// <param name="checks">The checks the copy had made, its own and those it began from.</param>
    public void CountOn(long checks) => Checks = Math.Max(Checks, checks);

    /// <summary>Throws when the operation was canceled.</summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public void Check()
    {
        if (++Checks == _cancelAtCheck || _cancellationToken.IsCancellationRequested)
        {
            Canceled = true;
            throw new OperationCanceledException(_cancellationToken);
        }
    }

    /// <summary>
    /// Gets a value indicating whether a check threw: what an operation canceled leaves is told from what a caller's own
    /// source throws, an <see cref="OperationCanceledException"/> of its own included.
    /// </summary>
    public bool Canceled { get; private set; }

    /// <summary>
    /// Gets the stage under way and how far its reports have gone, for a stage run within it to give back
    /// (<see cref="Resume"/>).
    /// </summary>
    public readonly (PdfProgressStage Stage, long Total, long NextReport) Suspend() => (_stage, _total, _nextReport);

    /// <summary>Takes up again the stage <see cref="Suspend"/> gave, the checks made meanwhile still counted.</summary>
    /// <param name="stage">What <see cref="Suspend"/> gave.</param>
    public void Resume((PdfProgressStage Stage, long Total, long NextReport) stage) =>
        (_stage, _total, _nextReport) = stage;

    /// <summary>Starts a stage: checks the token, and reports the stage with nothing completed.</summary>
    /// <param name="stage">What the operation now does.</param>
    /// <param name="total">The units the stage has in all, or −1 when that is not known.</param>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public void Start(PdfProgressStage stage, long total)
    {
        Check();
        _stage = stage;
        _total = total;

        if (_progress is not null)
        {
            _progress.Report(new PdfProgress(stage, 0, total));
            _nextReport = NextReportAfter(0);
        }
    }

    /// <summary>
    /// Begins a unit of work: checks the token, and reports how far the stage has gone when it has passed the next percent of
    /// its total, or the next <see cref="UnitsPerReport"/> units.
    /// </summary>
    /// <param name="completed">The units of the stage completed before this one.</param>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public void Advance(long completed)
    {
        Check();

        if (_progress is not null && completed >= _nextReport)
        {
            _progress.Report(new PdfProgress(_stage, completed, _total));
            _nextReport = NextReportAfter(completed);
        }
    }

    /// <summary>
    /// Ends a stage, reporting it with its total — <paramref name="completed"/> for a stage whose total was not known. Checks
    /// nothing: the stage's work is done.
    /// </summary>
    /// <param name="completed">The units of the stage completed.</param>
    public readonly void End(long completed) =>
        _progress?.Report(new PdfProgress(_stage, completed, _total < 0 ? completed : _total));

    /// <summary>The units completed at which the stage next reports: the first unit of the next percent, or 1,000 units on.</summary>
    private readonly long NextReportAfter(long completed)
    {
        if (_total <= 0)
        {
            return completed + UnitsPerReport;
        }

        // The first unit of percent p is ceil(p × total / 100); the products are taken in 128 bits, so that a total as long
        // as a file's length never overflows.
        var percent = ((Int128)completed * 100 / _total) + 1;
        return (long)(((percent * _total) + 99) / 100);
    }
}
