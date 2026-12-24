namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfSplitter.Analyze"/> makes: the parts, and what their write needs of the analysis.</summary>
/// <param name="document">The document, held open by the caller.</param>
/// <param name="parts">The parts.</param>
/// <param name="preludes">What the analysis found of each part's pages: the signatures they lose, the version they need.</param>
/// <param name="report">What the strategy met.</param>
internal sealed class PdfSplitPlan(PdfDocument document, PdfSplitPart[] parts, PageAssemblyWriter.Prelude[] preludes, PdfOperationReport report) : IPdfSplitPlan
{
    /// <summary>Gets the document the parts are taken from.</summary>
    public PdfDocument Document { get; } = document;

    /// <summary>Gets the document's <see cref="PdfDocument.ChangeVersion"/> as the analysis read it.</summary>
    public int ChangeVersion { get; } = document.ChangeVersion;

    /// <summary>Gets what the analysis found of each part, by its index.</summary>
    public PageAssemblyWriter.Prelude[] Preludes { get; } = preludes;

    /// <summary>Gets how many diagnostics the document had when the analysis began.</summary>
    public required int DiagnosticsFrom { get; init; }

    /// <summary>Gets how many diagnostics the document had counted without keeping when the analysis began.</summary>
    public required int SuppressedFrom { get; init; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfSplitPart> Parts { get; } = Array.AsReadOnly(parts);

    /// <inheritdoc/>
    public PdfOperationReport Report { get; } = report;
}
