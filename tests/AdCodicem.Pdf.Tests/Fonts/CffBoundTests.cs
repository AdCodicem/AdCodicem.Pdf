using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.CffFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Where the parts of a CFF font stop, and what one that goes further than the font, or than it says, is read as.</summary>
public class CffBoundTests
{
    [Theory]
    [InlineData("0005010101", 1)] // Five objects, of which the font holds two places.
    [InlineData("000105000000000100000000024100", 0)] // Offsets of five bytes.
    [InlineData("0002010103024142", 2)] // The last offset goes back.
    public void An_index_that_goes_past_what_it_holds_is_cut(string bytes, int count)
    {
        var index = CffIndex.Read(Convert.FromHexString(bytes), 0);

        (index.Count, index.IsTruncated).Should().Be((count, true));
    }

    [Fact]
    public void An_index_gives_nothing_outside_its_objects()
    {
        var index = CffIndex.Read(Convert.FromHexString("00010101020304050607"), 0);

        (index[0].Length, index[-1].Length, index[1].Length, index[2].Length).Should().Be((1, 0, 0, 0));
    }

    [Theory]
    [InlineData("1E1B10FF" + "0F", 0, 7)] // 1E10
    [InlineData("1EE1B10F" + "0F", 0, 7)] // -1E10
    [InlineData("8C" + "0F", 0, 1)]
    [InlineData("8C" + "0F", 1, 7)]
    [InlineData("F7" + "0F", 0, 123)] // The operator is the second byte of the number.
    public void An_operand_that_is_no_offset_is_missing(string dict, int index, int expected)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        operands.Fill(99);
        var reader = new CffDictReader(Convert.FromHexString(dict), operands);
        _ = reader.Next(out _);

        reader.IntegerAt(index, 7).Should().Be(expected);
    }

    [Theory]
    [InlineData("0C", true, -1)]
    [InlineData("F7", false, -1)]
    [InlineData("1C05", false, -1)]
    [InlineData("1D050607", false, -1)]
    [InlineData("1E12", false, -1)]
    public void A_dict_cut_within_a_number_or_an_operator_ends(string dict, bool isOperator, int code)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(Convert.FromHexString(dict), operands);

        (reader.Next(out var read), read).Should().Be((isOperator, code));
        reader.Next(out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(47, 47)]
    [InlineData(48, 48)]
    [InlineData(49, 48)]
    public void An_operator_has_forty_eight_operands_at_most(int written, int read)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader([.. Enumerable.Range(0, written).SelectMany(_ => (byte[])[0x1E, 0x1A, 0x5F]), 5], operands);

        reader.Next(out _).Should().BeTrue();
        reader.Operands.ToArray().Should().Equal(Enumerable.Repeat(1.5, read));
    }

    [Theory]
    [InlineData("1B999", 0)]
    [InlineData("1B99999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999", 0)]
    [InlineData("1111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111", 1.1111111111111112E63)]
    [InlineData("0A11111111111111111111111111111111111111111111111111111111111111111111111111111111111111111111B2", 11.111111111111111)]
    public void A_real_number_is_read_as_far_as_its_digits_say_something(string digits, double expected)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader([30, .. Convert.FromHexString(digits.Length % 2 == 0 ? digits + "FF" : digits + "F"), 5], operands);

        reader.Next(out var code).Should().BeTrue();
        (code, reader.Operands[0]).Should().Be((5, expected));
    }

    [Theory]
    [InlineData("00", "its encoding is past its end")]
    [InlineData("0000", null)]
    [InlineData("8000", null)]
    public void An_encoding_at_the_font_s_end_has_its_format_and_its_count(string encoding, string? problem)
    {
        var length = new CffFile { Glyphs = Blank(2), PredefinedEncoding = 9_999 }.ToArray().Length;
        byte[] font = [.. new CffFile { Glyphs = Blank(2), PredefinedEncoding = length }.ToArray(), .. Convert.FromHexString(encoding)];

        var cff = CffFont.Read(font)!;

        cff.Problem.Should().Be(problem);
        Enumerable.Range(0, 256).Select(code => cff.GlyphOfCode((byte)code)).Should().OnlyContain(glyph => glyph == 0);
    }

    [Theory]
    [InlineData("00054142434445", "41=1 42=2")] // More codes than the font has glyphs.
    [InlineData("01014109", "41=1 42=2")]
    [InlineData("0002414201430022", "41=1 42=2")] // No supplement: its format says none.
    [InlineData("8002414201430022", "41=1 42=2 43=1")]
    [InlineData("8002414201430022440023", "41=1 42=2 43=1")] // One supplement is said, and two follow.
    public void An_encoding_gives_codes_to_the_glyphs_there_are_and_no_more_than_it_says(string encoding, string expected)
    {
        var font = CffFont.Read(new CffFile { Glyphs = Blank(3), Set = [0, 0, 34, 0, 35], Encoding = Convert.FromHexString(encoding) }.ToArray())!;

        Codes(font).Should().Be(expected);
    }

    [Fact]
    public void A_supplement_the_font_s_end_cuts_changes_no_code()
    {
        var length = new CffFile { Glyphs = Blank(2), PredefinedEncoding = 9_999 }.ToArray().Length;
        byte[] font = [.. new CffFile { Glyphs = Blank(2), PredefinedEncoding = length }.ToArray(), 0x80, 1, 0x41, 1, 0x41, 0];

        Codes(CffFont.Read(font)!).Should().Be("41=1");
    }

    [Theory]
    [InlineData(1, 0, null)]
    [InlineData(1, 99_999, "which Font DICT")]
    [InlineData(2, 0, "which Font DICT")]
    [InlineData(2, 99_999, "which Font DICT")]
    public void A_font_of_one_font_dict_need_not_say_which_a_glyph_has(int dicts, int select, string? problem)
    {
        var font = CffFont.Read(Cid(dicts, select, []))!;

        (font.Problem ?? "none").Should().Contain(problem ?? "none");
        Enumerable.Range(-1, 5).Select(font.FontDictOf).Should().Equal(0, 0, 0, 0, 0);
    }

    [Theory]
    [InlineData("0000010100", "0110", null)]
    [InlineData("00000101", "0110", "which Font DICT")] // The last glyph is past the font.
    [InlineData("0000010102", "0110", "the font lacks")] // The first number that is no Font DICT.
    [InlineData("030001000001FFFF", "1111", null)]
    [InlineData("0300010000010004", "1111", null)]
    [InlineData("03000100000100", "0000", "which Font DICT")]
    [InlineData("030002000001000400FFFF", "1111", null)] // A run after the last glyph is not read.
    [InlineData("0300030000010002000000000001", "1100", "which Font DICT")] // The third goes back, and ends before the first does.
    [InlineData("0300010003010002", "0000", "which Font DICT")] // The run ends before it starts.
    public void What_says_which_font_dict_a_glyph_has_is_read_to_the_font_s_end(string select, string expected, string? problem)
    {
        var font = CffFont.Read(Cid(2, Cid(2, 0, []).Length, Convert.FromHexString(select)))!;

        string.Concat(Enumerable.Range(0, 4).Select(font.FontDictOf)).Should().Be(expected);
        (font.Problem ?? "none").Should().Contain(problem ?? "none");
    }

    [Fact]
    public void A_font_has_two_hundred_and_fifty_six_font_dicts_at_most()
    {
        CffFont.Read(Cid(300, 0, []))!.FontDicts.Should().HaveCount(256);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void The_dicts_of_a_font_have_together_as_many_bytes_as_it_has(int more, bool isTold)
    {
        // Two Private DICTs that overlap: the first of 40 bytes, the second of what the Top DICT, of 37, the Font DICTs, of 11 each, and the first leave.
        byte[] Build(int length) => [.. Dicts([Entry(18, 40, 1), Entry(18, length - 37 - 22 - 40 + more, 1)]), .. new byte[100]];

        var font = CffFont.Read(Build(Build(0).Length))!;

        (font.Problem?.Contains("overlap", StringComparison.Ordinal) ?? false).Should().Be(isTold);
        (font.FontDicts[1].Private.Length == 0).Should().Be(isTold);
    }

    [Fact]
    public void Font_dicts_that_overlap_are_read_no_further_than_the_font_is_long()
    {
        // The offsets go forth and back, so that every other Font DICT is the whole data: a matrix, and numbers.
        byte[] data = [.. Entry(0x0C07, 1, 0, 0, 1, 0, 0), .. new byte[5_000]];
        byte[] index = [0, 100, 4, .. Enumerable.Range(0, 101).SelectMany(i => FontFile.Longs(i % 2 == 0 ? 1 : data.Length + 1)), .. data];

        var font = CffFont.Read(Placed(index))!;

        font.FontDicts.Count(dict => dict.Matrix.Length > 0).Should().Be(1);
        font.FontDicts.Should().HaveCount(100);
    }

    [Fact]
    public void A_matrix_of_fewer_than_six_numbers_is_none()
    {
        CffFont.Read(Dicts([Entry(0x0C07, 5, 5)]))!.FontDicts[0].Matrix.Length.Should().Be(0);
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(-5, 20, null)]
    [InlineData(5, -20, "a Private DICT runs past its end")]
    [InlineData(5, 0, "a Private DICT runs past its end")]
    [InlineData(5, 99_999, "a Private DICT runs past its end")]
    public void A_private_dict_that_is_nowhere_is_empty(int length, int offset, string? problem)
    {
        var font = CffFont.Read(Dicts([Entry(18, length, offset)]))!;

        font.FontDicts[0].Should().Be(new CffFontDict(0, 0, default, default, font.FontDicts[0].Matrix));
        font.Problem.Should().Be(problem);
    }

    [Fact]
    public void A_private_dict_may_be_the_last_of_the_font()
    {
        var length = Dicts([Entry(18, 6, 0)]).Length;

        var font = CffFont.Read((byte[])[.. Dicts([Entry(18, 6, length)]), .. Entry(20, 321)])!;

        (font.FontDicts[0].DefaultWidth, font.Problem).Should().Be((321, null));
    }

    [Theory]
    [InlineData("1E1C99FF", 1E-99)]
    [InlineData("1E1C100F", 0)] // 1E-100
    [InlineData("1E1C309F", 0)] // 1E-309
    [InlineData("1E9999C99F", 9999E-99)]
    [InlineData("1E1B100F", 1E100)]
    [InlineData("1E1BFF", 0)] // An exponent of no digit.
    [InlineData("1E1A5F", 1.5)]
    public void A_real_number_too_small_for_a_font_to_mean_is_0(string number, double expected)
    {
        Span<double> operands = stackalloc double[CffDictReader.MaxOperands];
        var reader = new CffDictReader(Convert.FromHexString(number + "0F"), operands);

        reader.Next(out _).Should().BeTrue();
        reader.Operands.ToArray().Should().Equal(expected);
    }

    [Fact]
    public void An_index_starts_where_it_was_read()
    {
        var index = CffIndex.Read(Convert.FromHexString("FF00010101020304050607"), 1);

        (index.StartsAt(0), index.StartsAt(1), index.StartsAt(2)).Should().Be((false, true, false));
        CffIndex.Read(new byte[2], 0).StartsAt(-3).Should().BeFalse("it has no object, and no place");
    }

    [Fact]
    public void Private_dicts_have_the_subroutines_of_the_place_each_names()
    {
        // Three Private DICTs, of six bytes each, whose subroutines are the first INDEX, the second, and the first again.
        var at = Dicts([Entry(18, 6, 0), Entry(18, 6, 0), Entry(18, 6, 0)]).Length;
        var font = CffFont.Read((byte[])
        [
            .. Dicts([Entry(18, 6, at), Entry(18, 6, at + 6), Entry(18, 6, at + 12)]),
            .. Entry(19, 18), .. Entry(19, 18), .. Entry(19, 6), .. Index([[1]], offsetSize: 1), .. Index([[2], [3]], offsetSize: 1),
        ])!;

        font.FontDicts.Select(dict => dict.Subroutines.Count).Should().Equal(1, 2, 1);
        font.Problem.Should().NotContain("subroutines");
    }

    [Fact]
    public void Subroutines_and_charstrings_that_do_not_follow_one_another_are_told()
    {
        var sound = Dicts([Entry(18, 6, 0)]);
        byte[] subroutines = [.. Entry(19, 6), 0, 1, 1, 2, 3];
        CffFont.Read((byte[])[.. Dicts([Entry(18, 6, sound.Length)]), .. subroutines])!.Problem.Should().StartWith("its subroutines run past its end");

        byte[] Start(int at) => [1, 0, 4, 4, .. Index([[65]]), .. Index([Entry(17, at)]), .. Index([]), .. Index([])];
        CffFont.Read((byte[])[.. Start(Start(0).Length), 0, 2, 1, 1, 3, 2, 14, 14])!.Problem.Should().StartWith("its charstrings run past its end");
    }

    [Theory]
    [InlineData(3, 0, 1000)] // 3 units an em, which its inverse rounds to none.
    [InlineData(1, 0, 1)]
    public void A_scale_that_makes_no_unit_is_a_thousandth(int scale, int skew, int expected)
    {
        CffFont.Read(new CffFile { Top = Entry(0x0C07, scale, skew, 0, scale, 0, 0) }.ToArray())!.UnitsPerEm.Should().Be(expected);
    }

    [Fact]
    public void A_name_is_a_hundred_and_twenty_seven_bytes_long_at_most()
    {
        byte[] Start(int at) => [1, 0, 4, 4, .. Index([[.. Enumerable.Repeat((byte)65, 200)]]), .. Index([Entry(17, at)]), .. Index([]), .. Index([])];

        CffFont.Read((byte[])[.. Start(Start(0).Length), .. Index([Code("endchar")])])!.Name.Should().HaveLength(127);
    }

    [Fact]
    public void A_font_keyed_by_cids_finds_a_glyph_by_its_cid_alone()
    {
        var font = CffFont.Read(new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto 1 1 rlineto endchar"), Code("0 0 65 65 endchar")], Select = [0, 0, 0, 0], Set = [0, 0, 34, 0xFF, 0xFB] }.ToArray())!;

        (font.GlyphOf(34), font.GlyphOf(0xFFFB), font.GlyphOf(-5), font.GlyphOfCode(65)).Should().Be((1, 2, 0, 0));
        new CharstringInterpreter(font, 100).Run(2).Fault.Should().Be(CharstringFault.Component, "no code stands for a CID");
    }

    [Theory]
    [InlineData("0 0 65 193 endchar", "None")]
    [InlineData("0 0 65 66 endchar", "Component")] // No B.
    [InlineData("0 0 66 193 endchar", "Component")]
    [InlineData("0 0 67 194 endchar", "Truncated")] // Both have a fault: the first is told.
    public void An_accented_glyph_needs_both_that_it_is_made_of(string code, string fault)
    {
        var font = CffFont.Read(new CffFile
        {
            Glyphs = [Code("endchar"), Code("endchar"), Code("endchar"), Code("#1C00"), Code("5 callsubr"), Code(code)],
            Set = [0, 0, 34, 0, 124, 0, 36, 0, 125, 0, 200],
        }.ToArray())!;

        new CharstringInterpreter(font, 100).Run(5).Fault.ToString().Should().Be(fault);
    }

    [Theory]
    [InlineData("0 hmoveto 1 1 rlineto #1C0005")]
    [InlineData("0 hmoveto 1 1 rlineto 1 2 hstemhm hintmask #80")]
    public void A_charstring_may_end_with_the_last_byte_of_a_number_or_a_mask(string code)
    {
        var font = CffFont.Read(new CffFile { Glyphs = [Code("endchar"), Code(code)] }.ToArray())!;

        new CharstringInterpreter(font, 100).Run(1).Fault.Should().Be(CharstringFault.None);
    }

    [Fact]
    public void A_width_that_is_no_number_is_none()
    {
        // The nominal width is the largest there is, 1.79E308, and the glyph adds 1E307 to it.
        byte[] nominal = [30, 0x1A, 0x79, 0xB3, 0x08, 0xFF, 21];
        var width = "32767 " + string.Concat(Enumerable.Repeat("dup mul ", 6)) + string.Concat(Enumerable.Repeat("32767 mul ", 4));
        byte[] Build(int at) =>
        [
            1, 0, 4, 4, .. Index([[65]]), .. Index([[.. Entry(17, at + nominal.Length), .. Entry(18, nominal.Length, at)]]), .. Index([]), .. Index([]),
            .. at == 0 ? [] : (byte[])[.. nominal, .. Index([Code("endchar"), Code(width + "0 hmoveto endchar")])],
        ];

        var result = new CharstringInterpreter(CffFont.Read(Build(Build(0).Length))!, 1000).Run(1);

        (result.Width, result.Fault).Should().Be((0, CharstringFault.Operands));
    }

    [Fact]
    public void A_component_is_whole_or_none()
    {
        var reader = new GlyfComponentReader([.. FontFile.Words(-1, 0, 0, 1, 1, 0, 7), 0]);

        (reader.Next(out _), reader.IsTruncated).Should().Be((false, true));
    }

    private static string Codes(CffFont font) => string.Join(' ', Enumerable.Range(0, 256)
        .Where(code => font.GlyphOfCode((byte)code) > 0).Select(code => string.Create(CultureInfo.InvariantCulture, $"{code:X2}={font.GlyphOfCode((byte)code)}")));

    private static List<byte[]> Blank(int count) => [.. Enumerable.Repeat(Code("endchar"), count)];

    /// <summary>A font of four glyphs keyed by CIDs, of empty Font DICTs, whose Top DICT places what says which a glyph has; <paramref name="end"/> are its last bytes.</summary>
    private static byte[] Cid(int dicts, int select, byte[] end) => [.. Placed(Index([.. Enumerable.Repeat<byte[]>([139, 0], dicts)]), glyphs: 4, select), .. end];

    /// <summary>A font of a glyph keyed by CIDs, of the given Font DICTs.</summary>
    private static byte[] Dicts(List<byte[]> dicts) => Placed(Index(dicts));

    private static byte[] Placed(byte[] fontDicts, int glyphs = 1, int select = 0)
    {
        byte[] charstrings = Index(Blank(glyphs));
        byte[] Start(int at) =>
        [
            1, 0, 4, 4, .. Index([[65]]), .. Index([[.. Entry(0x0C1E, 1, 2, 0), .. Entry(17, at), .. Entry(0x0C24, at + charstrings.Length), .. Entry(0x0C25, select)]]),
            .. Index([]), .. Index([]),
        ];
        return [.. Start(Start(0).Length), .. charstrings, .. fontDicts];
    }

    /// <summary>What reading a font must take little time for, whatever the machine: run apart (<see cref="TimingCollection"/>).</summary>
    [Collection(TimingCollection.Name)]
    [Trait("Category", "timing")]
    public class Time
    {
        [Fact]
        public void Subroutines_that_every_font_dict_names_are_read_once()
        {
            // Private DICTs that start alike and end each elsewhere name one INDEX of 65,535 objects, all empty.
            byte[] Build(int dicts)
            {
                byte[] Start(int at) => Dicts([.. Enumerable.Range(0, dicts).Select(i => Entry(18, 6 + i, at))]);
                return [.. Start(Start(0).Length), .. Entry(19, 300), .. Enumerable.Repeat((byte)0x8B, 294), 0xFF, 0xFF, 1, .. Enumerable.Repeat((byte)1, 65_536)];
            }

            var (one, many) = (Build(1), Build(256));
            CffFont.Read(many)!.FontDicts.Should().OnlyContain(dict => dict.Subroutines.Count == 65_535);
            _ = Read(one);

            // Some five times as long; two hundred and fifty times where each reads the INDEX again.
            Read(many).Should().BeLessThan(60 * Read(one));

            static TimeSpan Read(byte[] font)
            {
                var started = Stopwatch.GetTimestamp();

                for (var i = 0; i < 50; i++)
                {
                    _ = CffFont.Read(font);
                }

                return Stopwatch.GetElapsedTime(started);
            }
        }
    }
}
