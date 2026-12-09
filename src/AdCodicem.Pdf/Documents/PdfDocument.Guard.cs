using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>
    /// Gives the signatures whose permissions an incremental update of the change set would break, each with the changes that
    /// break one — the write guard's check (M04 slice 9), which M05, M06 and M09 make before they write: the update's revision
    /// built in memory and judged as a save judges it (<see cref="SignatureGuard"/>), nothing written.
    /// </summary>
    /// <param name="monitor">The operation's token and reporter.</param>
    /// <exception cref="InvalidOperationException">Another operation runs on the document, or it is reading an object or rebuilding its index.</exception>
    internal IReadOnlyList<PdfSignatureChanges> WouldBreakSignatures(ref OperationMonitor monitor) => DocumentRewriter.JudgeUpdate(this, ref monitor);
}
