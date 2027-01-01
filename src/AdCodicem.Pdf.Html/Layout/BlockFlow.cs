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

    /// <summary>Gets what is in the block, so far.</summary>
    internal readonly IReadOnlyList<PlacedFragment> Children => _children;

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
            (_end, IsOpen) = (LayoutUnit.Longer(_end, top + line.Height), false);
        }
    }

    /// <summary>Gives the height of the content.</summary>
    /// <param name="isOpenBelow">Whether the margins below the last block go out.</param>
    /// <returns>The height.</returns>
    internal readonly LayoutUnit HeightWith(bool isOpenBelow) => LayoutUnit.Longer(isOpenBelow ? _end : _end + _pending.Sum, LayoutUnit.Zero);
}
