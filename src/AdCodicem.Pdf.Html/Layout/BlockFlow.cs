namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where the blocks put one under the other in a block have come to. All there is to go on from.</summary>
/// <param name="edges">The border and the padding of the block.</param>
/// <param name="isOpen">Whether the margins of its first blocks go out of it: nothing is above them.</param>
internal struct BlockFlow(BoxEdges edges, bool isOpen)
{
    private List<PlacedFragment> _children = [];

    /// <summary>How many of them are in it: a copy of the flow is what it was, and the list goes on.</summary>
    private int _count;

    /// <summary>Where the last block ends, from the top of the content.</summary>
    private LayoutUnit _end;

    /// <summary>The margins below it.</summary>
    private MarginStrut _pending;

    /// <summary>How high the content is at least: as the marker that is beside it, where that has no line of it to stand on.</summary>
    private LayoutUnit _least;

    /// <summary>Gets what is in the block, so far.</summary>
    internal readonly IReadOnlyList<PlacedFragment> Children => _count == _children.Count ? _children : _children.GetRange(0, _count);

    /// <summary>Gets how many there are.</summary>
    internal readonly int Count => _count;

    /// <summary>Gets where the last block ends, or what is beside them all, from the top of the content: no margin is in it.</summary>
    internal readonly LayoutUnit End => LayoutUnit.Longer(_end, _least);

    /// <summary>Gets where the first line is, from the top of the block; null where there is none.</summary>
    internal FirstLine? FirstLine { get; private set; }

    /// <summary>Gets whether nothing is in the way of margins yet, from the top of the block.</summary>
    internal bool IsOpen { get; private set; } = isOpen;

    /// <summary>Gets the margins that go out of the block, above it.</summary>
    internal MarginStrut Before { get; private set; }

    /// <summary>Gets the margins that go out of the block, below it, where they may.</summary>
    internal readonly MarginStrut After => _pending;

    /// <summary>Puts a block under the last.</summary>
    /// <param name="block">The block.</param>
    internal void Add(in BlockResult block)
    {
        if (IsOpen)
        {
            // Its top is that of the block around, whatever the margins come to.
            Before = Before.With(block.Before);
        }
        else
        {
            _pending = _pending.With(block.Before);
            _end += _pending.Sum;
        }

        Put(new PlacedFragment(edges.Left + block.Left, edges.Top + _end, block.Fragment));
        FirstLine ??= block.Fragment.FirstLine?.Down(edges.Top + _end);

        if (!block.IsPassedThrough)
        {
            (_end, _pending, IsOpen) = (_end + block.Fragment.Height, block.After, false);
        }
        else if (IsOpen)
        {
            Before = Before.With(block.After);
        }
        else
        {
            // It was put where its own margin has it, and what comes next is not there yet.
            _end -= _pending.Sum;
            _pending = _pending.With(block.After);
        }
    }

    /// <summary>Puts a line in the block, which has nothing else.</summary>
    /// <param name="line">The line, from the top of the content.</param>
    internal void Add(in PlacedLine line)
    {
        Put(new PlacedFragment(edges.Left + line.Left, edges.Top + line.Top, line.Line));
        FirstLine ??= line.Line.FirstLine?.Down(edges.Top + line.Top);
        (_end, IsOpen) = (LayoutUnit.Longer(_end, line.Top + line.Line.Height), false);
    }

    /// <summary>Gives the block as it was after some of its lines, those on this page, of which it has more.</summary>
    /// <param name="count">How many, one at least.</param>
    /// <returns>The block.</returns>
    internal readonly BlockFlow UpTo(int count)
    {
        var last = _children[count - 1];

        return this with { _count = count, _end = last.Top + last.Fragment.Height - edges.Top };
    }

    /// <summary>Gives where the line after one starts.</summary>
    /// <param name="count">How many lines there are to that one, it included.</param>
    /// <returns>The place.</returns>
    internal readonly InlinePlace PlaceAfter(int count) => ((LineFragment)_children[count - 1].Fragment).Next;

    /// <summary>
    /// Puts the marker of a list item beside what is in the block, which is all there: it stands on the first line there is. Where it is higher than that line, and
    /// would start above the block, it moves all down.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="left">Where its left edge is, from that of the border of the block.</param>
    /// <returns>How far down it moves all.</returns>
    internal LayoutUnit AddMarker(Fragment marker, LayoutUnit left)
    {
        // It has a line: one that says nothing is not made.
        var rise = marker.FirstLine?.Baseline ?? LayoutUnit.Zero;
        var top = edges.Top;
        var moved = LayoutUnit.Zero;

        if (FirstLine is { } line)
        {
            top = line.Baseline - rise;
            moved = LayoutUnit.Longer(DownFor(rise, line.Baseline - line.Top, line.Top - edges.Top), LayoutUnit.Zero);
            (top, _end, FirstLine) = (top + moved, _end + moved, line.Down(moved));
        }
        else
        {
            // With no line to stand on it has one of its own, which what there is starts on.
            (_least, FirstLine) = (marker.Height, new FirstLine(top, top + rise));
        }

        // A list of its own: a copy of the flow may still need the other.
        List<PlacedFragment> children = new(_count + 1) { new PlacedFragment(left, top, marker) };

        foreach (var child in Children)
        {
            children.Add(child with { Top = child.Top + moved });
        }

        (_children, _count, IsOpen) = (children, children.Count, false);

        return moved;
    }

    /// <summary>Gives how far down a marker moves the first line it stands on.</summary>
    /// <param name="rise">How high the marker is above its baseline.</param>
    /// <param name="ascent">How high the line is.</param>
    /// <param name="above">What is between the top of the content and the line.</param>
    /// <returns>How far; less than nothing where there is room for it.</returns>
    internal static LayoutUnit DownFor(LayoutUnit rise, LayoutUnit ascent, LayoutUnit above) => rise - ascent - LayoutUnit.Longer(above, LayoutUnit.Zero);

    private void Put(in PlacedFragment child)
    {
        if (_count < _children.Count)
        {
            // Another copy of the flow has more in the list.
            _children = _children.GetRange(0, _count);
        }

        _children.Add(child);
        _count++;
    }

    /// <summary>Gives the height of the content.</summary>
    /// <param name="isOpenBelow">Whether the margins below the last block go out.</param>
    /// <returns>The height.</returns>
    internal readonly LayoutUnit HeightWith(bool isOpenBelow) => LayoutUnit.Longer(isOpenBelow ? _end : _end + _pending.Sum, _least);
}
