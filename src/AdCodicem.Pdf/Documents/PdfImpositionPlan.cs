namespace AdCodicem.Pdf.Documents;

/// <summary>The plan <see cref="PdfImposer.Analyze"/> makes: the sheets, and what their write needs of the analysis.</summary>
/// <param name="document">The document, held open by the caller.</param>
/// <param name="pages">The sheets, and where each page lies on them.</param>
/// <param name="prelude">What the analysis found of the document: the signatures the sheets lose, the version they need.</param>
/// <param name="report">What the layout met.</param>
internal sealed class PdfImpositionPlan(PdfDocument document, ImposedPages pages, PageAssemblyWriter.Prelude prelude, PdfOperationReport report) : IPdfImpositionPlan
{
    /// <summary>Gets the document whose pages are laid.</summary>
    public PdfDocument Document { get; } = document;

    /// <summary>Gets the document's <see cref="PdfDocument.ChangeVersion"/> as the analysis read it.</summary>
    public int ChangeVersion { get; } = document.ChangeVersion;

    /// <summary>Gets the sheets, and where each page lies on them.</summary>
    public ImposedPages Pages { get; } = pages;

    /// <summary>Gets what the analysis found of the document.</summary>
    public PageAssemblyWriter.Prelude Prelude { get; } = prelude;

    /// <summary>Gets how many diagnostics the document had when the analysis began.</summary>
    public required int DiagnosticsFrom { get; init; }

    /// <summary>Gets how many diagnostics the document had counted without keeping when the analysis began.</summary>
    public required int SuppressedFrom { get; init; }

    /// <inheritdoc/>
    public IReadOnlyList<PdfImposedSheet> Sheets => Pages.Sheets;

    /// <inheritdoc/>
    public PdfOperationReport Report { get; } = report;
}
