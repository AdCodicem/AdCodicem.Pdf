namespace AdCodicem.Pdf.Documents;

/// <summary>A cell left blank: after the last page in a grid, or one that makes a booklet's pages a multiple of four.</summary>
/// <param name="Area">The cell, in points from the lower-left corner of the sheet.</param>
public sealed record PdfBlankCell(PdfRectangle Area) : PdfImposedCell(Area);
