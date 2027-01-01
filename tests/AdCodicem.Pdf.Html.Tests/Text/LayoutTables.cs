using System.Buffers.Binary;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Writes the tables of layout no font maker would, and puts them in a font.</summary>
internal static class LayoutTables
{
    /// <summary>Gives a font another table in the place of one it has.</summary>
    internal static byte[] With(byte[] font, string tag, byte[] table)
    {
        var made = new byte[((font.Length + 3) & ~3) + table.Length];
        font.CopyTo(made, 0);
        table.CopyTo(made, made.Length - table.Length);
        var record = made.AsSpan(RecordOf(font, tag), 16);
        BinaryPrimitives.WriteInt32BigEndian(record[8..], made.Length - table.Length);
        BinaryPrimitives.WriteInt32BigEndian(record[12..], table.Length);

        return made;
    }

    /// <summary>Gives where a table of a font is, and how long it is.</summary>
    internal static (int Offset, int Length) Find(byte[] font, string tag)
    {
        var record = font.AsSpan(RecordOf(font, tag), 16);

        return (BinaryPrimitives.ReadInt32BigEndian(record[8..]), BinaryPrimitives.ReadInt32BigEndian(record[12..]));
    }

    /// <summary>A <c>GSUB</c> or a <c>GPOS</c> of lookups that are always on, each written from its type on; several may be the same one.</summary>
    internal static byte[] Lookups(bool isPlacing, int[] uses, params int[][] lookups)
    {
        int[] tag = isPlacing ? [0x6B65, 0x726E] : [0x6363, 0x6D70]; // kern, ccmp
        int[] places = [.. lookups.Select((_, i) => 2 + (2 * uses.Length) + (2 * lookups.Take(i).Sum(static before => before.Length)))];

        return Write(
        [
            1, 0, 10, 30, 42 + (2 * uses.Length),
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, .. tag, 8, 0, uses.Length, .. Enumerable.Range(0, uses.Length),
            uses.Length, .. uses.Select(use => places[use]), .. lookups.SelectMany(static lookup => lookup),
        ]);
    }

    /// <summary>A <c>GSUB</c> that has one glyph drawn by several others, by none, or by one the font lacks.</summary>
    internal static byte[] Substitution(int glyph, params int[] others)
    {
        int[] values =
        [
            1, 0, 10, 30, 44, // The version, then where the scripts, the features and the lookups are.
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0, // DFLT, its only language, whose one feature is the first.
            1, 0x6363, 0x6D70, 8, 0, 1, 0, // ccmp, always on, of the first lookup.
            1, 4, 2, 0, 1, 8, // A lookup that puts several glyphs in the place of one.
            1, 8, 1, 14, 1, 1, glyph, others.Length, .. others,
        ];

        return Write(values);
    }

    /// <summary>A <c>GSUB</c> of lookups that are all the same, whose rules are too: three times a glyph and then another.</summary>
    internal static byte[] Context(int glyph, int lookups, int rules, int padding)
    {
        var features = 30;
        int[] values =
        [
            1, 0, 10, features, features + 12 + (2 * lookups),
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, 0x6363, 0x6D70, 8, 0, lookups, .. Enumerable.Range(0, lookups),
            lookups, .. Enumerable.Repeat(2 + (2 * lookups), lookups),
            5, 0, 1, 8,
            1, 8, 1, 14, 1, 1, glyph,
            rules, .. Enumerable.Repeat(2 + (2 * rules), rules), 4, 0, glyph, glyph, glyph + 1,
        ];

        // HarfBuzz reads again and again no more than a table's length lets it.
        return [.. Write(values), .. new byte[padding]];
    }

    /// <summary>A <c>GSUB</c> that has one glyph become two, some times over, tries rules on them all, and has each two be one again.</summary>
    internal static byte[] Swelling(int glyph, int doublings, int rules, bool isJoined = true)
    {
        // Lookups: the doublings, the rules, the ligatures of two; each kind is written once.
        var lookups = ((isJoined ? 2 : 1) * doublings) + 1;
        var list = 2 + (2 * lookups);
        int[] doubling = [2, 0, 1, 8, 1, 8, 1, 14, 1, 1, glyph, 2, glyph, glyph];
        int[] joining = [4, 0, 1, 8, 1, 8, 1, 14, 1, 1, glyph, 1, 4, glyph, 2, glyph];
        int[] trying = [5, 0, 1, 8, 1, 8, 1, 14, 1, 1, glyph, rules, .. Enumerable.Repeat(2 + (2 * rules), rules), 4, 0, glyph, glyph, glyph + 1];
        var (joins, tries) = (list + (2 * doubling.Length), list + (2 * (doubling.Length + joining.Length)));
        int[] values =
        [
            1, 0, 10, 30, 42 + (2 * lookups),
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, 0x6363, 0x6D70, 8, 0, lookups, .. Enumerable.Range(0, lookups),
            lookups, .. Enumerable.Repeat(list, doublings), tries, .. Enumerable.Repeat(joins, isJoined ? doublings : 0),
            .. doubling, .. joining, .. trying,
        ];

        return Write(values);
    }

    /// <summary>A font whose every glyph is a mark, a letter of which is doubled some times over, then has pairs looked for by a lookup that ignores marks, all or those out of a set: each walks to the end of the text.</summary>
    internal static byte[] Walking(byte[] font, int glyph, int doublings, int subtables, int calls = 1, bool isOfSet = false)
    {
        int[] calling = [7, 0, 1, 8, 1, 8, 1, 14, 1, 1, glyph, 1, 4, 1, calls, .. Enumerable.Repeat((int[])[0, 1], calls).SelectMany(static call => call)];
        int[] placing =
        [
            1, 0, 10, 30, 44,
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, 0x6B65, 0x726E, 8, 0, 1, 0,
            2, 6, 6 + (2 * calling.Length), .. calling,
            2, isOfSet ? 0x10 : 8, subtables, .. Enumerable.Repeat((isOfSet ? 8 : 6) + (2 * subtables), subtables), .. isOfSet ? (int[])[0] : [], 1, 12, 4, 0, 1, 18, 1, 1, glyph, 1, glyph + 1, 0,
        ];
        var made = With(With(font, "GDEF", isOfSet ? MarkSets(1, 300, 0) : Write(1, 0, 12, 0, 0, 0, 2, 1, 0, 65535, 3)), "GPOS", Write(placing));

        return doublings == 0 ? With(made, "GSUB", new byte[10]) : With(made, "GSUB", Swelling(glyph, doublings, 1, isJoined: false));
    }

    /// <summary>A font with a lookup of one kind, always on, whose subtables all start from one glyph and look for another. Nothing places nor substitutes but that.</summary>
    internal static byte[] Looking(byte[] font, string kind, int glyph, int other, int subtables, int flag = 0)
    {
        int[] offsets = [.. Enumerable.Repeat(6 + (2 * subtables), subtables)];
        var (isPlacing, type, subtable) = kind switch
        {
            "ligature" => (false, 4, [1, 8, 1, 14, 1, 1, glyph, 1, 4, other, 2, other]),
            "context" => (false, 5, [1, 8, 1, 14, 1, 1, glyph, 1, 4, 2, 0, other]),
            "chain" => (false, 6, [3, 0, 1, 16, 1, 22, 0, 0, 1, 1, glyph, 1, 1, other]),
            "chain from the end" => (false, 8, [1, 12, 0, 1, 18, 0, 1, 1, glyph, 1, 1, other]),
            "pair" => (true, 2, [1, 12, 4, 0, 1, 18, 1, 1, glyph, 1, other, 0]),
            "cursive" => (true, 3, [1, 10, 1, 16, 16, 1, 1, glyph, 1, 0, 0]),
            _ => (true, 6, (int[])[1, 12, 18, 1, 24, 30, 1, 1, glyph, 1, 1, other, 1, 0, 6, 1, 0, 0, 1, 2, 1, 0, 0]),
        };
        int[] values =
        [
            1, 0, 10, 30, 44,
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, .. isPlacing ? (int[])[0x6B65, 0x726E] : [0x6363, 0x6D70], 8, 0, 1, 0,
            1, 4, type, flag, subtables, .. offsets, .. subtable,
        ];

        return With(With(font, isPlacing ? "GPOS" : "GSUB", Write(values)), isPlacing ? "GSUB" : "GPOS", new byte[10]);
    }

    /// <summary>A <c>GSUB</c> of lookups that have nothing in them, which are all the same bytes, each used by some features.</summary>
    internal static byte[] Empty(int lookups, int features)
    {
        int[] tags = [0x6363, 0x6D70, 0x6C69, 0x6761]; // ccmp, liga
        var list = 2 + (6 * features);
        int[] uses =
        [
            features, .. Enumerable.Range(0, features).SelectMany(feature => (int[])[tags[2 * feature], tags[(2 * feature) + 1], list]),
            0, lookups, .. Enumerable.Range(0, lookups),
        ];
        int[] values =
        [
            1, 0, 10, 28 + (2 * features), 28 + (2 * features) + (2 * uses.Length),
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, features, .. Enumerable.Range(0, features),
            .. uses,
            lookups, .. Enumerable.Repeat(2 + (2 * lookups), lookups), 1, 0, 0,
        ];

        return Write(values);
    }

    /// <summary>A font that lacks a letter of Greek with three marks, and has the letter and each mark, drawn as another: HarfBuzz writes it as four.</summary>
    internal static byte[] Decomposing(byte[] font, int glyph) =>
        With(font, "cmap", Write([0, 1, 3, 10, 0, 12, 12, 0, 0, 64, 0, 0, 0, 4, .. ((int[])[0x300, 0x313, 0x345, 0x3B1]).SelectMany(character => (int[])[0, character, 0, character, 0, glyph])]));

    /// <summary>A font of two consonants, in Devanagari, whose first becomes several, after which a lookup is tried on each to find which are written below or after another, by four features.</summary>
    internal static byte[] Reordering(byte[] font, int glyph, int other, int times, int subtables)
    {
        int[] map = [0, 1, 3, 10, 0, 12, 12, 0, 0, 40, 0, 0, 0, 2, 0, 0x915, 0, 0x915, 0, glyph, 0, 0x94D, 0, 0x94D, 0, other];
        int[] swelling = [2, 0, 1, 8, 1, 8, 1, 14, 1, 1, glyph, times, .. Enumerable.Repeat(glyph, times)];
        int[] joining = [4, 0, subtables, .. Enumerable.Repeat(6 + (2 * subtables), subtables), 1, 10, 2, 18, 18, 1, 2, glyph, other, 1, 4, glyph, 2, 5];
        int[] values =
        [
            1, 0, 10, 38, 38 + 32 + 12,
            1, 0x6465, 0x7632, 8, 4, 0, 0, 0xFFFF, 5, 0, 1, 2, 3, 4,
            5, 0x626C, 0x7766, 38, 0x6363, 0x6D70, 32, 0x7072, 0x6566, 38, 0x7073, 0x7466, 38, 0x7661, 0x7475, 38, // blwf, ccmp, pref, pstf, vatu
            0, 1, 0, 0, 1, 1,
            2, 6, 6 + (2 * swelling.Length), .. swelling, .. joining,
        ];

        return With(With(With(font, "cmap", Write(map)), "GPOS", new byte[10]), "GSUB", Write(values));
    }

    /// <summary>A <c>GPOS</c> that looks for each pair in the same subtable of classes, over and over, of which it says nothing.</summary>
    internal static byte[] Pairs(int subtables)
    {
        int[] ranges = [2, 8, .. Enumerable.Range(0, 8).SelectMany(static range => (int[])[100 * range, (100 * range) + 99, 1])];
        int[] classes = [2, 24, 0, 0, 24 + (2 * ranges.Length), 24 + (4 * ranges.Length), 1, 9, 0, 0, 0, 0, .. ranges, .. ranges, .. ranges];
        int[] values =
        [
            1, 0, 10, 30, 44,
            1, 0x4446, 0x4C54, 8, 4, 0, 0, 0xFFFF, 1, 0,
            1, 0x6B65, 0x726E, 8, 0, 1, 0,
            1, 4, 2, 0, subtables, .. Enumerable.Repeat(6 + (2 * subtables), subtables), .. classes,
        ];

        // HarfBuzz reads again and again no more than a table's length lets it.
        return [.. Write(values), .. new byte[40_000]];
    }

    /// <summary>A <c>GDEF</c> whose every glyph is a mark, and of sets of marks which are all the same, of ranges of one glyph, every other.</summary>
    internal static byte[] MarkSets(int sets, int ranges, int padding) =>
    [
        .. Write([1, 2, 14, 0, 0, 0, 24, 2, 1, 0, 65535, 3, 1, sets, .. Enumerable.Repeat((int[])[0, 4 + (4 * sets)], sets).SelectMany(static set => set), 2, ranges, .. Enumerable.Range(0, ranges).SelectMany(static range => (int[])[(2 * range) + 1, (2 * range) + 1, range])]),
        .. new byte[padding],
    ];

    /// <summary>A <c>GSUB</c> of Javanese, that puts glyphs in the place of one that shows nothing, and then, by another feature, has the next that is not one of them looked for from each.</summary>
    internal static byte[] Swarming(int nothing, int times, int glyph, int other, int subtables)
    {
        int[] adding = [2, 0, 1, 8, 1, 8, 1, 14, 1, 1, nothing, times, .. Enumerable.Repeat(glyph, times)];
        int[] looking = [6, 0, subtables, .. Enumerable.Repeat(6 + (2 * subtables), subtables), 3, 0, 1, 16, 1, 22, 0, 0, 1, 1, glyph, 1, 1, other];

        int[] values =
        [
            1, 0, 10, 32, 58,
            1, 0x6A61, 0x7661, 8, 4, 0, 0, 0xFFFF, 2, 0, 1, // java
            2, 0x6363, 0x6D70, 14, 0x7073, 0x7473, 20, 0, 1, 0, 0, 1, 1, // ccmp, psts
            2, 6, 6 + (2 * adding.Length), .. adding, .. looking,
        ];

        return Write(values);
    }

    /// <summary>Writes numbers of sixteen bits.</summary>
    internal static byte[] Write(params int[] values)
    {
        var table = new byte[2 * values.Length];

        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2 * i), (ushort)values[i]);
        }

        return table;
    }

    private static int RecordOf(byte[] font, string tag)
    {
        for (var at = 12; ; at += 16)
        {
            if (font.AsSpan(at, 4).SequenceEqual(System.Text.Encoding.ASCII.GetBytes(tag)))
            {
                return at;
            }
        }
    }
}
