using System.Buffers.Binary;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>How a subset numbers the glyphs drawn, and the TrueType program it writes of them.</summary>
public class FontSubsetterTests
{
    [Fact]
    public void Each_pair_of_a_glyph_and_its_text_has_the_next_number_at_its_first_use()
    {
        var subsetter = new FontSubsetter(Open(TestFonts.Read(TestFonts.NotoSansLatin)).Program);

        Add(subsetter, 36, "A").Should().Be(1);
        Add(subsetter, 100, "µ").Should().Be(2);
        Add(subsetter, 100, "μ").Should().Be(3);
        Add(subsetter, 36, "A").Should().Be(1);
        Add(subsetter, 100, "μ").Should().Be(3);
        Add(subsetter, 100, "µ").Should().Be(2);
        Add(subsetter, 0, "").Should().Be(0);
        Add(subsetter, 100, "").Should().Be(4);
        Add(subsetter, 0, "字").Should().Be(5);
        Add(subsetter, 0, "字").Should().Be(5);
        Add(subsetter, 0, "").Should().Be(0);

        subsetter.Count.Should().Be(6);
        Enumerable.Range(0, 6).Select(subsetter.GlyphOf).Should().Equal(0, 36, 100, 100, 100, 0);
        Enumerable.Range(0, 6).Select(subsetter.TextOf).Should().Equal("", "A", "µ", "μ", "", "字");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(361)]
    public void A_glyph_the_font_lacks_has_no_number(int glyph)
    {
        var subsetter = new FontSubsetter(Open(TestFonts.Read(TestFonts.NotoSansLatin)).Program);

        FluentActions.Invoking(() => subsetter.TryAdd(glyph, "A", out _)).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("glyf", null)]
    [InlineData("maxp", new byte[] { 0, 0, 80, 0, 0, 0 })]
    public void A_font_without_an_outline_has_no_subset(string tag, byte[]? table)
    {
        var program = Open((table is null ? Sound().Without(tag) : Sound().With(tag, table)).ToArray()).Program;

        FluentActions.Invoking(() => new FontSubsetter(program)).Should().Throw<PdfFontFormatException>().WithMessage("*no glyph whose outline*");
    }

    [Theory]
    [InlineData("fpgm", 1, 8)]
    [InlineData("prep", 1, 8)]
    [InlineData("fpgm", 8, 1)]
    [InlineData("fpgm", 9, 0)]
    [InlineData("fpgm", 10, 0)]
    [InlineData("cvt ", 1, 0)]
    public void A_program_with_instructions_ends_with_blank_glyphs_up_to_ten(string table, int used, int blanks)
    {
        var subsetter = new FontSubsetter(Open(Sound().With(table, new byte[4]).ToArray()).Program);

        for (var glyph = 1; glyph <= used; glyph++)
        {
            Add(subsetter, glyph, "x").Should().Be(glyph);
        }

        var result = subsetter.Finish();
        var subset = Open(result.Program.ToArray()).Program;

        result.Blanks.Should().Be(blanks);
        result.Glyphs.Should().HaveCount(used + 1);
        subset.GlyphCount.Should().Be(used + 1 + blanks);
        Enumerable.Range(used + 1, blanks).Should().OnlyContain(glyph => subset.Glyphs!.LengthOf(glyph) == 0 && subset.AdvanceOf(glyph) == 500);
    }

    [Fact]
    public void A_glyph_used_again_allocates_nothing()
    {
        var subsetter = new FontSubsetter(Open(TestFonts.Read(TestFonts.NotoSansLatin)).Program);
        _ = (Add(subsetter, 100, "µ"), Add(subsetter, 100, "μ"));

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            _ = subsetter.TryAdd(100, "µ", out _) && subsetter.TryAdd(100, "μ", out _);
        }

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
    }

    [Theory]
    [InlineData(TestFonts.NotoSans, 0)]
    [InlineData(TestFonts.NotoSansCollection, 1)]
    [InlineData(TestFonts.NotoSansCjk, 0)]
    [InlineData(TestFonts.Stix, 0)]
    public void The_same_pairs_in_the_same_order_give_the_same_bytes(string file, int face)
    {
        var font = TestFonts.Read(file);

        FontSubset Subset(params int[] glyphs)
        {
            var subsetter = new FontSubsetter(Open(font, face).Program);
            Array.ForEach(glyphs, glyph => Add(subsetter, glyph, "x"));
            return subsetter.Finish();
        }

        var (first, second, other) = (Subset(40, 41, 42, 100), Subset(40, 41, 42, 100), Subset(41, 40, 42, 100));

        second.Program.ToArray().Should().Equal(first.Program.ToArray());
        second.Tag.Should().Be(first.Tag).And.MatchRegex("^[A-Z]{6}$");
        other.Tag.Should().NotBe(first.Tag, "a CID shows another glyph in it");
    }

    [Fact]
    public void A_subset_is_written_as_often_as_asked_and_takes_glyphs_in_between()
    {
        var subsetter = new FontSubsetter(Open(TestFonts.Read(TestFonts.NotoSansLatin)).Program);
        _ = Add(subsetter, 40, "x");
        var first = subsetter.Finish();
        subsetter.Finish().Program.ToArray().Should().Equal(first.Program.ToArray());

        _ = Add(subsetter, 41, "y");
        subsetter.Finish().Glyphs.Should().Equal(0, 40, 41);
    }

    [Theory]
    [InlineData(TestFonts.NotoSans, 0)]
    [InlineData(TestFonts.NotoSansCollection, 0)]
    [InlineData(TestFonts.NotoSansCollection, 1)]
    public void A_glyph_of_the_subset_is_the_source_s_with_its_advance_and_its_bearing(string file, int face)
    {
        var source = Open(TestFonts.Read(file), face).Program;
        var subsetter = new FontSubsetter(source);

        for (var glyph = source.GlyphCount - 1; glyph > 0; glyph -= 3)
        {
            _ = Add(subsetter, glyph, "x");
        }

        var result = subsetter.Finish();
        var (subset, diagnostics) = Open(result.Program.ToArray());
        ReadAll(subset);

        diagnostics.Should().BeEmpty();
        result.IsCff.Should().BeFalse();
        result.Glyphs.Should().OnlyHaveUniqueItems();
        result.Glyphs.Count.Should().BeGreaterThan(subsetter.Count, "some are made of others");
        subset.GlyphCount.Should().Be(result.Glyphs.Count);
        (subset.UnitsPerEm, subset.ReadFace().PostScriptName, subset.ReadFace().Weight).Should().Be((source.UnitsPerEm, source.ReadFace().PostScriptName, source.ReadFace().Weight));

        for (var number = 0; number < subset.GlyphCount; number++)
        {
            var glyph = result.Glyphs[number];
            (subset.AdvanceOf(number), subset.BearingOf(number), subset.BoxOf(number)).Should().Be((source.AdvanceOf(glyph), source.BearingOf(glyph), source.BoxOf(glyph)));
            Parts(subset, number).Select(part => result.Glyphs[part]).Should().Equal(Parts(source, glyph));
        }
    }

    [Fact]
    public void Instructions_and_every_flag_of_a_composite_glyph_are_kept()
    {
        // Two parts, the first scaled, then three bytes of instructions, and bytes that are no one's.
        byte[] made = [.. Words(-1, 1, 2, 3, 4, 0x0228, 2, 0x0505, 0x4000, 0x1103, 3, 7, 8, 3), 9, 9, 9, 0xEE, 0xEE, 0xEE];
        var (program, _) = Open(Font(true, [], made, Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray());
        var subsetter = new FontSubsetter(program);
        _ = Add(subsetter, 3, "b");
        _ = Add(subsetter, 1, "a");

        var result = subsetter.Finish();

        result.Glyphs.Should().Equal(0, 3, 1, 2);
        Open(result.Program.ToArray()).Program.Glyphs!.DataOf(2).ToArray().Should()
            .Equal([.. Words(-1, 1, 2, 3, 4, 0x0228, 3, 0x0505, 0x4000, 0x1103, 1, 7, 8, 3), 9, 9, 9, 0]);
    }

    [Theory]
    [InlineData("FFFF0000000000010001" + "0020" + "0063" + "0000" + "0000" + "0002" + "0000", "FFFF0000000000010001" + "0000" + "0001" + "0000")]
    [InlineData("FFFF0000000000010001" + "0020" + "0002" + "0000" + "0000" + "0063" + "0000", "FFFF0000000000010001" + "0000" + "0001" + "0000")]
    [InlineData("FFFF0000000000010001" + "0020" + "0002" + "0000" + "0000", "FFFF0000000000010001" + "0000" + "0001" + "0000")]
    [InlineData("FFFF0000000000010001" + "0100" + "0002" + "0000" + "0009" + "11", "FFFF0000000000010001" + "0000" + "0001" + "0000")]
    [InlineData("FFFF0000000000010001" + "0100" + "0002" + "0000", "FFFF0000000000010001" + "0000" + "0001" + "0000")]
    [InlineData("FFFF0000000000010001" + "0000" + "0063" + "0000", "")]
    [InlineData("FFFF0000000000010001" + "00", "")]
    public void What_a_composite_glyph_cannot_have_is_left_out(string made, string written)
    {
        var (program, _) = Open(Font(true, [], Convert.FromHexString(made), Simple(1, 2, 3, 4)).ToArray());
        var subsetter = new FontSubsetter(program);
        _ = Add(subsetter, 2, "b");
        _ = Add(subsetter, 1, "a");

        var (subset, diagnostics) = Open(subsetter.Finish().Program.ToArray());

        Convert.ToHexString(subset.Glyphs!.DataOf(2).Span).Should().Be(written);
        _ = new GlyfComponents(subset.Glyphs);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_glyph_that_closes_a_cycle_is_empty()
    {
        var (program, diagnostics) = Open(Font(true, [], Made(2, 3), Made(1), Simple(1, 2, 3, 4)).ToArray());
        var subsetter = new FontSubsetter(program);
        _ = Add(subsetter, 1, "a");

        var (subset, _) = Open(subsetter.Finish().Program.ToArray());

        Enumerable.Range(0, 4).Select(number => subset.BoxOf(number) is null).Should().Equal(true, false, true, false);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.FontProgramCompositeCycle);
    }

    [Theory]
    [InlineData(4096, false)]
    [InlineData(4100, true)]
    public void A_long_glyph_that_stands_for_two_texts_is_written_once(int length, bool isReferred)
    {
        byte[] glyph = [.. Simple(1, 2, 3, 4), .. Enumerable.Repeat((byte)7, length - 12)];
        var subsetter = new FontSubsetter(Open(Font(true, [], glyph).ToArray()).Program);
        _ = Add(subsetter, 1, "a");
        _ = Add(subsetter, 1, "b");

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        subset.Glyphs!.DataOf(1).ToArray().Should().Equal(glyph);
        subset.Glyphs.DataOf(2).ToArray().Should().Equal(isReferred ? Words(-1, 1, 2, 3, 4, 0x0202, 1, 0) : glyph);
        subset.BoxOf(2).Should().Be(new PdfRectangle(1, 2, 3, 4));
        (subset.LoadTable(FontTag.Maxp).Span.UInt16At(28), subset.LoadTable(FontTag.Maxp).Span.UInt16At(30)).Should().Be(isReferred ? (1, 1) : (0, 0));
    }

    [Fact]
    public void A_glyph_that_stands_for_many_texts_is_written_again_as_far_as_a_megabyte()
    {
        byte[] glyph = [.. Simple(1, 2, 3, 4), .. Enumerable.Repeat((byte)7, 4084)];
        var font = Font(true, [], glyph).With("maxp", Words(1, 0, 2, 60, 3, 50, 2, 0, 0, 0, 0, 0, 0, 0, 0, 65_535));
        var subsetter = new FontSubsetter(Open(font.ToArray()).Program);

        for (var i = 0; i < 2_000; i++)
        {
            _ = Add(subsetter, 1, $"{i}");
        }

        var (subset, diagnostics) = Open(subsetter.Finish().Program.ToArray());

        Enumerable.Range(1, 2_000).Count(number => subset.Glyphs!.LengthOf(number) == 4096).Should().Be(1 + 256);
        Enumerable.Range(1, 2_000).Select(subset.BoxOf).Should().OnlyContain(box => box == new PdfRectangle(1, 2, 3, 4));
        var counts = subset.LoadTable(FontTag.Maxp).Span;
        (counts.UInt16At(10), counts.UInt16At(12)).Should().Be((60, 3), "a glyph made of another has its points and its contours");
        (counts.UInt16At(14), counts.UInt16At(30)).Should().Be((2, 65_535), "a glyph has two zones, and the depth is as much as may be said");
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_table_the_font_s_end_cuts_is_told_once_however_often_a_subset_is_written()
    {
        var font = TestFonts.Read(TestFonts.NotoSansLatin);
        var (program, diagnostics) = Open(font[..(font.Length / 2)]);
        var subsetter = new FontSubsetter(program);
        _ = Add(subsetter, 1, "a");

        _ = subsetter.Finish();
        _ = subsetter.Finish();

        diagnostics.Select(entry => entry.Message).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(131_070, 0)]
    [InlineData(131_072, 1)]
    public void The_offsets_are_long_where_short_ones_do_not_reach(int length, int format)
    {
        byte[] glyph = [.. Simple(1, 2, 3, 4), .. new byte[length - 12]];
        var subsetter = new FontSubsetter(Open(Font(true, [], glyph).ToArray()).Program);
        _ = Add(subsetter, 1, "a");

        var (subset, diagnostics) = Open(subsetter.Finish().Program.ToArray());

        subset.LoadTable(FontTag.Head).Span.UInt16At(50).Should().Be(format);
        subset.Glyphs!.DataOf(1).Length.Should().Be(length);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(new[] { 500, 600, 600, 600 }, 2)]
    [InlineData(new[] { 600, 600, 600, 600 }, 1)]
    [InlineData(new[] { 600, 600, 600, 500 }, 4)]
    public void Glyphs_that_end_the_font_with_one_advance_state_it_once(int[] advances, int metrics)
    {
        var font = Font(true, [], [], [], []).With("hhea", Hhea(4)).With("hmtx", [.. advances.SelectMany((advance, i) => Words(advance, i))]);
        var subsetter = new FontSubsetter(Open(font.ToArray()).Program);
        _ = (Add(subsetter, 1, "a"), Add(subsetter, 2, "b"), Add(subsetter, 3, "c"));

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        Enumerable.Range(0, 4).Select(subset.AdvanceOf).Should().Equal(advances);
        Enumerable.Range(0, 4).Select(subset.BearingOf).Should().Equal(0, 1, 2, 3);
        subset.LoadTable(FontTag.Hhea).Span.UInt16At(34).Should().Be(metrics);
    }

    [Fact]
    public void Every_table_is_on_four_bytes_in_the_order_of_its_tag_and_the_whole_sums_up()
    {
        var source = Sound().With("cvt ", [1, 2, 3]).With("fpgm", [4]).With("prep", [5, 6]).With("GSUB", [7]).With("kern", [8]);
        var subsetter = new FontSubsetter(Open(source.ToArray()).Program);
        var font = subsetter.Finish().Program.ToArray();
        var subset = Open(font).Program;

        var tags = subset.Tables.ToArray().Select(table => table.Tag).ToArray();
        tags.Should().BeInAscendingOrder().And.Equal(
            FontTag.Os2, FontTag.Cmap, FontTag.Cvt, FontTag.Fpgm, FontTag.Glyf, FontTag.Head, FontTag.Hhea, FontTag.Hmtx, FontTag.Loca, FontTag.Maxp, FontTag.Name, FontTag.Post, FontTag.Prep);
        subset.Tables.ToArray().Should().OnlyContain(table => table.Offset % 4 == 0);
        subset.LoadTable(FontTag.Cvt).ToArray().Should().Equal(1, 2, 3);
        Convert.ToHexString(font.AsSpan(4, 8)).Should().Be("000D008000030050");

        var sum = 0u;
        for (var at = 0; at < font.Length; at += 4)
        {
            sum += BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(at));
        }

        sum.Should().Be(0xB1B0AFBA);
    }

    [Fact]
    public void A_font_that_states_no_style_nor_name_has_a_subset_all_the_same()
    {
        var font = Font(true, [], Simple(1, 2, 3, 4)).Without("OS/2").Without("name").Without("post");
        var subsetter = new FontSubsetter(Open(font.ToArray()).Program);
        _ = Add(subsetter, 1, "a");

        var (subset, diagnostics) = Open(subsetter.Finish().Program.ToArray());

        var face = subset.ReadFace();
        (face.Weight, face.Width, face.Permissions.Embedding).Should().Be((PdfFontWeight.Regular, PdfFontWidth.Normal, PdfFontEmbedding.Installable));
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(65_534, 0, true)]
    [InlineData(65_533, 1, true)]
    [InlineData(65_534, 1, false)]
    public void A_subset_takes_no_more_glyphs_than_a_font_holds_those_they_are_made_of_among_them(int alone, int composites, bool isWhole)
    {
        // Glyph 1 is made of glyph 2, which nothing else shows; glyph 3 stands for every text.
        var subsetter = new FontSubsetter(Open(Font(true, [], Made(2), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray()).Program);

        for (var i = 0; i < alone - (2 * composites) + (isWhole ? 0 : 1); i++)
        {
            subsetter.TryAdd(3, $"{i}", out _).Should().BeTrue();
        }

        for (var i = 0; i < composites; i++)
        {
            subsetter.TryAdd(1, "x", out var number).Should().Be(isWhole);
            (number > 0).Should().Be(isWhole);
        }

        if (isWhole)
        {
            subsetter.TryAdd(3, "one more", out _).Should().Be(composites > 0);
        }

        subsetter.TryAdd(3, "0", out var known).Should().Be(alone > 0);
        known.Should().Be(1, "what has a number keeps it");
        Open(subsetter.Finish().Program.ToArray()).Program.GlyphCount.Should().BeLessThanOrEqualTo(65_535);
    }

    [Fact]
    public void Glyphs_that_share_their_data_are_written_no_longer_than_glyf_is()
    {
        // Every other glyph has the whole table, 100,000 bytes; those between go back, and have what follows their start.
        const int Glyphs = 2_000;
        byte[] table = [.. Simple(1, 2, 3, 4), .. new byte[99_988]];
        var places = Enumerable.Range(0, Glyphs + 1).Select(i => i % 2 == 0 ? 0L : table.Length);
        var (program, diagnostics) = Open(Font(true, [.. Enumerable.Repeat<byte[]>([], Glyphs)]).With("glyf", table).With("loca", Longs([.. places])).ToArray());
        var subsetter = new FontSubsetter(program);

        for (var glyph = 1; glyph < Glyphs; glyph++)
        {
            _ = Add(subsetter, glyph, "x");
        }

        subsetter.Finish().Program.Length.Should().BeLessThan(300_000);
        diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.FontProgramGlyphMalformed && entry.Message.Contains(GlyfTable.SharedData));
    }

    [Fact]
    public void A_subset_that_is_full_takes_no_new_pair_even_one_there_is_room_for()
    {
        // Glyph 1 is made of glyph 2, and needs two numbers where one is left; glyph 2 would need that one alone.
        var subsetter = new FontSubsetter(Open(Font(true, [], Made(2), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray()).Program);

        for (var i = 0; i < 65_533; i++)
        {
            subsetter.TryAdd(3, $"{i}", out _).Should().BeTrue();
        }

        subsetter.TryAdd(1, "x", out _).Should().BeFalse();
        subsetter.TryAdd(2, "one more", out var number).Should().BeFalse();
        number.Should().Be(0);
    }

    [Fact]
    public void A_glyph_drawn_after_one_made_of_it_is_counted_once()
    {
        var subsetter = new FontSubsetter(Open(Font(true, [], Made(2), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray()).Program);
        _ = (Add(subsetter, 1, "x"), Add(subsetter, 2, "y"));

        for (var i = 0; i < 65_532; i++)
        {
            subsetter.TryAdd(3, $"{i}", out _).Should().BeTrue();
        }

        subsetter.TryAdd(3, "one more", out _).Should().BeFalse();
        subsetter.Finish().Glyphs.Should().HaveCount(65_535);
    }

    [Theory]
    [InlineData("0", 65_534)] // Made of .notdef, which has its number.
    [InlineData("1", 65_534)] // Made of itself.
    [InlineData("3", 65_534)] // Made of the glyph that stands for every text.
    [InlineData("2", 65_533)]
    [InlineData("2 2", 65_533)]
    public void What_a_glyph_is_made_of_takes_a_number_where_it_has_none(string parts, int others)
    {
        var made = Made([.. parts.Split(' ').Select(part => int.Parse(part, CultureInfo.InvariantCulture))]);
        var subsetter = new FontSubsetter(Open(Font(true, Simple(0, 0, 1, 1), made, Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray()).Program);
        subsetter.TryAdd(3, "first", out _).Should().BeTrue();
        subsetter.TryAdd(1, "x", out _).Should().BeTrue();

        for (var i = 0; i < others - 2; i++)
        {
            subsetter.TryAdd(3, $"{i}", out _).Should().BeTrue();
        }

        var (written, count) = (subsetter.Finish(), subsetter.Count);

        written.Glyphs.Should().HaveCount(others == 65_534 ? count : count + 1);
        subsetter.TryAdd(3, "one more", out _).Should().Be(written.Glyphs.Count < 65_535);
        subsetter.TryAdd(3, "and another", out _).Should().BeFalse();
    }

    [Fact]
    public void Two_glyphs_made_of_one_count_it_once()
    {
        var subsetter = new FontSubsetter(Open(Font(true, [], Made(3), Made(3), Simple(1, 2, 3, 4), Simple(5, 6, 7, 8)).ToArray()).Program);
        _ = (Add(subsetter, 1, "x"), Add(subsetter, 2, "y"));

        for (var i = 0; i < 65_531; i++)
        {
            subsetter.TryAdd(4, $"{i}", out _).Should().BeTrue();
        }

        subsetter.TryAdd(4, "one more", out _).Should().BeFalse();
    }

    [Fact]
    public void A_part_just_past_the_last_glyph_is_left_out()
    {
        var subsetter = new FontSubsetter(Open(Font(true, [], Made(2, 3), Simple(1, 2, 3, 4)).ToArray()).Program);
        _ = Add(subsetter, 1, "x");

        subsetter.Finish().Glyphs.Should().Equal(0, 1, 2);
    }

    [Fact]
    public void Instructions_that_follow_a_part_cut_short_are_none()
    {
        // The first part says that others follow, and instructions after them; the second ends after its glyph.
        byte[] cut = [.. Words(-1, 0, 0, 1, 1, 0x120, 2, 0), .. Words(0, 2)];
        var subsetter = new FontSubsetter(Open(Font(true, [], cut, Simple(1, 2, 3, 4)).ToArray()).Program);
        _ = Add(subsetter, 1, "x");

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        subset.Glyphs!.DataOf(1).ToArray().Should().Equal(Words(-1, 0, 0, 1, 1, 0, 2, 0));
    }

    [Fact]
    public void A_font_of_blanks_alone_has_an_outline_table_that_is_not_empty()
    {
        var subsetter = new FontSubsetter(Open(FontFile.Sound().ToArray()).Program);
        _ = Add(subsetter, 1, "x");

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        subset.LoadTable(FontTag.Glyf).ToArray().Should().Equal(0, 0);
        subset.LoadTable(FontTag.Os2).ToArray().Should().Equal(FontFile.Os2());
    }

    [Fact]
    public void Glyphs_that_share_the_whole_table_are_written_to_the_last_byte_there_may_be()
    {
        // Glyphs 0, 2 and 4 each have the whole table, which twice is as much as a sound font has: the third is the last written, and glyph 5 has nothing to lose.
        byte[] glyph = [.. Simple(1, 2, 3, 4), .. new byte[GlyfTable.MaxUnendedLength - 12]];
        var font = Font(true, glyph, [], [], [], [], []).With("loca", FontFile.Longs(0, glyph.Length, 0, glyph.Length, 0, glyph.Length, glyph.Length));
        var (program, diagnostics) = Open(font.ToArray());
        var subsetter = new FontSubsetter(program);
        _ = (Add(subsetter, 2, "x"), Add(subsetter, 4, "y"), Add(subsetter, 5, "z"));

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        Enumerable.Range(0, 4).Select(subset.Glyphs!.LengthOf).Should().Equal(glyph.Length, glyph.Length, glyph.Length, 0);
        diagnostics.Should().NotContain(entry => entry.Message.Contains(GlyfTable.SharedData));
    }

    [Fact]
    public void Names_as_long_as_their_table_places_are_kept()
    {
        var long1 = new string('a', 20_000);
        var table = Name((3, 1, 0x409, 0, long1), (3, 1, 0x409, 5, long1[..12_768]));
        FontNames.Reduce(table).Should().HaveCount(6 + 12 + 40_000);

        // The second a byte shorter, they are 65,535 bytes.
        (table[6 + 12 + 8], table[6 + 12 + 9]) = (25_535 >> 8, 25_535 & 0xFF);
        FontNames.Reduce(table).Should().HaveCount(6 + 24 + 65_535);
    }

    [Fact]
    public void Names_that_are_cut_or_have_no_room_together_are_left_out()
    {
        var table = Name((3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 6, "Test-Regular"));
        FontNames.Reduce(table.AsSpan(0, table.Length - 1)).Should().Equal(Name((3, 1, 0x409, 1, "Test")));

        var long1 = new string('a', 20_000);
        FontNames.Reduce(Name((3, 1, 0x409, 0, long1), (3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 5, long1[..12_763]), (3, 1, 0x409, 6, "T")))
            .Should().Equal(Name((3, 1, 0x409, 0, long1), (3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 5, long1[..12_763])));
    }

    [Fact]
    public void A_name_table_keeps_the_seven_names_it_has_in_american_english_for_windows()
    {
        byte[] table = Name(
            (1, 0, 0, 1, "Mac"), (3, 1, 0x40C, 1, "French"), (3, 1, 0x409, 6, "Test-Regular"), (3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 1, "Second"),
            (3, 1, 0x409, 7, "Trademark"), (3, 0, 0x409, 2, "Symbol"));

        FontNames.Reduce(table).Should().Equal(Name((3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 6, "Test-Regular")));
        FontNames.Reduce([]).Should().Equal(Words(0, 0, 6));
        FontNames.Reduce(table.AsSpan(0, table.Length - 10)).Should().Equal(Name((3, 1, 0x409, 1, "Test"), (3, 1, 0x409, 6, "Test-Regular")), "what is cut is not kept");
    }

    private static int Add(FontSubsetter subsetter, int glyph, string text)
    {
        subsetter.TryAdd(glyph, text, out var number).Should().BeTrue();
        return number;
    }

    private static List<int> Parts(PdfFontProgram program, int glyph)
    {
        var parts = new List<int>();
        var reader = new GlyfComponentReader(program.Glyphs!.DataOf(glyph).Span);

        while (reader.Next(out var part))
        {
            parts.Add(part.Glyph);
        }

        return parts;
    }
}
