using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What every reference read from a document resolves through: the document itself, so that each read a reference makes
/// meets the document's own checks — <see cref="ObjectDisposedException"/> once it is disposed, and M03's change set once
/// there is one (#191).
/// </summary>
/// <remarks>
/// It is the source a reference's public <see cref="PdfReference.Source"/> gives, and the document is not: a holder of a
/// reference can read through it and do nothing else — it cannot dispose of the document, nor reach its reader.
/// </remarks>
internal sealed class DocumentObjectSource(PdfDocument document) : IPdfObjectSource, IPdfReferenceChainObserver
{
    /// <summary>Gets the reader behind the document, for what a value read from it asks of the reader that read it.</summary>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    internal PdfFileReader Reader => document.Reader;

    /// <inheritdoc/>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public PdfObject GetObject(PdfObjectId id) => document.GetObject(id);

    /// <inheritdoc/>
    void IPdfReferenceChainObserver.ChainCut(PdfReference start) => ((IPdfReferenceChainObserver)Reader).ChainCut(start);

    /// <inheritdoc/>
    void IPdfReferenceChainObserver.ChainCut(PdfReference start, PdfObjectId loopsBackTo) =>
        ((IPdfReferenceChainObserver)Reader).ChainCut(start, loopsBackTo);
}
