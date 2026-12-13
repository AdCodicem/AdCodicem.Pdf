namespace AdCodicem.Pdf.Documents;

/// <summary>Which kind of cross-reference section a save writes (<see cref="PdfSaveOptions.CrossReference"/>).</summary>
public enum PdfCrossReferenceFormat
{
    /// <summary>
    /// The kind of the newest section the document was read with: a classic table after a table, a cross-reference stream
    /// after a stream or a hybrid file — a table naming a stream through <c>/XRefStm</c>, which is never written. After an
    /// index the reader rebuilt, a stream when the rebuild found a cross-reference stream or an object stream, a table
    /// otherwise. A document whose XMP metadata claims PDF/A-1, which predates cross-reference streams, gets a table. A
    /// stream whatever the input when <see cref="PdfSaveOptions.ObjectStreams"/> is <see cref="PdfObjectStreamMode.Generate"/>,
    /// which needs one.
    /// </summary>
    Auto,

    /// <summary>A classic cross-reference table and a trailer, which every reader reads; no object stream can go with it.</summary>
    Table,

    /// <summary>A cross-reference stream, which PDF 1.5 brought, and which object streams need.</summary>
    Stream,
}
