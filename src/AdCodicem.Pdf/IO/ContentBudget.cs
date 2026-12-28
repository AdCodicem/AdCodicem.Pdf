using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IO;

/// <summary>
/// What a validation's content rules may read and decode across one document, <see cref="Documents.PdfReaderLimits.MaxContentCheckLength"/>,
/// shared by the stream rules and the change rules' classifications (ADR 57, #740): each weighs what it reads and decodes
/// before it, a stream begun within the bound decoded whole; and the verdict on two definitions of one stream, by where their
/// data lies, kept for every classification that compares them again. The listing of a document's fonts has one of its own.
/// </summary>
internal sealed class ContentBudget(PdfLimitGuard guard)
{
    private Dictionary<(long, long), (int OlderLength, int NewerLength, PdfObjectComparison Verdict)>? _verdicts;

    /// <summary>Gets the guard that holds the bound.</summary>
    public PdfLimitGuard Guard => guard;

    /// <summary>Gets how many bytes the content rules read and decoded so far.</summary>
    public long Weighed { get; private set; }

    /// <summary>Gets a value indicating whether the bound is spent; a bound at <see cref="int.MaxValue"/> bounds nothing.</summary>
    public bool IsSpent
    {
        get
        {
            var bound = guard.Bound(PdfLimit.ContentCheck);
            return bound < int.MaxValue && Weighed >= bound;
        }
    }

    /// <summary>Gets or sets a value indicating whether a comparison found the bound spent and decoded nothing.</summary>
    public bool Refused { get; set; }

    /// <summary>Gets or sets a value indicating whether the bound's report was made, once a validation.</summary>
    public bool Reported { get; set; }

    /// <summary>Counts <paramref name="bytes"/> read or decoded.</summary>
    public void Spend(long bytes) => Weighed += bytes;

    /// <summary>
    /// Gets the verdict a comparison of the stream data read at these two positions, at these lengths, gave, if one was kept:
    /// what each view read of the same bytes, which its own end or index may cut otherwise.
    /// </summary>
    public bool TryGetVerdict(long older, int olderLength, long newer, int newerLength, out PdfObjectComparison verdict)
    {
        verdict = default;

        if (older < 0 || newer < 0 || _verdicts is null || !_verdicts.TryGetValue((older, newer), out var kept)
            || kept.OlderLength != olderLength || kept.NewerLength != newerLength)
        {
            return false;
        }

        verdict = kept.Verdict;
        return true;
    }

    /// <summary>Keeps the verdict on the stream data read at these two positions, at these lengths.</summary>
    public void KeepVerdict(long older, int olderLength, long newer, int newerLength, PdfObjectComparison verdict)
    {
        if (older >= 0 && newer >= 0)
        {
            (_verdicts ??= new(SeededComparer.Instance))[(older, newer)] = (olderLength, newerLength, verdict);
        }
    }
}
