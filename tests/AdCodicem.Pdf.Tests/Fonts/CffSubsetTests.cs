using System.Buffers;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.CffFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>The CFF program a subset writes: keyed by CIDs, each glyph drawing what its source does.</summary>
public class CffSubsetTests
{
    [Theory]
    [InlineData(TestFonts.NotoSansCjk)]
    [InlineData(TestFonts.Stix)]
    public void A_glyph_of_the_subset_draws_what_its_source_does(string file)
    {
        var source = Open(TestFonts.Read(file)).Program;
        var (result, subset) = Subset(source, [.. Enumerable.Range(1, source.GlyphCount - 1).Where(glyph => glyph % 3 == 0)]);

        result.IsCff.Should().BeTrue();
        subset.GlyphCount.Should().Be(result.Glyphs.Count);
        subset.UnitsPerEm.Should().Be(source.UnitsPerEm);
        subset.Cff!.IsKeyedByCid.Should().BeTrue();
        subset.Cff.Name.Should().Be(source.Cff!.Name);
        subset.Cff.BoundingBox.Should().Be(source.Cff.BoundingBox);
        result.Program.Length.Should().BeLessThan(source.LoadTable(FontTag.Cff).Length);

        for (var number = 0; number < subset.GlyphCount; number++)
        {
            subset.Cff.CharacterOf(number).Should().Be(number);
            subset.RunCharstring(number).Should().Be(source.RunCharstring(result.Glyphs[number]));
            Drawn(subset, number).Should().Equal(Drawn(source, result.Glyphs[number]));
            subset.Cff.CharStrings[number].ToArray().Should().Equal(source.Cff.CharStrings[result.Glyphs[number]].ToArray(), "a charstring is copied");
        }
    }

    [Fact]
    public void Subroutines_no_glyph_calls_are_a_return_alone_and_none_is_moved()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("-107 callsubr -106 callgsubr endchar"), Code("-106 callsubr endchar")],
            Local = [[Code("1 hmoveto 5 hlineto return"), Code("2 hmoveto return"), Code("3 hmoveto return")]],
            Global = [Code("7 hlineto return"), Code("8 vlineto return")],
        };

        var (_, subset) = Subset(Open(file.ToArray()).Program, 1);

        Objects(subset.Cff!.FontDicts[0].Subroutines).Should().Equal(Convert.ToHexString(file.Local[0][0]), "0B", "0B");
        Objects(subset.Cff.GlobalSubroutines).Should().Equal("0B", Convert.ToHexString(file.Global[1]));
    }

    [Fact]
    public void Subroutines_are_left_out_whole_where_no_glyph_calls_one()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("-107 callsubr endchar"), Code("9 endchar")], Local = [[Code("return")]], Global = [Code("return")] };

        var (_, subset) = Subset(Open(file.ToArray()).Program, 2);

        (subset.Cff!.FontDicts[0].Subroutines.Count, subset.Cff.GlobalSubroutines.Count, subset.AdvanceOf(1)).Should().Be((0, 0, 609));
    }

    [Theory]
    [InlineData(1000, "")]
    [InlineData(2048, "0C07")]
    public void The_scale_of_a_font_keyed_by_names_stays_in_its_top_dict(int unitsPerEm, string code)
    {
        // 0.00048828125 0 0 0.00048828125 0 0
        var file = new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto 1 1 rlineto endchar")], Top = code.Length == 0 ? [] : [.. Real, 139, 139, .. Real, 139, 139, 12, 7] };

        var (result, subset) = Subset(Open(file.ToArray()).Program, 1);

        subset.UnitsPerEm.Should().Be(unitsPerEm);
        subset.Cff!.Matrix.Length.Should().Be(unitsPerEm == 1000 ? 0 : 6);
        subset.Cff.FontDicts.Should().ContainSingle().Which.Matrix.Length.Should().Be(0);

        // The Font DICT's name is followed by the place of its Private DICT, a number: by no matrix, not even one without its numbers.
        var written = result.Program.Span;
        written[written.IndexOf([(byte)12, (byte)38]) + 2].Should().Be(29);
    }

    [Fact]
    public void A_long_glyph_that_stands_for_many_texts_is_a_subroutine_each_of_them_calls()
    {
        // The first global subroutine is called, and the second is free; the third glyph's charstring finds a place after the last.
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Long(3_000, 1, "-107 callgsubr"), Long(100, 2), Long(64, 3)],
            Global = [Code("7 hlineto return"), Code("return")],
        };
        var (program, diagnostics) = Open(file.ToArray());

        var (result, subset) = Repeated(program, 500, once: 0, 1, 2, 3);

        var globals = subset.Cff!.GlobalSubroutines;
        Objects(globals).Should().Equal(new[] { file.Global[0], file.Glyphs[1], file.Glyphs[2] }.Select(Convert.ToHexString));
        subset.Cff.CharStrings[1].ToArray().Should().Equal(33, 29);
        subset.Cff.CharStrings[3].ToArray().Should().Equal(file.Glyphs[3], "a short one is written each time");
        AssertDrawn(program, subset, result);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(1_238, true)]
    [InlineData(1_239, false)]
    public void A_glyph_is_no_subroutine_where_it_would_change_what_a_call_adds_to_its_number(int called, bool isShared)
    {
        var calls = string.Concat(Enumerable.Range(0, called).Select(i => $"{i - 107} callgsubr "));
        var file = new CffFile { Glyphs = [Code("endchar"), Code(calls + "endchar"), Long(1_000, 1)], Global = [.. Enumerable.Repeat(Code("return"), called)] };
        var (program, diagnostics) = Open(file.ToArray());

        var (result, subset) = Repeated(program, 5, once: 0, 2);
        var (all, whole) = Repeated(program, 5, once: 1, 2);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(1, "none of the font's is called");
        whole.Cff!.GlobalSubroutines.Count.Should().Be(1_239);
        whole.Cff.CharStrings[1].Length.Should().Be(isShared ? 3 : 1_000);
        AssertDrawn(program, subset, result);
        AssertDrawn(program, whole, all);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(9, true)]
    [InlineData(10, false)]
    public void A_glyph_whose_calls_are_as_deep_as_may_be_is_no_subroutine(int depth, bool isShared)
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Long(1_000, 1, "-107 callsubr")],
            Local = [[.. Enumerable.Range(1, depth - 1).Select(i => Code($"{i - 107} callsubr return")), Code("return")]],
        };
        var (program, _) = Open(file.ToArray());
        program.RunCharstring(1).Depth.Should().Be(depth);

        var (result, subset) = Repeated(program, 3, once: 0, 1);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(isShared ? 1 : 0);
        AssertDrawn(program, subset, result);
    }

    [Fact]
    public void A_long_glyph_that_can_be_no_subroutine_is_repeated_as_far_as_a_font_may_be_long()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Long(60_000, 1, "-107 callsubr"), Long(5_000, 1), Long(64, 3)],
            Local = [[.. Enumerable.Range(1, 9).Select(i => Code($"{i - 107} callsubr return")), Code("return")]],
        };
        var (program, diagnostics) = OpenUnder(PdfReaderLimits.Default with { MaxFontLength = 1 << 20 }, file.ToArray());

        var (result, subset) = Repeated(program, 600, once: 0, 1, 2, 3);

        var empty = Enumerable.Range(1, 1_800).Where(number => subset.BoxOf(number) is null).ToList();
        empty.Should().HaveCount(600 - 18, "one is its own and seventeen are repeated").And.OnlyContain(number => result.Glyphs[number] == 1, "the others take no room");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
    }

    [Fact]
    public void More_glyphs_than_a_call_of_one_size_reaches_are_subroutines_where_the_font_calls_none()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), .. Enumerable.Range(0, 1_240).Select(i => Long(65 + (i % 2), 1 + (i % 7)))], OffsetSize = 4, Global = [Code("return")] };
        var (program, diagnostics) = Open(file.ToArray());

        var (result, subset) = Repeated(program, 3, once: 0, [.. Enumerable.Range(1, 1_240)]);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(1_240);
        subset.Cff.CharStrings[1].Length.Should().BeLessThan(5);
        AssertDrawn(program, subset, result);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_glyph_that_calls_a_subroutine_there_was_no_room_for_is_not_put_in_its_place()
    {
        // The two glyphs have the same bytes, more than half of what the font has: the second, and the subroutines, find no room.
        byte[] data = [.. Code("-107 callgsubr 0 hmoveto 1 1 rlineto endchar"), .. new byte[1_100_000]];
        byte[] glyphs = [.. FontFile.Words(4), 4, .. new[] { 1, data.Length + 1, 1, data.Length + 1, 1 }.SelectMany(offset => FontFile.Longs(offset)), .. data];
        byte[] Start(int at) => [1, 0, 4, 4, .. Index([[65]]), .. Index([Entry(17, at)]), .. Index([]), .. Index([.. Enumerable.Repeat(Code("return"), 40_000)])];
        var (program, diagnostics) = Open([.. Start(Start(0).Length), .. glyphs]);

        var (_, subset) = Repeated(program, 3, once: 0, 1, 2, 3);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(0);
        diagnostics.Should().Contain(entry => entry.Message.Contains("has no room for"));
    }

    [Fact]
    public void Glyphs_that_run_too_much_together_are_kept_whole_with_every_subroutine()
    {
        // Each glyph runs 5,000 bytes in 50 operators, of the 102,400 and the font's length that 100 operators a glyph give a subset.
        const int Glyphs = 200;
        var line = string.Concat(Enumerable.Repeat("1 ", 48));
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("0 hmoveto 1 hlineto endchar"), Code("0 hmoveto -107 callsubr endchar"), .. Enumerable.Range(0, Glyphs).Select(i => Code($"{i} hmoveto -107 callsubr endchar")), Code("50 0 0 65 193 endchar")],
            Set = [0, 0, 34, 0, 124, .. Enumerable.Range(200, Glyphs + 1).SelectMany(name => new[] { (byte)(name >> 8), (byte)name })],
            Local = [[Code(string.Concat(Enumerable.Repeat(line + "hlineto ", 100)) + "return"), Code("1 hlineto return")]],
        };
        var limits = PdfReaderLimits.Default with { MaxCharstringOperations = 110 };
        var (few, _) = OpenUnder(limits, file.ToArray());
        var (many, diagnostics) = OpenUnder(limits, file.ToArray());

        var (_, small) = Subset(few, 3, 4);
        var (result, subset) = Subset(many, [.. Enumerable.Range(3, Glyphs)]);

        small.Cff!.FontDicts[0].Subroutines[1].ToArray().Should().Equal(Code("return"));
        subset.Cff!.FontDicts[0].Subroutines[1].ToArray().Should().Equal(file.Local[0][1]);
        AssertDrawn(many, subset, result);
        diagnostics.Should().BeEmpty();

        var (_, composed) = Subset(many, [.. Enumerable.Range(3, Glyphs + 1)]);

        composed.RunCharstring(Glyphs + 1).Should().Be(new CharstringResult(650, null, CharstringFault.None));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitCharstringOperations);
    }

    [Fact]
    public void A_component_that_draws_before_it_moves_starts_where_it_is_placed()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("10 20 rlineto 5 hlineto endchar"), Code("7 8 rlineto endchar"), Code("50 100 200 65 193 endchar")], Set = [0, 0, 34, 0, 124, 0, 200] };
        var (program, diagnostics) = Open(file.ToArray());

        var (_, subset) = Subset(program, 3);

        Convert.ToHexString(subset.Cff!.CharStrings[1].Span).Should().Be("BD8B8B15959F05908B05E0F7481592930 50E".Replace(" ", "", StringComparison.Ordinal), "a width, then a move, two lines, a move and a line");
        subset.AdvanceOf(1).Should().Be(650);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Private_dicts_that_share_their_subroutines_share_them_in_the_subset()
    {
        // 200 Font DICTs, each with a Private DICT of its own, whose subroutines are one INDEX of 60,000.
        const int Dicts = 200;
        byte[] glyphs = Index([.. Enumerable.Range(0, Dicts).Select(i => Code($"{i - 32768} callsubr endchar"))]);
        byte[] select = [0, .. Enumerable.Range(0, Dicts).Select(i => (byte)i)];
        byte[] subroutines = Index([.. Enumerable.Range(0, 60_000).Select(i => i < Dicts ? Code($"{i} 1 rmoveto 2 hlineto return") : [])]);

        byte[] Build(int glyphsAt)
        {
            var dictsAt = glyphsAt + glyphs.Length + select.Length;
            var privatesAt = dictsAt + Index([.. Enumerable.Repeat(Entry(18, 6, 0), Dicts)]).Length;
            byte[] dicts = Index([.. Enumerable.Range(0, Dicts).Select(i => Entry(18, 6, privatesAt + (6 * i)))]);
            byte[] top = [.. Entry(0x0C1E, 1, 2, 0), .. Entry(17, glyphsAt), .. Entry(0x0C24, dictsAt), .. Entry(0x0C25, glyphsAt + glyphs.Length)];
            byte[] start = [1, 0, 4, 4, .. Index([[65]]), .. Index([top]), .. Index([]), .. Index([])];
            return glyphsAt == 0 ? start : [.. start, .. glyphs, .. select, .. dicts, .. Enumerable.Range(0, Dicts).SelectMany(i => Entry(19, 6 * (Dicts - i))), .. subroutines];
        }

        var (source, diagnostics) = Open(Build(Build(0).Length));
        source.BoxOf(7).Should().Be(new PdfRectangle(7, 1, 9, 1));

        var (result, subset) = Subset(source, [.. Enumerable.Range(1, Dicts - 1)]);

        AssertDrawn(source, subset, result);
        result.Program.Length.Should().BeLessThan(300_000);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Font_dicts_of_several_scales_keep_theirs()
    {
        // Within an sfnt of 1,000 units an em, a Font DICT of 2,048 and one of 1,000: the first is the one the font's scale is taken from.
        byte[] half = [.. Real, 139, 139, .. Real, 139, 139, 12, 7];
        byte[] thousandth = [30, 0x0A, 0x00, 0x1F, 139, 139, 30, 0x0A, 0x00, 0x1F, 139, 139, 12, 7];
        byte[] glyphs = Index([Code("endchar"), Code("endchar")]);

        byte[] Build(int glyphsAt, bool isOne)
        {
            var dictsAt = glyphsAt + glyphs.Length + 3;
            byte[] top = [.. Entry(0x0C1E, 1, 2, 0), .. Entry(17, glyphsAt), .. Entry(0x0C24, dictsAt), .. Entry(0x0C25, glyphsAt + glyphs.Length)];
            byte[] start = [1, 0, 4, 4, .. Index([[65]]), .. Index([top]), .. Index([]), .. Index([])];
            return glyphsAt == 0 ? start : [.. start, .. glyphs, 0, 0, 1, .. Index([half, isOne ? half : thousandth])];
        }

        PdfFontProgram Of(bool isOne) => Open(FontFile.Sound().Without("glyf").Without("loca").With("head", FontFile.Head(1000)).With("CFF ", Build(Build(0, isOne).Length, isOne)).ToArray(0x4F54544F)).Program;

        var (_, several) = Subset(Of(isOne: false), 1);
        var (_, one) = Subset(Of(isOne: true), 1);

        several.Cff!.Matrix.Length.Should().Be(0);
        several.Cff.FontDicts.Select(dict => dict.Matrix.Span[0]).Should().Equal(0.00048828125, 0.001);
        one.Cff!.Matrix.ToArray().Should().Equal(0.001, 0, 0, 0.001, 0, 0);
        one.Cff.FontDicts.Should().OnlyContain(dict => dict.Matrix.Length == 0);
    }

    [Theory]
    [InlineData(0, 0.015625, 0.015625, 0.015625, 0, 0)] // One for all, which FreeType would not see where it was.
    [InlineData(0, 0.015625, 0.03125, 0, 0.015625, 0.03125)]
    [InlineData(0.001, 0.5, 0.5, 0.001, 0.5, 0.5)]
    [InlineData(0.001, 1, 1, 0.001, 1, 1)]
    [InlineData(0, 1, 1, 0, 0, 0)] // A thousandth is meant.
    public void The_matrices_of_a_font_keyed_by_cids_are_kept(double top, double first, double second, double topKept, double firstKept, double secondKept)
    {
        static double[] Of(double scale) => scale == 0 ? [] : [scale, 0, 0, scale, 0, 0];
        var (source, diagnostics) = Open(Keyed(Of(top), Of(first), Of(second)));
        source.Cff!.FontDicts.Should().HaveCount(2);

        var (_, subset) = Subset(source, 1);

        subset.Cff!.Matrix.ToArray().Should().Equal(Of(topKept));
        subset.Cff.FontDicts[0].Matrix.ToArray().Should().Equal(Of(firstKept));
        subset.Cff.FontDicts[1].Matrix.ToArray().Should().Equal(Of(secondKept));
        subset.UnitsPerEm.Should().Be(source.UnitsPerEm);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_scale_of_the_sfnt_around_a_font_keyed_by_cids_is_for_all_its_font_dicts()
    {
        double[] top = [0.001, 0, 0, 0.001, 0, 0];
        double[] half = [0.5, 0, 0, 0.5, 0, 0];
        var font = FontFile.Sound().Without("glyf").Without("loca").With("head", FontFile.Head(1000)).With("CFF ", Keyed(top, half, half));

        var (_, subset) = Subset(Open(font.ToArray(0x4F54544F)).Program, 1);

        subset.Cff!.Matrix.ToArray().Should().Equal(top);
        subset.Cff.FontDicts.Should().OnlyContain(dict => dict.Matrix.Length == 0);
    }

    [Theory]
    [InlineData(0xFF)]
    [InlineData(0xFFFF)]
    [InlineData(0xFF_FFFF)]
    public void An_index_whose_last_offset_needs_one_byte_more_has_it(int length)
    {
        var glyph = new byte[length - 1];
        glyph[0] = 14;

        var (_, subset) = Subset(Open(new CffFile { Glyphs = [Code("endchar"), glyph], OffsetSize = 4 }.ToArray()).Program, 1);

        subset.Cff!.CharStrings[1].Length.Should().Be(length - 1);
        subset.Cff.CharStrings.IsTruncated.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void What_a_font_s_length_and_a_megabyte_leave_is_copied_to_the_last_byte(int more, bool isWhole)
    {
        // Glyphs 0 and 2 have the same bytes: twice their length is that of the font and a megabyte, or a byte or two past it.
        byte[] Font(int length)
        {
            byte[] glyphs = [.. FontFile.Words(3), 4, .. FontFile.Longs(1, length + 1, 1, length + 1), 14, .. new byte[length - 1]];
            byte[] Start(int at) => [1, 0, 4, 4, .. Index([[65]]), .. Index([Entry(17, at)]), .. Index([]), .. Index([])];
            return [.. Start(Start(0).Length), .. glyphs];
        }

        var besides = Font(10).Length - 10;
        var length = besides + (1 << 20) + more;
        var (program, diagnostics) = Open(Font(length));

        var (_, subset) = Subset(program, 2);

        subset.Cff!.CharStrings[1].Length.Should().Be(isWhole ? length : 1);
        diagnostics.Count(entry => entry.Message.Contains("has no room for")).Should().Be(isWhole ? 0 : 1);
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(4, 1)]
    public void What_the_guard_leaves_is_written_to_the_last_byte(int texts, int empty)
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Long(60_000, 1, "-107 callsubr")],
            Local = [[.. Enumerable.Range(1, 9).Select(i => Code($"{i - 107} callsubr return")), Code("return")]],
        };
        var (program, _) = OpenWithin(120_000, file.ToArray());

        var (_, subset) = Repeated(program, texts, once: 0, 1);

        Enumerable.Range(1, texts).Count(number => subset.BoxOf(number) is null).Should().Be(empty);
    }

    [Fact]
    public void Subroutines_that_share_their_bytes_are_written_no_longer_than_the_font_is()
    {
        const int Count = 400;
        byte[] data = [.. Code("return"), .. new byte[100_000]];
        byte[] global = [.. FontFile.Words(Count), 4, .. Enumerable.Range(0, Count + 1).SelectMany(i => FontFile.Longs(i % 2 == 0 ? 1 : data.Length + 1)), .. data];
        byte[] glyphs = Index([Code("endchar"), Code(string.Concat(Enumerable.Range(0, Count).Select(i => $"{i - 107} callgsubr ")) + "endchar")]);
        byte[] Start(int at) => [1, 0, 4, 4, .. Index([[65]]), .. Index([Entry(17, at)]), .. Index([]), .. global];
        var (program, _) = Open([.. Start(Start(0).Length), .. glyphs]);

        var (result, _) = Subset(program, 1);

        result.Program.Length.Should().BeInRange(1_100_000, 1_400_000);
    }

    [Fact]
    public void A_long_glyph_is_no_subroutine_where_there_are_as_many_as_may_be()
    {
        // The first glyph may call any of the 65,535, drawing at random.
        var file = new CffFile { Glyphs = [Code("endchar"), Code("random drop 0 hmoveto 1 hlineto endchar"), Long(1_000, 1)], Global = [.. Enumerable.Repeat(Array.Empty<byte>(), 65_534), Code("return")] };
        var (program, diagnostics) = Open(file.ToArray());

        var (result, subset) = Repeated(program, 3, once: 0, 1, 2);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(65_535);
        AssertDrawn(program, subset, result);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_long_glyph_among_many_subroutines_is_called_by_the_number_they_give_it()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto -1131 callgsubr endchar"), Long(1_000, 1)], Global = [Code("7 hlineto return"), .. Enumerable.Repeat(Code("return"), 1_999)] };
        var (program, _) = Open(file.ToArray());

        var (result, subset) = Repeated(program, 3, once: 0, 1, 2);

        subset.Cff!.CharStrings[2].Length.Should().BeLessThan(5);
        AssertDrawn(program, subset, result);
    }

    [Fact]
    public void A_long_glyph_past_the_guard_is_no_subroutine()
    {
        // How deep its calls go is not known.
        var (program, _) = OpenUnder(PdfReaderLimits.Default with { MaxCharstringOperations = 5 }, new CffFile { Glyphs = [Code("endchar"), Long(1_000, 1)] }.ToArray());

        var (_, subset) = Repeated(program, 3, once: 0, 1);

        subset.Cff!.GlobalSubroutines.Count.Should().Be(0);
        subset.Cff.CharStrings[3].Length.Should().Be(1_000);
    }

    [Fact]
    public void A_glyph_composed_of_two_others_is_not_drawn_in_memory_past_the_room_there_is()
    {
        // The accent is some 4 MB of lines, by subroutines, and the guard leaves 64 KB.
        var line = string.Concat(Enumerable.Repeat("1 ", 48)) + "rlineto ";
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("endchar"), Code("0 hmoveto -106 callsubr endchar"), Code("50 0 0 65 193 endchar")],
            Set = [0, 0, 34, 0, 124, 0, 200],
            Local = [[Code(string.Concat(Enumerable.Repeat(line, 100)) + "return"), Code(string.Concat(Enumerable.Repeat("-107 callsubr ", 600)) + "return")]],
        };
        var (program, _) = OpenWithin(1 << 16, file.ToArray());
        program.RunCharstring(3).Fault.Should().Be(CharstringFault.None);
        var subsetter = new FontSubsetter(program);
        _ = subsetter.TryAdd(3, "a", out _);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = subsetter.Finish();

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(2_000_000);
    }

    [Fact]
    public void How_much_a_subset_may_run_and_write_follows_the_guards()
    {
        var font = new CffFile().ToArray();

        var program = Open(font).Program;
        (program.SubsetWork, program.SubsetRoom).Should().Be((font.Length + (64L << 20), 64 << 20));

        program = OpenUnder(PdfReaderLimits.Unbounded, font).Program;
        (program.SubsetWork, program.SubsetRoom).Should().Be((font.Length + (1024L * int.MaxValue), 1 << 30));
    }

    [Fact]
    public void A_glyph_runs_what_is_left_to_the_last_byte_and_a_kilobyte_whatever_is()
    {
        var font = Open(new CffFile().ToArray()).Program.Cff!;
        var use = new CffSubroutineUse(font, most: 2_000);

        (use.Run(2_000), use.Run(1)).Should().Be((true, false));
        use.Start();
        (use.Run(1_024), use.Run(1)).Should().Be((true, false));
    }

    [Fact]
    public void Each_subset_past_a_guard_is_an_exception_where_the_caller_asked_for_one_and_is_told_once_otherwise()
    {
        var bomb = string.Concat(Enumerable.Repeat("1 ", 48)) + "hlineto ";
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("0 hmoveto -107 callsubr endchar"), Code("0 hmoveto -107 callsubr endchar"), .. Enumerable.Repeat(Code("50 0 0 65 193 endchar"), 40)],
            Set = [0, 0, 34, 0, 124, .. Enumerable.Range(200, 40).SelectMany(name => new[] { (byte)(name >> 8), (byte)name })],
            Local = [[Code(string.Concat(Enumerable.Repeat(bomb, 40)) + "return")]],
        };
        int[] glyphs = [.. Enumerable.Range(3, 40)];

        foreach (var (limits, code) in new[]
        {
            (PdfReaderLimits.Default with { MaxFontLength = 20_000 }, PdfDiagnosticCode.LimitFontLength),
            (PdfReaderLimits.Default with { MaxCharstringOperations = 100 }, PdfDiagnosticCode.LimitCharstringOperations),
        })
        {
            var (throwing, _) = OpenUnder(limits, file.ToArray(), throws: true);
            var write = () => Subset(throwing, glyphs);
            write.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(code);
            write.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(code);

            var (telling, diagnostics) = OpenUnder(limits, file.ToArray());
            _ = (Subset(telling, glyphs), Subset(telling, glyphs));
            diagnostics.Should().ContainSingle().Which.Code.Should().Be(code);
        }
    }

    [Fact]
    public void A_glyph_of_no_byte_ends_all_the_same()
    {
        var (_, subset) = Subset(Open(new CffFile { Glyphs = [Code("endchar"), []] }.ToArray()).Program, 1);

        subset.Cff!.CharStrings[1].ToArray().Should().Equal(Code("endchar"));
        subset.AdvanceOf(1).Should().Be(500);
    }

    [Fact]
    public void Glyphs_composed_of_two_others_are_written_whole_as_far_as_there_is_room()
    {
        // The accent is 4,000 lines, by subroutines, in a few bytes: 300 glyphs composed with it would take 3.6 MB.
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("endchar"), Code("0 hmoveto -106 callsubr endchar"), .. Enumerable.Repeat(Code("50 0 0 65 193 endchar"), 300)],
            Set = [0, 0, 34, 0, 124, .. Enumerable.Range(200, 300).SelectMany(name => new[] { (byte)(name >> 8), (byte)name })],
            Local = [[Code(string.Concat(Enumerable.Repeat("1 2 rlineto ", 100)) + "return"), Code(string.Concat(Enumerable.Repeat("-107 callsubr ", 40)) + "return")]],
        };
        var (program, diagnostics) = OpenUnder(PdfReaderLimits.Default with { MaxFontLength = 1 << 20 }, file.ToArray());

        var (result, subset) = Subset(program, [.. Enumerable.Range(3, 300)]);

        result.Program.Length.Should().BeInRange(1_000_000, 1_100_000);
        subset.BoxOf(1).Should().Be(program.BoxOf(3));
        subset.RunCharstring(300).Should().Be(new CharstringResult(650, null, CharstringFault.None), "a glyph drawn empty keeps its width");
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
    }

    [Fact]
    public void A_glyph_that_takes_all_the_room_there_is_is_not_cut()
    {
        var writer = new CharstringWriter(new ArrayBufferWriter<byte>(), most: 3);

        writer.Move(0, 0);
        writer.IsCut.Should().BeFalse();
        writer.End();
        writer.IsCut.Should().BeTrue();
    }

    [Fact]
    public void A_composed_glyph_is_written_no_further_than_there_is_room()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("endchar"), Code("0 hmoveto -106 callsubr endchar"), Code("50 0 0 65 193 endchar")],
            Set = [0, 0, 34, 0, 124, 0, 200],
            Local = [[Code(string.Concat(Enumerable.Repeat("1 2 rlineto ", 100)) + "return"), Code(string.Concat(Enumerable.Repeat("-107 callsubr ", 40)) + "return")]],
        };
        var output = new ArrayBufferWriter<byte>();

        _ = Open(file.ToArray()).Program.RunCharstring(3, path: new CharstringWriter(output, 100));

        output.WrittenCount.Should().BeInRange(101, 110);
    }

    [Fact]
    public void A_composed_glyph_past_the_guard_is_empty_and_keeps_its_width()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("endchar"), Code("0 hmoveto 1 hlineto 2 hlineto endchar"), Code("50 0 0 65 193 endchar")], Set = [0, 0, 34, 0, 124, 0, 200] };
        var (program, diagnostics) = OpenUnder(PdfReaderLimits.Default with { MaxCharstringOperations = 3 }, file.ToArray());

        var (_, subset) = Subset(program, 3);

        subset.RunCharstring(1).Should().Be(new CharstringResult(650, null, CharstringFault.None));
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitCharstringOperations);
    }

    [Theory]
    [InlineData("*Times New Roman-Bold (1)", "*TimesNewRoman-Bold1")]
    [InlineData("[ ]", "Subset")]
    [InlineData("", "Subset")]
    public void The_name_has_the_characters_a_postscript_name_can(string name, string written)
    {
        var (_, subset) = Subset(Open(new CffFile { Name = name }.ToArray()).Program);

        subset.Cff!.Name.Should().Be(written);
    }

    [Fact]
    public void What_a_private_dict_kept_of_type_1_is_left_out()
    {
        byte[] kept = [.. Entry(6, -10, 0), .. Entry(11, 80), .. Entry(0x0C09, 1), .. Entry(0x0C0E, 1), .. Entry(0x0C11, 1), .. Entry(0x0C12, 1)];
        var file = new CffFile { Private = [.. kept, .. Entry(0x0C0F, 1), .. Entry(0x0C10, 4), .. Entry(0x0C13, 3)] };

        var (_, subset) = Subset(Open(file.ToArray()).Program);

        subset.Cff!.FontDicts[0].Private.ToArray().Should().Equal([.. kept, .. Entry(20, 500), .. Entry(21, 600)]);
    }

    [Fact]
    public void A_font_keyed_by_cids_keeps_the_font_dicts_its_glyphs_have()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("endchar"), Code("endchar"), Code("endchar")],
            Select = [0, 0, 1, 2, 1],
            Widths = [(100, 0), (200, 0), (300, 0)],
            Local = [[], [], []],
        };
        var source = Open(file.ToArray()).Program;

        var (_, subset) = Subset(source, 3, 1);

        subset.Cff!.FontDicts.Select(dict => dict.DefaultWidth).Should().Equal(100, 200);
        Enumerable.Range(0, 3).Select(subset.AdvanceOf).Should().Equal(100, 200, 200);
        Subset(source, 2).Subset.Cff!.FontDicts.Select(dict => dict.DefaultWidth).Should().Equal(100, 300);
    }

    [Fact]
    public void Font_dicts_that_share_a_private_dict_share_it_in_the_subset_with_all_their_subroutines()
    {
        // Two Font DICTs name one Private DICT, and a glyph of each calls a subroutine of its own.
        byte[] glyphs = Index([Code("endchar"), Code("-107 callsubr endchar"), Code("-106 callsubr endchar")]);
        byte[] shared = [.. Entry(20, 500), .. Entry(19, 12), .. Index([Code("1 hmoveto 2 hlineto return"), Code("3 hmoveto 4 hlineto return"), Code("return")])];
        byte[] select = [0, 0, 0, 1];

        byte[] Build(int glyphsAt)
        {
            var dictsAt = glyphsAt + glyphs.Length + select.Length;
            byte[] dicts = Index([Entry(18, 12, 0), Entry(18, 12, 0)]);
            byte[] placed = Index([Entry(18, 12, dictsAt + dicts.Length), Entry(18, 12, dictsAt + dicts.Length)]);
            byte[] top = [.. Entry(0x0C1E, 1, 2, 0), .. Entry(17, glyphsAt), .. Entry(0x0C24, dictsAt), .. Entry(0x0C25, glyphsAt + glyphs.Length)];
            byte[] start = [1, 0, 4, 4, .. Index([[65]]), .. Index([top]), .. Index([]), .. Index([])];
            return glyphsAt == 0 ? start : [.. start, .. glyphs, .. select, .. placed, .. shared];
        }

        var (source, _) = Open(Build(Build(0).Length));
        var (result, subset) = Subset(source, 1, 2);

        subset.Cff!.FontDicts.Should().HaveCount(2);
        Objects(subset.Cff.FontDicts[1].Subroutines).Should().Equal(Objects(source.Cff!.FontDicts[1].Subroutines).Take(2).Append("0B"));
        result.Program.Span.Count((byte)29).Should().BeLessThan(40);
        (subset.BoxOf(1), subset.BoxOf(2)).Should().Be((source.BoxOf(1), source.BoxOf(2)));
    }

    [Theory]
    [InlineData("50 -20 0 65 1 endchar", 650)]
    [InlineData("0 0 65 1 endchar", 500)]
    public void A_glyph_composed_of_two_others_is_drawn_whole(string code, int width)
    {
        // The accent, grave (code 193, identifier 124), and A (code 65, identifier 34).
        var composed = code.Replace("65 1", "65 193", StringComparison.Ordinal);
        var file = new CffFile
        {
            Glyphs =
            [
                Code("endchar"), Code("10 20 hstem 5 7 rmoveto 100.5 hlineto 1 2 3 4 5 6 rrcurveto endchar"), Code("40 700 rmoveto -300 1500 rlineto 7 vlineto endchar"), Code(composed),
            ],
            Set = [0, 0, 34, 0, 124, 0, 200],
        };
        var source = Open(file.ToArray()).Program;

        var (result, subset) = Subset(source, 3);

        result.Glyphs.Should().Equal(0, 3);
        (subset.AdvanceOf(1), subset.BoxOf(1), subset.RunCharstring(1).Base).Should().Be((width, source.BoxOf(3), 0));
        Drawn(subset, 1).Should().Equal(Drawn(source, 3));
    }

    [Theory]
    [InlineData("77 hmoveto 1 rlineto rmoveto", 677, "Operands")]
    [InlineData("1 77 hmoveto 99 callsubr", 601, "Subroutine")]
    public void A_glyph_whose_charstring_has_a_fault_is_empty_and_keeps_its_width(string code, int width, string fault)
    {
        code = code.Replace("77 hmoveto 1", "77 0 hmoveto 1", StringComparison.Ordinal);
        var source = Open(new CffFile { Glyphs = [Code("endchar"), Code(code)] }.ToArray()).Program;
        source.RunCharstring(1).Fault.ToString().Should().Be(fault);

        var (_, subset) = Subset(source, 1);

        subset.RunCharstring(1).Should().Be(new CharstringResult(width, null, CharstringFault.None));
    }

    [Fact]
    public void A_glyph_past_the_guard_is_kept_as_it_is_with_every_subroutine()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("0 hmoveto 1 hlineto 2 hlineto 3 hlineto -106 callsubr endchar")],
            Local = [[Code("return"), Code("9 vlineto return")]],
        };
        var (program, diagnostics) = OpenUnder(PdfReaderLimits.Default with { MaxCharstringOperations = 3 }, file.ToArray());

        var (_, subset) = Subset(program, 1);

        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitCharstringOperations);
        subset.BoxOf(1).Should().Be(new PdfRectangle(0, 0, 6, 9));
    }

    [Fact]
    public void A_glyph_that_stands_for_two_texts_has_its_charstring_twice()
    {
        var subsetter = new FontSubsetter(Open(TestFonts.Read(TestFonts.Stix)).Program);
        subsetter.TryAdd(40, "a", out _).Should().BeTrue();
        subsetter.TryAdd(40, "b", out _).Should().BeTrue();

        var subset = Open(subsetter.Finish().Program.ToArray()).Program;

        subset.Cff!.CharStrings[2].ToArray().Should().Equal(subset.Cff.CharStrings[1].ToArray());
    }

    [Fact]
    public void Charstrings_that_share_their_bytes_are_written_no_longer_than_the_font_is()
    {
        // The offsets go to the end and back, so that every other glyph has the whole of the data.
        const int Glyphs = 400;
        byte[] data = [.. Code("0 hmoveto 1 1 rlineto endchar"), .. new byte[100_000]];
        var offsets = Enumerable.Range(0, Glyphs + 1).SelectMany(i => FontFile.Longs(i % 2 == 0 ? 1 : data.Length + 1));
        byte[] glyphs = [.. FontFile.Words(Glyphs), 4, .. offsets, .. data];
        byte[] Start(int at) => [1, 0, 4, 4, .. Index([[65]]), .. Index([Entry(17, at)]), .. Index([]), .. Index([])];
        var (program, diagnostics) = Open([.. Start(Start(0).Length), .. glyphs]);

        var (result, _) = Subset(program, [.. Enumerable.Range(1, Glyphs - 1)]);

        result.Program.Length.Should().BeInRange(1_100_000, 1_400_000);
        diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.FontProgramGlyphMalformed && entry.Message.Contains("has no room for"));
    }

    [Theory]
    [InlineData(0, "8B")]
    [InlineData(107, "F6")]
    [InlineData(-107, "20")]
    [InlineData(108, "F700")]
    [InlineData(1131, "FAFF")]
    [InlineData(-108, "FB00")]
    [InlineData(-1131, "FEFF")]
    [InlineData(1132, "1C046C")]
    [InlineData(-1132, "1CFB94")]
    [InlineData(32767, "1C7FFF")]
    [InlineData(-32768, "1C8000")]
    [InlineData(0.5, "FF00008000")]
    [InlineData(-1.25, "FFFFFEC000")]
    [InlineData(40000, "FF7FFFFFFF")]
    public void A_number_of_a_charstring_is_as_short_as_the_format_has_it(double value, string written)
    {
        var output = new ArrayBufferWriter<byte>();
        new CharstringWriter(output).Width(value, usual: 77, nominal: 0);

        Convert.ToHexString(output.WrittenSpan).Should().Be(written);
    }

    [Fact]
    public void What_the_numbers_of_an_outline_round_off_does_not_add_up()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new CharstringWriter(output);
        writer.Move(0, 0);

        for (var i = 1; i <= 3000; i++)
        {
            writer.Line(i / 3.0, 0);
        }

        writer.End();
        var program = Open(new CffFile { Glyphs = [Code("endchar"), output.WrittenSpan.ToArray()] }.ToArray()).Program;

        program.BoxOf(1)!.Value.Right.Should().BeApproximately(1000, 0.0001);
    }

    /// <summary>A bare font keyed by CIDs, of two glyphs, with the matrices given; an empty one is left out.</summary>
    private static byte[] Keyed(double[] top, params double[][] dicts)
    {
        byte[] glyphs = [.. Index([Code("endchar"), Code("0 hmoveto 1 hlineto endchar")]), 0, 0, (byte)(dicts.Length - 1)];
        byte[] Start(int at) =>
        [
            1, 0, 4, 4, .. Index([[65]]),
            .. Index([[.. Entry(0x0C1E, 1, 2, 0), .. Scale(top), .. Entry(17, at), .. Entry(0x0C24, at + glyphs.Length), .. Entry(0x0C25, at + glyphs.Length - 3)]]), .. Index([]), .. Index([]),
        ];
        return [.. Start(Start(0).Length), .. glyphs, .. Index([.. dicts.Select(Scale)])];
    }

    private static byte[] Scale(double[] matrix) => matrix.Length == 0 ? [] : [.. matrix.SelectMany(Number), 12, 7];

    private static byte[] Number(double value)
    {
        var digits = value.ToString("0.########", CultureInfo.InvariantCulture).Replace('.', 'A').Replace('-', 'E') + "F";
        return [30, .. Convert.FromHexString(digits.Length % 2 == 0 ? digits : digits + "F")];
    }

    private static ReadOnlySpan<byte> Real => [30, 0x0A, 0x00, 0x04, 0x88, 0x28, 0x12, 0x5F];

    private static (FontSubset Result, PdfFontProgram Subset) Subset(PdfFontProgram source, params int[] glyphs)
    {
        var subsetter = new FontSubsetter(source);

        foreach (var glyph in glyphs)
        {
            subsetter.TryAdd(glyph, "x", out _).Should().BeTrue();
        }

        var result = subsetter.Finish();
        var (subset, diagnostics) = Open(result.Program.ToArray());
        diagnostics.Should().BeEmpty();
        return (result, subset);
    }

    /// <summary>A charstring of that many bytes, which draws in steps of <paramref name="step"/>.</summary>
    private static byte[] Long(int length, int step, string calls = "")
    {
        byte[] start = [.. Code("0 hmoveto " + calls)];
        byte[] line = [(byte)(139 + step), 140, 5];
        var (lines, rest) = Math.DivRem(length - start.Length - 1, line.Length);
        return [.. start, .. Enumerable.Repeat(line, lines).SelectMany(bytes => bytes), .. Enumerable.Repeat((byte)139, rest), .. Code("endchar")];
    }

    /// <summary>A subset where each glyph stands for that many texts, and <paramref name="once"/>, unless it is 0, for one.</summary>
    private static (FontSubset Result, PdfFontProgram Subset) Repeated(PdfFontProgram source, int texts, int once, params int[] glyphs)
    {
        var subsetter = new FontSubsetter(source);

        for (var text = 0; text < texts; text++)
        {
            _ = text == 1 && once > 0 && subsetter.TryAdd(once, "once", out _);

            foreach (var glyph in glyphs)
            {
                subsetter.TryAdd(glyph, $"{text}", out _).Should().BeTrue();
            }
        }

        var result = subsetter.Finish();
        var (subset, diagnostics) = Open(result.Program.ToArray());
        diagnostics.Should().BeEmpty();
        return (result, subset);
    }

    private static void AssertDrawn(PdfFontProgram source, PdfFontProgram subset, FontSubset result)
    {
        for (var number = 0; number < subset.GlyphCount; number++)
        {
            Drawn(subset, number).Should().Equal(Drawn(source, result.Glyphs[number]));
            subset.AdvanceOf(number).Should().Be(source.AdvanceOf(result.Glyphs[number]));
        }
    }

    /// <summary>What a glyph draws, its subroutines expanded and its hints left out.</summary>
    private static byte[] Drawn(PdfFontProgram program, int glyph)
    {
        var output = new ArrayBufferWriter<byte>();
        _ = program.RunCharstring(glyph, path: new CharstringWriter(output));
        return output.WrittenSpan.ToArray();
    }

    private static IEnumerable<string> Objects(CffIndex index) => Enumerable.Range(0, index.Count).Select(i => Convert.ToHexString(index[i].Span));
}
