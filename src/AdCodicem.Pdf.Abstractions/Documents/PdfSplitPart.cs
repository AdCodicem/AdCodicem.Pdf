namespace AdCodicem.Pdf.Documents;

/// <summary>One part a split writes (<see cref="IPdfSplitPlan.Parts"/>).</summary>
/// <param name="Index">The part's place among the parts, counted from 0.</param>
/// <param name="Title">
/// What the part is, for a person to read: its bookmark's title, in a split by bookmark; otherwise the pages it holds, by
/// their labels or by their numbers counted from 1.
/// </param>
/// <param name="Pages">The document's pages the part holds, in order, each once.</param>
/// <param name="FileName">
/// The part's file name, with its extension: safe on every file system, and no other part's, whatever its case.
/// </param>
public sealed record PdfSplitPart(int Index, string Title, IReadOnlyList<PdfPageIndex> Pages, string FileName);
