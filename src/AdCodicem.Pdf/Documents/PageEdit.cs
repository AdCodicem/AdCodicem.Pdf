using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a save adds to a page it writes, whose object no edit recorded: the marks put on it, the first put first. Shared by the pages
/// that have the same, so that what a document of thousands of pages keeps is a number a page.
/// </summary>
/// <remarks>
/// A transformation of the page joins it as another member, apart from the marks: the save applies it before them, whatever the
/// order of the calls (ADR 74).
/// </remarks>
/// <param name="Marks">The marks.</param>
internal sealed record PageEdit(PageEdit.PlacedMarks Marks)
{
    /// <summary>A mark put on a page, after those put on it before.</summary>
    /// <param name="Before">Those put on it before, or null.</param>
    /// <param name="Mark">The mark.</param>
    /// <param name="Fonts">The fonts it is drawn with.</param>
    internal sealed record PlacedMarks(PlacedMarks? Before, PdfMark Mark, PdfFontRegistry Fonts);
}
