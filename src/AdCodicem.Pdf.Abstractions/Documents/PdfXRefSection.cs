namespace AdCodicem.Pdf.Documents;

/// <summary>One cross-reference section of a revision, where the reader found it (<see cref="IPdfRevision.Sections"/>).</summary>
/// <param name="Offset">
/// Where the section starts, a position in the file — past any bytes before the header —: where the reader found it, which
/// is where the file names it unless it was found a few bytes off; for a table of a history reconstructed from a rebuilt
/// index (<see cref="IPdfRevisionHistory.IsReliable"/>), where its <c>trailer</c> keyword lies, the one place the rebuild's
/// scan records; for a <see cref="PdfXRefSectionKind.Missing"/> section,
/// where the file names it, or −1 where the file names it by something that is no offset.
/// </param>
/// <param name="Kind">What the section is.</param>
/// <param name="StreamOffset">
/// Where the cross-reference stream a <see cref="PdfXRefSectionKind.HybridTable"/> names starts, as the reader found it;
/// null for every other kind, and where no stream was read where the table names it.
/// </param>
public readonly record struct PdfXRefSection(long Offset, PdfXRefSectionKind Kind, long? StreamOffset = null);
