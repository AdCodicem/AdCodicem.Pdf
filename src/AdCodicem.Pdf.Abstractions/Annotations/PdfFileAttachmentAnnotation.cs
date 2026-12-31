namespace AdCodicem.Pdf.Annotations;

/// <summary>A file pinned on the page, as the file has it: its bytes are read from the document's attachments (<see cref="Documents.IPdfDocument.Attachments"/>).</summary>
public sealed record PdfFileAttachmentAnnotation : PdfMarkupAnnotation
{
    internal PdfFileAttachmentAnnotation()
    {
    }

    /// <summary>Gets the icon the file is shown as; <see cref="PdfAttachmentIcon.PushPin"/> where the file does not say.</summary>
    public PdfAttachmentIcon Icon { get; internal init; } = PdfAttachmentIcon.PushPin;

    /// <summary>Gets the name of the file; null where the document does not say.</summary>
    public string? FileName { get; internal init; }
}
