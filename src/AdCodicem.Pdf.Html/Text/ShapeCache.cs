namespace AdCodicem.Pdf.Html.Text;

/// <summary>The glyphs of the texts shaped last, found again without an allocation. What has not been asked for since the clock last came by goes first. It serves one thread.</summary>
/// <param name="capacity">What they take at most, in bytes, near enough.</param>
internal sealed class ShapeCache(int capacity = ShapeCache.Capacity)
{
    /// <summary>What they take at most by default: the lines of some hundred pages.</summary>
    internal const int Capacity = 8 * 1024 * 1024;

    /// <summary>The longest text kept: a longer one is hardly met twice.</summary>
    internal const int LongestKept = 1024;

    /// <summary>What an entry takes besides its text and its glyphs.</summary>
    private const int EntrySize = 256;

    /// <summary>What a feature takes.</summary>
    private const int FeatureSize = 16;

    /// <summary>What a glyph takes: its number, its cluster, its advance, its offsets and whether it is joined.</summary>
    private const int GlyphSize = 24;

    private readonly Dictionary<Entry, Entry> _entries = new(Comparer.Instance);
    private readonly List<Entry> _clock = [];
    private int _hand;

    /// <summary>Gets how many texts are kept.</summary>
    public int Count => _clock.Count;

    /// <summary>Gets what they take, in bytes, near enough.</summary>
    public long Size { get; private set; }

    /// <summary>Finds the glyphs of a text.</summary>
    /// <param name="query">What they depend on.</param>
    /// <returns>The glyphs; null where they are not kept.</returns>
    public ShapedText? Find(ShapeQuery query)
    {
        if (!_entries.GetAlternateLookup<ShapeQuery>().TryGetValue(query, out var entry))
        {
            return null;
        }

        entry.IsUsed = true;

        return entry.Shaped;
    }

    /// <summary>Keeps the glyphs of a text <see cref="Find"/> did not find, if it is short enough.</summary>
    /// <param name="query">What they depend on.</param>
    /// <param name="shaped">The glyphs.</param>
    public void Add(ShapeQuery query, ShapedText shaped)
    {
        var size = EntrySize + (query.Text.Length * sizeof(char)) + (shaped.Run.Glyphs.Length * GlyphSize) + (query.Settings.Features.ForShaper.Length * FeatureSize);

        if (query.Text.Length > LongestKept || size > capacity)
        {
            return;
        }

        while (Size + size > capacity)
        {
            Forget();
        }

        var entry = new Entry(query.Settings, query.Text.Length == query.Length ? shaped.Run.Text : query.Text.ToString(), query.Start, query.Length, shaped, size);
        _entries.Add(entry, entry);
        _clock.Add(entry);
        Size += size;
    }

    /// <summary>Moves the hand to the first text not asked for since it last came by, and forgets it.</summary>
    private void Forget()
    {
        while (true)
        {
            _hand = _hand < _clock.Count ? _hand : 0;
            var entry = _clock[_hand];

            if (!entry.IsUsed)
            {
                // The last takes its place, which the hand is then past.
                _clock[_hand] = _clock[^1];
                _clock.RemoveAt(_clock.Count - 1);
                _entries.Remove(entry);
                Size -= entry.Size;
                _hand++;

                return;
            }

            entry.IsUsed = false;
            _hand++;
        }
    }

    private sealed class Entry(ShapeSettings settings, string text, int start, int length, ShapedText shaped, int size)
    {
        public ShapedText Shaped { get; } = shaped;

        public int Size { get; } = size;

        public bool IsUsed { get; set; }

        public ShapeQuery Query => new(text, start, length) { Settings = settings };
    }

    /// <summary>Compares what glyphs depend on. The hash of a text is seeded for the process, so that a document cannot choose texts that collide.</summary>
    private sealed class Comparer : IEqualityComparer<Entry>, IAlternateEqualityComparer<ShapeQuery, Entry>
    {
        public static Comparer Instance { get; } = new();

        public bool Equals(Entry? x, Entry? y) => ReferenceEquals(x, y) || (x is not null && y is not null && Equals(x.Query, y));

        public int GetHashCode(Entry entry) => GetHashCode(entry.Query);

        public bool Equals(ShapeQuery query, Entry entry)
        {
            var other = entry.Query;

            return query.Start == other.Start && query.Length == other.Length && query.Text.SequenceEqual(other.Text) && query.Settings.Equals(other.Settings);
        }

        public int GetHashCode(ShapeQuery query) => HashCode.Combine(string.GetHashCode(query.Text), query.Start, query.Settings);

        /// <summary>An entry is made with its glyphs, by <see cref="Add"/>.</summary>
        public Entry Create(ShapeQuery query) => throw new NotSupportedException();
    }
}
