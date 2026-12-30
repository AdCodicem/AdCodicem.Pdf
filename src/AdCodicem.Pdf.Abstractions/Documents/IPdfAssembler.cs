
namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes one document of several (M06, ADR 63): a case file of generated pages and third-party documents. First a plan, which
/// reads every part and writes nothing, then its write.
/// </summary>
/// <remarks>
/// <c>PdfAssembler</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfAssembler
{
    /// <summary>Gets how this assembler reads its parts and writes the document they make.</summary>
    PdfAssemblyOptions Options { get; }

    /// <summary>Reads every part of <paramref name="parts"/>, in order, and plans their assembly; writes nothing.</summary>
    /// <param name="parts">The parts, whose order <see cref="PdfAssemblyOptions.PageOrder"/> takes their pages by.</param>
    /// <param name="progress">Where the analysis reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfSignatureInvalidationException">
    /// A part is certified and the options' <see cref="PdfAssemblyOptions.CertifiedParts"/> refuse it — a copy of its pages
    /// voids the certification —, or a part is signed and <see cref="PdfAssemblyOptions.SignedParts"/> refuse it: the plan
    /// refuses it, before a byte is written. A part's signatures are never carried, each left out and reported.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// Marks were put on the pages of a document given as a part (<see cref="IPdfStamper"/>), or their content was moved
    /// (<see cref="IPdfPageGeometry.FitTo"/>, <see cref="IPdfPageGeometry.MoveOriginToZero"/>,
    /// <see cref="IPdfPageGeometry.FoldUserUnit"/>, <see cref="IPdfPageGeometry.FlattenRotation"/>), saved since or not: open the
    /// file saved in its place.
    /// </exception>
    IPdfAssemblyPlan Analyze(IReadOnlyList<PdfAssemblyPart> parts, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the document <paramref name="plan"/> makes into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of parts unchanged since.</param>
    /// <param name="output">The stream to write to, from where it stands, left open.</param>
    /// <param name="progress">Where the write reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// What the assembly changed beyond what was asked of it, and the diagnostics reading the parts and writing raised.
    /// </returns>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfLimitExceededException">
    /// A read of a part — the copy of its pages, or a merge of the catalog — went past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>: what it read as null is not what the part holds.
    /// </exception>
    PdfOperationReport Write(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the document <paramref name="plan"/> makes into <paramref name="output"/> as <see cref="Write"/> does, the same
    /// bytes, giving them to the stream through its asynchronous writes: an HTTP response, a cloud blob.
    /// </summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of parts unchanged since.</param>
    /// <param name="output">The stream to write to, from where it stands, left open.</param>
    /// <param name="progress">Where the write reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's writes.</param>
    /// <returns>The task of the write, whose result is <see cref="Write"/>'s report.</returns>
    /// <exception cref="AdCodicem.Pdf.Diagnostics.PdfLimitExceededException">
    /// A read of a part — the copy of its pages, or a merge of the catalog — went past
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>: what it read as null is not what the part holds.
    /// </exception>
    ValueTask<PdfOperationReport> WriteAsync(IPdfAssemblyPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
