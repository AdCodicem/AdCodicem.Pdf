using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A reporter that keeps the reports it is given in an array it allocated beforehand, so that reporting allocates nothing,
/// and that can cancel a token at a given report, so that the next check throws.
/// </summary>
public sealed class ProgressRecorder : IProgress<PdfProgress>
{
    private readonly PdfProgress[] _reports;
    private readonly CancellationTokenSource? _cancellation;
    private readonly Func<int, PdfProgress, bool>? _cancelWhen;

    /// <param name="capacity">How many reports are kept; those past it are counted only.</param>
    /// <param name="cancellation">What the recorder cancels, or null.</param>
    /// <param name="cancelWhen">Whether to cancel at a report, given its number, counted from 1, and the report.</param>
    public ProgressRecorder(int capacity = 4096, CancellationTokenSource? cancellation = null, Func<int, PdfProgress, bool>? cancelWhen = null)
    {
        _reports = new PdfProgress[capacity];
        _cancellation = cancellation;
        _cancelWhen = cancelWhen;
    }

    /// <summary>Gets the number of reports given.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the reports kept, in the order they were given.</summary>
    public PdfProgress[] Reports => _reports[..Math.Min(Count, _reports.Length)];

    public void Report(PdfProgress value)
    {
        if (Count < _reports.Length)
        {
            _reports[Count] = value;
        }

        Count++;

        if (_cancelWhen?.Invoke(Count, value) == true)
        {
            _cancellation!.Cancel();
        }
    }

    /// <summary>Forgets the reports given.</summary>
    public void Clear() => Count = 0;
}
