namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="PdfDocument.Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> writes a document.</summary>
public enum PdfSaveMode
{
    /// <summary>
    /// The whole document written anew from its trailer: every object reachable from it renumbered in the order it is met,
    /// what nothing reaches left out, and the streams copied as they are encoded.
    /// </summary>
    FullRewrite,
}
