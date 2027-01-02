using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What a line meets that is out of the flow, while its end is looked for.</summary>
internal interface ILineAsides
{
    /// <summary>Takes note of what the line has come to.</summary>
    /// <param name="item">It, by its place among the items.</param>
    /// <param name="used">How much of the line is before it, the white space that would be lost there left aside.</param>
    /// <param name="available">How much there is.</param>
    /// <returns>How much it takes from the line.</returns>
    double Meet(int item, double used, double available);
}

/// <summary>The floats of a line: those there is room for beside what is before them, and the others, which go under it (CSS 2.2, section 9.5.1). Used for one line after the other.</summary>
/// <remarks>None but the first of a line is at its place before the end of the line is known: one that is in a word which goes on the next line goes there with it, as browsers have it.</remarks>
/// <param name="text">The text.</param>
/// <param name="space">Where floats go.</param>
internal sealed class LineAsides(LineText text, ILineSpace space) : ILineAsides
{
    private readonly IReadOnlyList<InlineItem> _items = text.Content.Items;
    private readonly bool _isRightToLeft = text.Content.Style.IsRightToLeft;
    private readonly List<(int Item, double Width)> _beside = [];
    private LayoutUnit _top;

    /// <summary>Whether one is beside the line on each side, and whether the line has come to one that goes under it.</summary>
    private bool _hasLeft;
    private bool _hasRight;
    private bool _hasUnder;

    /// <summary>The first item that is not at its place already.</summary>
    private int _first;

    /// <summary>Puts at their place the floats that a line starts with: it is beside them, or under them where it has no room there.</summary>
    /// <param name="first">The first item of the line.</param>
    /// <param name="top">Where it may be.</param>
    /// <param name="context">What says what is around its boxes.</param>
    /// <returns>The last of them, by its place among the items; null where there is none.</returns>
    public int? PlaceFirst(int first, LayoutUnit top, LineContext context)
    {
        var last = default(int?);

        for (_first = first; _first < _items.Count; _first++)
        {
            switch (_items[_first])
            {
                case InlineAside { Box.Placing: BoxPlacing.Float } aside:
                    space.Place(aside, top, LayoutUnit.Zero);
                    last = _first;
                    break;

                case InlineAside or InlineClear:
                case InlineStart { Box: var box } when context.EdgesOf(box) == default:
                case InlineEnd { Box: var ended } when context.EdgesOf(ended) == default:
                    break;

                default:
                    return last;
            }
        }

        return last;
    }

    /// <summary>Starts a line, or the same again at another place.</summary>
    /// <param name="top">Where it is.</param>
    public void Start(LayoutUnit top)
    {
        _top = top;
        (_hasLeft, _hasRight, _hasUnder) = (false, false, false);
        _beside.Clear();
    }

    /// <inheritdoc/>
    public double Meet(int item, double used, double available)
    {
        if (item < _first || _items[item] is not InlineAside { Box: { Placing: BoxPlacing.Float } box } aside)
        {
            return 0;
        }

        var width = Math.Max(space.WidthOf(aside).Pixels, 0);

        // None is above one that is before it, be that one further down than the line.
        _hasUnder = _hasUnder || !space.HasFloatsFrom(_top) || !LineFinder.Fits(used + width, available) || IsUnder(box.Style.Box.Clear);

        if (_hasUnder)
        {
            return 0;
        }

        _beside.Add((item, width));
        var isRight = FloatSides.IsRight(box, _isRightToLeft);
        _hasRight |= isRight;
        _hasLeft |= !isRight;

        return width;
    }

    /// <summary>Gives how much of the line its floats take, those it starts with left aside.</summary>
    /// <param name="past">The first item after it.</param>
    /// <returns>The width, in CSS pixels.</returns>
    public double WidthBefore(int past)
    {
        var width = 0d;

        foreach (var (item, own) in _beside)
        {
            width += item < past ? own : 0;
        }

        return width;
    }

    /// <summary>Puts at their place the floats that are beside the line.</summary>
    /// <param name="past">The first item after it.</param>
    /// <returns>Whether there is one.</returns>
    public bool PlaceBeside(int past)
    {
        foreach (var (item, _) in _beside)
        {
            if (item < past)
            {
                space.Place((InlineAside)_items[item], _top, LayoutUnit.Zero);
            }
        }

        return _beside.Count > 0 && _beside[0].Item < past;
    }

    /// <summary>Puts at their place the floats the line has no room for: those after the last that is beside it, be they where the line was found to end before they were met.</summary>
    /// <param name="past">The first item after it.</param>
    /// <param name="bottom">Where the line ends.</param>
    public void PlaceUnder(int past, LayoutUnit bottom)
    {
        var first = _first;

        foreach (var (item, _) in _beside)
        {
            first = Math.Max(first, item + 1);
        }

        for (var item = first; item < past; item++)
        {
            if (_items[item] is InlineAside { Box.Placing: BoxPlacing.Float } aside)
            {
                space.Place(aside, bottom, LayoutUnit.Zero);
            }
        }
    }

    /// <summary>Puts at their place all that is out of the flow and comes after the last line, one after the other: a page that has no room for one has those before it.</summary>
    /// <param name="first">The first item there.</param>
    /// <param name="top">Where a line would be.</param>
    /// <param name="leftOf">What gives where its text would start, from the side lines start on: beside the floats put there so far.</param>
    /// <param name="context">What gives how far the inline boxes move.</param>
    public void PlaceRest(int first, LayoutUnit top, Func<LayoutUnit> leftOf, LineContext context)
    {
        // From the first item on: a box that moves may have started on any line.
        var moved = (Left: LayoutUnit.Zero, Top: LayoutUnit.Zero);

        for (var item = 0; item < _items.Count; item++)
        {
            switch (_items[item])
            {
                case InlineStart { Box.Style: var style } when context.ShiftOf(style) is var (across, down):
                    moved = (moved.Left + across, moved.Top + down);
                    break;

                case InlineEnd { Box.Style: var style } when context.ShiftOf(style) is var (across, down):
                    moved = (moved.Left - across, moved.Top - down);
                    break;

                case InlineAside { Box: { Placing: BoxPlacing.Float } } aside when item >= first:
                    space.Place(aside, top, LayoutUnit.Zero);
                    break;

                case InlineAside { Box: var box } aside when item >= first:
                    space.Place(aside, top + moved.Top, (box.Style.WouldBeInLine ? leftOf() : LayoutUnit.Zero) + (_isRightToLeft ? LayoutUnit.Zero - moved.Left : moved.Left));
                    break;
            }
        }
    }

    /// <summary>Gives whether a float is to be under others that are beside the line.</summary>
    private bool IsUnder(Keyword clear)
    {
        var isUnder = FloatSides.ClearOf(clear, _isRightToLeft) switch
        {
            Keyword.Left => _hasLeft,
            Keyword.Right => _hasRight,
            Keyword.Both => _hasLeft || _hasRight,
            _ => false,
        };

        return isUnder || space.Clear(clear, _top) > _top;
    }
}
