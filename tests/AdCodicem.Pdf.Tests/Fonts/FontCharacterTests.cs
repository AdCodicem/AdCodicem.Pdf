using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What a font's <c>cmap</c> maps, in every format the library reads, sound and hostile.</summary>
public class FontCharacterTests
{
    [Fact]
    public void A_font_of_symbols_covers_its_codes_and_the_bytes_that_stand_for_them_whatever_the_runs()
    {
        // The runs below U+F000 meet those brought down from it: they are joined.
        var (program, _) = Open(Sound().With("cmap", Cmap((3, 0, Groups(13, null, (0x41, 0x43, 1), (0xEFFF, 0xF041, 1), (0xF044, 0x10FFFF, 1))))).ToArray());

        program.ReadCoverage().Ranges.Should().Equal(
            new PdfCodePointRange(0, 0xFF), new PdfCodePointRange(0xEFFF, 0xF041), new PdfCodePointRange(0xF044, 0x10FFFF));
        program.Cost.Should().BeInRange(0x100000, 0x120000, "every code gone through counts");
    }

    [Fact]
    public void A_run_of_a_font_of_symbols_within_another_adds_nothing()
    {
        var (program, _) = Open(Sound().With("cmap", Cmap((3, 0, Groups(13, null, (0, 0x1000, 1), (0xF000, 0xF010, 1), (0xF100, 0xF100, 1))))).ToArray());

        program.ReadCoverage().Ranges.Should().Equal(new PdfCodePointRange(0, 0x1000), new PdfCodePointRange(0xF000, 0xF010), new PdfCodePointRange(0xF100, 0xF100));
        program.GlyphOf(0x1001).Should().Be(0);
    }

    [Fact]
    public void A_code_past_a_byte_is_no_sign_of_a_font_of_symbols()
    {
        var (program, _) = Open(Sound().With("cmap", Cmap((3, 0, Groups(13, null, (0xF0FF, 0xF100, 1))))).ToArray());

        program.GlyphOf(0xFF).Should().Be(1);
        program.GlyphOf(0x100).Should().Be(0);
    }

    [Fact]
    public void What_a_map_costs_counts_its_runs_those_it_keeps_and_its_codes()
    {
        // 1,000 runs of two codes, none next to another.
        var file = Sound().With("cmap", Cmap((3, 10, Groups(13, null, [.. Enumerable.Range(0, 1_000).Select(i => (4L * i, (4L * i) + 1, 1L))])))).ToArray();
        var (program, _) = Open(file);
        var before = program.Cost;

        _ = program.GlyphOf('A');
        var mapped = program.Cost;
        mapped.Should().BeInRange(before + (1_000 * (12 + 32)), before + (1_000 * (12 + 32)) + 100);

        _ = program.ReadCoverage();
        program.Cost.Should().Be(mapped + 2_000 + (1_000 * 32));
    }

    [Fact]
    public void A_mac_os_font_covers_what_its_one_byte_codes_stand_for_and_no_other()
    {
        var (program, _) = Open(Sound().With("cmap", Cmap((1, 0, Groups(13, null, (0x41, 0x42, 1), (0x8E, 0x8E, 1), (0x100, 0x10FFFF, 1))))).ToArray());

        program.ReadCoverage().Ranges.Should().Equal(new PdfCodePointRange(0x41, 0x42), new PdfCodePointRange(0xE9, 0xE9));
    }

    [Fact]
    public void Format_0_maps_the_codes_of_one_byte()
    {
        byte[] glyphs = new byte[256];
        (glyphs[65], glyphs[255]) = (7, 9);

        Read([.. Words(0, 262, 0), .. glyphs]).Should().Equal((65, 7), (255, 9));
    }

    [Fact]
    public void Format_2_maps_the_codes_of_one_byte_and_of_two()
    {
        // The codes of one byte are the first header's; 0x81 starts those of two, whose second byte is 0x40 to 0x42.
        var keys = new int[256];
        keys[0x81] = 8;
        byte[] table =
        [
            .. Words(2, 6 + 512 + 16 + 10, 0), .. Words(keys),
            .. Words(0x41, 2, 0, 10), .. Words(0x40, 3, 5, 6),
            .. Words(3, 4), .. Words(10, 0, 12),
        ];

        // A glyph of 0 stays none whatever the header adds.
        Read(table).Should().Equal((0x41, 3), (0x42, 4), (0x8140, 15), (0x8142, 17));
    }

    [Fact]
    public void Format_4_adds_a_number_modulo_65536_or_goes_through_an_array()
    {
        // Three runs: 65-66 less 60, 97-99 through the array and one more, and the end.
        byte[] table =
        [
            .. Words(4, 46, 0, 6, 0, 0, 0), .. Words(66, 99, 0xFFFF), 0, 0, .. Words(65, 97, 0xFFFF), .. Words(65536 - 60, 1, 1), .. Words(0, 4, 0),
            .. Words(20, 0, 22),
        ];

        Read(table).Should().Equal((65, 5), (66, 6), (97, 21), (99, 23));
    }

    [Fact]
    public void Format_6_maps_one_run_through_an_array()
    {
        Read([.. Words(6, 16, 0, 0x2000, 3), .. Words(4, 0, 6)]).Should().Equal((0x2000, 4), (0x2002, 6));
        Read([.. Words(6, 10, 0, 0x2000, 0)]).Should().BeEmpty();
        Read([.. Words(6, 14, 0, 0xFFFF, 2), .. Words(4, 5)]).Should().Equal((0xFFFF, 4));
    }

    [Fact]
    public void Format_12_maps_groups_of_following_glyphs_and_13_of_one()
    {
        Read(Groups(12, null, (65, 67, 5), (0x1F600, 0x1F601, 40))).Should().Equal((65, 5), (66, 6), (67, 7), (0x1F600, 40), (0x1F601, 41));
        Read(Groups(13, null, (65, 67, 5), (0x1F600, 0x1F601, 40))).Should().Equal((65, 5), (66, 5), (67, 5), (0x1F600, 40), (0x1F601, 40));
    }

    [Theory]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(14)]
    [InlineData(99)]
    public void Another_format_is_not_read_and_a_face_that_has_no_other_says_so(int format)
    {
        var subtable = Words(format, 0, 0, 0, 0, 0, 0, 0);
        FontCharacterMap.Read(subtable, 0).Should().BeNull();

        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 1, subtable), (0, 3, subtable))).ToArray());

        program.ReadCoverage().Count.Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramUnsupported && entry.Message.Contains($"format {format}"));
    }

    [Fact]
    public void A_subtable_the_library_does_not_read_gives_way_to_the_next()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 10, Words(8, 0, 0)), (3, 1, Segments((65, 90, -64))))).ToArray());

        program.GlyphOf('B').Should().Be(2);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_subtable_of_the_most_characters_is_looked_up()
    {
        (int, int, byte[])[] ranked =
        [
            (3, 10, Groups(12, null, (65, 65, 1))), (0, 4, Groups(12, null, (65, 65, 2))), (0, 6, Groups(13, null, (65, 65, 3))), (3, 1, Segments((65, 65, -61))),
            (0, 3, Segments((65, 65, -60))), (0, 2, Segments((65, 65, -59))), (0, 1, Segments((65, 65, -58))),
            (0, 0, Segments((65, 65, -57))), (3, 0, Segments((65, 65, -56))), (1, 0, Segments((65, 65, -55))),
        ];

        for (var i = 0; i < ranked.Length; i++)
        {
            // The order of the directory says nothing.
            var program = Open(Sound().With("cmap", Cmap([.. ranked[i..].Reverse()])).ToArray()).Program;
            program.GlyphOf('A').Should().Be(i + 1);
        }

        Open(Sound().With("cmap", Cmap((3, 4, Segments((65, 65, -64))), (1, 1, Segments((65, 65, -64))))).ToArray()).Program.GlyphOf('A').Should().Be(0);
    }

    [Fact]
    public void A_mac_os_roman_subtable_is_looked_up_by_unicode()
    {
        // 0x8E is é, 0xDE and 0xDF the ligatures fi and fl, 0xD0 and 0xD1 the two dashes.
        var glyphs = new byte[256];
        (glyphs[65], glyphs[0x8E], glyphs[0xDE], glyphs[0xDF], glyphs[0xD0], glyphs[0xD1], glyphs[0xCA]) = (1, 2, 3, 4, 5, 6, 7);
        var program = Open(Sound().With("cmap", Cmap((1, 0, [.. Words(0, 262, 0), .. glyphs]))).ToArray()).Program;

        "Aéﬁﬂ–—\u00A0\u008EЖ".Select(character => program.GlyphOf(character)).Should().Equal(1, 2, 3, 4, 5, 6, 7, 0, 0);
        program.GlyphOf(0x1F600).Should().Be(0);
        program.ReadCoverage().Ranges.Should().Equal(
            new PdfCodePointRange('A', 'A'), new PdfCodePointRange(0xA0, 0xA0), new PdfCodePointRange('é', 'é'), new PdfCodePointRange(0x2013, 0x2014), new PdfCodePointRange(0xFB01, 0xFB02));
    }

    [Fact]
    public void A_glyph_past_the_font_s_last_is_none()
    {
        var (program, _) = Open(Sound().With("cmap", Cmap((3, 1, Segments((65, 70, 30))))).ToArray());

        (program.GlyphOf(69), program.GlyphOf(70), program.ReadCoverage().Count).Should().Be((99, 0, 5));
    }

    [Fact]
    public void A_variation_sequence_gives_its_own_glyph_or_the_character_s()
    {
        var program = Open(TestFonts.Read(TestFonts.NotoSansCjk)).Program;

        // 葛 before the first selector is the glyph it has alone or another, and before a letter's no sequence at all.
        var alone = program.GlyphOf('葛');
        var forms = Enumerable.Range(0xE0100, 4).Select(selector => program.GlyphOf('葛', selector)).ToList();

        alone.Should().BePositive();
        forms.Should().Contain(alone).And.Contain(glyph => glyph != alone && glyph > 0);
        (program.GlyphOf('A', 0xE0100), program.GlyphOf('葛', 0xFE00)).Should().Be((0, 0));
        Open(Sound().ToArray()).Program.GlyphOf('A', 0xE0100).Should().Be(0);
    }

    [Theory]
    [InlineData(0x40, 0xE0100, 0)]
    [InlineData(0x41, 0xE0100, 1)]
    [InlineData(0x43, 0xE0100, 3)]
    [InlineData(0x44, 0xE0100, 0)]
    [InlineData(0x50, 0xE0100, 30)]
    [InlineData(0x51, 0xE0100, 0)]
    [InlineData(0x41, 0xE00FF, 0)]
    [InlineData(0x41, 0xE0102, 0)]
    [InlineData(0x42, 0xE0101, 31)]
    public void Format_14_is_looked_up_by_the_selector_then_the_character(int character, int selector, int expected)
    {
        var program = Open(Sound().With("cmap", Cmap((3, 1, Segments((65, 90, -64))), (0, 5, Variations()))).ToArray()).Program;

        program.GlyphOf(character, selector).Should().Be(expected);
    }

    [Fact]
    public void A_variation_glyph_past_the_font_s_last_is_none()
    {
        var program = Open(Sound().With("maxp", Words(0, 0x5000, 31)).With("cmap", Cmap((3, 1, Segments((65, 90, -64))), (0, 5, Variations()))).ToArray()).Program;

        (program.GlyphOf(0x50, 0xE0100), program.GlyphOf(0x42, 0xE0101)).Should().Be((30, 0));
    }

    [Theory]
    [InlineData(6, 0xFFFFFFFF)]
    [InlineData(13, 0xFFFFFF)]
    [InlineData(17, 0xFFFFFF)]
    [InlineData(32, 0xFFFFFFFF)]
    public void A_variation_list_cut_short_is_told_and_read_as_far_as_it_goes(int place, long value)
    {
        // The count of the selectors, the offsets of the first one's two lists, and the count of one of them.
        var variations = Variations();
        Longs(value).CopyTo(variations, place);

        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 1, Segments((65, 90, -64))), (0, 5, variations))).ToArray());

        _ = program.GlyphOf(0x50, 0xE0100);
        program.GlyphOf('A').Should().Be(1);
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("format 14");
    }

    [Fact]
    public void A_format_12_that_counts_more_groups_than_it_holds_gives_those_it_holds()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 10, Groups(12, 0xFFFFFFFF, (65, 67, 5), (80, 81, 20))))).ToArray());

        program.ReadCoverage().Ranges.Should().Equal(new PdfCodePointRange(65, 67), new PdfCodePointRange(80, 81));
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramTableTruncated && entry.Message.Contains("format 12"));
    }

    [Theory]
    [InlineData(70L, 65L, 5L, 0)]
    [InlineData(0x110000L, 0x110005L, 5L, 0)]
    [InlineData(0x10FFFFL, 0xFFFFFFFFL, 5L, 1)]
    [InlineData(65L, 70L, 0x10000L, 0)]
    [InlineData(65L, 70L, 0xFFFEL, 2)]
    [InlineData(0xFFFFFFFFL, 0xFFFFFFFFL, 5L, 0)]
    public void A_group_no_font_can_have_is_kept_within_unicode_and_the_glyphs_there_are(long first, long last, long glyph, int expected)
    {
        Read(Groups(12, null, (first, last, glyph))).Should().HaveCount(expected);
    }

    [Fact]
    public void A_format_4_that_does_not_end_with_its_last_run_is_read_whole()
    {
        Read(SegmentsWithoutEnd((65, 66, -60), (97, 98, 0))).Should().Equal((65, 5), (66, 6), (97, 97), (98, 98));
    }

    [Fact]
    public void A_format_4_cut_short_keeps_the_runs_it_holds_whole()
    {
        var whole = Segments((65, 66, -60), (97, 98, 0));

        // The last run, of 0xFFFF, has lost half of its offset; then the second one all of it.
        Cut(1).Should().BeEquivalentTo((true, new[] { (65, 5), (66, 6), (97, 97), (98, 98) }));
        Cut(3).Should().BeEquivalentTo((true, new[] { (65, 5), (66, 6) }));

        (bool, (int, int)[]) Cut(int bytes)
        {
            var map = FontCharacterMap.Read(whole.AsMemory(0, whole.Length - bytes), 0)!;
            return (map.IsTruncated, Mapped(map));
        }
    }

    [Theory]
    [InlineData(0xFFFF, false)]
    [InlineData(0x7000, true)]
    public void A_format_4_run_whose_array_lies_past_the_table_has_no_glyph(int offset, bool truncated)
    {
        var table = Segments((65, 66, -60), (97, 98, 0));
        Words(offset).CopyTo(table, table.Length - 4);

        var map = FontCharacterMap.Read(table, 0)!;

        Mapped(map).Should().Equal((65, 5), (66, 6));
        map.IsTruncated.Should().Be(truncated);
    }

    [Fact]
    public void The_run_that_ends_a_format_4_may_lead_anywhere()
    {
        var table = Segments((65, 66, -60));
        Words(0x7000).CopyTo(table, table.Length - 2);

        var map = FontCharacterMap.Read(table, 0)!;

        map.IsTruncated.Should().BeFalse();
        Mapped(map).Should().Equal((65, 5), (66, 6));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(12)]
    [InlineData(13)]
    public void A_subtable_of_its_format_alone_is_truncated_and_maps_nothing(int format)
    {
        var map = FontCharacterMap.Read(Words(format), 0)!;

        map.IsTruncated.Should().BeTrue();
        Mapped(map).Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    [InlineData(12)]
    public void A_subtable_is_truncated_from_its_last_byte_on(int format)
    {
        byte[] subtable = format switch
        {
            0 => [.. Words(0, 262, 0), .. new byte[256]],
            2 => TwoBytes(first: 65, count: 2, 5, 6),
            4 => [.. Words(4, 0, 0, 2, 0, 0, 0, 66, 0, 65, 0, 2, 5, 6)],
            6 => [.. Words(6, 0, 0, 65, 2, 5, 6)],
            _ => Groups(12, null, (65, 66, 5)),
        };

        FontCharacterMap.Read(subtable, 0)!.IsTruncated.Should().BeFalse();
        FontCharacterMap.Read(subtable.AsMemory(..^1), 0)!.IsTruncated.Should().BeTrue();
        FontCharacterMap.Read(subtable.AsMemory(0, 1), 0).Should().BeNull();
    }

    [Fact]
    public void A_subtable_cut_short_is_not_said_to_misstate_its_length_too()
    {
        var subtable = Segments((65, 66, -60));
        var stated = FontCharacterMap.Read((byte[])[.. Words(4, 100), .. subtable[4..]], 0)!;
        var cut = FontCharacterMap.Read(((byte[])[.. Words(4, 100), .. subtable[4..]]).AsMemory(..^3), 0)!;

        (stated.IsTruncated, stated.IsMisstated).Should().Be((false, true));
        (cut.IsTruncated, cut.IsMisstated).Should().Be((true, false));
    }

    [Fact]
    public void Runs_of_no_code_are_left_out()
    {
        FontCharacterMap.Read(Words(6, 10, 0, 65, 0), 0)!.Segments.Length.Should().Be(0);
        FontCharacterMap.Read(SegmentsWithoutEnd((70, 60, -60), (80, 80, 0)), 0)!.Segments.Length.Should().Be(1);
        FontCharacterMap.Read(Groups(12, null, (70, 60, 5), (80, 80, 5)), 0)!.Segments.Length.Should().Be(1);
    }

    [Fact]
    public void Every_run_read_is_counted_the_ones_left_out_too()
    {
        FontCharacterMap.Read(Groups(12, null, (70, 60, 5), (80, 90, 5), (80, 90, 5)), 0)!.RunsRead.Should().Be(3);
        FontCharacterMap.Read(Segments((65, 90, -64)), 0)!.RunsRead.Should().Be(2);
    }

    [Fact]
    public void A_format_2_whose_rows_lead_past_the_table_is_truncated()
    {
        // The key of 0x81 counts eight bytes a header, and there is one header.
        var subtable = TwoBytes(first: 65, count: 0);
        Words(8).CopyTo(subtable, 6 + (2 * 0x81));

        FontCharacterMap.Read(subtable, 0)!.IsTruncated.Should().BeTrue();
        FontCharacterMap.Read((byte[])[.. subtable, .. Words(65, 0, 0, 0x7000)], 0)!.IsTruncated.Should().BeFalse("a row of no code has no glyph to hold");
    }

    [Fact]
    public void A_format_2_row_stops_at_the_last_second_byte()
    {
        byte[] subtable = [.. TwoBytes(first: 65, count: 0), .. Words(254, 4, 0, 2, 5, 6, 7, 8)];
        Words(8).CopyTo(subtable, 6 + (2 * 0x81));

        Mapped(FontCharacterMap.Read(subtable, 0)!).Should().Equal((0x81FE, 5), (0x81FF, 6));
    }

    [Fact]
    public void A_group_of_one_glyph_keeps_its_codes_and_a_glyph_no_font_has_is_none()
    {
        Read(Groups(13, null, (65, 70, 0xFFFE))).Should().HaveCount(6);
        Read(Groups(13, null, (65, 70, 0x10005))).Should().BeEmpty();
        Read(Groups(12, null, (65, 65, 0xFFFF))).Should().Equal((65, 0xFFFF));
    }

    [Fact]
    public void Runs_that_share_one_code_give_it_to_the_first()
    {
        var map = FontCharacterMap.Read(Groups(12, null, (10, 20, 100), (20, 30, 200)), 0)!;

        (map.GlyphOf(20), map.GlyphOf(21)).Should().Be((110, 201));
        map.Segments.ToArray().Where(run => run.First <= 20 && run.Last >= 20).Should().ContainSingle();
    }

    [Fact]
    public void The_glyphs_counted_are_those_the_font_has()
    {
        var map = FontCharacterMap.Read(Groups(12, null, (65, 70, 0)), 0)!;

        Enumerable.Range(0, 8).Select(map.CountMapped).Should().Equal(0, 0, 1, 2, 3, 4, 5, 5);
    }

    [Fact]
    public void As_many_groups_as_there_are_code_points_are_read_and_the_next_subtable_after_them()
    {
        var most = new byte[16 + (12 * FontCharacterMap.MaxGroups)];
        Groups(12, FontCharacterMap.MaxGroups).CopyTo(most, 0);
        FontCharacterMap.Read(most, 0)!.IsTruncated.Should().BeFalse();

        Longs(FontCharacterMap.MaxGroups + 1).CopyTo(most, 12);
        Open(Sound().With("cmap", Cmap((3, 10, most), (0, 4, Groups(12, null, (65, 65, 7))))).ToArray()).Program.GlyphOf('A').Should().Be(7);
    }

    [Fact]
    public void A_format_the_library_does_not_read_is_told_beside_a_subtable_cut_before_its_first_character()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 1, [.. Words(8, 0), .. new byte[8]]), (3, 10, Groups(12, 3)))).ToArray());

        program.GlyphOf('A').Should().Be(0);
        diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FontProgramTableTruncated, PdfDiagnosticCode.FontProgramUnsupported);
    }

    [Fact]
    public void A_mac_os_roman_subtable_that_maps_more_than_bytes_covers_those_alone()
    {
        Open(Sound().With("cmap", Cmap((1, 0, Segments((65, 65, -60), (300, 300, -290))))).ToArray()).Program.ReadCoverage().Ranges.Should().Equal(new PdfCodePointRange(65, 65));
    }

    [Fact]
    public void A_subtable_is_read_by_its_place_as_far_as_the_directory_lists_them()
    {
        var program = Open(Sound().ToArray()).Program;
        program.ReadCharacterMap(1, out var platform, out _, out _).Should().BeNull();
        platform.Should().Be(-1);

        // The record is all the table holds.
        _ = Open(Sound().With("cmap", [.. Words(0, 1, 3, 1), .. Longs(0)]).ToArray()).Program.ReadCharacterMap(0, out platform, out _, out _);
        platform.Should().Be(3);
    }

    [Fact]
    public void A_variation_list_that_ends_with_its_count_is_truncated_and_empty()
    {
        FontVariationMap[] maps =
        [
            new((byte[])[.. Words(14), .. Longs(10, 1)], 0),
            new((byte[])[.. Words(14), .. Longs(25, 1), 0x0E, 0x01, 0x00, .. Longs(21, 0), .. Longs(1)], 0),
        ];

        maps.Should().OnlyContain(map => map.IsTruncated);
        maps.Select(map => map.TryFind(0, 0xE0100, out _)).Should().Equal(false, false);
    }

    /// <summary>Gives a format 2 subtable of codes of one byte alone.</summary>
    private static byte[] TwoBytes(int first, int count, params int[] glyphs) =>
        [.. Words(2, 0, 0), .. new byte[512], .. Words(first, count, 0, 2), .. Words(glyphs)];

    [Fact]
    public void A_directory_of_subtables_that_runs_past_cmap_is_read_as_far_as_it_goes()
    {
        var cmap = Cmap((3, 1, Segments((65, 90, -64))));
        (cmap[2], cmap[3]) = (0xFF, 0xFF);

        var (program, diagnostics) = Open(Sound().With("cmap", cmap).ToArray());

        program.GlyphOf('Z').Should().Be(26);
        diagnostics.Should().ContainSingle().Which.Message.Should().StartWith("The font's cmap table lists 65535 subtables, and ends after ");
        program.ReadCharacterMap(1000, out var platform, out _, out _).Should().BeNull();
        platform.Should().Be(-1);
    }

    [Theory]
    [InlineData(5000, "places a subtable at ")]
    [InlineData(0, "places a subtable at 0")]
    [InlineData(11, "places a subtable at 11")]
    [InlineData(-1, "format 12 runs past the end")]
    public void A_damaged_subtable_does_not_hide_a_whole_one(int offset, string expected)
    {
        // The table of more characters, looked up first, lies elsewhere than the font says, or counts a group more than it holds.
        var cmap = Cmap((3, 1, Segments((65, 90, -64))), (3, 10, Groups(12, offset < 0 ? 2 : 1, (65, 65, 9))));

        if (offset >= 0)
        {
            Longs(offset).CopyTo(cmap, 16);
        }

        var (program, diagnostics) = Open(Sound().With("cmap", cmap).ToArray());

        program.GlyphOf('B').Should().Be(2);
        program.ReadCoverage().Count.Should().Be(26);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramTableTruncated && entry.Message.Contains(expected));
    }

    [Fact]
    public void Of_damaged_subtables_alone_the_one_that_maps_the_most_is_looked_up()
    {
        var empty = Groups(12, 3);
        var program = Open(Sound().With("cmap", Cmap((0, 4, Groups(12, 100_000, (65, 65, 9))), (3, 10, empty), (1, 0, Words(0, 262, 0, 0)))).ToArray()).Program;

        program.GlyphOf('A').Should().Be(9);
        Open(Sound().With("cmap", Cmap((0, 4, Groups(12, 100_000, (65, 90, 9))), (3, 10, Groups(12, 100_000, (65, 65, 7))))).ToArray()).Program
            .GlyphOf('A').Should().Be(9, "the one looked up first maps fewer");

        var nothing = Open(Sound().With("cmap", Cmap((3, 10, empty))).ToArray());
        nothing.Program.GlyphOf('A').Should().Be(0);
        nothing.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramTableTruncated);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void A_subtable_that_states_too_great_a_length_and_holds_all_it_should_is_whole(int format)
    {
        // Acrobat Distiller 5 writes the length of format 4 six bytes too great, in symbol fonts, before a Mac OS Roman subtable.
        var subtable = format switch
        {
            0 => [.. Words(0, 0, 0), .. new byte[65], 5, .. new byte[190]],
            2 => [.. Words(2, 0, 0), .. new byte[512], .. Words(65, 1, 0, 2, 5)],
            _ => Segments((65, 65, -60)),
        };
        Words(subtable.Length + 6).CopyTo(subtable, 2);

        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((1, 0, Segments((65, 90, -64))), (3, 1, subtable))).ToArray());

        program.GlyphOf('A').Should().Be(5);
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain($"format {format} runs past the end");
    }

    [Theory]
    [InlineData(20, 7)]
    [InlineData(26, 7)]
    [InlineData(27, 1)]
    public void A_subtable_cut_short_is_looked_up_in_as_long_as_no_other_maps_more(int others, int expected)
    {
        // The first maps A to Z of the groups it counts, and the whole one, listed after, more or less.
        var cmap = Cmap((3, 1, Segments((65, 64 + others, -64))), (3, 10, Groups(12, 9, (65, 90, 7))));

        Open(Sound().With("cmap", cmap).ToArray()).Program.GlyphOf('A').Should().Be(expected);
    }

    [Fact]
    public void Glyphs_the_font_lacks_count_for_nothing_in_the_choice_of_a_subtable()
    {
        var cmap = Cmap((3, 1, Segments((65, 70, -64))), (3, 10, Groups(12, 9, (65, 66, 7), (1000, 2000, 5000))));

        Open(Sound().With("cmap", cmap).ToArray()).Program.GlyphOf('F').Should().Be(6);
    }

    [Fact]
    public void A_damaged_subtable_listed_for_two_encodings_is_read_and_told_once()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", CmapSharing((3, 10), (0, 4), Groups(12, 9, (65, 65, 7)))).ToArray());

        program.GlyphOf('A').Should().Be(7);
        diagnostics.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void No_subtable_is_read_after_more_runs_than_a_sound_one_holds(bool overlap)
    {
        // Each counts more groups than there are, and the first two hold together more than Unicode has code points.
        var many = new byte[16 + (12 * (FontCharacterMap.MaxGroups / 2 + 1))];
        Groups(12, 0xFFFFFFFF).CopyTo(many, 0);

        for (var i = 0; i < FontCharacterMap.MaxGroups / 2 + 1; i++)
        {
            Longs(overlap ? 0 : i, overlap ? 1000 : i, 200).CopyTo(many, 16 + (12 * i));
        }

        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 10, many), (0, 4, many), (0, 6, Groups(12, null, (65, 65, 7))))).ToArray());

        program.GlyphOf('A').Should().Be(0);
        diagnostics.Should().HaveCount(2);
    }

    /// <summary>Gives a <c>cmap</c> of one subtable listed for two encodings.</summary>
    private static byte[] CmapSharing((int Platform, int Encoding) first, (int Platform, int Encoding) second, byte[] subtable) =>
        [.. Words(0, 2, first.Platform, first.Encoding), .. Longs(20), .. Words(second.Platform, second.Encoding), .. Longs(20), .. subtable];

    [Fact]
    public void One_subtable_of_an_encoding_is_read_however_many_a_font_lists()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", Cmap([.. Enumerable.Repeat((3, 10, Groups(12, 100_000, (65, 65, 9))), 50)])).ToArray());

        program.GlyphOf('A').Should().Be(9);
        diagnostics.Should().ContainSingle();
    }

    [Fact]
    public void A_font_of_east_asian_encodings_alone_says_why_it_has_no_character()
    {
        var (program, diagnostics) = Open(Sound().With("cmap", Cmap((3, 2, Segments((65, 90, -64))))).ToArray());

        program.GlyphOf('A').Should().Be(0);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramUnsupported && entry.Message.EndsWith("its first is 2 of platform 3."));
    }

    [Fact]
    public void A_source_that_fails_as_the_characters_are_read_is_read_again()
    {
        using var source = new FailingSource(Sound().ToArray());
        var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, new PdfDiagnostics());

        source.Fails = true;
        FluentActions.Invoking(() => program.GlyphOf('A')).Should().Throw<IOException>();
        source.Fails = false;

        program.GlyphOf('A').Should().Be(1);
    }

    [Fact]
    public void Groups_past_the_code_points_there_are_are_left_out_and_told()
    {
        const int Count = FontCharacterMap.MaxGroups + 1;
        var subtable = new byte[16 + (12 * Count)];
        Groups(12, Count).CopyTo(subtable, 0);
        Longs(65, 65, 7).CopyTo(subtable, subtable.Length - 12);

        var map = FontCharacterMap.Read(subtable, 0)!;

        (map.GlyphOf(65), map.IsTruncated).Should().Be((0, true));
    }

    [Fact]
    public void Reading_one_subtable_first_leaves_the_characters_to_be_looked_up()
    {
        var program = Open(Sound().ToArray()).Program;

        program.ReadCharacterMap(0, out var platform, out var encoding, out var format)!.GlyphOf('C').Should().Be(3);

        (platform, encoding, format, program.GlyphOf('C')).Should().Be((3, 1, 4, 3));
    }

    [Fact]
    public void Runs_that_overlap_give_each_code_to_the_first_in_the_table()
    {
        Read(Groups(12, null, (10, 20, 100), (15, 25, 200), (5, 30, 300), (12, 13, 400), (40, 40, 500), (40, 41, 600))).Should().Equal(
        [
            .. Enumerable.Range(5, 5).Select(code => (code, 300 + code - 5)),
            .. Enumerable.Range(10, 11).Select(code => (code, 100 + code - 10)),
            .. Enumerable.Range(21, 5).Select(code => (code, 200 + code - 15)),
            .. Enumerable.Range(26, 5).Select(code => (code, 300 + code - 5)),
            (40, 500), (41, 601),
        ]);
    }

    [Fact]
    public void Runs_that_overlap_go_through_their_own_arrays()
    {
        byte[] table =
        [
            .. Words(4, 0, 0, 6, 0, 0, 0), .. Words(66, 67, 0xFFFF), 0, 0, .. Words(65, 64, 0xFFFF), .. Words(0, 0, 1), .. Words(6, 8, 0),
            .. Words(11, 12), .. Words(21, 22, 23, 24),
        ];

        Read(table).Should().Equal((64, 21), (65, 11), (66, 12), (67, 24));
    }

    /// <summary>A subtable of format 14: 0xE0100 leaves A to C as they are and draws P with glyph 30, 0xE0101 draws B with glyph 31.</summary>
    private static byte[] Variations() =>
    [
        .. Words(14), .. Longs(57, 2),
        0x0E, 0x01, 0x00, .. Longs(32, 40), 0x0E, 0x01, 0x01, .. Longs(0, 49),
        .. Longs(1), 0, 0, 0x41, 2,
        .. Longs(1), 0, 0, 0x50, 0, 30,
        .. Longs(1), 0, 0, 0x42, 0, 31,
    ];

    private static (int Code, int Glyph)[] Read(byte[] subtable)
    {
        // Behind four bytes: an offset counts from the table's start, a subtable's own from its.
        var map = FontCharacterMap.Read((byte[])[1, 2, 3, 4, .. subtable], 4)!;
        return Mapped(map);
    }

    private static (int Code, int Glyph)[] Mapped(FontCharacterMap map) =>
        [.. map.MappedTo(65_536).SelectMany(range => Enumerable.Range(range.First, range.Last - range.First + 1)).Select(code => (code, map.GlyphOf(code)))];

    /// <summary>A source whose reads fail when it is told to.</summary>
    private sealed class FailingSource(byte[] bytes) : PdfFileSource
    {
        public bool Fails { get; set; }

        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> destination)
        {
            if (Fails)
            {
                throw new IOException("The file is gone.");
            }

            var held = Math.Min(destination.Length, bytes.Length - (int)offset);
            bytes.AsSpan((int)offset, held).CopyTo(destination);
            return held;
        }
    }
}
