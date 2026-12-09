namespace AdCodicem.Pdf.Documents;

/// <summary>The revisions of a document, oldest first (<see cref="PdfDocument.GetRevisions"/>).</summary>
/// <remarks>
/// The history is read from the cross-reference chain the document was opened through: from the section <c>startxref</c>
/// names, through each <c>/Prev</c>. What the chain leaves out — an update <c>startxref</c> does not reach, junk after the
/// last <c>%%EOF</c> — is not a revision: what lies past the newest revision's end is counted in <see cref="TrailingBytes"/>,
/// and an update between two revisions the chain skips belongs to none, reported
/// (<see cref="Diagnostics.PdfDiagnosticCodes.RevisionUnattributedBytes"/>).
/// </remarks>
public sealed class PdfRevisionHistory
{
    internal PdfRevisionHistory(IReadOnlyList<PdfRevision> revisions, bool isReliable, long trailingBytes)
    {
        Revisions = revisions;
        IsReliable = isReliable;
        TrailingBytes = trailingBytes;
    }

    /// <summary>
    /// Gets the revisions, oldest first: the original file's at index 0, the newest last; none for a file whose index was
    /// rebuilt from no cross-reference section at all, whose history is then not reliable.
    /// </summary>
    public IReadOnlyList<PdfRevision> Revisions { get; }

    /// <summary>
    /// Gets a value indicating whether the history is the file's own: false where the reader could not follow the chain and
    /// rebuilt the index as the document opened, the history then reconstructed from the trailers its scan found, one
    /// revision each; and where the chain loops back on itself, a <c>/Prev</c> names a section the reader could not find or
    /// read without its trailer, or one of the reader's limits ended the chain — <see cref="PdfReaderLimits.MaxXRefSectionCount"/>,
    /// a trailer or a table it cut, the index it filled —, the revisions past that point unknown. A rebuild that runs later,
    /// the chain read whole, leaves the history the chain's. What rests on revision
    /// boundaries — a signature's coverage — is undecidable on an unreliable history.
    /// </summary>
    public bool IsReliable { get; }

    /// <summary>
    /// Gets how many bytes lie past the newest revision's end — junk after the last <c>%%EOF</c>, an update the chain does
    /// not reach —, which <see cref="Diagnostics.PdfDiagnosticCodes.RevisionTrailingBytes"/> reports; 0 when none do, and
    /// when the newest revision's end is unknown (<see cref="PdfRevision.End"/>).
    /// </summary>
    public long TrailingBytes { get; }

    /// <summary>Gives the objects that differ between two revisions of the history.</summary>
    /// <param name="older">The earlier revision.</param>
    /// <param name="newer">A later revision of the same history.</param>
    /// <param name="progress">
    /// Where the comparison reports its progress, under <see cref="PdfProgressStage.Comparing"/>, one unit an object number
    /// whose entry differs between the two revisions' indexes; null for nowhere.
    /// </param>
    /// <param name="cancellationToken">Cancels the comparison, checked before each object.</param>
    /// <returns>The objects added, changed, rewritten unchanged and freed, computed anew by each call.</returns>
    /// <remarks>
    /// Both revisions are opened as their views (<see cref="PdfRevision.Open"/>), and only the objects whose entries differ
    /// between their indexes are read and compared: memory follows those objects and the two indexes. A redefined object
    /// is compared in depth, references by identifier, a stream by its dictionary and encoded bytes, and, where only those
    /// bytes differ, by its decoded bytes under the document's limits; a stream whose data one of those limits cut is changed.
    /// What the views report of their reading is their own and is not kept, but for a guard they reached, recorded in the
    /// document's <see cref="PdfDocument.Diagnostics"/> under its own code.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="older"/> or <paramref name="newer"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="older"/> or <paramref name="newer"/> is no revision of this history, or <paramref name="older"/> does
    /// not come before <paramref name="newer"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The end of either revision is unknown (<see cref="PdfRevision.End"/>).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// Reading or decoding an object reached one of the document's reader limits, and the document was opened to throw on one.
    /// </exception>
    /// <exception cref="Diagnostics.PdfFormatException">No PDF object could be found in either revision's bytes.</exception>
    public PdfRevisionDiff Compare(
        PdfRevision older, PdfRevision newer, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        var monitor = new IO.OperationMonitor(progress, cancellationToken);
        return CompareUnder(older, newer, ref monitor);
    }

    /// <summary>Compares as <see cref="Compare"/> does, under a monitor already made: the tests cancel at each of its checks in turn.</summary>
    internal PdfRevisionDiff CompareUnder(PdfRevision older, PdfRevision newer, ref IO.OperationMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(older);
        ArgumentNullException.ThrowIfNull(newer);

        if (older.Index >= Revisions.Count || !ReferenceEquals(Revisions[older.Index], older) ||
            newer.Index >= Revisions.Count || !ReferenceEquals(Revisions[newer.Index], newer))
        {
            throw new ArgumentException("Both revisions must be revisions of this history.", older.Index >= Revisions.Count || !ReferenceEquals(Revisions[older.Index], older) ? nameof(older) : nameof(newer));
        }

        if (older.Index >= newer.Index)
        {
            throw new ArgumentException($"Revision {older.Index} does not come before revision {newer.Index}.", nameof(older));
        }

        return IO.RevisionComparer.Compare(older, newer, ref monitor);
    }
}
