namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an assembly will write, found before a byte is written (ADR 63): made by <see cref="IPdfAssembler.Analyze"/>, written by
/// <see cref="IPdfAssembler.Write"/>.
/// </summary>
/// <remarks>
/// A plan is immutable. It applies to the parts as they stood when it was made: a file changed, or a document edited, since
/// makes it stale, and the write refuses a part whose pages no longer match.
/// </remarks>
public interface IPdfAssemblyPlan
{
    /// <summary>Gets what the analysis found of each part, in the order the parts were given.</summary>
    IReadOnlyList<PdfAssemblyPartPlan> Parts { get; }

    /// <summary>Gets how many pages the document made of parts will have.</summary>
    int PageCount { get; }
}
