namespace AdCodicem.Pdf.Documents;

/// <summary>What the analysis of an assembly found of one part (<see cref="IPdfAssemblyPlan.Parts"/>).</summary>
/// <param name="Part">The part, as the caller gave it.</param>
/// <param name="SourcePageCount">How many pages the part's document has.</param>
/// <param name="PageCount">How many of them the assembly takes.</param>
public sealed record PdfAssemblyPartPlan(PdfAssemblyPart Part, int SourcePageCount, int PageCount);
