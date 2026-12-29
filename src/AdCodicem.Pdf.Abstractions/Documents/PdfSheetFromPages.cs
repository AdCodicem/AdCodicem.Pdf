namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Sheets made from the pages' own size (<see cref="PdfImpositionSheet.FromPages"/>): every sheet has the same, whose cells are the
/// smallest that hold each page of the document at its own size.
/// </summary>
/// <remarks>
/// A cell stands or lies as most pages do; a page that does not is turned, unless pages are kept upright
/// (<see cref="PdfImpositionOptions.TurnPages"/>). A page smaller than its cell is centered in it. Pages are scaled down only where a
/// side of the sheet, or of the page, would pass the 14,400 points a page may have.
/// </remarks>
public sealed record PdfSheetFromPages : PdfImpositionSheet
{
    internal PdfSheetFromPages()
    {
    }
}
