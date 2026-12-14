namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an assembly will write, found before a byte is written (ADR 63): made by <see cref="IPdfAssembler.Analyze"/>, written by
/// <see cref="IPdfAssembler.Write"/>.
/// </summary>
/// <remarks>
/// A plan is immutable. It applies to the parts as they stood when it was made, and is the caller's to keep in step with them:
/// the write refuses a part whose page count changed since, or whose pages are no longer the ones found, and otherwise writes
/// a file replaced by another of as many pages under the ranges the plan resolved.
/// </remarks>
public interface IPdfAssemblyPlan
{
    /// <summary>Gets what the analysis found of each part, in the order the parts were given.</summary>
    IReadOnlyList<PdfAssemblyPartPlan> Parts { get; }

    /// <summary>Gets how many pages the document made of parts will have.</summary>
    int PageCount { get; }
}
