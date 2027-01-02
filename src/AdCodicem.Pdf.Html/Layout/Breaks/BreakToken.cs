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
    /// <summary>Gets the boxes it contains that are placed from its end, which is on a page to come; null where there is none.</summary>
    internal FromEnd? FromEnd { get; init; }

    /// <summary>Gets how many boxes the place is in, one in the other: each is laid out again on the next page.</summary>
    internal int Depth
    {
        get
        {
            var depth = 1;

            for (var at = Place as InChild; at is not null; at = at.Child.Place as InChild)
            {
                depth++;
            }

            return depth;
        }
    }

    /// <summary>Gives how many blocks of a body given in sections are on the pages before, whole or not.</summary>
    /// <param name="sections">What the sections come to.</param>
    /// <returns>How many: none where the body has not started.</returns>
    internal int StartedOf(SectionBlocks sections)
    {
        for (var at = this; at is not null; at = (at.Place as InChild)?.Child)
        {
            if ((at.Box as BlockBox)?.Content is BlockChildren children && children.AreOf(sections))
            {
                return StartedBy(at.Place);
            }
        }

        return 0;
    }

    private static int StartedBy(ContentPlace place)
    {
        while (place is RestOf rest)
        {
            place = rest.Then;
        }

        return place switch
        {
            NextChild next => next.Index,
            InChild inside => inside.Next,
            RestOf or NextLine or SideBySide or NoMore => int.MaxValue,
        };
    }

    /// <summary>Lets go of the blocks that are on the pages before, whole: those pages are not laid out again.</summary>
    internal void LetGo()
    {
        var isMeasured = false;

        for (var at = this; at is not null; at = (at.Place as InChild)?.Child)
        {
            isMeasured |= at.Box.Sizes is not null;
            at.LetGoBefore(at.Place, isMeasured);
        }
    }

    private void LetGoBefore(ContentPlace place, bool isMeasured)
    {
        switch (place)
        {
            case NextChild next:
                Children?.LetGoBefore(next.Index, isMeasured);
                break;
            case InChild inside:
                Children?.LetGoBefore(inside.Next, isMeasured);
                break;
            case RestOf rest:
                LetGoBefore(rest.Then, isMeasured);
                break;
            case NextLine or SideBySide or NoMore:
                break;
        }
    }
}
