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

    /// <summary>Gives whether <paramref name="mark"/> holds a drawing of the caller's, which the save alone knows.</summary>
    public static bool Draws(PdfMark mark) => mark is PdfStamp stamp && stamp.Elements.Any(static element => element is PdfStampDrawing);

    /// <summary>The marks put on a page.</summary>
    internal closed record PlacedMarks;

    /// <summary>No mark.</summary>
    internal sealed record NoMark : PlacedMarks;

    /// <summary>A mark put on a page, after those put on it before.</summary>
    /// <param name="Before">What was put on it before.</param>
    /// <param name="Mark">The mark.</param>
    /// <param name="Forms">What the pages of other documents and the images it draws became in the document, in their order.</param>
    /// <param name="Fonts">The fonts it is drawn with.</param>
    /// <param name="Conformance">What is done where what a drawing in it draws breaks a claim of the document's.</param>
    /// <param name="Numbers">The numbers its call gave the pages; <see cref="PageNumbers.None"/> for a mark that numbers none.</param>
    internal sealed record PlacedMark(PlacedMarks Before, PdfMark Mark, BroughtForms Forms, PdfFontRegistry Fonts, PdfConformancePolicy Conformance, PageNumbers Numbers) : PlacedMarks;

    /// <summary>What one stamping brought of other files: by itself, not by what it holds, it names that stamping.</summary>
    /// <param name="forms">The form each of the stamp's pages and images became, in their order.</param>
    internal sealed class BroughtForms(PageForm[] forms)
    {
        /// <summary>Gets what a stamp that draws no other file brings.</summary>
        public static BroughtForms None { get; } = new([]);

        /// <summary>Gets the form each of the stamp's pages and images became, in their order.</summary>
        public PageForm[] Forms { get; } = forms;
    }

    /// <summary>What the caller draws on a page, run by each save, after what was put on it before.</summary>
    /// <param name="Before">What was put on it before.</param>
    /// <param name="Draw">What draws.</param>
    /// <param name="Depth">Whether it draws over the page's content or under it.</param>
    /// <param name="Fonts">The fonts it may draw with.</param>
    /// <param name="Conformance">What is done where what it draws breaks a claim of the document's.</param>
    internal sealed record PlacedDrawing(PlacedMarks Before, Action<IPdfCanvas> Draw, PdfMarkDepth Depth, PdfFontRegistry Fonts, PdfConformancePolicy Conformance) : PlacedMarks;
}
