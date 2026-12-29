using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a save adds to a page it writes, whose object no edit recorded: the marks put on it, the first put first, and where its content
/// goes. Pages marked alike share one, so that what a document of thousands of pages keeps is a number a page; a page whose content moves has
/// its own.
/// </summary>
/// <remarks>The save moves the content before it draws the marks, whatever the order of the calls (ADR 74).</remarks>
/// <param name="Marks">The marks.</param>
/// <param name="Transform">Where the page's own content goes.</param>
internal sealed record PageEdit(PageEdit.PlacedMarks Marks, PageTransform Transform)
{
    /// <summary>Gets the edit that adds nothing.</summary>
    public static PageEdit None { get; } = new(new NoMark(), PageTransform.None);

    /// <summary>The marks put on a page.</summary>
    internal closed record PlacedMarks;

    /// <summary>No mark.</summary>
    internal sealed record NoMark : PlacedMarks;

    /// <summary>A mark put on a page, after those put on it before.</summary>
    /// <param name="Before">Those put on it before.</param>
    /// <param name="Mark">The mark.</param>
    /// <param name="Fonts">The fonts it is drawn with.</param>
    internal sealed record PlacedMark(PlacedMarks Before, PdfMark Mark, PdfFontRegistry Fonts) : PlacedMarks;
}
