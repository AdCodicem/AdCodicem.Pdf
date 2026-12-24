using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes one volume of a portfolio (ADR 68): its PDF members' pages in the collection's order, a bookmark for each member and
/// for each folder, the other members attached. First a plan, which reads the members and writes nothing, then its write.
/// </summary>
/// <remarks>
/// <c>PdfUnpacker</c> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfUnpacker
{
    /// <summary>Gets how this unpacker reads a portfolio and writes its volume.</summary>
    PdfUnpackOptions Options { get; }

    /// <summary>Reads every member of the portfolio <paramref name="document"/> is, and plans its volume; writes nothing.</summary>
    /// <param name="document">The portfolio's document, open and unedited until the plan is disposed.</param>
    /// <param name="progress">Where the analysis reports how far it has gone, or null: a unit a page taken.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>The plan, which the caller disposes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="document"/> is no portfolio (<see cref="IPdfDocument.Portfolio"/> is null), has no page to make a volume
    /// of, its members' and its own, or is not one <c>PdfReader</c> opened; or the options' page order
    /// (<see cref="PdfAssemblyOptions.PageOrder"/>) takes another number of parts than the volume has.
    /// </exception>
    /// <exception cref="PdfEncryptedException"><paramref name="document"/> is encrypted.</exception>
    /// <exception cref="PdfSignatureInvalidationException">
    /// A member is signed or certified, and <see cref="PdfUnpackOptions.SignedMembers"/> refuse it.
    /// </exception>
    /// <exception cref="PdfLimitExceededException">
    /// A read reached one of the reader's limits, and the document or the options' reader throw on one, or the read was the search
    /// for the portfolio's own signatures, one of which could have been missed.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// The scratch storage's callback gave no stream, or one that does not read, write and seek; or another operation is under way
    /// on the document.
    /// </exception>
    /// <exception cref="IOException">The portfolio's file cannot be read, or the scratch storage cannot be written.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="document"/> was disposed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    IPdfUnpackPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Writes the volume <paramref name="plan"/> makes into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, not disposed, its document unedited since.</param>
    /// <param name="output">The stream to write to, from where it stands, left open.</param>
    /// <param name="progress">Where the write reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>
    /// What the unpacking found and changed: the entries of its analysis first, then those of the assembly, each naming its part
    /// (<see cref="PdfUnpackedPages.Part"/>), and the diagnostics of the reading and of the write.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> or <paramref name="output"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="plan"/> is not one a <c>PdfUnpacker</c> made; <paramref name="output"/> does not write; or the portfolio's
    /// document was edited since it was analyzed.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfAssemblyOptions.BasePart"/> of the options' <see cref="PdfUnpackOptions.AssemblyOptions"/> is past the last part.
    /// </exception>
    /// <exception cref="InvalidOperationException">Another operation is under way on the portfolio's document.</exception>
    /// <exception cref="IOException">A file or the scratch storage cannot be read, or the output cannot be written.</exception>
    /// <exception cref="ObjectDisposedException">The plan, or the portfolio's document, was disposed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled: what was written so far stays in the output.</exception>
    /// <exception cref="PdfLimitExceededException">A guard cut what a member holds: what it read as null is not what the member holds.</exception>
    /// <exception cref="PdfWriteException">The volume cannot be written as a PDF.</exception>
    PdfOperationReport Write(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Writes the volume <paramref name="plan"/> makes into <paramref name="output"/> as <see cref="Write"/> does, the same bytes,
    /// giving them to the stream through its asynchronous writes.
    /// </summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, not disposed, its document unedited since.</param>
    /// <param name="output">The stream to write to, from where it stands, left open.</param>
    /// <param name="progress">Where the write reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the write, and is given to the stream's writes.</param>
    /// <returns>The task of the write, whose result is <see cref="Write"/>'s report; it fails as <see cref="Write"/> throws.</returns>
    ValueTask<PdfOperationReport> WriteAsync(IPdfUnpackPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
