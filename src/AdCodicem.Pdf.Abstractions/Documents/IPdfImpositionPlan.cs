namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The sheets an imposition will write, found before a byte is written (ADR 74): made by <see cref="IPdfImposer.Analyze"/>,
/// written by <see cref="IPdfImposer.Write"/>.
/// </summary>
/// <remarks>
/// A plan is immutable, and exact: the write makes these sheets, with these pages in these places. It applies to the document as
/// it stood when the plan was made, and the write refuses one edited since.
/// </remarks>
public interface IPdfImpositionPlan
{
    /// <summary>Gets the sheets, in the order they are written; one at least.</summary>
    IReadOnlyList<PdfImposedSheet> Sheets { get; }

    /// <summary>
    /// Gets what the layout met that the caller may not expect: the blank pages a booklet needed. The write's own report holds it too.
    /// </summary>
    PdfOperationReport Report { get; }
}
