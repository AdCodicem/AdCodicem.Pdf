namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// One subtable of a font's <c>cmap</c>, from character codes to glyphs: formats 0, 2, 4, 6, 12 and 13, each read into the same
/// runs of codes, sorted and apart, so that a look-up is one binary search that allocates nothing.
/// </summary>
/// <remarks>
/// Where two runs of a damaged subtable hold one code, the first in the table gives its glyph, as FreeType has it. The subtable's
/// arrays are read as far as the <c>cmap</c> table goes, whatever length the subtable states: fonts state it wrong.
/// </remarks>
internal sealed class FontCharacterMap
{
    /// <summary>
    /// The most groups read of a format 12 or 13 subtable: as many as Unicode has code points, one each at least, no group of a
    /// valid subtable sharing a code with another.
    /// </summary>
    internal const int MaxGroups = LastCodePoint + 1;

    private const int LastCodePoint = 0x10FFFF;

    private readonly ReadOnlyMemory<byte> _table;
    private readonly CharacterMapSegment[] _segments;

    private FontCharacterMap(ReadOnlyMemory<byte> table, CharacterMapSegment[] segments, int runsRead, bool isTruncated, bool isMisstated)
    {
        _table = table;
        _segments = segments;
        RunsRead = runsRead;
        IsTruncated = isTruncated;
        IsMisstated = isMisstated;
    }

    /// <summary>Gets whether some of the subtable lies past the end of its table.</summary>
    public bool IsTruncated { get; }

    /// <summary>
    /// Gets whether the length a subtable of format 0, 2 or 4 states, and it alone, runs past the end of its table: it maps all it should.
    /// The other formats count what they hold, and their length is not read.
    /// </summary>
    public bool IsMisstated { get; }

    /// <summary>Gets how many runs were read of the table, those that say nothing or overlap others among them: what reading it cost.</summary>
    public int RunsRead { get; }

    /// <summary>Gets how many codes the runs have: what going through them all costs.</summary>
    public int Codes
    {
        get
        {
            var codes = 0;

            // No two runs share a code: they have as many as Unicode at most.
            foreach (ref readonly var segment in _segments.AsSpan())
            {
                codes += segment.Last - segment.First + 1;
            }

            return codes;
        }
    }

    /// <summary>Gets the runs of codes the subtable maps, sorted, none sharing a code with another; some of their codes may have no glyph.</summary>
    public ReadOnlySpan<CharacterMapSegment> Segments => _segments;

    /// <summary>Reads the subtable at <paramref name="offset"/> of <paramref name="table"/>, a whole <c>cmap</c>; null for a format it does not read, or where the table ends before the format.</summary>
    public static FontCharacterMap? Read(ReadOnlyMemory<byte> table, long offset)
    {
        var bytes = table.Span;

        if (!bytes.Holds(offset, 2))
        {
            return null;
        }

        var segments = new List<CharacterMapSegment>();
        var stated = 0;
        var groups = 0;
        bool cut;

        switch (bytes.UInt16At(offset))
        {
            case 0:
                segments.Add(new CharacterMapSegment(0, 255, 0, offset + 6, 1));
                cut = !bytes.Holds(offset, 6 + 256);
                stated = bytes.UInt16At(offset + 2);
                break;
            case 2:
                cut = ReadHighByte(bytes, offset, segments);
                stated = bytes.UInt16At(offset + 2);
                break;
            case 4:
                cut = ReadSegments(bytes, offset, segments);
                stated = bytes.UInt16At(offset + 2);
                break;
            case 6:
                var (first, count) = (bytes.UInt16At(offset + 6), bytes.UInt16At(offset + 8));
                AddWithin(segments, new CharacterMapSegment(first, Math.Min(first + count - 1, 0xFFFF), 0, offset + 10, 2));
                cut = !bytes.Holds(offset, 10 + (2 * count));
                break;
            case 12:
                cut = ReadGroups(bytes, offset, segments, step: 1, out groups);
                break;
            case 13:
                cut = ReadGroups(bytes, offset, segments, step: 0, out groups);
                break;
            default:
                return null;
        }

        cut |= !bytes.Holds(offset, 6);
        return new FontCharacterMap(table, Apart(segments), Math.Max(groups, segments.Count), cut, !cut && offset + stated > bytes.Length);
    }

    /// <summary>Gives the glyph <paramref name="code"/> maps to; 0, <c>.notdef</c>, for none.</summary>
    public int GlyphOf(int code)
    {
        var (low, high) = (0, _segments.Length - 1);

        while (low <= high)
        {
            var middle = (low + high) >>> 1;
            ref readonly var segment = ref _segments[middle];

            if (code < segment.First)
            {
                high = middle - 1;
            }
            else if (code > segment.Last)
            {
                low = middle + 1;
            }
            else
            {
                return segment.GlyphOf(code, _table.Span);
            }
        }

        return 0;
    }

    /// <summary>Counts the codes that map to a glyph of a font that has <paramref name="glyphCount"/>, <c>.notdef</c> aside.</summary>
    public int CountMapped(int glyphCount)
    {
        var table = _table.Span;
        var count = 0;

        foreach (ref readonly var segment in _segments.AsSpan())
        {
            for (var code = segment.First; code <= segment.Last; code++)
            {
                var glyph = segment.GlyphOf(code, table);
                count += glyph > 0 && glyph < glyphCount ? 1 : 0;
            }
        }

        return count;
    }

    /// <summary>Gives the runs of codes that map to a glyph of a font that has <paramref name="glyphCount"/>, <c>.notdef</c> aside, merged where they touch.</summary>
    public List<PdfCodePointRange> MappedTo(int glyphCount)
    {
        var ranges = new List<PdfCodePointRange>();
        var table = _table.Span;

        foreach (ref readonly var segment in _segments.AsSpan())
        {
            for (var code = segment.First; code <= segment.Last; code++)
            {
                var glyph = segment.GlyphOf(code, table);

                if (glyph == 0 || glyph >= glyphCount)
                {
                    continue;
                }

                if (ranges.Count > 0 && ranges[^1].Last == code - 1)
                {
                    ranges[^1] = ranges[^1] with { Last = code };
                }
                else
                {
                    ranges.Add(new PdfCodePointRange(code, code));
                }
            }
        }

        return ranges;
    }

    private static void AddWithin(List<CharacterMapSegment> segments, CharacterMapSegment segment)
    {
        if (segment.First <= segment.Last)
        {
            segments.Add(segment);
        }
    }

    /// <summary>Format 2, whose codes are of one byte or two, the first of the two choosing how the second is read: East Asian encodings; true where the table ends before what it reads does.</summary>
    private static bool ReadHighByte(ReadOnlySpan<byte> table, long offset, List<CharacterMapSegment> segments)
    {
        const int Keys = 6;
        const int Headers = Keys + (2 * 256);
        var cut = false;

        for (var high = 0; high < 256; high++)
        {
            // A key counts bytes, eight a header.
            var key = table.UInt16At(offset + Keys + (2 * high)) & ~7;
            var header = offset + Headers + key;
            var first = table.UInt16At(header);
            var last = Math.Min(first + table.UInt16At(header + 2) - 1, 255);
            var delta = table.UInt16At(header + 4);
            var glyphs = header + 6 + table.UInt16At(header + 6);
            cut |= !table.Holds(header, 8) || (first <= last && !table.Holds(glyphs, 2 * (last - first + 1)));

            // The first header reads the codes of one byte, each a key of 0.
            if (key != 0)
            {
                AddWithin(segments, new CharacterMapSegment((high << 8) + first, (high << 8) + last, delta, glyphs, 2));
            }
            else if (high >= first && high <= last)
            {
                segments.Add(new CharacterMapSegment(high, high, delta, glyphs + (2 * (high - first)), 2));
            }
        }

        return cut;
    }

    /// <summary>Format 4, runs of 16-bit codes; true where the table ends before the last run, or the glyphs of one, does.</summary>
    private static bool ReadSegments(ReadOnlySpan<byte> table, long offset, List<CharacterMapSegment> segments)
    {
        var count = table.UInt16At(offset + 6) / 2;
        var ends = offset + 14;
        var starts = ends + (2L * count) + 2;
        var deltas = starts + (2L * count);
        var offsets = deltas + (2L * count);
        var cut = false;

        for (var i = 0; i < count; i++)
        {
            var place = offsets + (2 * i);

            // The runs whose four numbers the table holds are kept: a glyph read in place of one it lacks would be another's.
            if (!table.Holds(place, 2))
            {
                return true;
            }

            var (first, last) = (table.UInt16At(starts + (2 * i)), table.UInt16At(ends + (2 * i)));
            var (delta, range) = (table.UInt16At(deltas + (2 * i)), table.UInt16At(place));

            // An offset of 0xFFFF, which some fonts write on their last run, leads nowhere: the run has no glyph.
            if (first <= last && range != 0xFFFF)
            {
                // The run of 0xFFFF alone, which ends every subtable, maps to nothing, wherever a font has it lead.
                cut |= range != 0 && first != 0xFFFF && !table.Holds(place + range, 2 * (last - first + 1));
                segments.Add(range == 0
                    ? new CharacterMapSegment(first, last, first + delta, -1, 1)
                    : new CharacterMapSegment(first, last, delta, place + range, 2));
            }
        }

        return cut;
    }

    /// <summary>
    /// Formats 12 and 13, groups of codes of any length, whose glyphs follow each other or are one; true where the table ends before the last group does.
    /// </summary>
    private static bool ReadGroups(ReadOnlySpan<byte> table, long offset, List<CharacterMapSegment> segments, int step, out int count)
    {
        const int Header = 16;
        const int Group = 12;

        var stated = table.UInt32At(offset + 12);
        var held = Math.Max(0, table.Length - offset - Header) / Group;

        count = (int)Math.Min(Math.Min(stated, held), MaxGroups);
        segments.Capacity = count;

        for (var i = 0; i < count; i++)
        {
            var group = offset + Header + (i * (long)Group);
            var (first, last, glyph) = (table.UInt32At(group), Math.Min(table.UInt32At(group + 4), LastCodePoint), table.UInt32At(group + 8));

            // No font has a glyph past 65,535.
            if (first <= last && glyph <= 0xFFFF)
            {
                last = step == 0 ? last : Math.Min(last, first + (0xFFFF - glyph));
                segments.Add(new CharacterMapSegment((int)first, (int)last, (int)glyph, -1, step));
            }
        }

        return stated > count;
    }

    /// <summary>
    /// Gives <paramref name="segments"/> sorted, each code in the first that held it: as they are where they are so already, as in
    /// any sound font.
    /// </summary>
    private static CharacterMapSegment[] Apart(List<CharacterMapSegment> segments)
    {
        var sorted = true;

        for (var i = 1; i < segments.Count && sorted; i++)
        {
            sorted = segments[i].First > segments[i - 1].Last;
        }

        if (sorted)
        {
            return [.. segments];
        }

        // A sweep over the codes: the open segment that comes first in the table owns each, up to where it ends or another opens.
        var order = new int[segments.Count];

        for (var i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (x, y) => segments[x].First != segments[y].First ? segments[x].First.CompareTo(segments[y].First) : x.CompareTo(y));
        var apart = new List<CharacterMapSegment>(segments.Count);
        var open = new PriorityQueue<int, int>();
        var (next, code) = (0, 0);

        while (true)
        {
            while (open.TryPeek(out var ended, out _) && segments[ended].Last < code)
            {
                open.Dequeue();
            }

            if (open.Count == 0)
            {
                if (next == order.Length)
                {
                    return [.. apart];
                }

                code = segments[order[next]].First;
            }

            for (; next < order.Length && segments[order[next]].First == code; next++)
            {
                open.Enqueue(order[next], order[next]);
            }

            var owner = segments[open.Peek()];
            var last = next < order.Length ? Math.Min(owner.Last, segments[order[next]].First - 1) : owner.Last;
            apart.Add(owner.Part(code, last));
            code = last + 1;
        }
    }
}
