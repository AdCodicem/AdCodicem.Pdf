namespace AdCodicem.Pdf.Documents;

/// <inheritdoc cref="IPdfRevisionHistory"/>
public sealed class PdfRevisionHistory : IPdfRevisionHistory
{
    internal PdfRevisionHistory(IReadOnlyList<PdfRevision> revisions, bool isReliable, long trailingBytes)
    {
        Revisions = revisions;
        IsReliable = isReliable;
        TrailingBytes = trailingBytes;
    }

    /// <inheritdoc cref="IPdfRevisionHistory.Revisions"/>
    public IReadOnlyList<PdfRevision> Revisions { get; }

    IReadOnlyList<IPdfRevision> IPdfRevisionHistory.Revisions => Revisions;

    /// <inheritdoc/>
    public bool IsReliable { get; }

    /// <inheritdoc/>
    public long TrailingBytes { get; }

    /// <inheritdoc/>
    public PdfRevisionDiff Compare(
        IPdfRevision older, IPdfRevision newer, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var monitor = new IO.OperationMonitor(progress, cancellationToken);
        return CompareUnder(older, newer, ref monitor);
    }

    /// <summary>Compares as <see cref="Compare"/> does, under a monitor already made: the tests cancel at each of its checks in turn.</summary>
    internal PdfRevisionDiff CompareUnder(IPdfRevision older, IPdfRevision newer, ref IO.OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(older);
        ArgumentNullException.ThrowIfNull(newer);

        // A revision of this history is the one it holds at its index: a substitute, or another history's, is none.
        if (!Holds(older) || !Holds(newer))
        {
            throw new ArgumentException("Both revisions must be revisions of this history.", Holds(older) ? nameof(newer) : nameof(older));
        }

        if (older.Index >= newer.Index)
        {
            throw new ArgumentException($"Revision {older.Index} does not come before revision {newer.Index}.", nameof(older));
        }

        return IO.RevisionComparer.Compare(Revisions[older.Index], Revisions[newer.Index], ref monitor);
    }

    private bool Holds(IPdfRevision revision) =>
        (uint)revision.Index < (uint)Revisions.Count && ReferenceEquals(Revisions[revision.Index], revision);
}
