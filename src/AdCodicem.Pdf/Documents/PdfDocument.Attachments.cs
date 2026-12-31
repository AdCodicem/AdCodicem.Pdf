using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The document's attachments, made when first asked for.</summary>
    private PdfAttachmentCollection? _attachments;

    /// <summary>What the document's metadata claims, made when first asked for.</summary>
    private DocumentClaims? _claims;

    /// <summary>The document's annotations, made when first asked for.</summary>
    private PdfAnnotationCollection? _annotations;

    /// <inheritdoc cref="IPdfDocument.Annotations"/>
    public PdfAnnotationCollection Annotations
    {
        get
        {
            ThrowIfDisposed();
            return _annotations ??= new PdfAnnotationCollection(this);
        }
    }

    IPdfAnnotationCollection IPdfDocument.Annotations => Annotations;

    /// <inheritdoc cref="IPdfDocument.Attachments"/>
    public PdfAttachmentCollection Attachments
    {
        get
        {
            ThrowIfDisposed();
            return _attachments ??= new PdfAttachmentCollection(this);
        }
    }

    /// <summary>Gets what the document's metadata claims, read when first asked for.</summary>
    internal DocumentClaims Claims => _claims ??= new DocumentClaims(this);

    IPdfAttachmentCollection IPdfDocument.Attachments => Attachments;

    /// <summary>
    /// Tells whether object <paramref name="id"/> holds the parameters of a file this document's attachments added: a
    /// dictionary its file's copy fills, never to be shared with another (<see cref="AttachmentContent"/>).
    /// </summary>
    internal bool IsAddedFileParameters(PdfObjectId id) => _attachments?.IsAddedParameters(id) == true;
}
