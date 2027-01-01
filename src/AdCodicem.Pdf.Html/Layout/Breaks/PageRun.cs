namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A page being laid out, and the best place to end it that was met.</summary>
/// <param name="number">Its number, from 1.</param>
/// <param name="isForced">Whether a break that was asked for is above it: margins are then kept there (CSS Fragmentation 3, section 5.2).</param>
/// <param name="isRightToLeft">Whether the pages go from right to left.</param>
internal sealed class PageRun(int number, bool isForced, bool isRightToLeft)
{
    /// <summary>Gets its number.</summary>
    internal int Number { get; } = number;

    /// <summary>Gets whether a break that was asked for is above it.</summary>
    internal bool IsForced { get; } = isForced;

    /// <summary>Gets whether the pages go from right to left.</summary>
    internal bool IsRightToLeft { get; } = isRightToLeft;

    /// <summary>Gets or sets whether something shows on it, or at least takes room: until then, to end it is to put the whole off.</summary>
    internal bool HasContent { get; set; }

    /// <summary>Gets or sets how far down the markers of the list items under way move what is in them, once these end.</summary>
    internal LayoutUnit Shift { get; set; }

    /// <summary>Gets whether it has ended, and where is known.</summary>
    internal bool IsOver { get; private set; }

    /// <summary>Gets the best place to end it.</summary>
    internal BreakPoint? End { get; private set; }

    /// <summary>Gets what was asked for at its end, where a break was.</summary>
    internal BreakValue Turn { get; private set; }

    /// <summary>Takes note of a place where the page may end: the last of those that go against the least is the best. To cut one block that is to stay whole is less than to cut two.</summary>
    /// <param name="point">The place.</param>
    internal void Offer(in BreakPoint point)
    {
        if (End is not { } best || (point.Rank, point.Frame.Avoided).CompareTo((best.Rank, best.Frame.Avoided)) <= 0)
        {
            End = point;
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
internal readonly record struct BreakPoint(BlockFrame Frame, BlockFlow Flow, ContentPlace Place, LayoutUnit Shift, BreakRank Rank);
