namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Where the blocks put one under the other in a block have come to. All there is to go on from.</summary>
/// <param name="edges">The border and the padding of the block.</param>
/// <param name="isOpen">Whether the margins of its first blocks go out of it: nothing is above them.</param>
internal struct BlockFlow(BoxEdges edges, bool isOpen)
{
    private readonly List<PlacedFragment> _children = [];

    /// <summary>Where the last block ends, from the top of the content.</summary>
    private LayoutUnit _end;

    /// <summary>The margins below it.</summary>
    private MarginStrut _pending;

    /// <summary>How high the content is at least: as the marker that is beside it, where that has no line of it to stand on.</summary>
    private LayoutUnit _least;

    /// <summary>Gets what is in the block, so far.</summary>
    internal readonly IReadOnlyList<PlacedFragment> Children => _children;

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

        _children.Add(new PlacedFragment(edges.Left + block.Left, edges.Top + _end, block.Fragment));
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

    /// <summary>Puts lines in the block, which has nothing else.</summary>
    /// <param name="lines">The lines, from the top of the content.</param>
    internal void Add(IReadOnlyList<PlacedFragment> lines)
    {
        foreach (var (left, top, line) in lines)
        {
            _children.Add(new PlacedFragment(edges.Left + left, edges.Top + top, line));
            FirstLine ??= line.FirstLine?.Down(edges.Top + top);
            (_end, IsOpen) = (LayoutUnit.Longer(_end, top + line.Height), false);
        }
    }

    /// <summary>
    /// Puts the marker of a list item beside what is in the block, which is all there: it stands on the first line there is. Where it is higher than that line, and
    /// would start above the block, it moves all down.
    /// </summary>
    /// <param name="marker">The marker.</param>
    /// <param name="left">Where its left edge is, from that of the border of the block.</param>
    internal void AddMarker(Fragment marker, LayoutUnit left)
    {
        // It has a line: one that says nothing is not made.
        var rise = marker.FirstLine?.Baseline ?? LayoutUnit.Zero;
        var top = edges.Top;

        if (FirstLine is { } line)
        {
            top = line.Baseline - rise;
            var down = LayoutUnit.Shorter(edges.Top - top, rise - (line.Baseline - line.Top));

            if (down > LayoutUnit.Zero)
            {
                for (var index = 0; index < _children.Count; index++)
                {
                    _children[index] = _children[index] with { Top = _children[index].Top + down };
                }

                (top, _end, FirstLine) = (top + down, _end + down, line.Down(down));
            }
        }
        else
        {
            // With no line to stand on it has one of its own, which what there is starts on.
            (_least, FirstLine) = (marker.Height, new FirstLine(top, top + rise));
        }

        _children.Insert(0, new PlacedFragment(left, top, marker));
        IsOpen = false;
    }

    /// <summary>Gives the height of the content.</summary>
    /// <param name="isOpenBelow">Whether the margins below the last block go out.</param>
    /// <returns>The height.</returns>
    internal readonly LayoutUnit HeightWith(bool isOpenBelow) => LayoutUnit.Longer(isOpenBelow ? _end : _end + _pending.Sum, _least);
}
