namespace AdCodicem.Pdf.Documents;

/// <summary>A member that gives no page: the volume carries its file, attached to the document.</summary>
/// <param name="Reason">Why.</param>
public sealed record PdfKeptAttachment(PdfKeptAttachmentReason Reason) : PdfUnpackOutcome;
