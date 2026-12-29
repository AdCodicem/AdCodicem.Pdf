namespace AdCodicem.Pdf.Documents;

/// <summary>A cell that holds a page of the document.</summary>
/// <param name="Area">The cell, in points from the lower-left corner of the sheet.</param>
/// <param name="Page">The page, by its index in the document imposed.</param>
/// <param name="Bounds">Where the page's visible area lies on the sheet, within the cell.</param>
/// <param name="Scale">By how much the page is scaled: 1 keeps its size.</param>
/// <param name="Turned">Whether the page is turned a quarter counterclockwise from how a reader shows it.</param>
public sealed record PdfImposedPage(PdfRectangle Area, PdfPageIndex Page, PdfRectangle Bounds, double Scale, bool Turned) : PdfImposedCell(Area);
