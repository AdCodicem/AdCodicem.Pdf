namespace AdCodicem.Pdf.Documents;

/// <summary>The revisions of a document, oldest first (<see cref="PdfDocument.GetRevisions"/>).</summary>
/// <remarks>
/// The history is read from the cross-reference chain the document was opened through: from the section <c>startxref</c>
/// names, through each <c>/Prev</c>. What the chain leaves out — an update <c>startxref</c> does not reach, junk after the
/// last <c>%%EOF</c> — is not a revision: it is counted in <see cref="TrailingBytes"/>.
/// </remarks>
public sealed class PdfRevisionHistory
{
    internal PdfRevisionHistory(IReadOnlyList<PdfRevision> revisions, bool isReliable, long trailingBytes)
    {
        Revisions = revisions;
        IsReliable = isReliable;
        TrailingBytes = trailingBytes;
    }

    /// <summary>Gets the revisions, oldest first: the original file's at index 0, the newest last.</summary>
    public IReadOnlyList<PdfRevision> Revisions { get; }

    /// <summary>
    /// Gets a value indicating whether the history is the file's own: false where the reader rebuilt the index at opening, the
    /// history then reconstructed from the trailers its scan found, one revision each, and where the chain loops back on
    /// itself, names a section the reader could not find, or is longer than
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/>, the revisions past that point unknown. What rests on revision
    /// boundaries — a signature's coverage — is undecidable on an unreliable history.
    /// </summary>
    public bool IsReliable { get; }

    /// <summary>
    /// Gets how many bytes lie past the newest revision's end — junk after the last <c>%%EOF</c>, an update the chain does
    /// not reach —, which <see cref="Diagnostics.PdfDiagnosticCodes.RevisionTrailingBytes"/> reports; 0 when none do, and
    /// when the newest revision's end is unknown (<see cref="PdfRevision.End"/>).
    /// </summary>
    public long TrailingBytes { get; }
}
