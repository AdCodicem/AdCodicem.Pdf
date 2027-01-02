using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>The blocks of a body that is given in sections, one section after the other: they are added as the layout comes to them, and let go once they are laid out.</summary>
/// <remarks>Whoever reads them learns from <see cref="IsShort"/> that it came to the end of what there is, and not to that of the body: what it made of it is to be made again.</remarks>
/// <param name="inside">The blocks of the body, where these are those of the box around it: they end together. Null for those of the body.</param>
internal sealed class SectionBlocks(SectionBlocks? inside = null) : IEnumerable<Box>
{
    private readonly List<Box> _held = [];

    /// <summary>What sections without a block give to the margins of the pages, where no block is left to give it to, until there is one.</summary>
    private readonly List<PageAssignment> _waiting = [];

    /// <summary>How many were let go.</summary>
    private int _gone;

    /// <summary>The boxes they are in, whose widths are theirs.</summary>
    private readonly List<Box> _holders = [];

    /// <summary>The last in the flow that was added, whose end is on no page before the sections end; null before the first.</summary>
    private Box? _last;

    /// <summary>Gets whether no section comes after those there are.</summary>
    internal bool IsComplete { get => inside?.IsComplete ?? field; private set; }

    /// <summary>Gets whether there was none so far.</summary>
    internal bool IsEmpty => Count == 0;

    /// <summary>Gets whether a reader came to the end of those there are, where more may come.</summary>
    internal bool IsShort { get; private set; }

    /// <summary>Gets how many blocks there are, those that were let go included.</summary>
    internal int Count => _gone + _held.Count;

    /// <summary>Adds blocks after those there are.</summary>
    /// <param name="boxes">The blocks.</param>
    /// <param name="before">What is given to the margins of the pages where the first is, or the first of those that come next.</param>
    /// <param name="after">What is given to them where the next block to come is.</param>
    internal void Add(IReadOnlyList<Box> boxes, IReadOnlyList<PageAssignment> before, IReadOnlyList<PageAssignment> after)
    {
        _waiting.AddRange(before);

        if (boxes.FirstOrDefault(static box => box.Placing == BoxPlacing.InFlow) is { } first)
        {
            first.AssignBefore(_waiting);
            _waiting.Clear();
            _last = boxes.Last(static box => box.Placing == BoxPlacing.InFlow);
        }

        _waiting.AddRange(after);

        _held.AddRange(boxes);

        // Widths that were found without them.
        _holders.ForEach(static holder => holder.Sizes = null);
    }

    /// <summary>Says what box they are in, or what box that one is in.</summary>
    /// <param name="box">The box.</param>
    internal void AddHolder(Box box) => _holders.Add(box);

    /// <summary>Says that no section comes any more: what waited for a block is given where the last ends, or the box they are in.</summary>
    internal void Complete()
    {
        IsComplete = true;

        if ((_last ?? _holders.FirstOrDefault()) is { } last)
        {
            _waiting.ForEach(last.AssignAfter);
        }
    }

    /// <summary>Forgets that a reader came to the end.</summary>
    internal void ReadAgain() => IsShort = false;

    /// <summary>Lets go of the blocks before one.</summary>
    /// <param name="index">How many they are.</param>
    internal void LetGoBefore(int index)
    {
        // The body itself is asked for again on each page, and is held by whoever laid it out.
        if (inside is not null)
        {
            return;
        }

        _held.RemoveRange(0, index - _gone);
        _gone = index;
    }

    /// <inheritdoc/>
    public IEnumerator<Box> GetEnumerator() => new Reader(this);

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private bool TryRead(int index, [NotNullWhen(true)] out Box? box)
    {
        if (index - _gone < _held.Count)
        {
            box = _held[index - _gone];

            return true;
        }

        (inside ?? this).IsShort |= !IsComplete;
        box = null;

        return false;
    }

    /// <summary>Reads the blocks from the first that is held. Where it came to the end, it goes on once there are more.</summary>
    private sealed class Reader(SectionBlocks blocks) : IEnumerator<Box>
    {
        private int _next = blocks._gone;

        public Box Current { get; private set; } = null!;

        object IEnumerator.Current => Current;

        public bool MoveNext()
        {
            if (!blocks.TryRead(_next, out var box))
            {
                return false;
            }

            (Current, _next) = (box, _next + 1);

            return true;
        }

        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
        }
    }
}
