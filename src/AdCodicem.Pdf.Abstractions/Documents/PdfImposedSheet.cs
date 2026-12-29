namespace AdCodicem.Pdf.Documents;

/// <summary>A sheet an imposition will write: one page of the document written.</summary>
/// <param name="Size">The sheet's size.</param>
/// <param name="Cells">
/// Its cells, in the order pages fill a grid, or from left to right for a booklet; every one, those left blank included.
/// </param>
public sealed record PdfImposedSheet(PdfPageSize Size, IReadOnlyList<PdfImposedCell> Cells);
