using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The room that the floats of a page leave to the lines of a block.</summary>
internal sealed class LineSpace : ILineSpace
{
    private readonly BlockLayout _layout;
    private readonly BlockFrame _frame;

    /// <summary>Where the border of the block is, and where its first line here is.</summary>
    private readonly LayoutUnit _origin;
    private readonly LayoutUnit _top;

    /// <summary>The floats laid out and not at their place yet.</summary>
    private readonly Dictionary<Box, OuterBox> _floats = [];

    /// <summary>Those at their place, until their line is.</summary>
    private readonly List<Aside> _asides = [];

    /// <summary>The boxes out of the flow that a page before has, though their line is here.</summary>
    private readonly HashSet<Box> _above = [];

    /// <summary>The absolutely positioned blocks that come after something in the line under way: they would be under it.</summary>
    private readonly List<AbsoluteBox> _blocks = [];

    private bool _isSettled;
    private int _line;

    /// <summary>Starts with the first line there is on a page.</summary>
    /// <param name="layout">What lays out the floats.</param>
    /// <param name="frame">The block the lines are in.</param>
    /// <param name="content">What is in them.</param>
    /// <param name="flow">What is above them in the block.</param>
    /// <param name="start">Where they start.</param>
    /// <param name="placed">How many of the boxes out of the flow after that are on a page before.</param>
    internal LineSpace(BlockLayout layout, BlockFrame frame, InlineContent content, in BlockFlow flow, InlinePlace start, int placed)
    {
        (_layout, _frame, _isSettled, _line) = (layout, frame, !flow.IsOpen, flow.Count);
        _origin = frame.TopOf(flow.Before);
        _top = _origin + frame.Edges.Top + flow.End;

        for (var index = 0; index < content.Items.Count && _above.Count < placed; index++)
        {
            if (content.Items[index] is InlineAside aside && aside.Start >= start.Text)
            {
                _above.Add(aside.Box);
            }
        }
    }

    /// <summary>Gets whether the page has no room for a float of the line under way, which the next has.</summary>
    internal bool IsFull { get; private set; }

    /// <summary>Gets how many boxes out of the flow are at their place since the line under way starts.</summary>
    internal int Placed { get; private set; }

    /// <summary>Has what comes next be on no page: lines are only counted.</summary>
    internal void Close() => IsFull = true;

    /// <inheritdoc/>
    public FloatRoom Find(LayoutUnit top, LayoutUnit height)
    {
        Settle();

        if (_frame.Floats is not { } floats)
        {
            return new FloatRoom(LayoutUnit.Zero, _frame.Inside.Width, Until: null, IsNarrowed: false);
        }

        var room = floats.Space.Find(_frame.ContentLeft, _frame.Inside.Width, _top + top, height);

        return room with { Left = room.Left - _frame.ContentLeft, Until = room.Until - _top };
    }

    /// <inheritdoc/>
    public LayoutUnit WidthOf(InlineAside aside) => aside.Box.Placing == BoxPlacing.Float && !_above.Contains(aside.Box) ? LayOut(aside.Box).Width : LayoutUnit.Zero;

    /// <inheritdoc/>
    public void Place(InlineAside aside, LayoutUnit top, LayoutUnit left)
    {
        if (IsFull)
        {
            return;
        }

        Placed++;
        var met = _frame.Meet(_line);

        if (_above.Remove(aside.Box))
        {
            return;
        }

        if (aside.Box.Placing == BoxPlacing.Float)
        {
            var placed = new Aside(_line, isFloat: true);

            if (!_isSettled)
            {
                _frame.StartFloats().Wait(new WaitingFloat(met, aside.Box, placed, _layout));
            }
            else if (!_layout.PlaceFloat(met, aside.Box, LayOut(aside.Box), placed, _top + top, _origin, isUnderLine: _line > 0))
            {
                IsFull = true;
                Placed--;

                return;
            }

            _floats.Remove(aside.Box);
            _asides.Add(placed);

            return;
        }

        var (start, width, isRightToLeft) = (_frame.ContentLeft, _frame.Inside.Width, _frame.Inside.IsRightToLeft);
        var absolute = new AbsoluteBox(aside.Box, start + (isRightToLeft ? LayoutUnit.Zero : left), start + width - (isRightToLeft ? left : LayoutUnit.Zero), isRightToLeft) { Top = _top + top };

        if (left > LayoutUnit.Zero && !aside.Box.Style.WouldBeInLine)
        {
            _blocks.Add(absolute);
        }

        if (_isSettled)
        {
            _frame.Contain(absolute, met);
        }
        else
        {
            _frame.Wait(absolute, met);
        }
    }

    /// <inheritdoc/>
    public LayoutUnit Clear(Keyword sides, LayoutUnit top) =>
        _frame.Floats?.Space.BottomOf(FloatSides.ClearOf(sides, _frame.Inside.IsRightToLeft)) is { } bottom ? LayoutUnit.Longer(top, bottom - _top) : top;

    /// <summary>Takes note of the absolutely positioned boxes in those of a line, which the blocks around contain, and puts those that would be blocks under it.</summary>
    /// <param name="line">The line, from the top of the content.</param>
    internal void Keep(in PlacedLine line)
    {
        // Lines made without a question put what is above them at its place all the same.
        Settle();

        foreach (var block in _blocks)
        {
            block.GoUnder(_frame.ContentLeft, _frame.ContentLeft + _frame.Inside.Width, _origin + _frame.Edges.Top + line.Top + line.Line.Height);
        }

        _blocks.Clear();

        if (!_layout.HasUnplaced)
        {
            return;
        }

        var left = _frame.ContentLeft + line.Left;
        var top = _origin + _frame.Edges.Top + line.Top;
        var open = new Stack<(Fragment Fragment, LayoutUnit Left, LayoutUnit Top)>([(line.Line, left, top)]);

        while (open.TryPop(out var one))
        {
            if (one.Fragment is BoxFragment { Unplaced: var unplaced })
            {
                foreach (var box in unplaced)
                {
                    _frame.Contain(box.Moved(one.Left, one.Top), _frame.Meet(_line));
                }

                continue;
            }

            for (var index = one.Fragment.Children.Count - 1; index >= 0; index--)
            {
                var child = one.Fragment.Children[index];
                open.Push((child.Fragment, one.Left + child.Left, one.Top + child.Top));
            }
        }
    }

    /// <summary>Puts in the block what is out of the flow and with the line that is now in it.</summary>
    /// <param name="flow">The block.</param>
    internal void AddTo(ref BlockFlow flow)
    {
        foreach (var aside in _asides)
        {
            flow.Add(aside);
        }

        _asides.Clear();
        (_line, Placed) = (flow.Count, 0);
    }

    /// <summary>Has what waits for the top of the first line be at its place.</summary>
    private void Settle()
    {
        if (!_isSettled)
        {
            _isSettled = true;
            IsFull = !_layout.Settle(_frame, _top);
        }
    }

    private OuterBox LayOut(Box box)
    {
        if (!_floats.TryGetValue(box, out var known))
        {
            known = _layout.LayOutInLine(box, _frame.Inside);
            _floats.Add(box, known);
        }

        return known;
    }
}
