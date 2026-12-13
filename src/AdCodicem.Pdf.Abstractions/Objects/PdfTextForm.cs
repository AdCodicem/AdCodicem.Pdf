namespace AdCodicem.Pdf.Objects;

/// <summary>The encodings a text string is read in, told by the bytes that start it (ISO 32000-2 7.9.2.2).</summary>
internal enum PdfTextForm
{
    /// <summary>No byte order mark: PDFDocEncoding, a byte per character.</summary>
    PdfDocEncoding,

    /// <summary>After <c>FE FF</c>: UTF-16, big-endian, as ISO 32000 writes it.</summary>
    Utf16BigEndian,

    /// <summary>After <c>FF FE</c>: UTF-16, little-endian, which no part of ISO 32000 allows and some producers write.</summary>
    Utf16LittleEndian,

    /// <summary>After <c>EF BB BF</c>: UTF-8, from PDF 2.0.</summary>
    Utf8,
}
