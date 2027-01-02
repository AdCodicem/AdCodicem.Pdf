namespace AdCodicem.Pdf.Html.Layout;

/// <summary>An absolutely positioned box whose place is counted from the end of what contains it, and waits for the page that one ends on.</summary>
/// <param name="Box">The box, from the left of what contains it.</param>
/// <param name="Before">Those that came before it; null for the first. A page that none ends on has them from the one before as they are.</param>
internal sealed record FromEnd(AbsoluteBox Box, FromEnd? Before)
{
    /// <summary>Gives them all.</summary>
    /// <param name="last">The last; null where there is none.</param>
    /// <returns>The boxes, in the order of the document.</returns>
    internal static IEnumerable<AbsoluteBox> In(FromEnd? last)
    {
        var boxes = new Stack<AbsoluteBox>();

        for (; last is not null; last = last.Before)
        {
            boxes.Push(last.Box);
        }

        return boxes;
    }
}
