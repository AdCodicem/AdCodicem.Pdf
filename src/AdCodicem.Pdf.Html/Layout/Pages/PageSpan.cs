using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A page along one direction: its margins around its content, as a block is in what it is in (CSS Paged Media 3, section 3; CSS 2.2, section 10.3.3).</summary>
/// <param name="Sheet">What the margins, the border, the padding and the content take in all.</param>
/// <param name="Start">The margin on the left, or above.</param>
/// <param name="End">The margin on the right, or below.</param>
internal readonly record struct PageSpan(double Sheet, double Start, double End)
{
    /// <summary>Lays a page out along a direction.</summary>
    /// <param name="style">The style of the page.</param>
    /// <param name="sheet">The side of the sheet <c>size</c> asks for.</param>
    /// <param name="edges">What the border and the padding take.</param>
    /// <param name="size">Its <c>width</c>, or its <c>height</c>, a keyword being <c>auto</c>: a page is not sized by what it holds.</param>
    /// <param name="min">The least of it.</param>
    /// <param name="max">The most.</param>
    /// <param name="start">Its margin on the left, or above.</param>
    /// <param name="end">Its margin on the right, or below.</param>
    /// <returns>The sizes. Where the page leaves no margin to <c>auto</c>, the sheet is what they come to.</returns>
    internal static PageSpan Of(ComputedStyle style, double sheet, double edges, StyleValue size, StyleValue min, StyleValue max, StyleValue start, StyleValue end)
    {
        var (before, after) = (StyledLength.Of(start, sheet), StyledLength.Of(end, sheet));
        var content = StyledLength.ContentOf(style, size, sheet, edges);

        // Held as a width is: the most first, then the least, each then being what is asked for (CSS 2.2, section 10.4).
        if (StyledLength.ContentOf(style, max, sheet, edges) is { } most && (content ?? Filling()) > most)
        {
            content = most;
        }

        if (StyledLength.ContentOf(style, min, sheet, edges) is { } least && (content ?? Filling()) < least)
        {
            content = least;
        }

        if (content is not { } given)
        {
            return new PageSpan(sheet, before ?? 0, after ?? 0);
        }

        // What the margins leave to auto takes what remains, were it less than nothing: the content is centered between two. By CSS 2.2, such a margin would be none,
        // and the sheet would grow as it does below; browsers and print engines keep the sheet, and so does this.
        var left = sheet - edges - given - (before ?? 0) - (after ?? 0);

        return (before, after) switch
        {
            (null, null) => new PageSpan(sheet, left / 2, left / 2),
            (null, { } right) => new PageSpan(sheet, left, right),
            ({ } first, null) => new PageSpan(sheet, first, left),
            ({ } first, { } right) => new PageSpan(sheet - left, first, right),
        };

        double Filling() => sheet - edges - (before ?? 0) - (after ?? 0);
    }
}
