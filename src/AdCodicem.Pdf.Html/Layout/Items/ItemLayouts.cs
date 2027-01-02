namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What was made of an item, kept while what it is in is laid out.</summary>
/// <remarks>
/// A flexible box lays an item out to know its height, then again where it stretches it. One that holds another flexible box would do each of these twice, and so
/// on: the time would double at each level. With the last of each kept, a level adds what it has to those in it, and no more. Where what is in each has a share of
/// the height of what it is in, and that one another height each time, none of those kept is the one: <see cref="MostTimes"/> is where the last is taken for it.
/// </remarks>
internal sealed class ItemLayouts
{
    /// <summary>How many times an item is laid out while the outermost of the flexible boxes it is in is. Only as many boxes one in the other, each with such a share, ask for more.</summary>
    internal const int MostTimes = 16;

    private int _times;

    private (ContainingBlock Around, ItemSize Size, BlockResult Result)? _own;
    private (ContainingBlock Around, ItemSize Size, BlockResult Result)? _given;

    /// <summary>Gives what was made of the item for a size, where it is kept.</summary>
    /// <param name="around">What it was in.</param>
    /// <param name="size">The size.</param>
    /// <returns>What was made of it; null where it is not kept.</returns>
    internal BlockResult? Find(in ContainingBlock around, ItemSize size) =>
        (size.Height is GivenHeight ? _given : _own) is { } kept && ((kept.Around == around && kept.Size == size) || _times >= MostTimes) ? kept.Result : null;

    /// <summary>Gives what was made of the item with no height given to it, where it is kept.</summary>
    /// <param name="around">What it was in.</param>
    /// <param name="width">Its width.</param>
    /// <returns>What was made of it; null where it is not kept.</returns>
    internal BlockResult? FindOwn(in ContainingBlock around, LayoutUnit width) => _own is { } kept && kept.Around == around && kept.Size.Width == width ? kept.Result : null;

    /// <summary>Keeps what was made of it, in place of the last of its kind.</summary>
    /// <param name="around">What it was in.</param>
    /// <param name="size">The size.</param>
    /// <param name="result">What was made.</param>
    internal void Keep(in ContainingBlock around, ItemSize size, in BlockResult result)
    {
        _times++;

        if (size.Height is GivenHeight)
        {
            _given = (around, size, result);
        }
        else
        {
            _own = (around, size, result);
        }
    }
}
