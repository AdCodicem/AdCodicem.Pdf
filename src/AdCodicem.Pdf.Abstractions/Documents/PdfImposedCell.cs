namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A cell of an imposed sheet (<see cref="PdfImposedSheet.Cells"/>): a page of the document (<see cref="PdfImposedPage"/>), or
/// none (<see cref="PdfBlankCell"/>). Immutable.
/// </summary>
/// <param name="Area">The cell, in points from the lower-left corner of the sheet.</param>
public closed record PdfImposedCell(PdfRectangle Area);
