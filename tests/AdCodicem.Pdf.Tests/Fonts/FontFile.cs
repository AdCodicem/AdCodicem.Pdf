using System.Text;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>An sfnt made table by table, its directory and its checksums right unless a test has them otherwise.</summary>
internal sealed class FontFile
{
    /// <summary>How many glyphs the font of <see cref="Sound"/> has.</summary>
    public const int GlyphCount = 100;

    private readonly SortedDictionary<string, byte[]> _tables = new(StringComparer.Ordinal);

    public byte[] this[string tag]
    {
        get => _tables[tag];
        set => _tables[tag] = value;
    }

    /// <summary>Gives a font of 100 glyphs whose advances are 500, 501 and so on, and whose glyph 1 is the letter A, 2 the letter B, up to Z.</summary>
    public static FontFile Sound() => new()
    {
        ["head"] = Head(),
        ["hhea"] = Hhea(GlyphCount),
        ["maxp"] = [.. Words(0, 0x5000, GlyphCount)],
        ["hmtx"] = [.. Enumerable.Range(0, GlyphCount).SelectMany(glyph => Words(500 + glyph, 0))],
        ["OS/2"] = Os2(),
        ["post"] = [.. Words(3, 0, 0xFFF4, 0x8000, 0xFF9C, 50, 0, 1), .. new byte[16]],
        ["name"] = Name((3, 1, 0x409, 1, "Test")),
        ["cmap"] = Cmap((3, 1, Segments((65, 90, -64)))),
        ["glyf"] = [0],
        ["loca"] = new byte[202],
    };

    /// <summary>Gives a font of exactly the given glyphs.</summary>
    public static FontFile Font(bool hasLongOffsets, params byte[][] glyphs)
    {
        var offsets = new List<int> { 0 };

        foreach (var glyph in glyphs)
        {
            offsets.Add(offsets[^1] + glyph.Length);
        }

        return Sound()
            .With("head", Head(longOffsets: hasLongOffsets ? 1 : 0))
            .With("maxp", Words(0, 0x5000, glyphs.Length))
            .With("glyf", [.. glyphs.SelectMany(glyph => glyph)])
            .With("loca", hasLongOffsets ? Longs([.. offsets.Select(offset => (long)offset)]) : Words([.. offsets.Select(offset => offset / 2)]));
    }

    /// <summary>Gives a glyph of one contour, its box and nothing more.</summary>
    public static byte[] Simple(int left, int bottom, int right, int top) => [.. Words(1, left, bottom, right, top), 0, 0];

    /// <summary>Gives a glyph made of others.</summary>
    public static byte[] Made(params int[] parts) => [.. Words(-1, 0, 0, 1, 1), .. parts.SelectMany((part, i) => Words(i < parts.Length - 1 ? 0x20 : 0, part, 0))];

    /// <summary>Gives the 16-bit numbers, big-endian.</summary>
    public static byte[] Words(params int[] values) => [.. values.SelectMany(value => (byte[])[(byte)(value >> 8), (byte)value])];

    /// <summary>Gives the 32-bit numbers, big-endian.</summary>
    public static byte[] Longs(params long[] values) => [.. values.SelectMany(value => Words((int)(value >> 16), (int)value))];

    public static byte[] Head(int unitsPerEm = 2048, int style = 0, int longOffsets = 0) =>
        [.. Longs(0x10000, 0x10000, 0, 0x5F0F3CF5), .. Words(0, unitsPerEm), .. new byte[16], .. Words(-10, -200, 1500, 900, style, 8, 2, longOffsets, 0)];

    public static byte[] Hhea(int metrics, int ascender = 1900, int descender = -480, int lineGap = 20) =>
        [.. Words(1, 0, ascender, descender, lineGap), .. new byte[24], .. Words(metrics)];

    public static byte[] Os2(
        int version = 4, int weight = 400, int width = 5, int type = 0, int selection = 0x40, (int, int, int) typographic = default, (int, int) windows = default) =>
    [
        .. Words(version, 600, weight, width, type), .. new byte[16], .. Words(102, 512), .. new byte[32], .. Words(selection, 65, 90),
        .. Words(typographic.Item1, typographic.Item2, typographic.Item3, windows.Item1, windows.Item2), .. new byte[8], .. Words(1000, 1400), .. new byte[6],
    ];

    /// <summary>Gives a <c>name</c> table of records of a platform, an encoding, a language, a name's identifier and its text.</summary>
    public static byte[] Name(params (int Platform, int Encoding, int Language, int Name, string Text)[] records)
    {
        var texts = new List<byte>();
        var entries = new List<byte>();

        foreach (var (platform, encoding, language, name, text) in records)
        {
            var bytes = platform == 1 ? Encoding.Latin1.GetBytes(text) : Encoding.BigEndianUnicode.GetBytes(text);
            entries.AddRange(Words(platform, encoding, language, name, bytes.Length, texts.Count));
            texts.AddRange(bytes);
        }

        return [.. Words(0, records.Length, 6 + entries.Count), .. entries, .. texts];
    }

    /// <summary>Gives a <c>cmap</c> of the given subtables.</summary>
    public static byte[] Cmap(params (int Platform, int Encoding, byte[] Subtable)[] subtables)
    {
        var records = new List<byte>();
        var at = 4 + (8 * subtables.Length);

        foreach (var (platform, encoding, subtable) in subtables)
        {
            records.AddRange([.. Words(platform, encoding), .. Longs(at)]);
            at += subtable.Length;
        }

        return [.. Words(0, subtables.Length), .. records, .. subtables.SelectMany(subtable => subtable.Subtable)];
    }

    /// <summary>Gives a format 4 subtable of runs that each add a number to their codes, and the run of 0xFFFF that ends them.</summary>
    public static byte[] Segments(params (int First, int Last, int Delta)[] runs) =>
        SegmentsWithoutEnd([.. runs, (0xFFFF, 0xFFFF, 1)]);

    /// <summary>Gives a format 4 subtable of exactly the given runs.</summary>
    public static byte[] SegmentsWithoutEnd(params (int First, int Last, int Delta)[] runs) =>
    [
        .. Words(4, 16 + (8 * runs.Length), 0, 2 * runs.Length, 0, 0, 0), .. Words([.. runs.Select(run => run.Last)]), 0, 0,
        .. Words([.. runs.Select(run => run.First)]), .. Words([.. runs.Select(run => run.Delta)]), .. new byte[2 * runs.Length],
    ];

    /// <summary>Gives a format 12 or 13 subtable that states <paramref name="count"/> groups, or as many as it holds.</summary>
    public static byte[] Groups(int format, long? count, params (long First, long Last, long Glyph)[] groups) =>
        [.. Words(format, 0), .. Longs(16 + (12 * groups.Length), 0, count ?? groups.Length), .. groups.SelectMany(group => Longs(group.First, group.Last, group.Glyph))];

    /// <summary>Gives the font's bytes: each table on four bytes, in the order of its tag.</summary>
    /// <param name="version">Its first four bytes.</param>
    /// <param name="edit">What changes the directory's entry of a table: its checksum, its offset and its length.</param>
    /// <param name="start">Where the font starts in the file it is written into: its offsets count from the file's start.</param>
    public byte[] ToArray(long version = 0x10000, Func<string, (long Sum, long Offset, long Length), (long, long, long)>? edit = null, int start = 0)
    {
        var directory = new List<byte>();
        var data = new List<byte>();

        foreach (var (tag, table) in _tables)
        {
            var place = (Sum: (long)PdfFontProgram.SumOf(tag == "head" ? FontTag.Head : 0, table), Offset: (long)start + 12 + (16 * _tables.Count) + data.Count, Length: (long)table.Length);
            var (sum, offset, length) = edit?.Invoke(tag, place) ?? place;
            directory.AddRange([.. Encoding.ASCII.GetBytes(tag), .. Longs(sum, offset, length)]);
            data.AddRange([.. table, .. new byte[-table.Length & 3]]);
        }

        return [.. Longs(version), .. Words(_tables.Count, 0, 0, 0), .. directory, .. data];
    }

    /// <summary>Gives the font's bytes with a table at their end rather than in its place, and what the directory says of it alone changed.</summary>
    /// <param name="tag">The table.</param>
    /// <param name="version">The font's first four bytes.</param>
    public byte[] WithLast(string tag, long version = 0x10000)
    {
        var font = ToArray(version);
        Longs(font.Length).CopyTo(font, font.AsSpan().IndexOf(Encoding.ASCII.GetBytes(tag)) + 8);
        return [.. font, .. _tables[tag]];
    }

    /// <summary>Leaves a table out.</summary>
    public FontFile Without(string tag)
    {
        _ = _tables.Remove(tag);
        return this;
    }

    /// <summary>Puts a table in place of the one of its tag.</summary>
    public FontFile With(string tag, params byte[] table)
    {
        _tables[tag] = table;
        return this;
    }
}
