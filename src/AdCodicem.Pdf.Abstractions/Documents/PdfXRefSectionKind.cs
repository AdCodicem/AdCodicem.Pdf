namespace AdCodicem.Pdf.Documents;

/// <summary>What a cross-reference section of a revision is (<see cref="PdfXRefSection"/>).</summary>
public enum PdfXRefSectionKind
{
    /// <summary>A classic table: the <c>xref</c> keyword, its rows and its trailer.</summary>
    Table,

    /// <summary>A cross-reference stream, whose dictionary is its trailer.</summary>
    Stream,

    /// <summary>
    /// A classic table whose trailer names a cross-reference stream through <c>/XRefStm</c>, a hybrid file's: the two are
    /// one section, the stream at <see cref="PdfXRefSection.StreamOffset"/>.
    /// </summary>
    HybridTable,

    /// <summary>
    /// A section the chain names that the reader could neither find nor read: the revisions older than it are unknown, and
    /// the history is not reliable (<see cref="IPdfRevisionHistory.IsReliable"/>).
    /// </summary>
    Missing,
}
