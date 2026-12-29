using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What a font's <c>loca</c> and <c>glyf</c> tables say of its glyphs, sound and hostile.</summary>
public class GlyfTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_glyph_is_where_loca_places_it(bool hasLongOffsets)
    {
        var (program, diagnostics) = Open(Font(hasLongOffsets, Simple(1, 2, 3, 4), [], Simple(-5, -6, 7, 8), Words(0, 0, 0, 0, 0)).ToArray());

        Enumerable.Range(-1, 6).Select(program.BoxOf).Should().Equal(null, new PdfRectangle(1, 2, 3, 4), null, new PdfRectangle(-5, -6, 7, 8), null, null);
        program.Glyphs!.DataOf(2).ToArray().Should().Equal(Simple(-5, -6, 7, 8));
        (program.Glyphs.DataOf(-1).Length, program.Glyphs.DataOf(4).Length).Should().Be((0, 0));
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Glyphs_loca_misplaces_are_read_as_far_as_they_have_a_start_and_told_once()
    {
        var font = Font(true, Simple(1, 2, 3, 4), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8), Simple(1, 2, 3, 4));

        // Glyph 1 ends before it starts, and glyph 3 past the table: FreeType reads both to the table's end.
        var (program, diagnostics) = Open(font.With("loca", Longs(0, 12, 0, 12, 1000)).ToArray());

        Enumerable.Range(0, 4).Select(glyph => program.Glyphs!.DataOf(glyph).Length).Should().Equal(12, 36, 12, 36);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramGlyphMalformed && entry.Message.Contains("places 2 glyphs backward or past the end of its glyf table, glyph 1 the first"));
    }

    [Theory]
    [InlineData(36, 0, 12, 1)] // Oracle Outside In writes 0 as the last offset.
    [InlineData(48, 0, 0, 1)]
    [InlineData(1000, 0, 0, 2)]
    [InlineData(1000, 1200, 0, 2)]
    [InlineData(36, 48, 12, 0)]
    public void The_last_glyph_is_read_to_the_end_of_glyf_where_loca_misplaces_its_own(int start, int end, int length, int misplaced)
    {
        var font = Font(true, Simple(1, 2, 3, 4), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8), Simple(1, 2, 3, 4));

        var (program, diagnostics) = Open(font.With("loca", Longs(0, 12, 24, start, end)).ToArray());

        program.Glyphs!.DataOf(3).Length.Should().Be(length);
        (program.BoxOf(2) is null).Should().Be(start > 48, "a glyph that is not the last is empty where it ends past the table");
        diagnostics.Where(entry => entry.Message.Contains($"places {misplaced} glyphs")).Should().HaveCount(misplaced > 0 ? 1 : 0);
        diagnostics.Count.Should().Be(misplaced > 0 ? 1 : 0);
    }

    [Fact]
    public void A_glyph_without_an_end_is_read_no_further_than_a_glyph_is_long()
    {
        var font = Font(true, Simple(1, 2, 3, 4), new byte[200_000]);

        var (program, _) = Open(font.With("loca", Longs(0, 12, 0)).ToArray());

        program.Glyphs!.DataOf(1).Length.Should().Be(65_536);
    }

    [Theory]
    [InlineData(3, "places 2;", 2)]
    [InlineData(4, "places 3;", 3)]
    [InlineData(1, "places 0;", 0)]
    public void Glyphs_a_short_loca_does_not_place_are_empty_and_told(int offsets, string expected, int placed)
    {
        var font = Font(true, Simple(1, 2, 3, 4), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8), Simple(1, 2, 3, 4));
        var (program, diagnostics) = Open(font.With("loca", font["loca"][..(4 * offsets)]).ToArray());

        Enumerable.Range(0, 4).Count(glyph => program.BoxOf(glyph) is not null).Should().Be(placed);
        diagnostics.Select(entry => entry.Code).Should().OnlyContain(code => code == PdfDiagnosticCode.FontProgramTableTruncated);
        diagnostics.Should().ContainSingle(entry => entry.Message.Contains(expected));
    }

    [Fact]
    public void A_font_without_loca_says_so_and_has_no_outline()
    {
        var (program, diagnostics) = Open(Font(true, Simple(1, 2, 3, 4)).Without("loca").ToArray());

        program.BoxOf(0).Should().BeNull();
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableMissing);
    }

    [Fact]
    public void What_the_guard_cuts_off_glyf_is_not_told_as_the_font_s_damage()
    {
        var font = Font(true, Simple(1, 2, 3, 4), Simple(5, 6, 7, 8));

        // The table is written again as the font's last, and the directory made to lead there.
        byte[] bytes = [.. font.ToArray(), .. font["glyf"]];
        Longs(bytes.Length - font["glyf"].Length).CopyTo(bytes, bytes.AsSpan().IndexOf("glyf"u8) + 8);

        var (program, diagnostics) = OpenWithin(bytes.Length - 6, bytes);

        (program.BoxOf(0) is null, program.BoxOf(1) is null).Should().Be((false, true));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
    }

    [Theory]
    [InlineData("made of a glyph the font lacks")]
    [InlineData("ends before its parts do")]
    [InlineData("ends within its header")]
    public void A_glyph_of_a_font_the_guard_cuts_is_not_told_as_malformed(string problem)
    {
        var glyph = problem switch
        {
            "made of a glyph the font lacks" => Made(0, 9),
            "ends before its parts do" => Made(0, 0)[..^4],
            _ => Words(-1, 2),
        };

        // A table past the outlines stands for what the guard leaves unread.
        var font = Font(true, Simple(1, 2, 3, 4), glyph).With("zzzz", new byte[100]).ToArray();
        var (whole, said) = Open(font);
        new GlyfComponents(whole.Glyphs!).Add(1);
        said.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramGlyphMalformed);

        var (program, diagnostics) = OpenWithin(font.Length - 1, font);
        new GlyfComponents(program.Glyphs!).Add(1);

        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
    }

    [Fact]
    public void A_glyph_cut_within_its_header_is_empty_and_told_once()
    {
        var (program, diagnostics) = Open(Font(true, Words(1, 2), Words(1, 2, 3, 4), Simple(1, 2, 3, 4)).ToArray());

        (program.BoxOf(0), program.BoxOf(1), program.BoxOf(2)).Should().Be((null, null, new PdfRectangle(1, 2, 3, 4)));
        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("Glyph 0 of the font ends within its header");
    }

    [Theory]
    [InlineData(0x0000, 2)]
    [InlineData(0x0001, 4)]
    [InlineData(0x0008, 4)]
    [InlineData(0x0040, 6)]
    [InlineData(0x0080, 10)]
    [InlineData(0x0089, 6)]
    public void A_component_is_as_long_as_its_flags_say(int flags, int rest)
    {
        byte[] glyph = [.. Words(-1, 0, 0, 1, 1, flags | 0x20, 7), .. new byte[rest], .. Words(0, 8, 0)];

        var reader = new GlyfComponentReader(glyph);
        reader.Next(out var first).Should().BeTrue();
        reader.Next(out var second).Should().BeTrue();
        reader.Next(out _).Should().BeFalse();

        (first, second, reader.IsTruncated).Should().Be((new GlyfComponent(7, 12), new GlyfComponent(8, 16 + rest), false));
    }

    [Fact]
    public void A_glyph_of_contours_is_made_of_no_other()
    {
        var reader = new GlyfComponentReader(Simple(1, 2, 3, 4));

        (reader.Next(out _), reader.IsTruncated).Should().Be((false, false));
    }

    [Fact]
    public void A_subset_holds_what_its_glyphs_are_made_of_once_each_after_them()
    {
        // 1 is made of 2 and 3, 3 of 4 and 2, and 5 of 3.
        var (program, diagnostics) = Open(Font(true, Simple(0, 0, 1, 1), Made(2, 3), Simple(0, 0, 1, 1), Made(4, 2), Simple(0, 0, 1, 1), Made(3)).ToArray());

        Subset(program, 1, 5).Should().Equal(1, 5, 2, 3, 4);
        Subset(program, 4, 5, 2).Should().Equal(4, 5, 2, 3);
        Subset(program, 0).Should().Equal(0);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_glyph_that_is_a_part_of_itself_is_told_once_and_not_followed()
    {
        var (program, diagnostics) = Open(Font(true, Made(1), Made(2, 3), Made(1), Made(3)).ToArray());

        Subset(program, 0).Should().Equal(0, 1, 2, 3);

        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramCompositeCycle && entry.Message.StartsWith("Glyph 1 of the font is a part of itself"));
    }

    [Fact]
    public void A_glyph_made_of_one_the_font_lacks_or_cut_short_keeps_its_other_parts()
    {
        var (program, diagnostics) = Open(Font(true, Made(9, 1), Simple(0, 0, 1, 1)).ToArray());
        Subset(program, 0).Should().Equal(0, 1);
        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("Glyph 0 of the font is made of glyph 9, which the font lacks");

        (program, diagnostics) = Open(Font(true, Made(1, 1)[..^2], Simple(0, 0, 1, 1)).ToArray());
        Subset(program, 0).Should().Equal(0, 1);
        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("Glyph 0 of the font ends before what it is made of does");
    }

    [Fact]
    public void Glyphs_made_of_one_another_to_any_depth_are_walked_without_recursion()
    {
        var chain = Enumerable.Range(1, 60_000).Select(next => Made(next)).Append(Simple(0, 0, 1, 1)).ToArray();
        var program = Open(Font(true, chain).ToArray()).Program;

        Subset(program, 0).Should().HaveCount(60_001);
    }

    [Fact]
    public void Composite_glyphs_that_share_their_data_are_read_no_further_than_glyf_is_long()
    {
        // Every other glyph has the whole table, a glyph made of 7,000 others; those between go back, and are empty but for what it is.
        const int Glyphs = 2_000;
        var made = Made([.. Enumerable.Range(1, 7_000).Select(i => 2 * i % Glyphs)]);
        var places = Enumerable.Range(0, Glyphs + 1).Select(i => i % 2 == 0 ? 0L : made.Length);
        var (program, diagnostics) = Open(Font(true, [.. Enumerable.Repeat<byte[]>([], Glyphs)]).With("glyf", made).With("loca", Longs([.. places])).ToArray());

        var before = GC.GetAllocatedBytesForCurrentThread();
        Subset(program, 0).Should().HaveCount(Glyphs / 2);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(2_000_000);

        diagnostics.Should().Contain(entry => entry.Message.Contains("shares its data with others"));
    }

    [Fact]
    public void A_font_s_composite_glyphs_are_walked_whole_as_often_as_asked()
    {
        var (program, diagnostics) = Open(Font(true, Made(1, 2), Simple(0, 0, 1, 1), Simple(0, 0, 1, 1)).ToArray());

        for (var i = 0; i < 5_000; i++)
        {
            Subset(program, 0).Should().Equal(0, 1, 2);
        }

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Composite_glyphs_stored_backward_are_walked_whole()
    {
        // Glyphs 0 to 19 are made of one other each, and each lies before the one it follows: every one but the first goes on to the table's end.
        const int Composites = 20;
        byte[][] glyphs = [.. Enumerable.Range(0, Composites).Select(i => Made(Composites + i))];
        var length = glyphs[0].Length;
        byte[] table = [.. Enumerable.Range(0, Composites).Reverse().SelectMany(i => glyphs[i]), .. new byte[100_000]];
        var places = Enumerable.Range(0, (2 * Composites) + 1).Select(i => i < Composites ? (long)(Composites - 1 - i) * length : table.Length);

        var (program, _) = Open(Font(true, [.. Enumerable.Repeat<byte[]>([], 2 * Composites)]).With("glyf", table).With("loca", Longs([.. places])).ToArray());

        Subset(program, [.. Enumerable.Range(0, Composites)]).Should().Equal(Enumerable.Range(0, 2 * Composites));
    }

    [Fact]
    public void What_a_long_composite_glyph_is_made_of_is_read_to_its_end()
    {
        var parts = Enumerable.Range(1, 500).ToArray();
        var (program, diagnostics) = Open(Font(true, [Made(parts), .. Enumerable.Repeat<byte[]>([], 500)]).ToArray());

        Subset(program, 0).Should().Equal(Enumerable.Range(0, 501));
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(4_098, false)]
    [InlineData(4_099, true)]
    public void Composite_glyphs_are_read_to_the_length_of_glyf_and_of_a_glyph_together(int composites, bool isTold)
    {
        // Each has the 16 bytes of the table, and 65,536 more may be read: 4,097 of them, and the one that finds nothing left but has not passed it.
        var made = Made(1);
        var places = Enumerable.Range(0, (2 * composites) + 1).Select(i => i % 2 == 0 ? 0L : made.Length);
        var (program, diagnostics) = Open(Font(true, [.. Enumerable.Repeat<byte[]>([], 2 * composites)]).With("glyf", made).With("loca", Longs([.. places])).ToArray());

        _ = Subset(program, [.. Enumerable.Range(0, composites).Select(i => 2 * i)]);

        diagnostics.Any(entry => entry.Message.Contains("shares its data with others")).Should().Be(isTold);
    }

    [Fact]
    public void A_glyph_many_are_made_of_is_walked_once()
    {
        // Each is made of the next one twice: followed each time, the last would be walked 2^40 times.
        var (program, diagnostics) = Open(Font(true, [.. Enumerable.Range(1, 40).Select(i => Made(i, i)), Simple(1, 2, 3, 4)]).ToArray());

        Subset(program, 0).Should().Equal(Enumerable.Range(0, 41));
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_first_glyph_the_font_lacks_is_part_of_none_and_has_no_data()
    {
        var font = Font(true, Made(2), Simple(1, 2, 3, 4));
        byte[] table = [.. font["glyf"], .. Simple(5, 6, 7, 8)];

        var (program, diagnostics) = Open(font.With("glyf", table).With("loca", [.. font["loca"], .. Longs(table.Length)]).ToArray());

        Subset(program, 0).Should().Equal(0);
        program.Glyphs!.DataOf(2).Length.Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("is made of glyph 2, which the font lacks");
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void A_glyph_has_the_ten_bytes_of_its_header_or_none(int length, bool isEmpty)
    {
        var (program, diagnostics) = Open(Font(true, Simple(1, 2, 3, 4)[..length], Simple(1, 2, 3, 4)).ToArray());

        program.Glyphs!.DataOf(0).IsEmpty.Should().Be(isEmpty);
        diagnostics.Count.Should().Be(isEmpty ? 1 : 0);
    }

    [Fact]
    public void A_font_of_no_outline_at_all_is_not_told_as_one_of_cff()
    {
        var (program, diagnostics) = Open(Sound().Without("glyf").Without("loca").ToArray());

        (program.BoxOf(1), program.Glyphs, program.Cff).Should().Be((null, null, null));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramUnsupported);
    }

    [Fact]
    public void A_collection_lists_no_face_that_is_a_cff_font()
    {
        byte[] collection = [.. "ttcf"u8, .. Longs(0x10000, 1, 16), .. new CffFile().ToArray()];

        FluentActions.Invoking(() => Open(collection)).Should().Throw<PdfFontFormatException>().WithMessage("The source holds no TrueType or OpenType font*");
    }

    [Fact]
    public void Glyphs_without_data_are_not_misplaced_in_a_table_past_the_font_s_end()
    {
        var bytes = Font(true, [], []).ToArray(edit: (tag, place) => tag == "glyf" ? (place.Sum, 1_000_000, 4) : place);

        var (program, diagnostics) = Open(bytes);

        program.BoxOf(0).Should().BeNull();
        diagnostics.Should().NotContain(entry => entry.Message.Contains("places"));
    }

    [Fact]
    public void What_follows_a_composite_glyph_s_components_is_not_read()
    {
        byte[] data = [.. Made(1), .. new byte[1_000]];
        List<int> lengths = [];
        ReadOnlyMemory<byte> Read(long offset, int length)
        {
            lengths.Add(length);
            return data.AsMemory((int)offset, length);
        }

        var glyphs = new GlyfTable(Read, new FontTableRecord(FontTag.Glyf, 0, 0, (uint)data.Length), data.Length, isCut: false, Longs(0, data.Length, data.Length), hasLongOffsets: true, 2, new PdfDiagnostics());
        var components = new GlyfComponents(glyphs);
        components.Add(0);

        components.Found.Should().Equal(1);
        lengths.Sum().Should().BeLessThan(300);
    }

    [Fact]
    public void A_glyph_of_the_cff_table_past_those_the_font_counts_has_no_box()
    {
        var cff = new CffFile { Glyphs = [CffFile.Code("endchar"), CffFile.Code("10 20 rmoveto 5 5 rlineto endchar")] }.ToArray();

        var (program, _) = Open(Sound().Without("glyf").Without("loca").With("CFF ", cff).With("maxp", Words(0, 0x5000, 1)).ToArray(0x4F54544F));

        (program.GlyphCount, program.BoxOf(1)).Should().Be((1, null));
    }

    [Fact]
    public void The_heights_a_font_does_not_state_are_those_of_its_letters()
    {
        // Glyph 1 is an H and glyph 2 an x.
        var font = Font(true, [], Simple(10, 0, 600, 1433), Simple(10, 0, 600, 1062)).With("cmap", Cmap((3, 1, Segments((72, 72, -71), (120, 120, -118)))));

        var face = Open(font.With("OS/2", Os2(version: 1)).ToArray()).Program.ReadFace();
        (face.CapHeight, face.XHeight).Should().Be((1433, 1062));

        face = Open(font.With("OS/2", Os2()).ToArray()).Program.ReadFace();
        (face.CapHeight, face.XHeight).Should().Be((1400, 1000));

        face = Open(font.With("OS/2", Os2(version: 1)).With("cmap", Cmap((3, 1, Segments((65, 65, -64))))).ToArray()).Program.ReadFace();
        (face.CapHeight, face.XHeight).Should().Be((null, null));
    }

    private static List<int> Subset(PdfFontProgram program, params int[] glyphs)
    {
        var components = new GlyfComponents(program.Glyphs!);

        foreach (var glyph in glyphs)
        {
            components.Add(glyph);
        }

        return [.. glyphs, .. components.Found.Except(glyphs)];
    }
}
