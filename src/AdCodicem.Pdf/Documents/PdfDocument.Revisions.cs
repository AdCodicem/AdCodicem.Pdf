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

    /// <inheritdoc/>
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

    /// <inheritdoc cref="IPdfDocument.GetRevisions"/>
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

    IPdfRevisionHistory IPdfDocument.GetRevisions(IProgress<PdfProgress>? progress, CancellationToken cancellationToken) =>
        GetRevisions(progress, cancellationToken);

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
