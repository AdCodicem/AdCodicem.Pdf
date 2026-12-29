using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Writes the glyphs a document draws of a font of TrueType outlines as an sfnt of its own.</summary>
/// <remarks>
/// <para>
/// A glyph's data is the source's, byte for byte, but for the numbers of the glyphs a composite one is made of. <c>cvt</c>, <c>fpgm</c> and
/// <c>prep</c>, which its instructions refer to, are the source's. The tables that shape text or cache what a size renders are left out.
/// </para>
/// <para>
/// PDF needs no <c>cmap</c>, <c>name</c>, <c>OS/2</c> nor <c>post</c> of a font whose codes are its glyphs' numbers. They are there for the
/// OpenType Sanitizer, which browsers pass a font through, and which refuses one without them.
/// </para>
/// </remarks>
internal static class TrueTypeSubsetWriter
{
    private const int HeadLength = 54;
    private const int HheaLength = 36;
    private const int MaxpLength = 32;
    private const int PostLength = 32;

    /// <summary>
    /// The longest data written again for a second text its glyph stands for, in bytes. Past it, or past <see cref="MaxRepeated"/> bytes
    /// written again in all, the second glyph is made of the first: a font whose one glyph of many megabytes stands for every character
    /// would be written once for each.
    /// </summary>
    private const int MaxRepeatedLength = 4096;

    private const int MaxRepeated = 1 << 20;

    /// <summary>What <c>loca</c> can place on 16 bits, which give half of an offset.</summary>
    private const int MaxShortOffset = 2 * ushort.MaxValue;

    /// <summary>One subtable for Windows and Unicode, of format 4, that maps no character: nothing looks one up in it.</summary>
    private static ReadOnlySpan<byte> EmptyCharacterMap =>
    [
        0, 0, 0, 1, 0, 3, 0, 1, 0, 0, 0, 12,
        0, 4, 0, 24, 0, 0, 0, 2, 0, 2, 0, 0, 0, 0, 0xFF, 0xFF, 0, 0, 0xFF, 0xFF, 0, 1, 0, 0,
    ];

    /// <summary>Writes the font.</summary>
    /// <param name="program">The source, which has a <c>glyf</c> table.</param>
    /// <param name="sources">The glyph of the source each glyph is.</param>
    /// <param name="numbers">The first number of each glyph of the source that has one.</param>
    /// <param name="components">What the glyphs are made of.</param>
    /// <param name="blanks">How many glyphs that draw nothing follow them, as wide as the first.</param>
    public static byte[] Write(PdfFontProgram program, List<int> sources, int[] numbers, GlyfComponents components, int blanks)
    {
        var glyphs = new ArrayBufferWriter<byte>();
        var offsets = new int[sources.Count + blanks + 1];
        var isNested = false;
        var outlines = components.Table;
        var unread = outlines.MostData;
        var repeated = 0;

        for (var number = 0; number < sources.Count; number++)
        {
            var source = sources[number];
            var length = outlines.LengthOf(source);
            var isRepeated = numbers[source] != number;

            if (length > 0 && !components.IsCut(source))
            {
                if (isRepeated && (length > MaxRepeatedLength || (repeated += length) > MaxRepeated))
                {
                    WriteReference(glyphs, outlines.HeaderOf(source).Span, numbers[source]);
                    isNested = true;
                }
                else if (unread >= 0)
                {
                    var start = glyphs.WrittenCount;
                    WriteGlyph(glyphs, outlines, source, numbers);
                    unread -= isRepeated ? 0 : glyphs.WrittenCount - start;
                }
                else
                {
                    outlines.ReportMalformed(source, GlyfTable.SharedData);
                }
            }

            // The offsets are halved where they are short, so that each glyph starts on an even byte.
            if ((glyphs.WrittenCount & 1) != 0)
            {
                glyphs.Write([(byte)0]);
            }

            offsets[number + 1] = glyphs.WrittenCount;
        }

        offsets.AsSpan(sources.Count + 1).Fill(glyphs.WrittenCount);

        // A font of blanks alone has a table all the same, which holds nothing: the sanitizer refuses one of no byte.
        if (glyphs.WrittenCount == 0)
        {
            glyphs.Write((ReadOnlySpan<byte>)[0, 0]);
        }

        var hasLongOffsets = glyphs.WrittenCount > MaxShortOffset;
        var metrics = Metrics(program, [.. sources, .. Enumerable.Repeat(0, blanks)], out var metricCount);
        List<(uint, ReadOnlyMemory<byte>)> tables =
        [
            (FontTag.Os2, Style(program)),
            (FontTag.Cmap, EmptyCharacterMap.ToArray()),
            (FontTag.Glyf, glyphs.WrittenMemory),
            (FontTag.Head, Head(program, hasLongOffsets)),
            (FontTag.Hhea, Line(program, metricCount)),
            (FontTag.Hmtx, metrics),
            (FontTag.Loca, Locations(offsets, hasLongOffsets)),
            (FontTag.Maxp, Counts(program, sources.Count + blanks, isNested)),
            (FontTag.Name, FontNames.Reduce(program.CopyOf(FontTag.Name).Span)),
            (FontTag.Post, PostScript(program)),
        ];

        foreach (var tag in (ReadOnlySpan<uint>)[FontTag.Cvt, FontTag.Fpgm, FontTag.Prep])
        {
            if (program.CopyOf(tag) is { IsEmpty: false } table)
            {
                tables.Add((tag, table));
            }
        }

        return SfntWriter.Write(tables);
    }

    private static void WriteGlyph(ArrayBufferWriter<byte> output, GlyfTable table, int source, int[] numbers)
    {
        if (table.HeaderOf(source).Span.Int16At(0) >= 0)
        {
            output.Write(table.DataOf(source).Span);
            return;
        }

        var data = table.CompositeOf(source).Span;
        var glyph = output.GetSpan(data.Length);
        data[..GlyfComponentReader.HeaderLength].CopyTo(glyph);
        var reader = new GlyfComponentReader(data);
        var (at, last, flags, from) = (GlyfComponentReader.HeaderLength, 0, 0, GlyfComponentReader.HeaderLength);

        // The parts the font lacks, or that its end cuts, are left out: every flag but those that say what follows is the source's.
        while (reader.Next(out var part))
        {
            if (part.Glyph < numbers.Length)
            {
                (last, flags) = (at, data.UInt16At(from) & ~(GlyfComponentReader.MoreComponents | GlyfComponentReader.Instructions));
                data[from..reader.Position].CopyTo(glyph[at..]);
                BinaryPrimitives.WriteUInt16BigEndian(glyph[at..], (ushort)(flags | GlyfComponentReader.MoreComponents));
                BinaryPrimitives.WriteUInt16BigEndian(glyph[(at + 2)..], (ushort)numbers[part.Glyph]);
                at += reader.Position - from;
            }

            from = reader.Position;
        }

        // Made of nothing the font has, it is empty.
        if (last == 0)
        {
            return;
        }

        if (reader.HasInstructions && !reader.IsTruncated && reader.End <= data.Length)
        {
            data[from..reader.End].CopyTo(glyph[at..]);
            flags |= GlyfComponentReader.Instructions;
            at += reader.End - from;
        }

        BinaryPrimitives.WriteUInt16BigEndian(glyph[last..], (ushort)flags);
        output.Advance(at);
    }

    /// <summary>Writes a glyph made of another alone, where it is, with its box and its advance.</summary>
    private static void WriteReference(ArrayBufferWriter<byte> output, ReadOnlySpan<byte> header, int number)
    {
        const int OffsetsAndMetrics = 0x0202;
        var glyph = output.GetSpan(16)[..16];
        header.CopyTo(glyph);
        BinaryPrimitives.WriteInt16BigEndian(glyph, -1);
        BinaryPrimitives.WriteUInt16BigEndian(glyph[10..], OffsetsAndMetrics);
        BinaryPrimitives.WriteUInt16BigEndian(glyph[12..], (ushort)number);
        glyph[14..].Clear();
        output.Advance(16);
    }

    private static byte[] Locations(int[] offsets, bool hasLongOffsets)
    {
        var table = new byte[offsets.Length * (hasLongOffsets ? 4 : 2)];

        for (var i = 0; i < offsets.Length; i++)
        {
            if (hasLongOffsets)
            {
                BinaryPrimitives.WriteInt32BigEndian(table.AsSpan(4 * i), offsets[i]);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(2 * i), (ushort)(offsets[i] / 2));
            }
        }

        return table;
    }

    /// <summary>Writes <c>hmtx</c>: the last glyphs, where they share an advance, have it once.</summary>
    private static byte[] Metrics(PdfFontProgram program, List<int> sources, out int count)
    {
        count = sources.Count;
        var last = program.AdvanceOf(sources[^1]);

        while (count > 1 && program.AdvanceOf(sources[count - 2]) == last)
        {
            count--;
        }

        var table = new byte[(4 * count) + (2 * (sources.Count - count))];
        var at = 0;

        for (var number = 0; number < sources.Count; number++)
        {
            if (number < count)
            {
                BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(at), (ushort)program.AdvanceOf(sources[number]));
                at += 2;
            }

            BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(at), (short)program.BearingOf(sources[number]));
            at += 2;
        }

        return table;
    }

    /// <summary>Gives a table of the source on <paramref name="length"/> bytes: what it lacks is 0.</summary>
    private static byte[] Take(PdfFontProgram program, uint tag, int length)
    {
        var table = new byte[length];
        program.CopyOf(tag, length).Span.CopyTo(table);
        return table;
    }

    private static byte[] Head(PdfFontProgram program, bool hasLongOffsets)
    {
        var table = Take(program, FontTag.Head, HeadLength);
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(table.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(18), (ushort)program.UnitsPerEm);
        BinaryPrimitives.WriteInt16BigEndian(table.AsSpan(50), (short)(hasLongOffsets ? 1 : 0));
        table.AsSpan(52).Clear();
        return table;
    }

    private static byte[] Line(PdfFontProgram program, int metricCount)
    {
        var table = Take(program, FontTag.Hhea, HheaLength);
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
        table.AsSpan(32, 2).Clear();
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(34), (ushort)metricCount);
        return table;
    }

    /// <summary>Writes <c>maxp</c>: the most a glyph of the source has of anything is no less than one of the subset has.</summary>
    private static byte[] Counts(PdfFontProgram program, int count, bool isNested)
    {
        const int Points = 6;
        const int Contours = 8;
        const int MadePoints = 10;
        const int MadeContours = 12;
        const int Zones = 14;
        const int ComponentElements = 28;
        const int ComponentDepth = 30;
        var table = Take(program, FontTag.Maxp, MaxpLength);
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(4), (ushort)count);

        if (((ReadOnlySpan<byte>)table).UInt16At(Zones) is not (1 or 2))
        {
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(Zones), 2);
        }

        if (isNested)
        {
            Raise(MadePoints, ((ReadOnlySpan<byte>)table).UInt16At(Points));
            Raise(MadeContours, ((ReadOnlySpan<byte>)table).UInt16At(Contours));
            Raise(ComponentElements, 1);
            BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(ComponentDepth), (ushort)Math.Min(ushort.MaxValue, 1 + ((ReadOnlySpan<byte>)table).UInt16At(ComponentDepth)));
        }

        return table;

        void Raise(int at, int least) => BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(at), (ushort)Math.Max(least, ((ReadOnlySpan<byte>)table).UInt16At(at)));
    }

    /// <summary>Writes <c>post</c> without the glyphs' names: version 3.</summary>
    private static byte[] PostScript(PdfFontProgram program)
    {
        var table = Take(program, FontTag.Post, PostLength);
        BinaryPrimitives.WriteUInt32BigEndian(table, 0x00030000);
        return table;
    }

    /// <summary>Gives the source's <c>OS/2</c> where it is as long as its version is, and otherwise one of a regular face that says no more.</summary>
    private static ReadOnlyMemory<byte> Style(PdfFontProgram program)
    {
        const int Regular = 96;
        var table = program.CopyOf(FontTag.Os2, 100);
        var length = table.Span.UInt16At(0) switch { 0 => 78, 1 => 86, 2 or 3 or 4 => Regular, 5 => 100, _ => int.MaxValue };

        if (table.Length >= length)
        {
            return table[..length];
        }

        var style = new byte[Regular];
        BinaryPrimitives.WriteUInt16BigEndian(style, 3);
        BinaryPrimitives.WriteUInt16BigEndian(style.AsSpan(4), 400);
        BinaryPrimitives.WriteUInt16BigEndian(style.AsSpan(6), 5);
        Encoding.ASCII.GetBytes("    ").CopyTo(style, 58);
        BinaryPrimitives.WriteUInt16BigEndian(style.AsSpan(62), 0x0040);
        return style;
    }
}
