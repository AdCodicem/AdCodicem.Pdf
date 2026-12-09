using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>
    /// Gives the signatures whose permissions <paramref name="changes"/> would break if written as the next revision, each with
    /// its classified changes — the write guard's check (M04 slice 9), which M05, M06 and M09 make before they write.
    /// </summary>
    /// <param name="changes">The change set to judge, or null.</param>
    /// <param name="monitor">The operation's token and reporter.</param>
    internal IReadOnlyList<PdfSignatureChanges> WouldBreakSignatures(PdfChangeSet? changes, ref OperationMonitor monitor) =>
        SignatureGuard.WouldBreak(this, changes, ref monitor);
}
