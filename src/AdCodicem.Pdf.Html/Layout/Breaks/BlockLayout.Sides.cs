namespace AdCodicem.Pdf.Html.Layout;

/// <content>Boxes side by side that go on from a page to the next, each by itself (CSS Fragmentation 3, section 2: parallel flows).</content>
internal sealed partial class BlockLayout
{
    /// <summary>Lays out what a page has of boxes side by side, all from one top and to one end.</summary>
    /// <remarks>
    /// <para>
    /// Each goes on by itself. One that has ended stays so while the others go on, and a break that is asked for in one is for that one alone. One that the page has
    /// too little room for is all left to the next, where that one has more: the others are on this page all the same, and it is for the caller to put the row off
    /// where <see cref="SideRow.Rank"/> is worse than to end the page above it.
    /// </para>
    /// <para>
    /// A page with nothing else has more of them than the one before: a box may then be cut where it may not be. How many go on, page after page, counts in
    /// <see cref="LaidOutAgain"/>, past which nothing is left of any.
    /// </para>
    /// </remarks>
    /// <param name="boxes">The boxes.</param>
    /// <param name="least">How high the row is at least.</param>
    /// <param name="room">The height the page has for it.</param>
    /// <param name="most">The height that a page with nothing else has.</param>
    /// <param name="page">The page.</param>
    /// <param name="putOff">What it goes against that a box is all left to the next page: the boxes around may as well start there, or not.</param>
    /// <returns>What the page has of them.</returns>
    internal SideRow LayOutBeside(IReadOnlyList<SideBox> boxes, LayoutUnit least, LayoutUnit room, LayoutUnit most, PageRun page, BreakRank putOff)
    {
        var shown = new SideShown[boxes.Count];
        var (height, goesOn, rank) = (least, least > room, BreakRank.Allowed);

        for (var index = 0; index < shown.Length; index++)
        {
            (shown[index], var against) = LayOutSide(boxes[index], room, most, page, putOff);
            height = LayoutUnit.Longer(height, shown[index].Height);
            goesOn |= shown[index].Next is not SideEnd;
            rank = against > rank ? against : rank;
        }

        return goesOn
            ? new SideRow(shown, room, IsOverAgain ? LayoutUnit.Zero : LayoutUnit.Longer(least - room, LayoutUnit.Zero), rank)
            : new SideRow(shown, height, Least: null, rank);
    }

    private (SideShown Shown, BreakRank Rank) LayOutSide(in SideBox box, LayoutUnit room, LayoutUnit most, PageRun page, BreakRank putOff)
    {
        return box.Part switch
        {
            SideEnd end => End(end),

            // It starts as far down the next page as it does under the end of this one.
            SideStart { Top: var top } start when top > LayoutUnit.Zero && room - top < LayoutUnit.Pixel =>
                (new SideShown(Shown: null, room, start with { Top = LayoutUnit.Longer(top - room, LayoutUnit.Zero) }), BreakRank.Allowed),
            SideStart start => Start(box, start),
            SideRest { Left: var left } => LayOut(box, left, LayoutUnit.Zero),
        };

        // It takes part in the row all the same, page after page.
        (SideShown, BreakRank) End(SideEnd end)
        {
            LaidOutAgain++;

            return (new SideShown(Shown: null, LayoutUnit.Zero, end), BreakRank.Allowed);
        }

        (SideShown, BreakRank) Start(in SideBox box, SideStart start)
        {
            var (part, rank) = LayOut(box, new WholeFloat(start.HasMargin), start.Top);

            return room - start.Top < most && (rank > putOff || part is { Shown: null, Next: not SideEnd })
                ? (new SideShown(Shown: null, room, new SideStart(LayoutUnit.Zero, HasMargin: false)), putOff)
                : (part, rank);
        }

        (SideShown, BreakRank) LayOut(in SideBox box, FloatPart left, LayoutUnit top)
        {
            // What it goes against is for the row to say, where the page ends there.
            var run = new PageRun(page.Number, isForced: false, page.IsRightToLeft, most);
            var rest = new FloatRest(box.Box, LayoutUnit.Zero, box.Around, LayoutUnit.Zero, left) { Given = box.Given, IsCell = box.IsCell };
            var (fragment, height, next) = LayOutPart(rest, whole: null, room - top, run, WorseThanToPutOff.Nothing, most);
            page.HasAbsoluteRests |= run.HasAbsoluteRests;

            return (
                new SideShown(
                    fragment is { } one ? one with { Top = one.Top + top } : null,
                    top + height,
                    next is null ? new SideEnd() : new SideRest(next)),
                next is CutFloat { Whole.Height: var whole } ? whole > most ? BreakRank.CutAtTop : BreakRank.Cut : run.Against);
        }
    }
}
