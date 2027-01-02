using System.Buffers;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Items added one after the other, in one array that doubles for as many as most stylesheets have, then in arrays of a length that are never copied: a list that
/// only doubles holds the items twice while it grows, and up to twice the room they take after that, which for the tokens and the selectors of a stylesheet of the
/// length allowed is hundreds of megabytes.
/// </summary>
/// <typeparam name="T">The type of an item.</typeparam>
internal sealed class ChunkedList<T> : IDisposable
    where T : struct
{
    /// <summary>How many items the first array has at most: one in it is read as fast as in an array.</summary>
    internal const int MostInFirst = 1 << 16;

    /// <summary>How many items each of the others has, unless it was made for more that are side by side.</summary>
    internal const int ChunkLength = 1 << Shift;

    private const int Shift = 14;

    private readonly bool _isPooled;
    private T[] _first;

    /// <summary>The array each run of <see cref="ChunkLength"/> indexes after the first array's is in, and the index its first item has: a longer one is there for each run it covers.</summary>
    private (T[] Items, int Start)[] _chunks = [];
    private int _chunkCount;

    private ChunkedList(bool isPooled, int expected)
    {
        _isPooled = isPooled;
        _first = expected == 0 ? [] : NewArray(Math.Min(expected, MostInFirst));
    }

    /// <summary>Gets how many indexes were given, from 0: items that did not fit side by side in what was left of an array left some without an item.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets an item, which may be set.</summary>
    /// <param name="index">Its index, one that was given.</param>
    internal ref T this[int index]
    {
        get
        {
            var first = _first;

            if ((uint)index < (uint)first.Length)
            {
                return ref first[index];
            }

            ref readonly var chunk = ref _chunks[(index - MostInFirst) >> Shift];

            return ref chunk.Items[index - chunk.Start];
        }
    }

    /// <summary>Makes a list whose arrays are let go of with it.</summary>
    /// <returns>The list, which needs not be disposed of.</returns>
    internal static ChunkedList<T> Owned() => new(isPooled: false, expected: 0);

    /// <summary>Makes a list whose arrays are rented: dispose of it.</summary>
    /// <param name="expected">How many items there may well be.</param>
    /// <returns>The list.</returns>
    internal static ChunkedList<T> Pooled(int expected) => new(isPooled: true, expected);

    /// <summary>Gives items that were added together.</summary>
    /// <param name="start">The index of the first.</param>
    /// <param name="count">How many they are.</param>
    /// <returns>The items.</returns>
    internal ReadOnlySpan<T> Slice(int start, int count)
    {
        var first = _first;

        if (start < first.Length)
        {
            return first.AsSpan(start, count);
        }

        if (count == 0)
        {
            return [];
        }

        ref readonly var chunk = ref _chunks[(start - MostInFirst) >> Shift];

        return chunk.Items.AsSpan(start - chunk.Start, count);
    }

    /// <summary>Adds an item.</summary>
    /// <param name="item">The item.</param>
    /// <returns>Its index.</returns>
    internal int Add(in T item)
    {
        var index = Reserve(1);
        this[index] = item;

        return index;
    }

    /// <summary>Adds items, which are side by side for <see cref="Slice"/>.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The index of the first.</returns>
    internal int Add(ReadOnlySpan<T> items)
    {
        if (items.IsEmpty)
        {
            return Count;
        }

        var start = Reserve(items.Length);
        var first = _first;

        if (start < first.Length)
        {
            items.CopyTo(first.AsSpan(start));
        }
        else
        {
            ref readonly var chunk = ref _chunks[(start - MostInFirst) >> Shift];
            items.CopyTo(chunk.Items.AsSpan(start - chunk.Start));
        }

        return start;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        var (first, chunks, count) = (_first, _chunks, _chunkCount);
        (_first, _chunks, _chunkCount, Count) = ([], [], 0, 0);
        Return(first);

        for (var index = 0; index < count; index++)
        {
            // A longer one is there more than once.
            if (chunks[index].Start == MostInFirst + (index << Shift))
            {
                Return(chunks[index].Items);
            }
        }
    }

    /// <summary>Gives the index of the first of some items to add, for which there is room side by side.</summary>
    private int Reserve(int count)
    {
        var start = Count;

        if (_chunkCount == 0 && count <= MostInFirst - start)
        {
            if (count > _first.Length - start)
            {
                var larger = NewArray(Math.Clamp(Math.Max(4, 2 * _first.Length), start + count, MostInFirst));
                _first.AsSpan(0, start).CopyTo(larger);
                Return(_first);
                _first = larger;
            }

            Count += count;
            return start;
        }

        // Where the indexes of the last array end, which a rented one may be longer than.
        var end = MostInFirst + (_chunkCount << Shift);

        if (_chunkCount == 0 || count > Math.Min(end, _chunks[_chunkCount - 1].Start + _chunks[_chunkCount - 1].Items.Length) - start)
        {
            AddChunk(end, count);
            start = end;
        }

        Count = start + count;

        return start;
    }

    private void AddChunk(int start, int count)
    {
        var covered = ((count - 1) >> Shift) + 1;

        if (_chunkCount + covered > _chunks.Length)
        {
            Array.Resize(ref _chunks, Math.Max(_chunkCount + covered, 2 * _chunks.Length));
        }

        _chunks.AsSpan(_chunkCount, covered).Fill((NewArray(Math.Max(count, ChunkLength)), start));
        _chunkCount += covered;
    }

    private T[] NewArray(int length) => _isPooled ? ArrayPool<T>.Shared.Rent(length) : new T[length];

    private void Return(T[] items)
    {
        if (_isPooled && items.Length > 0)
        {
            ArrayPool<T>.Shared.Return(items);
        }
    }
}
