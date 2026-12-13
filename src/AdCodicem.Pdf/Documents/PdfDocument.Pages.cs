using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>Gets what the document's edits reported beyond what was asked of them, which a save carries in its result.</summary>
    internal PdfOperationReport PendingReport => _changes?.Report() ?? PdfOperationReport.Empty;

    /// <summary>Makes a reference to object <paramref name="id"/> that resolves through this document.</summary>
    internal PdfReference ReferenceTo(PdfObjectId id) => new(id, _objectSource);

    /// <summary>Records what an edit did beyond what was asked of it, for the save's report.</summary>
    internal void Report(PdfOperationEntry entry) => StartEdit().Report(entry);

    /// <summary>The document's pages, made when first asked for.</summary>
    private PdfPageCollection? _pages;

    /// <inheritdoc cref="IPdfDocument.Pages"/>
    public PdfPageCollection Pages
    {
        get
        {
            ThrowIfDisposed();
            return _pages ??= new PdfPageCollection(this);
        }
    }

    IPdfPageCollection IPdfDocument.Pages => Pages;
}
