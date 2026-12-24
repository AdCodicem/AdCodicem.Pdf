namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The parts a split will write, found before a byte is written (ADR 68): made by <see cref="IPdfSplitter.Analyze"/>, written
/// by <see cref="IPdfSplitter.Write"/>.
/// </summary>
/// <remarks>
/// A plan is immutable, and exact: the write makes these parts, with these pages, under these names. It applies to the document
/// as it stood when the plan was made, and the write refuses one edited since.
/// </remarks>
public interface IPdfSplitPlan
{
    /// <summary>Gets the parts, in the order they are written; one at least.</summary>
    IReadOnlyList<PdfSplitPart> Parts { get; }

    /// <summary>
    /// Gets what the strategy met that the caller may not expect: pages in no part, a document with nowhere to split it, a file
    /// name the pattern did not give as it stands. An entry's <see cref="PdfOperationEntry.Part"/> is the part's index.
    /// </summary>
    PdfOperationReport Report { get; }
}
