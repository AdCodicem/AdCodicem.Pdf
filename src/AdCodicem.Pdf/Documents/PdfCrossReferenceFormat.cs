namespace AdCodicem.Pdf.Documents;

/// <summary>Which kind of cross-reference section a save writes (<see cref="PdfSaveOptions.CrossReference"/>).</summary>
public enum PdfCrossReferenceFormat
{
    /// <summary>
    /// The kind of the newest section the document was read with: a classic table after a table, a cross-reference stream
    /// after a stream or a hybrid file. A document claiming PDF/A-1, which predates cross-reference streams, gets a table.
    /// </summary>
    Auto,

    /// <summary>A classic cross-reference table and a trailer, which every reader reads; no object stream can go with it.</summary>
    Table,

    /// <summary>A cross-reference stream, which PDF 1.5 brought, and which object streams need.</summary>
    Stream,
}
