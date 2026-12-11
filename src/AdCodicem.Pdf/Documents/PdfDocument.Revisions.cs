using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The name of a reading of the revision history, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string RevisionsOperation = "reading of the revision history";

    /// <summary>The revision history a completed <see cref="GetRevisions"/> read; null until one has.</summary>
    private PdfRevisionHistory? _revisions;

    /// <summary>The document a revision's view was opened from (<see cref="PdfRevision.Open"/>); null for a document of its own.</summary>
    private PdfDocument? _parent;

    /// <summary>
    /// Gets a value indicating whether the document is a revision's read-only view (<see cref="PdfRevision.Open"/>):
    /// <see cref="SetObject"/>, <see cref="AddObject"/>, <see cref="RemoveObject"/> and <see cref="SetInfo"/> then throw
    /// <see cref="InvalidOperationException"/>, since an update of an old revision would fork the history.
    /// </summary>
    public bool IsReadOnly => _parent is not null;

    /// <summary>
    /// Opens the read-only view of a revision of this document that ends at <paramref name="end"/>: the reader over the
    /// document's source cut there, with the document's options, encryption left to the view's <see cref="IsEncrypted"/>.
    /// </summary>
    /// <param name="end">Where the revision ends.</param>
    /// <param name="startXRef">The offset its chain is read from, where its tail holds no <c>startxref</c> of its own; <see cref="PdfFileReader.RebuildIndex"/> to rebuild its index; −1 otherwise.</param>
    /// <param name="monitor">The token and reporter of the operation that opens it; the default for none.</param>
    internal PdfDocument OpenRevision(long end, long startXRef, OperationMonitor monitor)
    {
        ThrowIfDisposed();
        var source = new RevisionSource(this, _reader.Source, end);
        return Open(source, _options with { ThrowOnEncrypted = false }, ownsSource: false, monitor, startXRef, this);
    }

    /// <summary>Copies the first <paramref name="end"/> bytes of the document's source to <paramref name="destination"/>.</summary>
    internal void CopyPrefix(long end, Stream destination)
    {
        ThrowIfDisposed();
        var source = _reader.Source;
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(81920);

        try
        {
            for (var at = 0L; at < end;)
            {
                var read = source.Fill(at, buffer.AsSpan(0, (int)Math.Min(buffer.Length, end - at)));

                if (read == 0)
                {
                    throw new IOException($"The document's source ended at offset {at}, before the revision's end at offset {end}.");
                }

                destination.Write(buffer, 0, read);
                at += read;
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// Gives the document's revisions — the original file and each incremental update appended to it —, oldest first, with
    /// where each ends and what lies past the newest.
    /// </summary>
    /// <param name="progress">
    /// Where the reading reports its progress, under <see cref="PdfProgressStage.Enumerating"/>, one unit a cross-reference
    /// section, their number unknown until the last; null for nowhere.
    /// </param>
    /// <param name="cancellationToken">Cancels the reading, checked before each revision.</param>
    /// <returns>The history, the same instance for every call once one has completed.</returns>
    /// <remarks>
    /// <para>
    /// The history comes from the cross-reference sections the document was opened through, recorded as it opened: reading
    /// it reads, for each revision, a window after its last-written section, where the <c>%%EOF</c> that ends it lies, and
    /// the tail of the file past the newest — no object, and no section again. A revision whose end is not found is reported
    /// (<see cref="PdfDiagnosticCodes.RevisionEndNotFound"/>), and so are bytes past the newest revision's end
    /// (<see cref="PdfDiagnosticCodes.RevisionTrailingBytes"/>), in <see cref="Diagnostics"/>, once, by the call that
    /// completes. Where the index was rebuilt as the document opened, the chain not followed, the history is reconstructed from the trailers the
    /// rebuild's scan found, and is not reliable (<see cref="PdfRevisionHistory.IsReliable"/>): it holds the newest
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/> of them, and where the scan found more, reports
    /// <see cref="PdfDiagnosticCodes.LimitXRefSectionCount"/> at the newest it leaves out, once, by the call that completes.
    /// </para>
    /// <para>
    /// A canceled call keeps and reports nothing, and the next reads the history again. The edits recorded on the document
    /// are no revision: the history is the file's.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    /// <exception cref="InvalidOperationException">
    /// No call has completed yet, and a save or a validation runs on the document, or it is reading an object or rebuilding its
    /// index: the call came before a <c>SaveAsync</c>'s task completed, or from a callback — a progress reporter, the output
    /// stream, the caller's source. A history a call has kept is given whenever it is asked for.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The history is reconstructed from a rebuilt index's trailers, the scan found more than
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, and the document was opened with
    /// <see cref="PdfReaderOptions.ThrowOnLimit"/>: nothing is kept, and the next call throws again.
    /// </exception>
    public PdfRevisionHistory GetRevisions(IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default) =>
        GetRevisionsUnder(new OperationMonitor(progress, cancellationToken));

    /// <summary>
    /// Gives the revision history as <see cref="GetRevisions"/> does, under a monitor already made: the tests cancel at each of
    /// its checks in turn.
    /// </summary>
    internal PdfRevisionHistory GetRevisionsUnder(OperationMonitor monitor)
    {
        ThrowIfDisposed();

        if (_revisions is { } revisions)
        {
            return revisions;
        }

        BeginOperation(RevisionsOperation);
        _reader.BeginOperation(monitor);

        try
        {
            return ReadRevisions();
        }
        finally
        {
            _reader.EndOperation();
            EndOperation();
        }
    }

    /// <summary>
    /// Reads the revision history, its reports recorded, and keeps it; from inside an operation already begun — a listing of
    /// the history or of the signatures.
    /// </summary>
    private PdfRevisionHistory ReadRevisions()
    {
        if (_revisions is { } kept)
        {
            return kept;
        }

        var reports = new List<PdfDiagnostic>();
        var revisions = RevisionHistoryReader.Read(this, _reader, reports);

        foreach (var report in reports)
        {
            // A guard's report is counted as one, as every guard's is.
            if (report.Code.StartsWith("limit.", StringComparison.Ordinal))
            {
                Diagnostics.ReachLimit(report.Code, report.Message, report.Position);
            }
            else
            {
                Diagnostics.Record(report.Severity, report.Code, report.Message, report.Position);
            }
        }

        return _revisions = revisions;
    }
}
