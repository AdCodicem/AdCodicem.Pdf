using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>In boxes side by side, each of which goes on by itself: the cells of a row, the items of a line.</summary>
/// <param name="Parts">What is left of each, in the order they have.</param>
/// <param name="Row">The first of their rows, or of their lines, that is not all on the pages before.</param>
/// <param name="Least">How high what is left of that one is at least, whatever is left in it.</param>
internal sealed record SideBySide(IReadOnlyList<SidePart> Parts, int Row, LayoutUnit Least) : ContentPlace;

/// <summary>What is left of a box beside others where a page starts.</summary>
internal closed record SidePart;

/// <summary>All of it.</summary>
/// <param name="Top">How far under the top of what the page has of the row it starts.</param>
/// <param name="HasMargin">Whether its margin above is left: it is not where the box had no room on the page before.</param>
internal sealed record SideStart(LayoutUnit Top, bool HasMargin = true) : SidePart;

/// <summary>What the page before had no room for.</summary>
/// <param name="Left">That.</param>
internal sealed record SideRest(FloatPart Left) : SidePart;

/// <summary>Nothing: others beside it go on.</summary>
internal sealed record SideEnd : SidePart;

/// <summary>A box beside others.</summary>
/// <param name="Box">The box.</param>
/// <param name="Around">What its lengths are shares of.</param>
/// <param name="Part">What of it is left for the page.</param>
internal readonly record struct SideBox(Box Box, ContainingBlock Around, SidePart Part)
{
    /// <summary>Gets the size that what contains it gives it; null where its style alone says it.</summary>
    internal AbsoluteSize? Given { get; init; }

    /// <summary>Gets whether it is the cell of a table (<see cref="BlockFrame.IsCell"/>).</summary>
    internal bool IsCell { get; init; }
}

/// <summary>What a page has of a box beside others.</summary>
/// <param name="Shown">What shows of it, from the left of what it is in and the top of what the page has of the row; null where nothing does.</param>
/// <param name="Height">How far under that top it ends, its margins in; how high the room is where it goes on.</param>
/// <param name="Next">What is left of it.</param>
internal readonly record struct SideShown(PlacedFragment? Shown, LayoutUnit Height, SidePart Next);

/// <summary>What a page has of boxes side by side.</summary>
/// <param name="Boxes">What it has of each, in the order they were given.</param>
/// <param name="Height">How high it is: all the room there is, where any goes on.</param>
/// <param name="Least">How high what is left of them is at least; null where nothing is left.</param>
/// <param name="Rank">The most that ending the page in one of them goes against.</param>
internal readonly record struct SideRow(SideShown[] Boxes, LayoutUnit Height, LayoutUnit? Least, BreakRank Rank)
{
    /// <summary>Gets whether the next page goes on with them.</summary>
    internal bool GoesOn => Least is not null;
}
