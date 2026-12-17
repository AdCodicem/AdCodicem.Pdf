using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>
    /// Gives the signatures whose permissions an incremental update of the change set would break, each with the changes that
    /// break one — the write guard's check (M04 slice 9), which M05, M06 and M09 make before they write: the update's revision
    /// built as a save builds it — in memory, past <see cref="PdfSaveOptions.IncrementalMemoryLimit"/> in a temporary file of
    /// <see cref="PdfSaveOptions.TemporaryDirectory"/> where it names one — and judged as a save judges it
    /// (<see cref="SignatureGuard"/>), no output written.
    /// </summary>
    /// <param name="options">The options the update would be saved under, its mode taken as incremental; null for the defaults.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    /// <exception cref="InvalidOperationException">Another operation runs on the document, or it is reading an object or rebuilding its index.</exception>
    /// <exception cref="ArgumentException"><paramref name="options"/> ask for object streams, or for a section of another kind than an incremental update writes.</exception>
    /// <exception cref="Diagnostics.PdfWriteException">The update could not be written, as a save of it would throw.</exception>
    /// <exception cref="System.IO.IOException">
    /// The source ended before a stream's data: the file changed since it was read; or the revision's temporary file could not
    /// be made, written or read back.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException"><see cref="PdfSaveOptions.TemporaryDirectory"/> refuses the revision's temporary file.</exception>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    internal IReadOnlyList<PdfSignatureChanges> WouldBreakSignatures(PdfSaveOptions? options, ref OperationMonitor monitor) =>
        DocumentRewriter.JudgeUpdate(this, options, ref monitor);
}
