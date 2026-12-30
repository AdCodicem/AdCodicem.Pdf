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
    /// Marks were put on the pages of the document (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), saved since or not: open the
    /// file saved in its place.
    /// </exception>
    IPdfImpositionPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the sheets of <paramref name="plan"/> into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the document goes, written forward; it is not closed.</param>
    /// <param name="progress">Where the write reports how far it has gone, one unit a page laid, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>What the write did: what it carried of the document, and what it left behind.</returns>
    /// <exception cref="ArgumentException">The plan is not one this service made; its document was edited since; or <paramref name="output"/> does not write.</exception>
    /// <exception cref="InvalidOperationException">Another operation runs on the document.</exception>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfSignatureInvalidationException">
    /// The document is certified, and <see cref="Options"/> refuse it, though those of the service that analyzed it took it.
    /// </exception>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfWriteException">An object holds a value no file holds.</exception>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfLimitExceededException">
    /// A page's content passes a limit of the reader, joined or checked, whether limits throw or not; or a read reached another, which throw.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    PdfOperationReport Write(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the sheets of <paramref name="plan"/> into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// through asynchronous writes.
    /// </summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the document goes, written forward; it is not closed.</param>
    /// <param name="progress">Where the write reports how far it has gone, one unit a page laid, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's writes.</param>
    /// <returns>The task of the write, whose result is what the write did; it fails as <see cref="Write"/> throws.</returns>
    ValueTask<PdfOperationReport> WriteAsync(IPdfImpositionPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
