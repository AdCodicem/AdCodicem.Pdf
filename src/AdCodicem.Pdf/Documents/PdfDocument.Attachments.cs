using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The document's attachments, made when first asked for.</summary>
    private PdfAttachmentCollection? _attachments;

    /// <inheritdoc cref="IPdfDocument.Attachments"/>
    public PdfAttachmentCollection Attachments
    {
        get
        {
            ThrowIfDisposed();
            return _attachments ??= new PdfAttachmentCollection(this);
        }
    }

    IPdfAttachmentCollection IPdfDocument.Attachments => Attachments;

    /// <summary>
    /// Tells whether object <paramref name="id"/> holds the parameters of a file this document's attachments added: a
    /// dictionary its file's copy fills, never to be shared with another (<see cref="AttachmentContent"/>).
    /// </summary>
    internal bool IsAddedFileParameters(PdfObjectId id) => _attachments?.IsAddedParameters(id) == true;
}
