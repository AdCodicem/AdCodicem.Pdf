namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A page being laid out, and the best place to end it that was met.</summary>
/// <param name="number">Its number, from 1.</param>
/// <param name="isForced">Whether a break that was asked for is above it: margins are then kept there (CSS Fragmentation 3, section 5.2).</param>
/// <param name="isRightToLeft">Whether the pages go from right to left.</param>
/// <param name="height">The height of its area.</param>
internal sealed class PageRun(int number, bool isForced, bool isRightToLeft, LayoutUnit height)
{
    /// <summary>How many blocks that are to stay whole, one in the other, are told apart: documents have two or three.</summary>
    private const int MostAvoided = 4;

    /// <summary>Gets its number.</summary>
    internal int Number { get; } = number;

    /// <summary>Gets whether a break that was asked for is above it.</summary>
    internal bool IsForced { get; } = isForced;

    /// <summary>Gets whether the pages go from right to left.</summary>
    internal bool IsRightToLeft { get; } = isRightToLeft;

    /// <summary>Gets the height of its area.</summary>
    internal LayoutUnit Height { get; } = height;

    /// <summary>Gets the height that a page with nothing else has, where this one is only what is left of one for a box beside others.</summary>
    internal LayoutUnit Most { get; init; } = height;

    /// <summary>Gets or sets whether something shows on it, or at least takes room: until then, to end it is to put the whole off.</summary>
    internal bool HasContent { get; set; }

    /// <summary>Gets or sets how far down the markers of the list items under way move what is in them, once these end.</summary>
    internal LayoutUnit Shift { get; set; }

    /// <summary>Gets or sets whether what the page before left of its floats is on it, above all there is: it may then end before that.</summary>
    internal bool HasRests { get; set; }

    /// <summary>Gets or sets whether something absolutely positioned may go on under its end.</summary>
    internal bool HasAbsoluteRests { get; set; }

    /// <summary>Gets or sets whether something out of the flow is cut by its end where it may not be, for want of room.</summary>
    internal bool HasCut { get; set; }

    /// <summary>Gets or sets what ending it in the part of a box that it has goes against, where it has no more than that (<see cref="BlockLayout.LayOutBeside"/>).</summary>
    internal BreakRank Against { get; set; }

    /// <summary>Gets where the first float starts that would not be on it, were it to end at the best place there is (<see cref="End"/>); null where there is none.</summary>
    internal LayoutUnit? FloatUnderEnd { get; private set; }

    /// <summary>Gets whether something would show on it, were it to end there.</summary>
    internal bool HasContentAtEnd { get; private set; }

    /// <summary>Takes note that it has a float.</summary>
    /// <param name="top">Where that one starts.</param>
    internal void HasFloat(LayoutUnit top)
    {
        HasContent = true;
        FloatUnderEnd ??= top;
    }

    /// <summary>Gets or sets how many boxes out of the flow were met on it that the blocks around place, or the next page has the rest of.</summary>
    internal int Met { get; set; }

    /// <summary>Gets whether it has ended, and where is known.</summary>
    internal bool IsOver { get; private set; }

    /// <summary>Gets the best place to end it.</summary>
    internal BreakPoint? End { get; private set; }

    /// <summary>Gets what was asked for at its end, where a break was.</summary>
    internal BreakValue Turn { get; private set; }

    /// <summary>Takes note of a place where the page may end: the last of those that go against the least is the best. To cut one block that is to stay whole is less than to cut two.</summary>
    /// <remarks>
    /// That is told up to <see cref="MostAvoided"/>, past which one more is no worse: each step back leaves what was laid out since to the next page, which would
    /// lay it out again for each of the blocks one in the other.
    /// </remarks>
    /// <param name="point">The place.</param>
    internal void Offer(in BreakPoint point)
    {
        if (End is not { } best || (point.Rank, Math.Min(point.Frame.Avoided, MostAvoided)).CompareTo((best.Rank, Math.Min(best.Frame.Avoided, MostAvoided))) <= 0)
        {
            (End, FloatUnderEnd, HasContentAtEnd) = (point, null, HasContent);
        }
    }

    /// <summary>Ends the page: what comes next has no room on it.</summary>
    internal void Stop() => IsOver = true;

    /// <summary>Ends the page where it was asked for.</summary>
    /// <param name="point">The place.</param>
    /// <param name="turn">What was asked.</param>
    internal void StopAt(in BreakPoint point, BreakValue turn) => (End, Turn, IsOver) = (point, turn, true);
}

/// <summary>A place where a page may end.</summary>
/// <param name="Frame">The block it is in.</param>
/// <param name="Flow">What the block has above it.</param>
/// <param name="Place">What the next page goes on from.</param>
/// <param name="Shift">What <see cref="PageRun.Shift"/> was there.</param>
/// <param name="Rank">What it goes against.</param>
/// <param name="Met">How many boxes out of the flow were met above it, of those whose place is another block's to know.</param>
internal readonly record struct BreakPoint(BlockFrame Frame, BlockFlow Flow, ContentPlace Place, LayoutUnit Shift, BreakRank Rank, int Met);
