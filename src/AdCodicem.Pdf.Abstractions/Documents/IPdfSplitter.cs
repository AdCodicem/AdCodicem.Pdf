namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes several documents of one (M07, ADR 68), each a copy of some of its pages with what belongs to them. First a plan,
/// which says what each part holds and writes nothing, then its write.
/// </summary>
/// <remarks>
/// <c>PdfSplitter</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfSplitter
{
    /// <summary>Gets where this splitter starts each part, and how it names and writes them.</summary>
    PdfSplitOptions Options { get; }

    /// <summary>Finds the parts <paramref name="document"/> splits into; writes nothing.</summary>
    /// <param name="document">The document, which the caller keeps open until the plan is written.</param>
    /// <param name="progress">Where the analysis reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfSignatureInvalidationException">
    /// The document is certified and <see cref="PdfSplitOptions.CertifiedParts"/> refuse it, or signed and
    /// <see cref="PdfSplitOptions.SignedParts"/> refuse it. A signature is never carried into a part.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Marks were put on the pages of the document (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), saved since or not: open the
    /// file saved in its place.
    /// </exception>
    IPdfSplitPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the parts of <paramref name="plan"/> into <paramref name="output"/>, one at a time.</summary>
    /// <remarks>
    /// A write that a limit, a cancellation or a failure stops leaves the parts written before in a folder, and in the streams
    /// a function gave, each whole; an archive is there only once it holds every part.
    /// </remarks>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the parts go.</param>
    /// <param name="progress">Where the write reports how far it has gone, over the pages of every part, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>What the write of each part did.</returns>
    PdfSplitResult Write(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the parts of <paramref name="plan"/> into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// through asynchronous writes.
    /// </summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document still open and unchanged since.</param>
    /// <param name="output">Where the parts go.</param>
    /// <param name="progress">Where the write reports how far it has gone, over the pages of every part, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the streams' writes.</param>
    /// <returns>The task of the write, whose result is what the write of each part did.</returns>
    ValueTask<PdfSplitResult> WriteAsync(IPdfSplitPlan plan, PdfSplitOutput output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
