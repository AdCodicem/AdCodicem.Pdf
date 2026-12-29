using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a save wrote, and what it noticed while writing.</summary>
public sealed class PdfSaveResult
{
    internal PdfSaveResult(long bytesWritten, string version, PdfSaveMode mode, int objectsWritten, PdfDiagnostics diagnostics, CrossReferencePlan crossReference = default)
    {
        CrossReference = crossReference;
        BytesWritten = bytesWritten;
        Version = PdfVersion.Create(version);
        Mode = mode;
        ObjectsWritten = objectsWritten;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets how many bytes the save wrote: for an incremental update, the file's and its revision's.</summary>
    public long BytesWritten { get; }

    /// <summary>
    /// Gets the version of PDF the file written declares, such as <c>1.7</c>: the version its header names — or, for an
    /// incremental update, the version the file read declared, as ISO 32000 defines one, or the catalog's <c>/Version</c> the
    /// update raised it to.
    /// </summary>
    public PdfVersion Version { get; }

    /// <summary>Gets how the document was written.</summary>
    public PdfSaveMode Mode { get; }

    /// <summary>
    /// Gets how many indirect objects the save wrote: the lengths of the streams it wrote on the fly, its object streams and
    /// its cross-reference stream included; for an incremental update, those of its revision alone.
    /// </summary>
    public int ObjectsWritten { get; }

    /// <summary>
    /// Gets what the save noticed: the objects it left out or wrote as null, the entries it removed, the guarantees it
    /// broke at the caller's request — the save's own record, apart from the reader's <see cref="IPdfDocument.Diagnostics"/>.
    /// </summary>
    public PdfDiagnostics Diagnostics { get; }

    /// <summary>
    /// Gets what the document's edits changed beyond what was asked of them, as the save wrote them: the references to a
    /// page removed that their owners dropped (<see cref="IPdfPageCollection.RemoveAt"/>), and what the content of a page marked left open
    /// (<see cref="IPdfStamper"/>). Empty when no edit reported anything.
    /// </summary>
    public PdfOperationReport Report { get; internal init; } = PdfOperationReport.Empty;

    /// <summary>Gets what the save wrote to locate its objects: a cross-reference stream, object streams.</summary>
    internal CrossReferencePlan CrossReference { get; }
}
