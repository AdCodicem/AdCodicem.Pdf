using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The name of a reading of the revision history, as <see cref="BeginOperation"/> takes it.</summary>
    internal const string RevisionsOperation = "reading of the revision history";

    /// <summary>The revision history a completed <see cref="GetRevisions"/> read; null until one has.</summary>
    private PdfRevisionHistory? _revisions;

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
    /// rebuild's scan found, and is not reliable (<see cref="PdfRevisionHistory.IsReliable"/>).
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
        var revisions = RevisionHistoryReader.Read(_reader, reports);

        foreach (var report in reports)
        {
            Diagnostics.Record(report.Severity, report.Code, report.Message, report.Position);
        }

        return _revisions = revisions;
    }
}
