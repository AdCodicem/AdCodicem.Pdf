using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Turns a damaged document into a sound one, and says precisely what it changed and what was lost (ADR 62): first a plan,
/// every remedy justified by a finding of the structural profile, then its application.
/// </summary>
/// <remarks>
/// <see cref="IPdfRepairer"/> implements it; a caller depends on the interface, which a test substitutes, and registers the
/// implementation as a singleton.
/// </remarks>
public interface IPdfRepairer
{
    /// <summary>Gets how this repairer applies a plan.</summary>
    PdfRepairOptions Options { get; }

    /// <summary>Plans the repair of <paramref name="document"/>, and writes nothing.</summary>
    /// <param name="document">
    /// A document the caller opened, and keeps, with no edit pending: it is left open, and its change set is not touched.
    /// </param>
    /// <param name="progress">Where the analysis reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the analysis.</param>
    /// <returns>Each finding of the structural profile given one remedy, or the reason it is left alone.</returns>
    IPdfRepairPlan Analyze(IPdfDocument document, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Applies <paramref name="plan"/>, writing the repaired file into <paramref name="output"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document unchanged since.</param>
    /// <param name="output">The stream to write to, from where it stands, left open.</param>
    /// <param name="progress">Where the repair reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the repair.</param>
    /// <returns>What the repair changed, what it left alone and why, and what was lost.</returns>
    PdfRepairReport Apply(IPdfRepairPlan plan, Stream output, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);

    /// <summary>Applies <paramref name="plan"/>, writing the repaired file at <paramref name="path"/>.</summary>
    /// <param name="plan">A plan <see cref="Analyze"/> made, of a document unchanged since.</param>
    /// <param name="path">
    /// The file to write: written beside, then moved into place. It must not be the file the plan's document reads, which the
    /// document holds open until it is disposed, nor a pipe or a device: each is refused.
    /// </param>
    /// <param name="progress">Where the repair reports how far it has gone, or null.</param>
    /// <param name="cancellationToken">Cancels the repair.</param>
    /// <returns>What the repair changed, what it left alone and why, and what was lost.</returns>
    PdfRepairReport Apply(IPdfRepairPlan plan, string path, IProgress<PdfProgress>? progress = null, CancellationToken cancellationToken = default);
}
