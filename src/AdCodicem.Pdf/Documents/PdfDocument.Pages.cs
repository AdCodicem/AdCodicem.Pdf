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

    /// <summary>
    /// Gets the document's pages, in the order the page tree lists them, each with what it inherits resolved
    /// (<see cref="PdfPage"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The pages are those M02's validation counts, and qpdf: a kid that is null, names an object the file lacks, or is
    /// neither a page nor a node takes the place of a page with nothing on it (<see cref="PdfPage.IsStandIn"/>); a page or a
    /// node the tree lists again is listed again, up to a bound no valid tree reaches
    /// (<see cref="Diagnostics.PdfDiagnosticCodes.PagesRepeatsCut"/>); a kid that loops back lists nothing.
    /// </para>
    /// <para>
    /// The tree is walked when the collection is first read, and again after the document changes: the collection keeps a
    /// few bytes a page, and each <see cref="PdfPage"/> is made when asked for.
    /// </para>
    /// </remarks>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public PdfPageCollection Pages
    {
        get
        {
            ThrowIfDisposed();
            return _pages ??= new PdfPageCollection(this);
        }
    }
}
