using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The floats of a block formatting context, or of what of it is on one page.</summary>
internal sealed class FloatContext
{
    private readonly List<WaitingAside> _waiting = [];

    /// <summary>The blocks that ended while what is in them waits.</summary>
    private readonly List<Fragment> _unsettled = [];

    /// <summary>Whether a float waits, on each side.</summary>
    private bool _isLeftWaiting;
    private bool _isRightWaiting;

    /// <summary>Gets how many times all that waited has got its place.</summary>
    internal int Settled { get; private set; }

    /// <summary>Gets where the floats are.</summary>
    internal FloatSpace Space { get; } = new();

    /// <summary>Gets the floats the page has a part of, or nothing, for want of room: the next has the rest. In the order of the document, each with the block and the line it starts in.</summary>
    internal List<(Meeting Met, FloatRest Left)> Rests { get; } = [];

    /// <summary>Those of the page before that this one has nothing of, all in a row, and how many of <see cref="Rests"/> come before them.</summary>
    private (ReadOnlyMemory<FloatRest> Floats, int Index) _untouched;

    /// <summary>Gets whether the next page has the rest of some.</summary>
    internal bool HasRests => Rests.Count > 0 || _untouched.Floats.Length > 0;

    /// <summary>Gets whether one had no room and was left whole to the next page: so are those that come after it.</summary>
    internal bool IsPuttingOff { get; private set; }

    /// <summary>Takes note that one is left whole to the next page. What is to be under it goes there too, and what may be beside it has the room it does not take.</summary>
    /// <param name="top">Where it would start.</param>
    /// <param name="room">How much of the page there is under that.</param>
    internal void PutOff(LayoutUnit top, LayoutUnit room)
    {
        IsPuttingOff = true;
        Space.Add(LayoutUnit.Zero, top, isRight: false, LayoutUnit.Zero, room);
        Space.Add(LayoutUnit.Zero, top, isRight: true, LayoutUnit.Zero, room);
    }

    /// <summary>Leaves to the next page what the one before left, where this one has room for none of it.</summary>
    /// <param name="floats">The floats, which are above all that is met on this page.</param>
    internal void LeaveAll(ReadOnlyMemory<FloatRest> floats) => _untouched = (floats, Rests.Count);

    /// <summary>Gets what the page before left, for the blocks that go on and that it is in: each takes its own as it starts.</summary>
    internal Dictionary<Box, List<HandedRest>> Handed { get; } = new(ReferenceEqualityComparer.Instance);

    /// <summary>Hands what the page before left to the block it is in.</summary>
    /// <param name="box">The block.</param>
    /// <param name="rest">What is left.</param>
    internal void Hand(Box box, HandedRest rest)
    {
        if (!Handed.TryGetValue(box, out var rests))
        {
            Handed.Add(box, rests = []);
        }

        rests.Add(rest);
    }

    /// <summary>Gives what the next page has the rest of.</summary>
    /// <param name="met">How many boxes out of the flow are above where this one ends.</param>
    /// <returns>The floats, in the order of the document.</returns>
    internal FloatRest[] RestsBefore(int met)
    {
        var count = 0;

        while (count < Rests.Count && Rests[count].Met.Order < met)
        {
            count++;
        }

        var (untouched, index) = _untouched;

        // What was on the page before is above wherever this one ends.
        index = Math.Min(index, count);
        var rests = new FloatRest[count + untouched.Length];

        for (var at = 0; at < count; at++)
        {
            rests[at < index ? at : at + untouched.Length] = Rests[at].Left;
        }

        untouched.Span.CopyTo(rests.AsSpan(index));

        return rests;
    }

    /// <summary>Gets what is to be put where the margins above it come to, once these are known. In the order of the document.</summary>
    internal IReadOnlyList<WaitingAside> Waiting => _waiting;

    /// <summary>Gives whether a float waits that something is to be under.</summary>
    /// <param name="sides">The sides whose floats it is to be under.</param>
    /// <returns>Whether one does.</returns>
    internal bool HasWaitingOn(Keyword sides) => sides switch
    {
        Keyword.Left => _isLeftWaiting,
        Keyword.Right => _isRightWaiting,
        Keyword.Both => _isLeftWaiting || _isRightWaiting,
        _ => false,
    };

    /// <summary>Has a box wait for its place.</summary>
    /// <param name="aside">The box.</param>
    internal void Wait(WaitingAside aside)
    {
        _waiting.Add(aside);

        if (aside is WaitingFloat { Box: var box, Met.From.Inside.IsRightToLeft: var isRightToLeft })
        {
            var isRight = FloatSides.IsRight(box, isRightToLeft);
            (_isLeftWaiting, _isRightWaiting) = (_isLeftWaiting || !isRight, _isRightWaiting || isRight);
        }
    }

    /// <summary>Takes note of a block that ends with nothing in the flow: how far it goes is known once what is in it is at its place.</summary>
    /// <param name="fragment">The block.</param>
    internal void EndsUnsettled(Fragment fragment) => _unsettled.Add(fragment);

    /// <summary>Ends the wait: all have their place.</summary>
    internal void Settle()
    {
        _waiting.Clear();
        (_isLeftWaiting, _isRightWaiting) = (false, false);
        Settled++;

        foreach (var fragment in _unsettled)
        {
            // Those within a block come before it.
            fragment.Settle();
        }

        _unsettled.Clear();
    }
}

/// <summary>What the page before left, for a block that goes on.</summary>
internal closed record HandedRest;

/// <summary>What the page has of something out of the flow.</summary>
/// <param name="Aside">It, from the left and the top of the page.</param>
internal sealed record HandedPart(Aside Aside) : HandedRest;

/// <summary>A box in such a thing that what contains that block, or the block, is to place.</summary>
/// <param name="Absolute">The box, from the left and the top of the page.</param>
internal sealed record HandedBox(AbsoluteBox Absolute) : HandedRest;

/// <summary>A box out of the flow that waits for the margins above it to come to something.</summary>
/// <param name="Met">Where it was met.</param>
internal closed record WaitingAside(Meeting Met);

/// <summary>A float that waits.</summary>
/// <param name="Met">Where it was met.</param>
/// <param name="Box">The float.</param>
/// <param name="Aside">Where it goes in the fragment of that block.</param>
/// <param name="Layout">What lays it out.</param>
internal sealed record WaitingFloat(Meeting Met, Box Box, Aside Aside, BlockLayout Layout) : WaitingAside(Met)
{
    private OuterBox? _whole;

    /// <summary>Gives what is made of it, which is laid out once.</summary>
    /// <returns>It, with its margins.</returns>
    internal OuterBox LayOut() => _whole ??= Layout.LayOutInLine(Box, Met.From.Inside);
}

/// <summary>An absolutely positioned box whose place in the flow is not known yet.</summary>
/// <param name="Met">Where it was met.</param>
/// <param name="Absolute">The box.</param>
internal sealed record WaitingAbsolute(Meeting Met, AbsoluteBox Absolute) : WaitingAside(Met);

/// <summary>What of a float is left for the next page.</summary>
/// <param name="Box">The float.</param>
/// <param name="Left">Where what the block it is in holds starts.</param>
/// <param name="Around">That block.</param>
/// <param name="Width">How wide it is, its margins in.</param>
/// <param name="Part">What is left.</param>
internal sealed record FloatRest(Box Box, LayoutUnit Left, ContainingBlock Around, LayoutUnit Width, FloatPart Part)
{
    /// <summary>Gets the size that what contains it gives it, where it is absolutely positioned; null for a float.</summary>
    internal AbsoluteSize? Given { get; init; }

    /// <summary>Gets whether it is the cell of a table.</summary>
    internal bool IsCell { get; init; }

    /// <summary>Gets what it is in, once a page has ended in it; null until then.</summary>
    internal Holder? In { get; init; }
}

/// <summary>What is left of a float where a page ends.</summary>
internal closed record FloatPart;

/// <summary>All of it.</summary>
/// <param name="HasMargin">Whether its margin above is left: one that no page has room for comes to an end with the page.</param>
internal sealed record WholeFloat(bool HasMargin) : FloatPart;

/// <summary>What comes after a place in it.</summary>
/// <param name="Token">The place.</param>
/// <param name="IsForced">Whether a break that was asked for is there: margins are then kept (CSS Fragmentation 3, section 5.2).</param>
internal sealed record FloatFrom(BreakToken Token, bool IsForced = false) : FloatPart;

/// <summary>The rest of one that is cut where it may not be, since no page has room for it.</summary>
/// <param name="Whole">The float, its margins around it.</param>
/// <param name="Shown">How much of it the pages before have.</param>
internal sealed record CutFloat(OuterBox Whole, LayoutUnit Shown) : FloatPart;

/// <summary>A box laid out with nothing around it, and its margins, which touch no other.</summary>
/// <param name="Fragment">The box, from the left and the top of its margins.</param>
/// <param name="Width">The width of the margins.</param>
/// <param name="Height">Their height.</param>
internal readonly record struct OuterBox(PlacedFragment Fragment, LayoutUnit Width, LayoutUnit Height);
