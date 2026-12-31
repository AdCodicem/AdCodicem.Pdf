namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The opening of a PDF embedded in the document (ISO 32000-1, 12.6.4.4), made with
/// <see cref="PdfLinkTarget.ToEmbedded"/>. One that reaches a file another way — in another document, through an annotation,
/// a parent, or a file embedded in an embedded file — is read as a <see cref="PdfOtherTarget"/>.
/// </summary>
public sealed record PdfEmbeddedTarget : PdfLinkTarget
{
    internal PdfEmbeddedTarget(string attachment, PdfRemoteDestination destination) =>
        (Attachment, Destination) = (attachment, destination);

    /// <summary>Gets the file's name among the document's embedded files.</summary>
    public string Attachment { get; }

    /// <summary>Gets where the file opens; one that holds null where the document says nothing, or nothing ISO 32000 defines.</summary>
    public PdfRemoteDestination Destination { get; }
}
