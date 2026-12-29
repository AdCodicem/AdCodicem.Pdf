namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Lays the pages of a document on the sheets of another (M09, ADR 74): several a sheet, or as a booklet to fold. First a plan,
/// which says what each sheet holds and writes nothing, then its write.
/// </summary>
/// <remarks>
/// <c>PdfImposer</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfImposer
{
    /// <summary>Gets how this imposer lays the pages, and how it writes the sheets.</summary>
    PdfImpositionOptions Options { get; }

    /// <summary>Lays the pages of <paramref name="document"/> on sheets; writes nothing.</summary>
    /// <param name="document">The document, which the caller keeps open until the plan is written.</param>
    /// <param name="progress">Where the analysis reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfSignatureInvalidationException">
    /// The document is certified, and <see cref="PdfImpositionOptions.SaveOptions"/> do not allow invalidating signatures; or
    /// its signature fields are signed, and those options refuse signed documents (<see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>). A
    /// signature is never carried onto the sheets.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Marks were put on the pages of the document (<see cref="IPdfStamper"/>), saved since or not: open the file saved in its place.
    /// </exception>
    IPdfImpositionPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the sheets of <paramref name="plan"/> into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the document goes, written forward; it is not closed.</param>
    /// <param name="progress">Where the write reports how far it has gone, one unit a page laid, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>What the write did: what it carried of the document, and what it left behind.</returns>
    PdfOperationReport Write(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the sheets of <paramref name="plan"/> into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// through asynchronous writes.
    /// </summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the document goes, written forward; it is not closed.</param>
    /// <param name="progress">Where the write reports how far it has gone, one unit a page laid, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's writes.</param>
    /// <returns>The task of the write, whose result is what the write did.</returns>
    ValueTask<PdfOperationReport> WriteAsync(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
