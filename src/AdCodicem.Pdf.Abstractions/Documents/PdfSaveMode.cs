namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="IPdfDocument.Save(Stream, PdfSaveOptions?, IProgress{PdfProgress}?, CancellationToken)"/> writes a document.</summary>
public enum PdfSaveMode
{
    /// <summary>
    /// The whole document written anew from its trailer: every object reachable from it renumbered in the order it is met,
    /// what nothing reaches left out, and the streams copied as they are encoded.
    /// </summary>
    FullRewrite,

    /// <summary>
    /// The file the document was read from copied byte for byte, then the change set appended to it as a new revision: each
    /// object changed or added under its own number, each one removed as a free entry, a cross-reference section of the kind
    /// the file's newest is, and a trailer whose <c>/Prev</c> names that section. Nothing the file holds is moved, so the
    /// signatures it carries still cover the bytes they signed; an empty change set writes the file as it is.
    /// </summary>
    Incremental,
}
