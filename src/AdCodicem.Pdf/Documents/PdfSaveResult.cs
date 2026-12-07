using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a save wrote, and what it noticed while writing.</summary>
public sealed class PdfSaveResult
{
    internal PdfSaveResult(long bytesWritten, string version, PdfSaveMode mode, int objectsWritten, PdfDiagnostics diagnostics, CrossReferencePlan crossReference = default)
    {
        CrossReference = crossReference;
        BytesWritten = bytesWritten;
        Version = version;
        Mode = mode;
        ObjectsWritten = objectsWritten;
        Diagnostics = diagnostics;
    }

    /// <summary>Gets how many bytes the save wrote.</summary>
    public long BytesWritten { get; }

    /// <summary>Gets the version of PDF the file's header names, such as <c>1.7</c>.</summary>
    public string Version { get; }

    /// <summary>Gets how the document was written.</summary>
    public PdfSaveMode Mode { get; }

    /// <summary>
    /// Gets how many indirect objects the save wrote: the lengths of the streams it wrote on the fly, its object streams and
    /// its cross-reference stream included.
    /// </summary>
    public int ObjectsWritten { get; }

    /// <summary>
    /// Gets what the save noticed: the objects it left out or wrote as null, the entries it removed, the guarantees it
    /// broke at the caller's request — the save's own record, apart from the reader's <see cref="PdfDocument.Diagnostics"/>.
    /// </summary>
    public PdfDiagnostics Diagnostics { get; }

    /// <summary>Gets what the save wrote to locate its objects: a cross-reference stream, object streams.</summary>
    internal CrossReferencePlan CrossReference { get; }
}
