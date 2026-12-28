using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Writes the fonts of a WOFF 2.0 file from its decompressed data: each table once, whichever fonts share it.</summary>
/// <param name="data">The decompressed data.</param>
/// <param name="tables">The tables it holds.</param>
/// <param name="font">What the fonts are written to.</param>
internal sealed class Woff2Builder(ReadOnlyMemory<byte> data, Woff2Table[] tables, SfntBuilder font)
{
    /// <summary>The version of a collection that gives a signature, whose three numbers follow its offsets.</summary>
    private const uint SignedCollection = 0x00020000;

    /// <summary>Where <c>hhea</c> has its <c>numberOfHMetrics</c>.</summary>
    private const int MetricCountOffset = 34;

    /// <summary>Where <c>head</c> has its <c>indexToLocFormat</c>.</summary>
    private const int LocationFormatOffset = 50;

    /// <summary>Where <c>maxp</c> has its <c>numGlyphs</c>.</summary>
    private const int GlyphCountOffset = 4;

    /// <summary>The length of what a glyph starts with: how many contours it has, and its box.</summary>
    private const int GlyphHeaderLength = 10;

    /// <summary>What was written of each table, or null.</summary>
    private readonly SfntTable?[] _written = new SfntTable?[tables.Length];

    /// <summary>Writes the fonts.</summary>
    /// <param name="fonts">The fonts, one for a file that is no collection.</param>
    /// <param name="collection">The version of the collection, or null for a file that is none.</param>
    public SfntData Build(Woff2Font[] fonts, uint? collection)
    {
        var offsets = 0;

        if (collection is { } version)
        {
            font.AppendUInt32(SfntTags.Collection);
            font.AppendUInt32(version);
            font.AppendUInt32((uint)fonts.Length);
            offsets = font.Length;
            font.Append(((long)fonts.Length * sizeof(uint)) + (version == SignedCollection ? 3 * sizeof(uint) : 0)).Clear();
        }

        var directories = new int[fonts.Length];

        for (var i = 0; i < fonts.Length; i++)
        {
            var (flavor, own) = fonts[i];
            Array.Sort(own, (left, right) => tables[left].Tag.CompareTo(tables[right].Tag));

            if (collection is not null)
            {
                BinaryPrimitives.WriteUInt32BigEndian(font.Written(offsets + (i * sizeof(uint)), sizeof(uint)), (uint)font.Length);
            }

            directories[i] = font.AppendHeader(flavor, own.Length);
        }

        for (var i = 0; i < fonts.Length; i++)
        {
            WriteTables(fonts[i].Tables, directories[i]);
        }

        // It is a checksum of the whole file, which a collection's fonts are not held to.
        if (collection is null && IndexOf(fonts[0].Tables, SfntTags.Head) is >= 0 and var head)
        {
            font.WriteAdjustment(_written[head]!.Value.Offset, _written[head]!.Value.Length);
        }

        return font.Build();
    }

    /// <summary>Writes the tables of a font that no font before it shares, then its directory.</summary>
    private void WriteTables(int[] own, int directory)
    {
        for (var i = 0; i < own.Length; i++)
        {
            var index = own[i];
            var table = tables[index];

            if (i > 0 && tables[own[i - 1]].Tag == table.Tag)
            {
                throw WebFontException.Malformed("has two tables of one name");
            }

            if (_written[index] is not null)
            {
                continue;
            }

            switch (table)
            {
                case { Transformed: false }:
                    var start = font.Length;
                    SourceOf(table).CopyTo(font.Append(table.Stored));
                    End(index, start);
                    break;

                case { Tag: SfntTags.Hmtx }:
                    WriteMetrics(own, index);
                    break;

                // In the order of their tags, a font's glyf comes first and gives its loca with it.
                case { Tag: SfntTags.Glyf } when IndexOf(own, SfntTags.Loca) is >= 0 and var locations && tables[locations].Transformed && _written[locations] is null:
                    WriteGlyphs(index, locations);
                    break;

                default:
                    throw WebFontException.Malformed("has one of the glyf and loca tables under a transform that is of both");
            }
        }

        for (var i = 0; i < own.Length; i++)
        {
            font.WriteEntry(directory, i, _written[own[i]]!.Value);
        }
    }

    private void WriteGlyphs(int glyphs, int locations)
    {
        var start = font.Length;
        using var decoder = new Woff2GlyphDecoder(data.Slice(tables[glyphs].Offset, tables[glyphs].Stored), font);
        decoder.WriteGlyphs();
        End(glyphs, start);
        start = font.Length;
        decoder.WriteLocations();
        End(locations, start);
    }

    /// <summary>
    /// Writes an <c>hmtx</c> table whose side bearings are left out where they are what the glyph's box starts at (WOFF 2.0,
    /// section 5.4).
    /// </summary>
    private void WriteMetrics(int[] own, int metrics)
    {
        const int WithoutProportional = 1;
        const int WithoutMonospaced = 2;
        var reader = new FontDataReader(SourceOf(tables[metrics]));
        var glyphCount = ReadUInt16(own, SfntTags.Maxp, GlyphCountOffset);
        var metricCount = ReadUInt16(own, SfntTags.Hhea, MetricCountOffset);
        var flags = reader.ReadByte();

        if (flags is 0 or > (WithoutProportional | WithoutMonospaced) || metricCount == 0 || metricCount > glyphCount)
        {
            throw WebFontException.Malformed("has an hmtx table under a transform that does not follow its format");
        }

        var advances = reader.Read(sizeof(ushort) * (long)metricCount);
        var proportional = (flags & WithoutProportional) == 0 ? reader.Read(sizeof(ushort) * (long)metricCount) : default;
        var monospaced = (flags & WithoutMonospaced) == 0 ? reader.Read(sizeof(ushort) * (long)(glyphCount - metricCount)) : default;
        var glyphs = IndexOf(own, SfntTags.Glyf);
        var locations = IndexOf(own, SfntTags.Loca);
        var isLong = ReadUInt16(own, SfntTags.Head, LocationFormatOffset) != 0;

        if (glyphs < 0 || locations < 0)
        {
            throw Missing();
        }

        var start = font.Length;
        var written = font.Append((2L * sizeof(ushort) * metricCount) + (sizeof(ushort) * (long)(glyphCount - metricCount)));

        // Read once the room is made, which may move what is written.
        var outlines = BytesOf(glyphs);
        var places = BytesOf(locations);
        var at = 0;

        for (var glyph = 0; glyph < glyphCount; glyph++)
        {
            var isProportional = glyph < metricCount;

            if (isProportional)
            {
                advances.Slice(sizeof(ushort) * glyph, sizeof(ushort)).CopyTo(written[at..]);
                at += sizeof(ushort);
            }

            var given = isProportional ? proportional : monospaced;
            var bearing = (flags & (isProportional ? WithoutProportional : WithoutMonospaced)) == 0
                ? BinaryPrimitives.ReadUInt16BigEndian(given[(sizeof(ushort) * (isProportional ? glyph : glyph - metricCount))..])
                : LeftOf(outlines, places, isLong, glyph);
            BinaryPrimitives.WriteUInt16BigEndian(written[at..], bearing);
            at += sizeof(ushort);
        }

        End(metrics, start);
    }

    /// <summary>Gives the least x of the box of <paramref name="glyph"/>, 0 for an empty one, as the 16 bits the font has.</summary>
    private static ushort LeftOf(ReadOnlySpan<byte> outlines, ReadOnlySpan<byte> locations, bool isLong, int glyph)
    {
        var size = isLong ? sizeof(uint) : sizeof(ushort);

        if ((glyph + 2) * size > locations.Length)
        {
            throw WebFontException.Malformed("has a loca table shorter than its glyphs ask for");
        }

        var place = locations.Slice(glyph * size, 2 * size);
        var start = isLong ? BinaryPrimitives.ReadUInt32BigEndian(place) : 2L * BinaryPrimitives.ReadUInt16BigEndian(place);
        var end = isLong ? BinaryPrimitives.ReadUInt32BigEndian(place[size..]) : 2L * BinaryPrimitives.ReadUInt16BigEndian(place[size..]);

        if (start >= end)
        {
            return 0;
        }

        return start + GlyphHeaderLength <= outlines.Length
            ? BinaryPrimitives.ReadUInt16BigEndian(outlines[((int)start + sizeof(ushort))..])
            : throw WebFontException.Malformed("has a glyph that lies outside its glyf table");
    }

    /// <summary>Ends table <paramref name="index"/>, written from <paramref name="start"/> on: its last word filled, its checksum computed.</summary>
    private void End(int index, int start)
    {
        var length = font.Length - start;
        var tag = tables[index].Tag;

        if (tag == SfntTags.Head)
        {
            font.ClearAdjustment(start, length);
        }

        font.Pad(start);
        _written[index] = new SfntTable(tag, font.Checksum(start, length), start, length);
    }

    /// <summary>Gives the index of the table of <paramref name="own"/> of <paramref name="tag"/>, or -1.</summary>
    private int IndexOf(int[] own, uint tag)
    {
        foreach (var index in own)
        {
            if (tables[index].Tag == tag)
            {
                return index;
            }
        }

        return -1;
    }

    private ReadOnlySpan<byte> SourceOf(in Woff2Table table) => data.Span.Slice(table.Offset, table.Stored);

    /// <summary>Gives a table as the font has it: its data, or, of one under a transform, what was made of it.</summary>
    private ReadOnlySpan<byte> BytesOf(int index) =>
        !tables[index].Transformed ? SourceOf(tables[index])
        : _written[index] is { } table ? font.Written(table.Offset, table.Length)
        : throw Missing();

    private ushort ReadUInt16(int[] own, uint tag, int offset) =>
        IndexOf(own, tag) is >= 0 and var index && tables[index].Stored >= offset + sizeof(ushort)
            ? BinaryPrimitives.ReadUInt16BigEndian(SourceOf(tables[index])[offset..])
            : throw Missing();

    private static WebFontException Missing() => WebFontException.Malformed("lacks a table that its hmtx table is made from");
}
