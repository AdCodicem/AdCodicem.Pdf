namespace AdCodicem.Pdf.Documents;

/// <summary>What a split wrote (<see cref="IPdfSplitter.Write"/>).</summary>
public sealed class PdfSplitResult
{
    /// <summary>Initializes the result of a split: what a splitter returns, and what a caller's test builds for its substitute.</summary>
    /// <param name="parts">What the write of each part did, copied in order.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is null, or holds a null element.</exception>
    public PdfSplitResult(IEnumerable<PdfSplitPartResult> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        PdfSplitPartResult[] copied = [.. parts];

        foreach (var part in copied)
        {
            ArgumentNullException.ThrowIfNull(part, nameof(parts));
        }

        Parts = Array.AsReadOnly(copied);
    }

    /// <summary>Gets what the write of each part did, in the plan's order.</summary>
    public IReadOnlyList<PdfSplitPartResult> Parts { get; }
}
