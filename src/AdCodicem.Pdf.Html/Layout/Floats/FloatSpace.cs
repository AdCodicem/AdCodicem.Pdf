using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The floats of a block formatting context, or of what of it is on one page, and the room they leave (CSS 2.2, section 9.5).</summary>
/// <remarks>All its places are from one point, which whoever uses it picks.</remarks>
internal sealed class FloatSpace
{
    /// <summary>The floats on the left, by their right edges, and those on the right by their left ones, turned over.</summary>
    private FloatSide _left = new();
    private FloatSide _right = new();

    /// <summary>Where the last float starts: none after it is above.</summary>
    private LayoutUnit _top = LayoutUnit.Min;

    /// <summary>Gives one to try something in, as this one is from a place on.</summary>
    /// <param name="top">The place.</param>
    /// <returns>The copy; null where it would be long.</returns>
    internal FloatSpace? Copy(LayoutUnit top) => (_left.Copy(top), _right.Copy(top)) is ({ } left, { } right) ? new FloatSpace { _left = left, _right = right, _top = _top } : null;

    /// <summary>Gets where the last float starts: no other will above.</summary>
    internal LayoutUnit Last => _top;

    /// <summary>Gives whether the room may be less under a place than it is there: a float starts under it.</summary>
    /// <param name="top">The place.</param>
    /// <returns>Whether it may.</returns>
    internal bool MayNarrowUnder(LayoutUnit top) => top < _top;

    /// <summary>Gives the room there is in a block at a place.</summary>
    /// <param name="left">Where the block starts.</param>
    /// <param name="width">How wide it is.</param>
    /// <param name="top">The place.</param>
    /// <param name="height">How far down the room has to go.</param>
    /// <returns>The room.</returns>
    internal FloatRoom Find(LayoutUnit left, LayoutUnit width, LayoutUnit top, LayoutUnit height)
    {
        var right = left + width;
        var bottom = top + height;
        var (before, one) = _left.Find(top, bottom);
        var (turned, other) = _right.Find(top, bottom);
        var start = before is { } edge ? LayoutUnit.Longer(left, edge) : left;
        var end = turned is { } after ? LayoutUnit.Shorter(right, LayoutUnit.Zero - after) : right;
        var until = one is { } first && other is { } second ? LayoutUnit.Shorter(first, second) : one ?? other;

        return new FloatRoom(start, end - start, until, start != left || end != right);
    }

    /// <summary>Finds the first place that has room in a block, from one on down.</summary>
    /// <param name="left">Where the block starts.</param>
    /// <param name="width">How wide it is.</param>
    /// <param name="top">The place to start from.</param>
    /// <param name="asked">How wide the room has to be.</param>
    /// <param name="height">How far down it has to go.</param>
    /// <returns>The place, and the room there.</returns>
    internal (LayoutUnit Top, FloatRoom Room) FindPlace(LayoutUnit left, LayoutUnit width, LayoutUnit top, LayoutUnit asked, LayoutUnit height)
    {
        var room = Find(left, width, top, height);

        while (!room.Has(asked) && room.Until is { } next)
        {
            (top, room) = (next, Find(left, width, next, height));
        }

        return (top, room);
    }

    /// <summary>Finds where a float goes: as high as it may, then as far to its side (section 9.5.1).</summary>
    /// <param name="left">Where the block it is in starts.</param>
    /// <param name="width">How wide that one is.</param>
    /// <param name="top">Where the float would be, were no other there.</param>
    /// <param name="isRight">Whether it goes to the right.</param>
    /// <param name="asked">How wide it is, its margins in.</param>
    /// <returns>Where its margins start.</returns>
    internal (LayoutUnit Left, LayoutUnit Top) PlaceOf(LayoutUnit left, LayoutUnit width, LayoutUnit top, bool isRight, LayoutUnit asked)
    {
        // Under where the last one starts the room only gets wider: how high it is changes nothing.
        var (place, room) = FindPlace(left, width, LayoutUnit.Longer(top, _top), asked, LayoutUnit.Zero);

        return (isRight ? room.Left + room.Width - asked : room.Left, place);
    }

    /// <summary>Puts a float where it goes.</summary>
    /// <param name="left">Where its margins start.</param>
    /// <param name="top">Where they do above, which <see cref="PlaceOf"/> gave.</param>
    /// <param name="isRight">Whether it is on the right.</param>
    /// <param name="width">How wide it is, its margins in.</param>
    /// <param name="height">How high. One that its margins make less than nothing ends where it starts.</param>
    internal void Add(LayoutUnit left, LayoutUnit top, bool isRight, LayoutUnit width, LayoutUnit height)
    {
        _top = LayoutUnit.Longer(_top, top);
        _left.StartAt(_top);
        _right.StartAt(_top);

        // One that takes no room across leaves it all to what is beside, as browsers have it: it is only there for what is to be under it.
        var edge = width <= LayoutUnit.Zero ? LayoutUnit.Min : isRight ? LayoutUnit.Zero - left : left + width;
        (isRight ? _right : _left).Add(top + LayoutUnit.Longer(height, LayoutUnit.Zero), edge);
    }

    /// <summary>Gives where the floats that something is to be under end.</summary>
    /// <param name="sides">Those of which side: <c>left</c>, <c>right</c> or <c>both</c>.</param>
    /// <returns>The place; null where there is none.</returns>
    internal LayoutUnit? BottomOf(Keyword sides) => sides switch
    {
        Keyword.Left => _left.Bottom,
        Keyword.Right => _right.Bottom,
        Keyword.Both => Bottom,
        _ => null,
    };

    /// <summary>Gets where the floats all end; null where there is none.</summary>
    internal LayoutUnit? Bottom => (_left.Bottom, _right.Bottom) is ({ } one, { } other) ? LayoutUnit.Longer(one, other) : _left.Bottom ?? _right.Bottom;
}
