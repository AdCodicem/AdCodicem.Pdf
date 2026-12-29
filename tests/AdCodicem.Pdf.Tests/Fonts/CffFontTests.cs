using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.CffFile;
using static AdCodicem.Pdf.Tests.Fonts.FontFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What a CFF font's structures say, sound and hostile.</summary>
public class CffFontTests
{
    [Theory]
    [InlineData(0, 229, 34, 34)]
    [InlineData(0, 230, 0, 229)]
    [InlineData(1, 166, 229, 2)]
    [InlineData(1, 166, 378, 165)]
    [InlineData(1, 166, 13, 12)]
    [InlineData(2, 87, 346, 86)]
    [InlineData(2, 87, 231, 2)]
    [InlineData(2, 87, 229, 0)]
    public void A_predefined_character_set_names_the_glyphs(int set, int glyphs, int character, int glyph)
    {
        var font = Read(new CffFile { Glyphs = Blank(glyphs), PredefinedSet = set });

        font.GlyphOf(character).Should().Be(character == 0 ? 0 : glyph);
        font.CharacterOf(glyph).Should().Be(character == 229 && glyph == 0 ? 0 : character);
    }

    [Theory]
    [InlineData(0, "0064006500C8")]
    [InlineData(1, "00640100C805")]
    [InlineData(2, "0064000100C80005")]
    public void A_character_set_of_each_format_numbers_the_glyphs(int format, string rest)
    {
        var font = Read(new CffFile { Glyphs = Blank(4), Set = [(byte)format, .. Convert.FromHexString(rest)] });

        Enumerable.Range(-1, 6).Select(font.CharacterOf).Should().Equal(0, 0, 100, 101, 200, 0);
        (font.GlyphOf(101), font.GlyphOf(200), font.GlyphOf(5), font.GlyphOf(-1), font.GlyphOf(0x10064)).Should().Be((2, 3, 0, 0, 0));
    }

    [Theory]
    [InlineData("01006400", 1)]
    [InlineData("0100", 0)]
    [InlineData("07", 0)]
    public void A_character_set_that_ends_early_numbers_the_glyphs_it_can(string set, int known)
    {
        // The set is the font's last bytes, but for what places it.
        var bytes = new CffFile { Glyphs = Blank(4) }.ToArray();
        var font = CffFont.Read((byte[])[.. new CffFile { Glyphs = Blank(4), PredefinedSet = bytes.Length }.ToArray(), .. Convert.FromHexString(set)])!;

        Enumerable.Range(0, 4).Count(glyph => font.CharacterOf(glyph) != 0).Should().Be(known);
    }

    [Fact]
    public void A_code_shows_the_glyph_of_its_name_in_a_predefined_encoding()
    {
        var standard = Read(new CffFile { Glyphs = Blank(229) });
        var expert = Read(new CffFile { Glyphs = Blank(166), PredefinedSet = 1, PredefinedEncoding = 1 });

        (standard.GlyphOfCode((byte)'A'), standard.GlyphOfCode(194), standard.GlyphOfCode(0), standard.GlyphOfCode(251)).Should().Be((34, 125, 0, 149));
        expert.CharacterOf(expert.GlyphOfCode(175)).Should().Be(313, "Macronsmall");
        expert.CharacterOf(expert.GlyphOfCode(255)).Should().Be(378, "Ydieresissmall");
        Enumerable.Range(0, 256).Select(code => expert.GlyphOfCode((byte)code)).Where(glyph => glyph != 0).Should().OnlyHaveUniqueItems().And.HaveCount(165);
        Enumerable.Range(0, 256).Select(code => standard.GlyphOfCode((byte)code)).Where(glyph => glyph != 0).Should().OnlyHaveUniqueItems().And.HaveCount(149);
    }

    [Theory]
    [InlineData("00034142C8")]
    [InlineData("01024101C800")]
    [InlineData("8003414205" + "01C80003")]
    [InlineData("810141" + "02" + "01C80003")]
    public void An_encoding_of_each_format_gives_the_codes_of_the_glyphs_in_their_order(string encoding)
    {
        var font = Read(new CffFile { Glyphs = Blank(4), Encoding = Convert.FromHexString(encoding) });

        (font.GlyphOfCode(0x41), font.GlyphOfCode(0x42), font.GlyphOfCode(0xC8), font.GlyphOfCode(0x20)).Should().Be((1, 2, 3, 0));
    }

    [Theory]
    [InlineData("00FF41")]
    [InlineData("01FF41")]
    [InlineData("80004141")]
    [InlineData("41")]
    public void An_encoding_that_ends_early_gives_the_codes_it_holds(string encoding)
    {
        var bytes = new CffFile { Glyphs = Blank(4) }.ToArray();
        var font = CffFont.Read((byte[])[.. new CffFile { Glyphs = Blank(4), PredefinedEncoding = bytes.Length }.ToArray(), .. Convert.FromHexString(encoding)])!;

        font.GlyphOfCode(0x41).Should().Be(encoding.StartsWith("00", StringComparison.Ordinal) ? 1 : 0);
    }

    [Theory]
    [InlineData("0000010101")]
    [InlineData("0300020000000001010004")]
    [InlineData("03000200000000010100FF")]
    public void Each_glyph_of_a_font_keyed_by_cids_has_the_widths_of_its_font_dict(string select)
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("7 endchar"), Code("endchar"), Code("endchar")],
            Local = [[], []],
            Widths = [(500, 600), (1000, 1100)],
            Select = Convert.FromHexString(select),
        };
        var (program, diagnostics) = Open(file.ToArray());

        Enumerable.Range(0, 5).Select(program.AdvanceOf).Should().Equal(500, 1107, 1000, 1000, 0);
        (program.Cff.IsKeyedByCid, program.Cff.CharacterOf(3), program.Cff.GlyphOfCode(65)).Should().Be((true, 3, 0));
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("07", 500, 500, "does not say well which Font DICT each glyph has")]
    [InlineData("0300010000010002", 1000, 500, "does not say well which Font DICT each glyph has")]
    [InlineData("0300010001010004", 500, 1000, "does not say well which Font DICT each glyph has")]
    [InlineData("0300020002000000010004", 1000, 1000, "does not say well which")]
    [InlineData("0300020000010000000004", 500, 500, "does not say well which")]
    [InlineData("0001010109", 1000, 500, "a glyph has a Font DICT the font lacks")]
    [InlineData("0300020000010001010004", 1000, 1000, null)]
    public void A_font_that_does_not_say_well_which_font_dict_a_glyph_has_is_read_with_the_first(string select, int first, int last, string? problem)
    {
        var file = new CffFile { Glyphs = Blank(4), Local = [[], []], Widths = [(500, 600), (1000, 1100)], Select = Convert.FromHexString(select) };
        var (program, diagnostics) = Open(file.ToArray());

        (program.AdvanceOf(0), program.AdvanceOf(3)).Should().Be((first, last));

        if (problem is null)
        {
            diagnostics.Should().BeEmpty();
        }
        else
        {
            diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
                entry.Code == PdfDiagnosticCode.FontProgramTableTruncated && entry.Message.Contains(problem));
        }
    }

    [Fact]
    public void A_font_alone_states_what_its_dict_does()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("7 endchar"), Code("0.5 endchar"), Code("-601 endchar")],

            // An angle of -12.5, a matrix of 1/2048, written 4.8828125E-4 and 0.00048828125.
            Top =
            [
                .. Entry(5, -10, -20, 30, 40), 30, 0xE1, 0x2A, 0x5F, 12, 2, .. Entry(0x0C01, 1), .. Entry(0x0C03, -120), .. Entry(0x0C04, 40),
                30, 0x4A, 0x88, 0x28, 0x12, 0x5C, 0x4F, 139, 139, 30, 0x0A, 0x00, 0x04, 0x88, 0x28, 0x12, 0x5F, 139, 139, 12, 7,
            ],
        };
        var (program, diagnostics) = Open(file.ToArray());
        var face = program.ReadFace();

        (face.PostScriptName, face.Family, face.UnitsPerEm, face.GlyphCount, face.ItalicAngle, face.Slope, face.IsMonospaced).Should()
            .Be(("Hand-Made", null, 2048, 4, -12.5, PdfFontSlope.Italic, true));
        (face.Underline, face.Strikeout, face.BoundingBox).Should().Be((new PdfFontLine(-100, 40), null, new PdfRectangle(-10, -20, 30, 40)));
        face.Coverage.Count.Should().Be(0);
        (program.Version, program.GlyphOf('A'), program.Outlines is CffFont).Should().Be((FontTag.Cff, 0, true));
        Enumerable.Range(-1, 6).Select(program.AdvanceOf).Should().Equal(0, 500, 607, 600, -1, 0);
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(new byte[] { 0x0C, 0x1E }, 1000)]
    [InlineData(new byte[] { 30, 0x0F, 139, 139, 139, 139, 139, 12, 7 }, 1000)]
    [InlineData(new byte[] { 30, 0xAA, 0xFF, 139, 139, 139, 139, 139, 12, 7 }, 1000)]
    [InlineData(new byte[] { 140, 139, 139, 140, 139, 139, 12, 7 }, 1)]
    [InlineData(new byte[] { 140, 139, 139, 140, 139, 12, 7 }, 1000)]
    public void A_matrix_that_is_none_is_a_thousandth(byte[] top, int unitsPerEm)
    {
        Read(new CffFile { Top = top }).UnitsPerEm.Should().Be(unitsPerEm);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void An_index_has_offsets_of_one_byte_to_four(int size)
    {
        var index = CffIndex.Read(Index([[1], [], [2, 3]], size), 0);

        (index.Count, index.IsTruncated, index.End).Should().Be((3, false, 3 + (4 * size) + 3));
        (index[0].ToArray(), index[1].Length, index[2].ToArray()).Should().BeEquivalentTo((new byte[] { 1 }, 0, new byte[] { 2, 3 }));
        (index[3].Length, index[-1].Length).Should().Be((0, 0));
    }

    [Theory]
    [InlineData("0003" + "01" + "01" + "03" + "02" + "04" + "AABBCC", "AABB,,BBCC", true)]
    [InlineData("0002" + "01" + "01" + "02" + "09" + "AABBCC", "AA,", true)]
    [InlineData("0002" + "01" + "02" + "03" + "04" + "AABBCC", "BB,CC", true)]
    [InlineData("0002" + "01" + "00" + "02" + "03" + "AABBCC", ",BB", true)]
    [InlineData("00FF" + "01" + "01" + "02", "", true)]
    [InlineData("0001" + "00" + "01" + "02" + "AA", "none", true)]
    [InlineData("0001" + "05" + "01" + "02" + "AA", "none", true)]
    [InlineData("0001" + "01", "none", true)]
    [InlineData("0000", "none", false)]
    [InlineData("00", "none", true)]
    [InlineData("0001" + "04" + "00000001" + "FFFFFFFF" + "AA", "", true)]
    public void An_index_that_misplaces_its_objects_gives_those_it_holds(string bytes, string objects, bool isTruncated)
    {
        var index = CffIndex.Read(Convert.FromHexString(bytes), 0);

        (index.Count == 0 ? "none" : string.Join(',', Enumerable.Range(0, index.Count).Select(i => Convert.ToHexString(index[i].Span)))).Should().Be(objects);
        index.IsTruncated.Should().Be(isTruncated);
    }

    [Fact]
    public void A_private_dict_many_font_dicts_share_counts_once()
    {
        // Counted for each of the 256, it would pass what a font's DICTs may hold together, and be reported.
        var (program, diagnostics) = Open(Shared(256, length: 100_000, step: 0));

        program.Cff.FontDicts.Should().HaveCount(256).And.OnlyContain(dict => dict.Private.Length == 100_000);
        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Private_dicts_that_overlap_are_read_no_further_than_the_font_is_long()
    {
        var (program, diagnostics) = Open(Shared(256, length: 100_000, step: 1));

        program.Cff.FontDicts.Count(dict => dict.Private.Length > 0).Should().Be(1);
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain("Font DICTs or Private DICTs overlap");
    }

    [Theory]
    [InlineData("00", false)]
    [InlineData("0000640065", false)]
    [InlineData("00006400650066", true)]
    [InlineData("01", false)]
    [InlineData("01006401", false)]
    [InlineData("010064010070", false)]
    [InlineData("01006401007000", true)]
    [InlineData("0200640001", false)]
    [InlineData("0200640002", true)]
    public void A_character_set_that_the_font_s_end_cuts_is_told(string set, bool isWhole)
    {
        var length = new CffFile { Glyphs = Blank(4), PredefinedSet = 9_999 }.ToArray().Length;
        byte[] font = [.. new CffFile { Glyphs = Blank(4), PredefinedSet = length }.ToArray(), .. Convert.FromHexString(set)];

        Open(font).Diagnostics.Select(entry => entry.Message.Contains("which character each glyph is")).Should().Equal(isWhole ? [] : [true]);
    }

    [Theory]
    [InlineData(99_999, null, 0, "which character each glyph is")]
    [InlineData(0, "03", 0, "which character each glyph is")]
    [InlineData(0, null, 99_999, "its encoding is past its end")]
    public void A_font_that_loses_its_character_set_or_its_encoding_says_so(int set, string? written, int encoding, string problem)
    {
        var file = new CffFile
        {
            Glyphs = Blank(2),
            PredefinedSet = set,
            Set = written is null ? null : Convert.FromHexString(written),
            PredefinedEncoding = encoding,
        };

        Open(file.ToArray()).Diagnostics.Should().ContainSingle().Which.Message.Should().Contain(problem);
    }

    [Fact]
    public void The_heights_of_a_font_alone_are_those_of_the_glyphs_named_h_and_x()
    {
        List<byte[]> glyphs = [Code("endchar"), Code("0 hmoveto 5 700 rlineto endchar"), Code("0 hmoveto 5 500 rlineto endchar")];
        byte[] names = [0, .. Words(41, 89)];

        var face = Open(new CffFile { Glyphs = glyphs, Set = names }.ToArray()).Program.ReadFace();
        (face.CapHeight, face.XHeight).Should().Be((700, 500));

        // 41 and 89 are CIDs here, which name nothing.
        face = Open(new CffFile { Glyphs = glyphs, Set = names, Select = [0, 0, 0, 0] }.ToArray()).Program.ReadFace();
        (face.CapHeight, face.XHeight).Should().Be((null, null));
    }

    [Theory]
    [InlineData("0A5" + "0000000000000000000000000000000000000000000000000000000000000000000000" + "B3F", 500)]
    [InlineData("0A5F", 0.5)]
    [InlineData("12B1FF", 120)]
    public void A_real_number_keeps_its_exponent_however_many_digits_it_has(string digits, double expected)
    {
        byte[] dict = [30, .. Convert.FromHexString(digits.Length % 2 == 0 ? digits : digits + "F"), 20];
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(dict, operands);

        reader.Next(out var code).Should().BeTrue();
        (code, operands[0]).Should().Be((20, expected));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_font_of_cff_outlines_counts_the_glyphs_maxp_does_not(bool isStated)
    {
        var cff = new CffFile { Glyphs = Blank(3) }.ToArray();
        var font = FontFile.Sound().Without("glyf").Without("loca").With("CFF ", cff);
        var (program, diagnostics) = Open((isStated ? font : font.Without("maxp")).ToArray(0x4F54544F));

        _ = program.Outlines;

        program.GlyphCount.Should().Be(isStated ? FontFile.GlyphCount : 3);
        diagnostics.Count(entry => entry.Message.Contains("counts 100 glyphs, and its CFF outlines hold 3")).Should().Be(isStated ? 1 : 0);
    }

    [Fact]
    public void What_the_guard_cuts_off_the_outlines_is_not_told_as_the_font_s_damage()
    {
        var alone = new CffFile { Glyphs = Blank(500) }.ToArray();
        var (program, diagnostics) = OpenWithin(alone.Length - 100, alone);
        _ = program.BoxOf(499);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);

        FluentActions.Invoking(() => OpenWithin(40, alone)).Should().Throw<PdfLimitExceededException>().WithMessage("No glyph of the font lies within*MaxFontLength*");
    }

    [Fact]
    public void A_subroutine_the_guard_cuts_off_is_not_told_as_one_the_font_lacks()
    {
        var font = new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto -107 callsubr endchar")], Local = [[Code("1 1 rlineto return")]] }.ToArray();
        var (whole, said) = Open(font);
        whole.RunCharstring(1).Fault.Should().Be(CharstringFault.None);
        said.Should().BeEmpty();

        var (program, diagnostics) = OpenWithin(font.Length - 12, font);

        program.RunCharstring(1).Fault.Should().Be(CharstringFault.Subroutine);
        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitFontLength);
    }

    [Fact]
    public void Every_beginning_of_a_font_is_read_as_far_as_it_goes_or_is_none()
    {
        var file = new CffFile
        {
            Glyphs = [Code("endchar"), Code("0 hmoveto -107 callsubr endchar"), Code("0 hmoveto -107 callgsubr endchar")],
            Global = [Code("1 1 rlineto return")],
            Local = [[Code("2 2 rlineto return")], []],
            Widths = [(1, 2), (3, 4)],
            Set = [2, .. Words(1, 1)],
            Encoding = [0, 2, 65, 66],
            Select = [3, .. Words(1, 0), 0, .. Words(3)],
        };
        var font = file.ToArray();
        var read = 0;

        for (var length = 0; length < font.Length; length++)
        {
            if (CffFont.Read(font.AsMemory(0, length)) is not { } cut)
            {
                continue;
            }

            read++;
            cut.Problem.Should().NotBeNull($"{length} of {font.Length} bytes are there");
            var charstrings = new CharstringInterpreter(cut, 100);

            for (var glyph = 0; glyph < cut.GlyphCount; glyph++)
            {
                _ = (charstrings.Run(glyph, new CffSubroutineUse(cut)), cut.CharacterOf(glyph), cut.FontDictOf(glyph), cut.GlyphOfCode(65));
            }
        }

        read.Should().BePositive();
        CffFont.Read(font)!.Problem.Should().BeNull();
    }

    [Theory]
    [InlineData(new byte[] { 1, 0, 4, 1 })]
    [InlineData(new byte[] { 1, 0, 4, 1, 0, 0, 0, 0, 0, 0, 0, 0 })]
    public void A_font_without_a_charstring_is_refused(byte[] font)
    {
        FluentActions.Invoking(() => Open(font)).Should().Throw<PdfFontFormatException>().WithMessage("*starts as a CFF font does*");
    }

    /// <summary>A font keyed by CIDs whose Font DICTs each name a Private DICT of numbers, <paramref name="step"/> bytes after the one before.</summary>
    private static byte[] Shared(int count, int length, int step)
    {
        byte[] glyphs = Index([Code("endchar")]);
        byte[] select = [0, 0];

        byte[] Build(int glyphsAt, int dictsAt, int dataAt)
        {
            byte[] top = [.. Entry(0x0C1E, 1, 2, 0), .. Entry(17, glyphsAt), .. Entry(0x0C24, dictsAt), .. Entry(0x0C25, glyphsAt + glyphs.Length)];
            byte[] dicts = Index([.. Enumerable.Range(0, count).Select(i => Entry(18, length, dataAt == 0 ? 0 : dataAt + (i * step)))]);
            byte[] start = [1, 0, 4, 4, .. Index([[65]]), .. Index([top]), .. Index([]), .. Index([])];
            return dataAt == 0 ? start : [.. start, .. glyphs, .. select, .. dicts, .. Enumerable.Repeat((byte)139, length + (count * step))];
        }

        var start = Build(0, 0, 0).Length;
        var dicts = Index([.. Enumerable.Range(0, count).Select(_ => Entry(18, length, 0))]).Length;
        return Build(start, start + glyphs.Length + select.Length, start + glyphs.Length + select.Length + dicts);
    }

    [Theory]
    [InlineData(new byte[] { 2, 0, 4, 1 })]
    [InlineData(new byte[] { 1, 0, 3, 1 })]
    [InlineData(new byte[] { 1, 0, 4, 5 })]
    [InlineData(new byte[] { 1, 0, 4 })]
    public void What_does_not_start_as_a_cff_font_is_none(byte[] font)
    {
        CffFont.IsCff(font).Should().BeFalse();
        CffFont.Read(font).Should().BeNull();
    }

    [Fact]
    public void An_opentype_font_has_its_advances_from_hmtx_and_its_boxes_from_its_charstrings()
    {
        var cff = new CffFile { Glyphs = [Code("endchar"), Code("7 0 hmoveto 10 700 rlineto endchar")] };
        var (program, diagnostics) = Open(Sound().Without("glyf").Without("loca").With("CFF ", cff.ToArray()).With("maxp", Words(0, 0x5000, 2)).ToArray(version: 0x4F54544F));

        (program.AdvanceOf(1), program.BoxOf(1), program.BoxOf(0), program.BoxOf(2)).Should().Be((501, new PdfRectangle(0, 0, 10, 700), null, null));
        program.ReadFace().CapHeight.Should().Be(1400, "OS/2 states it");
        diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData(new byte[] { 1, 0, 4, 1 }, "font-program.table-truncated", "hold no charstring")]
    [InlineData(null, "font-program.unsupported", "charstrings of type 1")]
    public void Outlines_an_opentype_font_does_not_hold_are_told_once(byte[]? cff, string code, string message)
    {
        cff ??= new CffFile { Top = Entry(0x0C06, 1) }.ToArray();
        var (program, diagnostics) = Open(Sound().Without("glyf").Without("loca").With("CFF ", cff).ToArray(version: 0x4F54544F));

        (program.Outlines is null, program.BoxOf(1), program.BoxOf(0)).Should().Be((true, null, null));
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry => entry.Code.Value == code && entry.Message.Contains(message));
    }

    [Fact]
    public void A_font_alone_of_charstrings_of_type_1_is_refused()
    {
        FluentActions.Invoking(() => Open(new CffFile { Top = Entry(0x0C06, 1) }.ToArray())).Should().Throw<PdfFontFormatException>();
    }

    [Fact]
    public void A_charstring_with_a_fault_is_told_once_a_font()
    {
        var (program, diagnostics) = Open(new CffFile { Glyphs = [Code("endchar"), Code("add"), Code("0 callsubr"), Code("#0C"), Code("1 2 3 4 endchar")] }.ToArray());

        Enumerable.Range(0, 5).Select(program.AdvanceOf).Should().OnlyContain(width => width == 500);
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.FontProgramGlyphMalformed && entry.Message.StartsWith("The charstring of glyph 1 of the font has an operator without"));
    }

    [Theory]
    [InlineData("0 callsubr", "calls a subroutine")]
    [InlineData("#0C", "ends within")]
    [InlineData("1 2 3 4 endchar", "composes it")]
    public void The_report_says_what_the_fault_is(string code, string message)
    {
        var (program, diagnostics) = Open(new CffFile { Glyphs = [Code(code)] }.ToArray());

        program.BoxOf(0).Should().BeNull();
        diagnostics.Should().ContainSingle().Which.Message.Should().Contain(message);
    }

    [Fact]
    public void A_charstring_past_the_guard_is_told_once_or_refused()
    {
        var font = new CffFile { Glyphs = [Code("endchar"), Code("7 0 hmoveto 1 1 rlineto endchar"), Code("7 0 hmoveto 1 1 rlineto endchar")] }.ToArray();
        var limits = PdfReaderLimits.Default with { MaxCharstringOperations = 2 };

        var (program, diagnostics) = OpenUnder(limits, font);
        (program.AdvanceOf(1), program.BoxOf(1), program.AdvanceOf(2)).Should().Be((607, null, 607));
        diagnostics.Should().ContainSingle().Which.Should().Match<PdfDiagnostic>(entry =>
            entry.Code == PdfDiagnosticCode.LimitCharstringOperations && entry.Message.EndsWith("Raise PdfReaderLimits.MaxCharstringOperations to read past it."));

        FluentActions.Invoking(() => OpenUnder(limits, font, throws: true).Program.AdvanceOf(1)).Should().Throw<PdfLimitExceededException>()
            .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxCharstringOperations));
        OpenUnder(limits with { MaxCharstringOperations = 3 }, font).Program.BoxOf(1).Should().NotBeNull();
    }

    private static CffFont Read(CffFile file) => CffFont.Read(file.ToArray())!;

    private static List<byte[]> Blank(int count) => [.. Enumerable.Repeat(Code("endchar"), count)];
}
