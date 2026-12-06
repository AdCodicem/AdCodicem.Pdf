using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// A reporter that keeps only the last report it was given: what an operation's reports cost the operation, with a
/// reporter that costs nothing itself (ADR 61).
/// </summary>
internal sealed class CountingProgress : IProgress<PdfProgress>
{
    /// <summary>Gets the number of reports given.</summary>
    public long Count { get; private set; }

    /// <summary>Gets the last report given.</summary>
    public PdfProgress Last { get; private set; }

    public void Report(PdfProgress value)
    {
        Count++;
        Last = value;
    }
}
