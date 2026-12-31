namespace AdCodicem.Pdf.Fonts;

/// <summary>What ranges of codes stand for, as a font's <c>/W</c> or a CMap gives it: kept as ranges, which a few bytes of a file may make of any length.</summary>
internal sealed class CodeRangeMap
{
    private readonly List<Entry> _entries = [];
    private bool _isOrdered = true;

    /// <summary>A range of codes, and what it stands for.</summary>
    /// <param name="First">The first code.</param>
    /// <param name="Last">The last.</param>
    /// <param name="Value">The value of each, or of the first.</param>
    public readonly record struct Entry(long First, long Last, double Value);

    /// <summary>Gets how many ranges there are.</summary>
    public int Count => _entries.Count;

    /// <summary>Adds a range.</summary>
    public void Add(long first, long last, double value)
    {
        _isOrdered &= _entries.Count == 0 || _entries[^1].First <= first;
        _entries.Add(new Entry(first, last, value));
    }

    /// <summary>Gives the range that holds <paramref name="code"/>: where several do, which no valid file has, the one that starts last, and was given last.</summary>
    public bool TryFind(long code, out Entry entry)
    {
        if (!_isOrdered)
        {
            // Stable, so that what is given twice is found the same way each time.
            var ordered = _entries.OrderBy(entry => entry.First).ToList();
            _entries.Clear();
            _entries.AddRange(ordered);
            _isOrdered = true;
        }

        var (low, high) = (0, _entries.Count - 1);

        while (low <= high)
        {
            var middle = (low + high) / 2;
            (low, high) = _entries[middle].First <= code ? (middle + 1, high) : (low, middle - 1);
        }

        entry = high >= 0 ? _entries[high] : default;
        return high >= 0 && code <= entry.Last;
    }
}
