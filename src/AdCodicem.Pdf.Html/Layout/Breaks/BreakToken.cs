using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where a page stopped in a block: all that the next page needs of those before it.</summary>
/// <param name="Box">The block.</param>
/// <param name="Place">The place in what it holds.</param>
/// <param name="Done">How much of its height the pages before have, without what <c>box-decoration-break: clone</c> adds to it.</param>
/// <param name="Children">What reads the blocks in it; null where it holds none.</param>
/// <param name="HasMarkerLeft">Whether the marker of a list item is still to be put beside its first line.</param>
/// <param name="Marker">That marker; null where there is none, or none was made yet.</param>
/// <param name="FirstPage">The number of the page it started on.</param>
/// <param name="Floats">What is left of the floats of its block formatting context, where it starts one.</param>
internal sealed record BreakToken(Box Box, ContentPlace Place, LayoutUnit Done, ChildReader? Children, bool HasMarkerLeft, Fragment? Marker, int FirstPage, FloatRest[] Floats)
{
    /// <summary>Lets go of the blocks that are on the pages before, whole: those pages are not laid out again.</summary>
    internal void LetGo()
    {
        for (var at = this; at is not null; at = (at.Place as InChild)?.Child)
        {
            at.LetGoBefore(at.Place);
        }
    }

    private void LetGoBefore(ContentPlace place)
    {
        switch (place)
        {
            case NextChild next:
                Children?.LetGoBefore(next.Index);
                break;
            case InChild inside:
                Children?.LetGoBefore(inside.Next);
                break;
            case RestOf rest:
                LetGoBefore(rest.Then);
                break;
            case NextLine or NoMore:
                break;
        }
    }
}
