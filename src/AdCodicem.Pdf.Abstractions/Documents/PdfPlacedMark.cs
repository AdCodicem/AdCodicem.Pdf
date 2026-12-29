namespace AdCodicem.Pdf.Documents;

/// <summary>A mark found in a document (<see cref="IPdfStamper.Find"/>): what it is known by, and the pages that have it.</summary>
/// <param name="Id">What it is known by, as <see cref="PdfMark.Id"/> said when it was put.</param>
/// <param name="Pages">The pages that have it, in the document's order: one at least.</param>
public sealed record PdfPlacedMark(PdfMarkId Id, IReadOnlyList<PdfPageIndex> Pages);
