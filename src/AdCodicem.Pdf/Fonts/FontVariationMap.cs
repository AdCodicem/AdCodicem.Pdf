namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// The format 14 subtable of a font's <c>cmap</c>: which glyph a character takes before a variation selector. It is read where it
/// lies, by binary searches.
/// </summary>
internal sealed class FontVariationMap
{
    private const int Header = 10;
    private const int Record = 11;

    private readonly ReadOnlyMemory<byte> _table;
    private readonly long _offset;
    private readonly int _records;

    /// <summary>Initializes the map at <paramref name="offset"/> of <paramref name="table"/>, a whole <c>cmap</c>.</summary>
    public FontVariationMap(ReadOnlyMemory<byte> table, long offset)
    {
        var bytes = table.Span;
        _table = table;
        _offset = offset;
        _records = Held(bytes, offset + 6, Record, out var cut);
        IsTruncated = cut;

        for (var i = 0; i < _records; i++)
        {
            var record = offset + Header + (i * (long)Record);
            IsTruncated |= Runs(bytes, bytes.UInt32At(record + 3), 4) || Runs(bytes, bytes.UInt32At(record + 7), 5);
        }

        bool Runs(ReadOnlySpan<byte> bytes, uint sequences, int length)
        {
            var past = false;
            return sequences != 0 && Held(bytes, offset + sequences, length, out past) >= 0 && past;
        }
    }

    /// <summary>Gets whether a list of the map runs past the end of the table.</summary>
    public bool IsTruncated { get; }

    /// <summary>
    /// Tells whether the font gives <paramref name="codePoint"/> a form before <paramref name="selector"/>, and its glyph: 0 where
    /// it is the one the character has alone.
    /// </summary>
    public bool TryFind(int codePoint, int selector, out int glyph)
    {
        glyph = 0;
        var table = _table.Span;
        var record = Search(table, _offset + 6, Record, selector, _records, spanned: false);

        if (record < 0)
        {
            return false;
        }

        var (defaults, others) = (table.UInt32At(record + 3), table.UInt32At(record + 7));

        if (others != 0)
        {
            var place = _offset + others;
            var mapping = Search(table, place, 5, codePoint, Held(table, place, 5, out _), spanned: false);

            if (mapping >= 0)
            {
                glyph = table.UInt16At(mapping + 3);
                return true;
            }
        }

        return defaults != 0 && Search(table, _offset + defaults, 4, codePoint, Held(table, _offset + defaults, 4, out _), spanned: true) >= 0;
    }

    /// <summary>Gives how many items of <paramref name="length"/> bytes the list at <paramref name="list"/>, its count first, holds within the table.</summary>
    private static int Held(ReadOnlySpan<byte> table, long list, int length, out bool cut)
    {
        var stated = table.UInt32At(list);
        var held = Math.Max(0, table.Length - list - 4) / length;
        cut = stated > held || !table.Holds(list, 4);
        return (int)Math.Min(stated, held);
    }

    /// <summary>
    /// Finds the item of a sorted list that starts with <paramref name="value"/>, 24 bits, or, <paramref name="spanned"/>, that spans it, its
    /// fourth byte counting the values after the first; -1 for none.
    /// </summary>
    private static long Search(ReadOnlySpan<byte> table, long list, int length, int value, int count, bool spanned)
    {
        var (low, high) = (0, count - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            var item = list + 4 + (middle * (long)length);
            var first = table.UInt24At(item);

            if (value < first)
            {
                high = middle - 1;
            }
            else if (value > first + (spanned ? table[(int)item + 3] : 0))
            {
                low = middle + 1;
            }
            else
            {
                return item;
            }
        }

        return -1;
    }
}
