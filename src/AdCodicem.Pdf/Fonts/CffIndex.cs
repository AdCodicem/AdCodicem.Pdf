namespace AdCodicem.Pdf.Fonts;

/// <summary>An INDEX of a CFF font: objects one after the other, their places before them (Adobe TN 5176, 5).</summary>
/// <remarks>Nothing is copied: an object is a view of the font's bytes, empty where its place makes no sense.</remarks>
internal readonly record struct CffIndex
{
    private readonly ReadOnlyMemory<byte> _font;
    private readonly int _offsets;
    private readonly int _offsetSize;

    private CffIndex(ReadOnlyMemory<byte> font, int offsets, int offsetSize, int count, int stated)
    {
        _font = font;
        _offsets = offsets;
        _offsetSize = offsetSize;
        Count = count;
        Data = offsets + ((stated + 1L) * offsetSize) - 1;
        End = Data + OffsetAt(count);
        IsTruncated = count < stated || !IsOrdered();
    }

    /// <summary>Gets how many objects the font holds the places of.</summary>
    public int Count { get; }

    /// <summary>Gets where what follows the INDEX starts.</summary>
    public long End { get; }

    /// <summary>Gets whether the INDEX runs past the font, or places an object elsewhere than after the one before.</summary>
    public bool IsTruncated { get; }

    /// <summary>Gets how many bytes come before the objects.</summary>
    public long HeaderLength => Count > 0 ? 3 + ((Count + 1L) * _offsetSize) : 2;

    /// <summary>
    /// Gets the byte before the objects, which the offsets count from: past the font where it ends within them, so that what is left after the
    /// last whole one is no object.
    /// </summary>
    private long Data { get; }

    /// <summary>Tells whether the INDEX holds objects and starts at <paramref name="offset"/>.</summary>
    public bool StartsAt(long offset) => Count > 0 && _offsets == offset + 3;

    /// <summary>Gets the object at <paramref name="index"/>; empty past the last, or for one whose place goes backward or past the font.</summary>
    public ReadOnlyMemory<byte> this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
            {
                return default;
            }

            var (start, end) = (Data + OffsetAt(index), Data + OffsetAt(index + 1));
            return start > Data && start <= end && end <= _font.Length ? _font[(int)start..(int)end] : default;
        }
    }

    /// <summary>Reads the INDEX at <paramref name="offset"/>; one of no object where there is none.</summary>
    public static CffIndex Read(ReadOnlyMemory<byte> font, long offset)
    {
        var bytes = font.Span;
        var stated = bytes.UInt16At(offset);
        var offsetSize = bytes.Holds(offset + 2, 1) ? bytes[(int)offset + 2] : 0;

        if (stated == 0 || offsetSize is < 1 or > 4)
        {
            // An INDEX of no object is its count alone, and has no offset to sound.
            return new CffIndex(offset + 2, isTruncated: stated > 0 || !bytes.Holds(offset, 2));
        }

        var held = (int)Math.Min(stated, Math.Max(0, ((bytes.Length - offset - 3) / offsetSize) - 1));
        return held == 0 ? new CffIndex(font.Length, isTruncated: true) : new CffIndex(font, (int)offset + 3, offsetSize, held, stated);
    }

    private CffIndex(long end, bool isTruncated)
    {
        End = end;
        IsTruncated = isTruncated;
    }

    private bool IsOrdered()
    {
        var last = OffsetAt(0);

        if (last != 1)
        {
            return false;
        }

        for (var i = 1; i <= Count; i++)
        {
            var next = OffsetAt(i);

            if (next < last)
            {
                return false;
            }

            last = next;
        }

        return End <= _font.Length;
    }

    private long OffsetAt(int index)
    {
        var bytes = _font.Span;
        var at = _offsets + ((long)index * _offsetSize);
        return _offsetSize switch
        {
            1 => bytes[(int)at],
            2 => bytes.UInt16At(at),
            3 => bytes.UInt24At(at),
            _ => bytes.UInt32At(at),
        };
    }
}
