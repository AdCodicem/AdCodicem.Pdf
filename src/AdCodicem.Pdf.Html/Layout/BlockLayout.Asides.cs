using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <content>Puts what is out of the flow at its place: floats (CSS 2.2, section 9.5), and boxes that are absolutely positioned (sections 10.3.7 and 10.6.4).</content>
internal sealed partial class BlockLayout
{
    /// <summary>
    /// How many boxes, one in the other, are laid out to know how high they are beside floats. Each is then laid out again where it goes, so that the cost doubles
    /// with each: past that, they have the room there is beside all the floats under their top.
    /// </summary>
    private const int MostTrials = 3;

    /// <summary>How many boxes may be laid out to know how high others are, for each that is laid out where it goes: roots one in the other, each beside floats, would otherwise have those inside laid out again at each place tried for each.</summary>
    private const int MostTriedPerBox = 8;

    private int _trials;

    /// <summary>How many boxes were laid out only to know how high they are.</summary>
    private long _tried;

    /// <summary>Gets whether, for all those there were, one more box may be laid out only to know how high it is. Few boxes may always be.</summary>
    private bool MayTry => _tried <= BoxesPerCheck + ((_laidOut - _tried) * MostTriedPerBox);

    /// <summary>Gets whether a box that was laid out with nothing around it has others in it that what is around it contains.</summary>
    internal bool HasUnplaced { get; private set; }

    /// <summary>Puts all that waits for its place where the margins above it have come to.</summary>
    /// <param name="frame">A block of the formatting context they are in.</param>
    /// <param name="top">The place.</param>
    /// <returns>Whether there is room for them on the page; if not it is over.</returns>
    internal bool Settle(BlockFrame frame, LayoutUnit top)
    {
        if (frame.Floats is not { Waiting: { Count: > 0 } waiting } floats)
        {
            return true;
        }

        // The first that puts something on the page, where nothing did.
        int? first = null;
        var isFirst = frame.Page is { HasContent: false };

        for (var index = 0; index < waiting.Count; index++)
        {
            switch (waiting[index])
            {
                case WaitingFloat one:
                    if (!PlaceFloat(one.Met, one.Box, one.LayOut(), one.Aside, top, top, isUnderLine: false))
                    {
                        one.Met.From.Page!.Stop();

                        return false;
                    }

                    break;

                case WaitingAbsolute one:
                    one.Absolute.Top = top;
                    one.Met.From.Contain(one.Absolute, one.Met);
                    break;
            }

            first ??= isFirst && frame.Page!.HasContent ? index : null;
        }

        floats.Settle();
        frame.OfferUnderFloats(first);

        return true;
    }

    /// <summary>Puts a float at its place.</summary>
    /// <param name="met">Where it was met.</param>
    /// <param name="box">The float.</param>
    /// <param name="whole">What was made of it.</param>
    /// <param name="aside">Where it goes in the fragment of the block.</param>
    /// <param name="top">Where it may start.</param>
    /// <param name="origin">Where the border of the block starts.</param>
    /// <param name="isUnderLine">Whether a line of the block is above it on the page.</param>
    /// <returns>Whether it is there: if not, the page has no room for it and the next has.</returns>
    internal bool PlaceFloat(Meeting met, Box box, in OuterBox whole, Aside aside, LayoutUnit top, LayoutUnit origin, bool isUnderLine)
    {
        var frame = met.From;
        var floats = frame.StartFloats();
        var under = floats.Space.BottomOf(FloatSides.ClearOf(box.Style.Box.Clear, frame.Inside.IsRightToLeft));
        var rest = new FloatRest(box, frame.ContentLeft, frame.Inside, whole.Width, new WholeFloat(HasMargin: true));

        return PlaceFloat(met, rest, whole, aside, under is { } bottom ? LayoutUnit.Longer(top, bottom) : top, origin, isUnderLine);
    }

    private bool PlaceFloat(Meeting met, FloatRest rest, in OuterBox? whole, Aside aside, LayoutUnit top, LayoutUnit origin, bool isUnderLine, List<AbsoluteBox>? unplaced = null)
    {
        var frame = met.From;
        var space = frame.Floats!.Space;
        var isRight = FloatSides.IsRight(rest.Box, rest.Around.IsRightToLeft);
        var (left, at) = space.PlaceOf(rest.Left, rest.Around.Width, top, isRight, rest.Width);
        var room = frame.Page is { } page ? frame.End - page.Shift - at : LayoutUnit.Max;

        // What was left by the page before is above all this one may end at.
        var isRest = unplaced is not null;
        var isInLine = isUnderLine && met.Line >= 0;
        var isPutOffAlone = frame.Page is not null && !isInLine && frame.IsPutOffAlone(at);

        // Whether the page may end above it, even where that is to be avoided: a line cut in it is worse.
        var canEndAbove = !isRest && frame.Page is { End: not null, HasContentAtEnd: true };
        var canPutOff = isPutOffAlone || (!isRest && (isInLine || frame.IsPutOffWithOthers(rest.Box)));

        // One that would take most of each page puts nothing off.
        if (frame.Page is not null && frame.MostShift(isUnderLine) is var shift && ((canPutOff && shift + shift <= frame.Room) || room - shift >= LayoutUnit.Pixel))
        {
            room -= shift;
        }

        PlacedFragment? shown;
        LayoutUnit height;
        var isAfterOneLeft = frame.Page is not null && frame.Floats.IsPuttingOff;

        if (!isAfterOneLeft && whole is { } all && HeightOf(all) <= LayoutUnit.Longer(room, LayoutUnit.Zero))
        {
            (shown, height) = (all.Fragment, all.Height);
        }
        else if (canPutOff && (isAfterOneLeft || room < LayoutUnit.Pixel || (whole is { } one && one.Fragment.Top + one.Fragment.Fragment.Height <= frame.RoomForLines && one.Fragment.Top + one.Fragment.Fragment.Reach.Bottom <= frame.RoomForLines)))
        {
            return PutOff();
        }
        else
        {
            // Where the page may end above it against nothing, it does not end in it against what is asked there.
            var worse = !(canPutOff || canEndAbove || frame.Page!.FloatUnderEnd is not null) || room >= frame.RoomForLines ? WorseThanToPutOff.Nothing
                : frame.Page is { End.Rank: BreakRank.Allowed, HasContentAtEnd: true } ? WorseThanToPutOff.EndAgainst
                : WorseThanToPutOff.Cut;
            (shown, height, var left2) = LayOutPart(rest, whole, room, frame.Page!, worse);

            if (shown is null && left2 == rest.Part)
            {
                return PutOff();
            }

            if (left2 is not null)
            {
                frame.Page!.HasCut |= left2 is CutFloat;
                frame.Leave(rest with { Part = left2 }, met);
                height = LayoutUnit.Longer(room, LayoutUnit.Zero);
            }
        }

        space.Add(left, at, isRight, rest.Width, height);

        if (height > LayoutUnit.Zero)
        {
            frame.Page?.HasFloat(at);
        }

        if (shown is not { } fragment)
        {
            return true;
        }

        bool PutOff()
        {
            if ((canPutOff || (canEndAbove && frame.Page!.FloatUnderEnd is null)) && !isPutOffAlone)
            {
                return false;
            }

            frame.PutOff(rest, met, at);

            return true;
        }

        // What goes out of a float of a given height takes pages as what is in it does.
        static LayoutUnit HeightOf(in OuterBox box) => LayoutUnit.Longer(box.Height, box.Fragment.Top + box.Fragment.Fragment.Reach.Bottom);

        aside.Placed = fragment with { Left = left - frame.Left + fragment.Left, Top = at - origin + fragment.Top };

        // One that is cut is there from its top once.
        var first = fragment.Fragment is CutFragment { Children: [{ Top: var above } cut] } && above == LayoutUnit.Zero ? cut.Fragment : fragment.Fragment;

        foreach (var box in (first as BoxFragment)?.Unplaced ?? [])
        {
            var moved = box.Moved(left + fragment.Left, at + fragment.Top);

            if (unplaced is null)
            {
                frame.Contain(moved, met);
            }
            else
            {
                unplaced.Add(moved);
            }
        }

        return true;
    }

    /// <summary>What is worse for a box out of the flow than to be all on the next page.</summary>
    private enum WorseThanToPutOff
    {
        /// <summary>Nothing: that one has no more room for it, or the page cannot end above it.</summary>
        Nothing,

        /// <summary>That a line or an image in it is cut, for want of room.</summary>
        Cut,

        /// <summary>That too, or that the page ends in it against what is asked there, as under a title.</summary>
        EndAgainst,
    }

    /// <summary>Lays out what of a box out of the flow goes on a page that has no room for it all.</summary>
    /// <param name="rest">The float, and what of it is left.</param>
    /// <param name="whole">What was made of all of it; null where that was on a page before.</param>
    /// <param name="room">The room there is for it.</param>
    /// <param name="page">The page.</param>
    /// <param name="worse">Where the next page, which has more room, is to have all of it instead.</param>
    /// <returns>What shows there, from the left and the top of its margins, how high that is with these, and what is left; null where nothing is.</returns>
    private (PlacedFragment? Shown, LayoutUnit Height, FloatPart? Left) LayOutPart(FloatRest rest, in OuterBox? whole, LayoutUnit room, PageRun page, WorseThanToPutOff worse)
    {
        if (room < LayoutUnit.Pixel)
        {
            return (null, LayoutUnit.Zero, rest.Part);
        }

        if (whole is null && rest.Part is not WholeFloat { HasMargin: true })
        {
            if (IsOverAgain)
            {
                return (null, LayoutUnit.Zero, null);
            }

            // The boxes that the page before ends in, one in the other: what comes after them was on none.
            LaidOutAgain += rest.Part is FloatFrom { Token: var from } ? from.Depth : 1;
        }

        return rest.Part switch
        {
            CutFloat cut => Cut(cut.Whole, cut.Shown, room),
            WholeFloat when BoxOpening.IsWhole(rest.Box) && worse != WorseThanToPutOff.Nothing => (null, room, rest.Part),
            WholeFloat when BoxOpening.IsWhole(rest.Box) => Cut(whole ?? LayOutInLine(rest.Box, rest.Around), LayoutUnit.Zero, room),
            WholeFloat { HasMargin: var hasMargin } => LayOutFrom(token: null, hasMargin),
            FloatFrom { Token: var token } => LayOutFrom(token, hasMargin: false),
        };

        (PlacedFragment?, LayoutUnit, FloatPart?) LayOutFrom(BreakToken? token, bool hasMargin)
        {
            var part = new PageRun(page.Number, hasMargin, page.IsRightToLeft, room);
            var (root, next) = LayOutPart(rest.Box, rest.Around, part, token, rest.Given);

            var isCut = part.HasCut || (next is not null && part.End is { Rank: BreakRank.Cut or BreakRank.CutAtTop });

            var isPutOff = worse switch
            {
                WorseThanToPutOff.Nothing => false,
                WorseThanToPutOff.Cut => isCut,
                _ => isCut || (next is not null && part.End is { Rank: > BreakRank.Allowed }),
            };

            if (isPutOff)
            {
                return (null, room, rest.Part);
            }

            page.HasCut |= isCut;
            page.HasAbsoluteRests |= part.HasAbsoluteRests;

            return (root, next) switch
            {
                (null, _) => (null, room, new WholeFloat(HasMargin: false)),
                ({ } shown, null) => (shown, LayoutUnit.Shorter(shown.Top + shown.Fragment.Height + new BoxSizing(rest.Box, rest.Around.Width, rest.Around.Height).Margins.Bottom, room), null),
                ({ } shown, { } left) => (shown, room, new FloatFrom(left)),
            };
        }
    }

    /// <summary>Gives what a page shows of a box that is cut where it may not be.</summary>
    private static (PlacedFragment? Shown, LayoutUnit Height, FloatPart? Left) Cut(in OuterBox whole, LayoutUnit done, LayoutUnit room)
    {
        if (done == LayoutUnit.Zero && whole.Height <= room)
        {
            return (whole.Fragment, whole.Height, null);
        }

        var (fragment, box) = (whole.Fragment.Fragment, whole.Fragment);

        // Its margin under it ends with the page, and none comes for that alone.
        var under = box.Top + fragment.Height;
        var end = LayoutUnit.Shorter(done + room, LayoutUnit.Longer(whole.Height, under));
        var (from, to) = (LayoutUnit.Longer(box.Top, done), LayoutUnit.Shorter(under, end));
        PlacedFragment? shown = to > from ? new PlacedFragment(box.Left, from - done, new CutFragment(fragment, from - box.Top, to - from)) : null;

        return (shown, LayoutUnit.Longer(LayoutUnit.Shorter(end, whole.Height) - done, LayoutUnit.Zero), end < under ? new CutFloat(whole, end) : null);
    }

    /// <summary>Puts at the top of a page what the one before left of its floats.</summary>
    private void PlaceRests(BlockFrame frame)
    {
        if (frame.RestsAbove.Length == 0)
        {
            return;
        }

        var floats = frame.StartFloats();
        var origin = frame.TopOf(default);
        var goingOn = frame.GoingOn();
        var places = new RestPlaces(box => goingOn.Contains(box) ? RestPlaces.Extent.Part : RestPlaces.Extent.None);

        for (var index = 0; index < frame.RestsAbove.Length; index++)
        {
            // None starts above the one before: where that one is all left to the next page, so are they.
            if (floats.IsPuttingOff || frame.End - frame.Page!.Shift - floats.Space.Last < LayoutUnit.Pixel)
            {
                floats.LeaveAll(frame.RestsAbove.AsMemory(index));
                break;
            }

            var rest = frame.RestsAbove[index];
            var aside = new Aside(line: -1, isFloat: true);

            // One that starts here is under those its style asks it to be, as the pages before have left them.
            var top = origin + frame.Edges.Top;
            var under = rest.Part is WholeFloat ? floats.Space.BottomOf(FloatSides.ClearOf(rest.Box.Style.Box.Clear, rest.Around.IsRightToLeft)) : null;
            List<AbsoluteBox> unplaced = [];
            OuterBox? whole = rest.Part is WholeFloat { HasMargin: true } ? LayOutInLine(rest.Box, rest.Around) : null;
            PlaceFloat(frame.Meet(line: -1), rest, whole, aside, under is { } bottom ? LayoutUnit.Longer(top, bottom) : top, origin, isUnderLine: false, unplaced);
            var place = places.Of(rest.In!);
            place.Add(aside.Moved(frame.Left, origin).Placed, rest: null, isFloat: true);

            if (unplaced.Count > 0)
            {
                PlaceIn(places, rest.In!, unplaced, goingOn, frame);
            }
        }

        places.End();
        LaidOutAgain += places.Made;

        foreach (var (box, aside) in places.Given)
        {
            floats.Hand(box, new HandedPart(aside));
        }

        frame.Page!.HasRests = frame.Page.HasContent;
    }

    /// <summary>Gives the boxes that are in what is left of a float to what contains them: a block that goes on, which places them as its own, or one that has ended above.</summary>
    /// <param name="places">What is made of those that have ended.</param>
    /// <param name="holder">What the float is in.</param>
    /// <param name="unplaced">The boxes.</param>
    /// <param name="goingOn">The blocks that go on.</param>
    /// <param name="frame">The block that starts the formatting context.</param>
    private void PlaceIn(RestPlaces places, Holder holder, List<AbsoluteBox> unplaced, HashSet<Box> goingOn, BlockFrame frame)
    {
        while (holder.Around is { } around && !goingOn.Contains(holder.Box) && !StackingOrder.IsPositioned(holder.Box.Style))
        {
            holder = around;
        }

        if (holder.Around is null || goingOn.Contains(holder.Box))
        {
            foreach (var box in unplaced)
            {
                frame.Floats!.Hand(holder.Box, new HandedBox(box));
            }

            return;
        }

        // All of that one is above: where its style puts them is there too, and they are where this page starts.
        var border = new BoxSizing(holder.Box, holder.Width, LayoutUnit.Zero).Border;
        var within = new ContainingBlock(holder.Width - border.Across, LayoutUnit.Zero, holder.Box.Style.IsRightToLeft);
        var page = frame.Page!;

        foreach (var box in unplaced)
        {
            var aside = LayOutAbsolute(box, holder.Left + border.Left, LayoutUnit.Zero, within, done: page.Height, page, page.Height - page.Shift);
            places.Of(holder).Add(aside.Placed, aside.Rest, isFloat: false);
        }
    }

    /// <summary>Puts a box out of the flow in a block, where the next would be.</summary>
    /// <returns>Whether the page, if there is one, goes on.</returns>
    private bool TryAddAside(BlockFrame frame, Box child, ref BlockFlow flow)
    {
        var origin = frame.TopOf(flow.Before);
        var top = origin + frame.Edges.Top + flow.Next;

        var met = frame.Meet(line: -1);

        if (child.Placing == BoxPlacing.Absolute)
        {
            var (left, isRightToLeft) = (frame.ContentLeft, frame.Inside.IsRightToLeft);
            var box = new AbsoluteBox(child, left, left + frame.Inside.Width, StaticSides.Of(isRightToLeft)) { Top = top };

            if (flow.IsOpen)
            {
                frame.Wait(box, met);
            }
            else
            {
                frame.Contain(box, met);
            }

            return true;
        }

        var aside = new Aside(line: -1, isFloat: true);
        flow.Add(aside);

        if (flow.IsOpen)
        {
            frame.StartFloats().Wait(new WaitingFloat(met, child, aside, this));

            return true;
        }

        if (PlaceFloat(met, child, LayOutInLine(child, frame.Inside), aside, top, origin, isUnderLine: flow.FirstLine is not null))
        {
            return true;
        }

        frame.Page!.Stop();

        return false;
    }

    /// <summary>Gives a block that starts a formatting context its place beside the floats around it: what it holds is over none (CSS 2.2, section 9.5).</summary>
    /// <param name="next">The block, which has its margins.</param>
    /// <param name="frame">The block it is in.</param>
    private void Avoid(BlockFrame next, BlockFrame frame)
    {
        var (space, around) = (frame.Floats!.Space, frame.Inside);
        var (left, start) = (frame.ContentLeft, next.TopOf(default));
        var top = start;
        var room = space.Find(left, around.Width, top, LayoutUnit.Zero);

        while (!FitsAt(space, next, frame, top, room))
        {
            if (room.Until is not { } under)
            {
                break;
            }

            (top, room) = (under, space.Find(left, around.Width, under, LayoutUnit.Zero));
        }

        if (top != start)
        {
            next.MoveTo(top);
        }
    }

    /// <summary>Gives whether a block that starts a formatting context has room beside the floats at a place, and gives it the margins they leave it there.</summary>
    /// <param name="space">The floats.</param>
    /// <param name="next">The block.</param>
    /// <param name="frame">The block it is in.</param>
    /// <param name="top">The place.</param>
    /// <param name="room">The room there is at that place.</param>
    private bool FitsAt(FloatSpace space, BlockFrame next, BlockFrame frame, LayoutUnit top, FloatRoom room)
    {
        var (around, left) = (frame.Inside, frame.ContentLeft);

        if (!TryFit(next, around, left, room))
        {
            return false;
        }

        if (!space.MayNarrowUnder(top))
        {
            return true;
        }

        // A float that starts lower may take more of the room before the block ends: it is then as narrow as that leaves it, and the higher for it.
        for (var tries = _trials; tries < MostTrials && MayTry; tries++)
        {
            var (laidOut, tried) = (_laidOut, _tried);
            _trials++;
            var height = LayOut(BlockFrame.Alone(next.Box, next.Margins), around, fits: false).Fragment.Height;
            _trials--;
            _tried = tried + _laidOut - laidOut;
            var there = space.Find(left, around.Width, top, height);

            if ((there.Left, there.Width) == (room.Left, room.Width))
            {
                return true;
            }

            if (!TryFit(next, around, left, there))
            {
                return false;
            }

            room = there;
        }

        return TryFit(next, around, left, space.Find(left, around.Width, top, LayoutUnit.Max - LayoutUnit.Longer(top, LayoutUnit.Zero)));
    }

    /// <summary>Gives a block the margins that floats beside it leave it.</summary>
    /// <returns>Whether it has room between them. One whose width is that of the room may have none at all.</returns>
    private bool TryFit(BlockFrame next, in ContainingBlock around, LayoutUnit left, in FloatRoom room)
    {
        if (!room.IsNarrowed)
        {
            next.Margins = null;

            return true;
        }

        var sizing = new BoxSizing(next.Box, around.Width, around.Height);
        var margins = Beside(sizing.Margins, room, left, around.Width);
        next.Margins = margins;
        var (start, end) = (room.Left - left, left + around.Width - room.Left - room.Width);
        var available = LayoutUnit.Longer(around.Width - margins.Across, LayoutUnit.Zero);

        // What is on the left goes beyond what is on the right.
        if (room.Width < LayoutUnit.Zero && start > LayoutUnit.Zero && end > LayoutUnit.Zero)
        {
            return false;
        }

        // The margin lines start from has to be there; that they end at goes out of the block, as it does where no float is.
        if (around.IsRightToLeft ? margins.Right > around.Width - start && margins.Right > end : margins.Left > around.Width - end && margins.Left > start)
        {
            return false;
        }

        // A width of its own goes over its margin on the side where lines end, as it does where no float is (section 10.3.3), and not over a float.
        var kept = around.IsRightToLeft ? margins.Left - (room.Left - left) : margins.Right - (left + around.Width - room.Left - room.Width);
        var width = sizing.WidthIn(LayoutUnit.Longer(available, sizing.Edges.Across), next.Box is ReplacedBox, this);

        return width <= available || width <= around.Width - margins.Across + kept;
    }

    /// <summary>Gives whether a block that starts a formatting context has room beside the floats where its margins have it start, those that wait put there.</summary>
    /// <param name="next">The block, which has its margins.</param>
    /// <param name="frame">The block it is in.</param>
    private bool FitsWithItsMargins(BlockFrame next, BlockFrame frame)
    {
        if ((frame.Floats!.Waiting.Count == 0 ? frame.Floats.Space : frame.Floats.Space.Copy(next.TopOf(default))) is not { } space)
        {
            return true;
        }

        var top = next.TopOf(default);

        foreach (var waiting in frame.Floats.Waiting)
        {
            if (waiting is WaitingFloat { Met.From: { Inside: var within } from, Box: var box } one)
            {
                var whole = one.LayOut();
                var isRight = FloatSides.IsRight(box, within.IsRightToLeft);
                var under = space.BottomOf(FloatSides.ClearOf(box.Style.Box.Clear, within.IsRightToLeft)) ?? top;
                var (left, at) = space.PlaceOf(from.ContentLeft, within.Width, LayoutUnit.Longer(top, under), isRight, whole.Width);
                space.Add(left, at, isRight, whole.Width, whole.Height);
            }
        }

        return FitsAt(space, next, frame, top, space.Find(frame.ContentLeft, frame.Inside.Width, top, LayoutUnit.Zero));
    }

    /// <summary>Has a block that goes on from a page before be beside what is left of the floats.</summary>
    private static void AvoidRests(BlockFrame frame, BlockFrame next)
    {
        if (frame.Floats is not { } floats || next.Context != next)
        {
            return;
        }

        var around = frame.Inside;
        var sizing = new BoxSizing(next.Box, around.Width, around.Height);
        next.Size(sizing);
        var top = next.TopOf(default);

        // One of them may be lower, which was to come after it starts: it is beside all of them where they leave it room.
        var room = floats.Space.Find(frame.ContentLeft, around.Width, top, frame.Page!.Height);

        if (room.Width < sizing.Edges.Across)
        {
            room = floats.Space.Find(frame.ContentLeft, around.Width, top, LayoutUnit.Zero);
        }

        next.Margins = room is { IsNarrowed: true, Width: var width } && width >= sizing.Edges.Across ? Beside(sizing.Margins, room, frame.ContentLeft, around.Width) : null;
    }

    private static BoxEdges Beside(in BoxEdges margins, in FloatRoom room, LayoutUnit left, LayoutUnit width)
    {
        var (start, end) = (room.Left - left, left + width - room.Left - room.Width);

        // A side where no float is keeps its margin, be it less than nothing.
        return margins with { Left = start > LayoutUnit.Zero ? LayoutUnit.Longer(margins.Left, start) : margins.Left, Right = end > LayoutUnit.Zero ? LayoutUnit.Longer(margins.Right, end) : margins.Right };
    }

    /// <summary>Lays out an absolutely positioned box, and gives it its place.</summary>
    /// <param name="absolute">The box, from the left and the top of some point.</param>
    /// <param name="left">Where the block that contains it starts, from that point.</param>
    /// <param name="top">Where it does above.</param>
    /// <param name="within">That block.</param>
    /// <param name="done">How much of it the pages before have.</param>
    /// <param name="page">The page, where what is under its end goes on the next; null where there is none.</param>
    /// <param name="pageEnd">Where the page ends, from that point.</param>
    /// <returns>The box, from that point.</returns>
    internal Aside LayOutAbsolute(AbsoluteBox absolute, LayoutUnit left, LayoutUnit top, in ContainingBlock within, LayoutUnit done, PageRun? page, LayoutUnit pageEnd)
    {
        var box = absolute.Box;
        var sides = box.Style.Box;
        var (width, height) = (within.Width, within.Height ?? LayoutUnit.Zero);
        var (start, end) = (BoxSizing.LengthOf(sides.Left, width), BoxSizing.LengthOf(sides.Right, width));
        var (above, under) = (BoxSizing.LengthOf(sides.Top, height), BoxSizing.LengthOf(sides.Bottom, height));

        // From here on, of what is left of that block. A place on a page before is not to be had any more: it is where this one starts.
        height -= done;
        above = above > LayoutUnit.Zero ? LayoutUnit.Longer(above.Value - done, LayoutUnit.Zero) : above;

        var margins = new BoxSizing(box, width, within.Height).Margins;
        var isStretched = start is not null && end is not null;
        var size = new AbsoluteSize(
            width - (start ?? LayoutUnit.Zero) - (end ?? LayoutUnit.Zero) - margins.Across,
            above is { } one && under is { } other ? LayoutUnit.Longer(height - one - other, LayoutUnit.Zero) - margins.Down : null);

        var isInMiddle = false;

        if (start is null && end is null)
        {
            switch (absolute.Across)
            {
                case StaticSide.Before:
                    start = absolute.Left - left;
                    break;
                case StaticSide.After:
                    end = left + width - absolute.Right;
                    break;
                case StaticSide.Middle:
                    // What there is for it goes as far on each side, to the first that what contains it ends at (CSS Positioned Layout 3, section 4.2).
                    var middle = new LayoutUnit((absolute.Left.Count + absolute.Right.Count) / 2) - left;
                    var half = LayoutUnit.Shorter(middle, width - middle);
                    (start, end, isInMiddle) = (middle - half, width - middle - half, true);
                    break;
            }

            size = size with { Width = size.Width - (start ?? LayoutUnit.Zero) - (end ?? LayoutUnit.Zero) };
        }

        var fragment = LayOut(BlockFrame.Alone(box, given: size), within, fits: !isStretched).Fragment;
        var across = isInMiddle ? start!.Value + margins.Left + new LayoutUnit((size.Width - fragment.Width).Count / 2)
            : PlaceOf(start, end, width, fragment.Width, (margins.Left, IsAuto(sides.MarginLeft)), (margins.Right, IsAuto(sides.MarginRight)), within.IsRightToLeft, isNeverNegative: true);
        var down = above is null && under is null
            ? (absolute.Top is { } place ? place - top : LayoutUnit.Zero) + margins.Top + StaticSides.Shift(absolute.Down, absolute.Height - fragment.Height - margins.Down)
            : PlaceOf(above, under, height, fragment.Height, (margins.Top, IsAuto(sides.MarginTop)), (margins.Bottom, IsAuto(sides.MarginBottom)), isFromEnd: false, isNeverNegative: false);

        if (above is null && under is not null && done > LayoutUnit.Zero)
        {
            down = LayoutUnit.Longer(down, LayoutUnit.Zero);
        }

        var (x, y) = (left + across, top + down);

        if (page is null || y + fragment.Reach.Bottom <= pageEnd || fragment.Reach.Bottom == LayoutUnit.Zero)
        {
            return new Aside(line: -1, isFloat: false) { Placed = new PlacedFragment(x, y, fragment) };
        }

        // Its margins have had their part: only the border and what is in it take pages.
        var whole = new OuterBox(new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero, fragment), fragment.Width, fragment.Height);
        var (shown, rest) = LayOutAbsolutePart(
            new AbsoluteRest(x, y, new FloatRest(box, LayoutUnit.Zero, within, fragment.Width, new WholeFloat(HasMargin: false)) { Given = size with { Width = fragment.Width } }),
            whole,
            page,
            pageEnd);

        return new Aside(line: -1, isFloat: false) { Placed = shown, Rest = rest };

        static bool IsAuto(StyleValue margin) => margin is KeywordValue;
    }

    /// <summary>Lays out a box that stays at one place of each page (CSS 2.2, section 9.6.1). It is the same on all that have an area of one size.</summary>
    /// <param name="box">The box. It is in no flow: where its style gives it no place, it is where the page starts.</param>
    /// <param name="area">The area of the page.</param>
    /// <returns>The box, from the left and the top of that area; what goes out of the page shows on none.</returns>
    internal PlacedFragment LayOutFixed(Box box, in ContainingBlock area) =>
        LayOutAbsolute(new AbsoluteBox(box, LayoutUnit.Zero, area.Width, StaticSides.Of(area.IsRightToLeft)) { Top = LayoutUnit.Zero }, LayoutUnit.Zero, LayoutUnit.Zero, area, done: default, page: null, LayoutUnit.Max).Placed!.Value;

    /// <summary>Puts on a page what those before have left of their absolutely positioned boxes.</summary>
    /// <param name="rests">What is left, from the left and the top of the page.</param>
    /// <param name="root">The root of the document.</param>
    /// <param name="content">What the page has of it; null where it has nothing.</param>
    /// <param name="page">The page.</param>
    /// <returns>What the page has, with these.</returns>
    internal PlacedFragment? AddRests(List<AbsoluteRest> rests, Box root, PlacedFragment? content, PageRun page)
    {
        if (rests.Count == 0)
        {
            return content;
        }

        var whole = content ?? new PlacedFragment(LayoutUnit.Zero, LayoutUnit.Zero, new BoxFragment(root, LayoutUnit.Zero, LayoutUnit.Zero, default, default, [], firstLine: null, [], hasStart: false, hasEnd: false));
        var parts = new ContinuedParts();
        parts.Look(whole);
        var places = new RestPlaces(parts.ExtentOf);

        foreach (var rest in rests)
        {
            var place = places.Of(rest.What.In!);

            if (place is RestPlaces.HiddenPlace)
            {
                continue;
            }

            var (shown, next) = LayOutAbsolutePart(rest, whole: null, page, page.Height);
            place.Add(shown, next, isFloat: false);

            if (shown is { } part)
            {
                // Boxes in it may have left something too: they come after it.
                parts.Look(part);
            }
        }

        places.End();
        LaidOutAgain += places.Made;
        parts.Add(places.Given);

        return whole;
    }

    /// <summary>Lays out what a page has of an absolutely positioned box that goes under its end.</summary>
    /// <param name="rest">What is left of the box.</param>
    /// <param name="whole">What was made of all of it; null where that was on a page before.</param>
    /// <param name="page">The page.</param>
    /// <param name="end">Where the page ends, from where the place of the box is counted.</param>
    /// <returns>What shows there, and what is left; null where nothing is.</returns>
    private (PlacedFragment? Shown, AbsoluteRest? Left) LayOutAbsolutePart(AbsoluteRest rest, in OuterBox? whole, PageRun page, LayoutUnit end)
    {
        if (end - rest.Top < LayoutUnit.Pixel)
        {
            page.HasAbsoluteRests = true;

            return (null, rest);
        }

        var (shown, _, left) = LayOutPart(rest.What, whole, end - rest.Top, page, end - rest.Top < page.Height ? WorseThanToPutOff.Cut : WorseThanToPutOff.Nothing);
        page.HasAbsoluteRests |= left is not null;

        return (
            shown is { } fragment ? fragment with { Left = rest.Left, Top = rest.Top + fragment.Top } : null,
            left is null ? null : rest with { Top = end, What = rest.What with { Part = left } });
    }

    /// <summary>Gives where the border of an absolutely positioned box starts in what contains it, one way or the other.</summary>
    /// <param name="start">What its style has before it; null for <c>auto</c>.</param>
    /// <param name="end">What it has after it.</param>
    /// <param name="whole">The size of what contains it.</param>
    /// <param name="size">That of the box.</param>
    /// <param name="before">Its margin before.</param>
    /// <param name="after">The one after.</param>
    /// <param name="isFromEnd">Whether what is before gives way where all are given and come to another size.</param>
    /// <param name="isNeverNegative">Whether two margins that share what is left are never less than nothing.</param>
    private static LayoutUnit PlaceOf(
        LayoutUnit? start, LayoutUnit? end, LayoutUnit whole, LayoutUnit size, (LayoutUnit Length, bool IsAuto) before, (LayoutUnit Length, bool IsAuto) after, bool isFromEnd, bool isNeverNegative)
    {
        if (start is not { } first)
        {
            return whole - (end ?? LayoutUnit.Zero) - after.Length - size;
        }

        if (end is not { } last)
        {
            return first + before.Length;
        }

        if (first + last > whole)
        {
            // The two sides never cross: the one lines end at, or the one below, gives way (CSS Positioned Layout 3, section 3.5.2).
            (first, last) = isFromEnd ? (whole - last, last) : (first, whole - first);
        }

        var left = whole - first - last - size - before.Length - after.Length;

        return (before.IsAuto, after.IsAuto) switch
        {
            (true, true) => first + (left >= LayoutUnit.Zero || !isNeverNegative ? new LayoutUnit(left.Count / 2) : isFromEnd ? left : LayoutUnit.Zero),
            (true, false) => first + left,
            (false, true) => first + before.Length,
            (false, false) => first + before.Length + (isFromEnd ? left : LayoutUnit.Zero),
        };
    }
}
