using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The document's layers, made when first asked for.</summary>
    private PdfLayerCollection? _layers;

    /// <inheritdoc cref="IPdfDocument.Layers"/>
    public PdfLayerCollection Layers
    {
        get
        {
            ThrowIfDisposed();
            return _layers ??= new PdfLayerCollection(this);
        }
    }

    IPdfLayerCollection IPdfDocument.Layers => Layers;

    /// <summary>Throws where the document cannot be read now: it was disposed, or a save of it waits on its output.</summary>
    internal void ThrowIfUnreadable()
    {
        ThrowIfDisposed();
        ThrowIfSavePending();
    }
}
