using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Tests.Fonts.CffFile;
using static AdCodicem.Pdf.Tests.Fonts.FontPrograms;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What running a Type 2 charstring gives: the glyph's width, its box, its subroutines and its components.</summary>
public class CharstringTests
{
    [Theory]
    [InlineData("endchar", 500)]
    [InlineData("-50 endchar", 550)]
    [InlineData("7 10 20 rmoveto endchar", 607)]
    [InlineData("10 20 rmoveto endchar", 500)]
    [InlineData("7 10 hmoveto endchar", 607)]
    [InlineData("7 10 vmoveto endchar", 607)]
    [InlineData("10 vmoveto 9 endchar", 500)]
    [InlineData("7 0 10 hstem 5 10 vstem endchar", 607)]
    [InlineData("0 10 hstem 7 5 10 vstem endchar", 500)]
    [InlineData("7 0 10 hstemhm 5 10 hintmask #C0 1 2 rmoveto endchar", 607)]
    [InlineData("7 cntrmask endchar", 607)]
    [InlineData("0.5 endchar", 600.5)]
    public void The_width_is_the_operand_too_many_of_the_first_operator_that_clears_them(string code, double width)
    {
        var result = Run(code);

        (result.Width, result.Fault).Should().Be((width, CharstringFault.None));
    }

    [Theory]
    [InlineData("10 20 rmoveto", null)]
    [InlineData("10 20 rmoveto 5 6 rlineto", "10 20 15 26")]
    [InlineData("10 20 rmoveto 5 6 -30 -40 rlineto 900 900 rmoveto", "-15 -14 15 26")]
    [InlineData("10 hmoveto 5 6 7 hlineto", "10 0 22 6")]
    [InlineData("10 vmoveto 5 6 7 vlineto", "0 10 6 22")]
    [InlineData("0 hmoveto 1 2 3 4 5 6 rrcurveto", "0 0 9 12")]
    [InlineData("0 hmoveto 1 2 3 4 5 6 7 8 rcurveline", "0 0 16 20")]
    [InlineData("0 hmoveto 7 8 1 2 3 4 5 6 rlinecurve", "0 0 16 20")]
    [InlineData("0 hmoveto 1 2 3 4 vvcurveto", "0 0 2 8")]
    [InlineData("0 hmoveto 9 1 2 3 4 vvcurveto", "0 0 11 8")]
    [InlineData("0 hmoveto 1 2 3 4 hhcurveto", "0 0 7 3")]
    [InlineData("0 hmoveto 9 1 2 3 4 hhcurveto", "0 0 7 12")]
    [InlineData("0 hmoveto 1 2 3 4 hvcurveto", "0 0 3 7")]
    [InlineData("0 hmoveto 1 2 3 4 9 hvcurveto", "0 0 12 7")]
    [InlineData("0 hmoveto 1 2 3 4 vhcurveto", "0 0 6 4")]
    [InlineData("0 hmoveto 1 2 3 4 9 vhcurveto", "0 0 6 13")]
    [InlineData("0 hmoveto 1 2 3 4 10 20 30 40 50 hvcurveto", "0 0 63 97")]
    [InlineData("0 hmoveto 1 2 3 4 5 6 7 hflex", "0 0 25 3")]
    [InlineData("0 hmoveto 1 2 3 4 5 6 7 8 9 10 11 12 50 flex", "0 0 36 42")]
    [InlineData("0 hmoveto 1 2 3 4 5 6 7 8 9 hflex1", "0 0 31 14")]
    [InlineData("0 hmoveto 10 1 10 1 10 1 10 1 10 1 90 flex1", "0 0 140 5")]
    [InlineData("0 hmoveto 1 10 1 10 1 10 1 10 1 10 90 flex1", "0 0 5 140")]
    [InlineData("0 hmoveto 1 1 dotsection 5 6 rlineto", "0 0 5 6")]
    [InlineData("0 hmoveto 1.5 -2.25 rlineto", "0 -2.25 1.5 0")]
    [InlineData("0 hmoveto #EF #8B #F700 #8B rlineto", "0 0 208 0")]
    public void The_box_holds_every_point_the_outline_goes_through_or_bends_to(string code, string? box)
    {
        // The last line writes its numbers on one byte and on two: 100, 0, 108 and 0.
        Run(code + " endchar").Should().Be(new CharstringResult(500, box is null ? null : Box(box), CharstringFault.None));
    }

    [Theory]
    [InlineData("3 0 and", 0)]
    [InlineData("3 4 and", 1)]
    [InlineData("0 4 or", 1)]
    [InlineData("0 0 or", 0)]
    [InlineData("0 not", 1)]
    [InlineData("3 not", 0)]
    [InlineData("-3 abs", 3)]
    [InlineData("3 4 add", 7)]
    [InlineData("9 4 sub", 5)]
    [InlineData("9 2 div", 4.5)]
    [InlineData("-9 neg", 9)]
    [InlineData("9 9 eq", 1)]
    [InlineData("9 8 eq", 0)]
    [InlineData("9 8 drop", 9)]
    [InlineData("9 31 put 31 get", 9)]
    [InlineData("5 get", 0)]
    [InlineData("8 9 1 2 ifelse", 8)]
    [InlineData("8 9 2 2 ifelse", 8)]
    [InlineData("8 9 3 2 ifelse", 9)]
    [InlineData("random", 0.5)]
    [InlineData("3 4 mul", 12)]
    [InlineData("16 sqrt", 4)]
    [InlineData("3 dup mul", 9)]
    [InlineData("3 9 exch sub", 6)]
    [InlineData("7 8 9 0 index sub sub sub", -1, "7-(8-(9-9)), the top one again")]
    [InlineData("7 8 9 -5 index add add add", 33)]
    [InlineData("7 8 9 2 index add add add", 31)]
    [InlineData("1 2 3 3 1 roll 100 mul exch 10 mul add add", 213, "3 1 2")]
    [InlineData("1 2 3 3 -1 roll 100 mul exch 10 mul add add", 132, "2 3 1")]
    [InlineData("5 0 3 roll", 5)]
    public void Arithmetic_gives_what_the_format_says(string code, double expected, string? note = null)
    {
        _ = note;

        // Drawn as a line that far across, or, as a check that nothing else is left, as a width that is not there.
        var result = Run($"0 hmoveto {code} 1 rlineto endchar");

        result.Should().Be(new CharstringResult(500, new PdfRectangle(0, 0, expected, 1), CharstringFault.None));
    }

    [Theory]
    [InlineData("rmoveto", nameof(CharstringFault.Operands))]
    [InlineData("1 rmoveto", nameof(CharstringFault.Operands))]
    [InlineData("hmoveto", nameof(CharstringFault.Operands))]
    [InlineData("callsubr", nameof(CharstringFault.Operands))]
    [InlineData("1 add", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 ifelse", nameof(CharstringFault.Operands))]
    [InlineData("1 32 put", nameof(CharstringFault.Operands))]
    [InlineData("1 -1 put", nameof(CharstringFault.Operands))]
    [InlineData("32 get", nameof(CharstringFault.Operands))]
    [InlineData("-1 get", nameof(CharstringFault.Operands))]
    [InlineData("1 2 2 index", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 1 roll", nameof(CharstringFault.Operands))]
    [InlineData("1 -1 1 roll", nameof(CharstringFault.Operands))]
    [InlineData("1 0 div", nameof(CharstringFault.Operands))]
    [InlineData("0 0 div", nameof(CharstringFault.Operands))]
    [InlineData("-1 sqrt", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 4 5 6 hflex", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 4 5 6 7 8 9 10 11 12 flex", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 4 5 6 7 8 hflex1", nameof(CharstringFault.Operands))]
    [InlineData("1 2 3 4 5 6 7 8 9 10 flex1", nameof(CharstringFault.Operands))]
    [InlineData("#1C00", nameof(CharstringFault.Truncated))]
    [InlineData("#F7", nameof(CharstringFault.Truncated))]
    [InlineData("#FF000000", nameof(CharstringFault.Truncated))]
    [InlineData("#0C", nameof(CharstringFault.Truncated))]
    [InlineData("1 2 hstemhm 1 2 hintmask", nameof(CharstringFault.Truncated))]
    [InlineData("0 callsubr", nameof(CharstringFault.Subroutine))]
    [InlineData("-108 callgsubr", nameof(CharstringFault.Subroutine))]
    [InlineData("1 2 200 201 endchar", nameof(CharstringFault.Component))]
    [InlineData("1 2 300 65 endchar", nameof(CharstringFault.Component))]
    public void A_charstring_that_does_not_hold_together_has_no_box_and_keeps_its_width(string code, string fault)
    {
        Run($"7 3 4 rmoveto 5 6 rlineto {code}").Should().Be(new CharstringResult(607, null, Enum.Parse<CharstringFault>(fault)));
    }

    [Fact]
    public void Forty_eight_operands_are_taken_and_no_more()
    {
        var numbers = string.Join(' ', Enumerable.Repeat("1", 48));

        Run($"0 hmoveto {numbers} rlineto endchar").Box.Should().Be(new PdfRectangle(0, 0, 24, 24));
        Run($"0 hmoveto 1 {numbers} rlineto endchar").Fault.Should().Be(CharstringFault.Operands);
    }

    [Fact]
    public void Numbers_that_leave_what_a_font_can_hold_are_a_fault()
    {
        var squares = string.Join(' ', Enumerable.Repeat("dup mul", 12));

        Run($"0 hmoveto 30000 {squares} 0 rlineto endchar").Fault.Should().Be(CharstringFault.Operands);

        // Some 1.4 × 10^308 is a number yet, and a line that long is drawn; two of them, one after the other, lead nowhere.
        var huge = $"30000 {string.Join(' ', Enumerable.Repeat("dup mul", 6))} {string.Join(' ', Enumerable.Repeat("30000 mul", 4))} 5000 mul 0";
        Run($"0 hmoveto {huge} rlineto endchar").Fault.Should().Be(CharstringFault.None);
        Run($"0 hmoveto {huge} {huge} rlineto endchar").Should().Be(new CharstringResult(500, null, CharstringFault.Operands));
    }

    [Theory]
    [InlineData(1, 107)]
    [InlineData(1239, 107)]
    [InlineData(1240, 1131)]
    [InlineData(33899, 1131)]
    [InlineData(33900, 32768)]
    public void A_call_counts_from_a_bias_the_number_of_subroutines_gives(int count, int bias)
    {
        var subroutines = Enumerable.Repeat(Code("return"), count - 1).Append(Code("5 6 rlineto return")).ToList();
        var last = (count - 1 - bias).ToString(CultureInfo.InvariantCulture);
        var font = Read(new CffFile { Glyphs = [Code("endchar"), Code($"0 hmoveto {last} callsubr {last} callgsubr endchar")], Global = subroutines, Local = [subroutines] });
        var use = new CffSubroutineUse(font);

        new CharstringInterpreter(font, 100).Run(1, use).Box.Should().Be(new PdfRectangle(0, 0, 10, 12));

        (use.IsGlobalUsed(count - 1), use.IsLocalUsed(0, count - 1)).Should().Be((true, true));
        (count > 1 && (use.IsGlobalUsed(0) || use.IsLocalUsed(0, 0))).Should().BeFalse();
    }

    [Fact]
    public void A_subroutine_may_end_the_glyph_and_need_not_return()
    {
        var font = Read(new CffFile { Glyphs = [Code("0 hmoveto -107 callsubr 5 6 rlineto"), Code("0 hmoveto -106 callsubr 5 6 rlineto")], Local = [[Code("endchar"), Code("1 1 rlineto")]] });
        var charstrings = new CharstringInterpreter(font, 100);

        charstrings.Run(0).Should().Be(new CharstringResult(500, null, CharstringFault.None, Depth: 1));
        charstrings.Run(1).Box.Should().Be(new PdfRectangle(0, 0, 6, 7));
    }

    [Fact]
    public void Calls_nest_ten_deep_and_no_more()
    {
        // Each subroutine calls the next; the last ends the glyph.
        var chain = Enumerable.Range(1, 10).Select(next => Code($"{next - 107} callsubr return")).Append(Code("endchar")).ToList();
        var font = Read(new CffFile { Glyphs = [Code("-106 callsubr"), Code("-107 callsubr")], Local = [chain] });
        var charstrings = new CharstringInterpreter(font, 100);

        charstrings.Run(0).Fault.Should().Be(CharstringFault.None);
        charstrings.Run(1).Fault.Should().Be(CharstringFault.Subroutine);
    }

    [Fact]
    public void A_glyph_that_calls_itself_ends()
    {
        var font = Read(new CffFile { Glyphs = [Code("-107 callsubr")], Local = [[Code("-107 callsubr")]] });

        new CharstringInterpreter(font, int.MaxValue).Run(0).Fault.Should().Be(CharstringFault.Subroutine);
    }

    [Fact]
    public void How_deep_calls_go_is_the_deepest_of_them()
    {
        var file = new CffFile { Glyphs = [CffFile.Code("-107 callsubr -106 callsubr endchar")], Local = [[CffFile.Code("-106 callsubr return"), CffFile.Code("return")]] };

        new CharstringInterpreter(CffFont.Read(file.ToArray())!, 100).Run(0).Depth.Should().Be(2);
    }

    [Fact]
    public void The_operators_of_a_glyph_are_counted_to_the_bound_its_subroutines_among_them()
    {
        // Ten levels that each call the next a hundred times: valid, and more steps than any machine takes.
        var bomb = Enumerable.Range(1, 9).Select(next => Code(string.Concat(Enumerable.Repeat($"{next - 107} callsubr ", 100)))).Append(Code("return")).ToList();
        var font = Read(new CffFile { Glyphs = [Code("7 -107 callsubr endchar"), Code("7 0 hmoveto 1 1 rlineto endchar")], Local = [bomb] });

        new CharstringInterpreter(font, 65_536).Run(0).Should().Be(new CharstringResult(500, null, CharstringFault.Limit, Depth: 10));
        new CharstringInterpreter(font, 3).Run(1).Fault.Should().Be(CharstringFault.None);
        new CharstringInterpreter(font, 2).Run(1).Should().Be(new CharstringResult(607, null, CharstringFault.Limit));
    }

    [Fact]
    public void An_accented_glyph_is_composed_of_two_by_their_standard_codes()
    {
        // The set names a space, an A and an acute accent; 65 and 194 are their codes.
        var font = Read(new CffFile
        {
            Glyphs = [Code("endchar"), Code("9 0 hmoveto 10 20 rlineto endchar"), Code("8 1 hmoveto 2 3 rlineto endchar"), Code("7 100 200 65 194 endchar"), Code("7 100 200 65 193 endchar")],
            Set = [0, .. FontFile.Words(34, 125, 171, 124)],
        });
        var charstrings = new CharstringInterpreter(font, 100);

        charstrings.Run(3).Should().Be(new CharstringResult(607, new PdfRectangle(0, 0, 103, 203), CharstringFault.None, Base: 1, Accent: 2));
        charstrings.Run(4).Fault.Should().Be(CharstringFault.Component, "the accent is composed itself, of glyph 4");
        charstrings.Run(1).Should().Be(new CharstringResult(609, new PdfRectangle(0, 0, 10, 20), CharstringFault.None));
    }

    [Theory]
    [InlineData("0 hmoveto random drop endchar")]
    [InlineData("0 hmoveto add")]
    public void A_charstring_whose_calls_cannot_be_known_uses_every_subroutine(string code)
    {
        var font = Read(new CffFile
        {
            Glyphs = [Code(code)],
            Global = [Code("return")],
            Local = [[Code("return")], [Code("return")]],
            Widths = [(0, 0), (0, 0)],
            Select = [0, 0],
        });
        var use = new CffSubroutineUse(font);

        _ = new CharstringInterpreter(font, 100).Run(0, use);

        (use.IsGlobalUsed(0), use.IsLocalUsed(0, 0), use.IsLocalUsed(1, 0)).Should().Be((true, true, false));
    }

    [Fact]
    public void What_a_glyph_stored_is_gone_for_the_next()
    {
        var font = Read(new CffFile { Glyphs = [Code("0 hmoveto 9 0 put endchar"), Code("0 hmoveto 0 get 1 rlineto endchar")] });
        var charstrings = new CharstringInterpreter(font, 100);

        _ = charstrings.Run(0);
        charstrings.Run(1).Box.Should().Be(new PdfRectangle(0, 0, 0, 1));
    }

    [Fact]
    public void Stems_without_end_are_a_fault()
    {
        // Calls within calls of 24 stems an operator, then the last sixteen: 1,048,576, and one more.
        byte[] stems = [.. Enumerable.Repeat((byte)140, 48), 18, 11];
        byte[] Calls(int count, int subroutine, string end) => Code(string.Concat(Enumerable.Repeat($"{subroutine} callsubr ", count)) + end);
        byte[] Glyph(int last) =>
        [
            .. Calls(4, -105, ""), .. Calls(36, -106, ""), .. Calls(90, -107, ""), .. Enumerable.Repeat((byte)140, 2 * last), .. Code("hstem endchar"),
        ];
        var file = new CffFile { Glyphs = [Glyph(16), Glyph(17)], Local = [[stems, Calls(100, -107, "return"), Calls(100, -106, "return")]] };

        var charstrings = new CharstringInterpreter(CffFont.Read(file.ToArray())!, int.MaxValue);

        (charstrings.Run(0).Fault, charstrings.Run(1).Fault).Should().Be((CharstringFault.None, CharstringFault.Operands));
    }

    [Fact]
    public void A_point_that_is_no_number_is_a_fault_and_not_a_glyph_without_outline()
    {
        // The largest numbers a font can compute: the sums of a flex1 leave them, one to each infinity.
        var large = "32767 " + string.Concat(Enumerable.Repeat("dup mul ", 6)) + string.Concat(Enumerable.Repeat("32767 mul ", 4)) + "7 mul 0 put ";
        var file = new CffFile { Glyphs = [Code("0 hmoveto " + large + string.Concat(Enumerable.Repeat("0 get ", 10)) + "0 flex1 endchar")] };

        new CharstringInterpreter(CffFont.Read(file.ToArray())!, 65_536).Run(0).Fault.Should().Be(CharstringFault.Operands);
    }

    [Fact]
    public void What_a_charstring_executes_is_counted_in_what_the_font_costs()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto " + string.Concat(Enumerable.Repeat("1 1 rlineto ", 100)) + "endchar")] };
        var (program, _) = Open(file.ToArray());
        var before = program.Cost;

        _ = program.RunCharstring(1);

        program.Cost.Should().Be(before + (102 * 48));
    }

    [Fact]
    public void Each_glyph_past_the_operators_throws_where_the_caller_asked_for_it()
    {
        var file = new CffFile { Glyphs = [Code("endchar"), Code("0 hmoveto 1 1 rlineto endchar"), Code("0 hmoveto 1 1 rlineto endchar")] };
        var (program, diagnostics) = OpenUnder(PdfReaderLimits.Default with { MaxCharstringOperations = 2 }, file.ToArray(), throws: true);

        foreach (var glyph in Enumerable.Range(1, 2))
        {
            FluentActions.Invoking(() => program.BoxOf(glyph)).Should().Throw<PdfLimitExceededException>();
            FluentActions.Invoking(() => program.AdvanceOf(glyph)).Should().Throw<PdfLimitExceededException>();
        }

        diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Running_a_glyph_allocates_nothing()
    {
        var font = CffFont.Read(FontPrograms.Open(TestFonts.Read(TestFonts.Stix)).Program.LoadTable(FontTag.Cff))!;
        var charstrings = new CharstringInterpreter(font, 65_536);
        var use = new CffSubroutineUse(font);
        _ = charstrings.Run(40, use);

        var allocated = Allocations.Least(
            () =>
            {
                for (var glyph = 0; glyph < 500; glyph++)
                {
                    _ = charstrings.Run(glyph, use);
                }

                return 0;
            },
            out _);

        allocated.Should().Be(0);
    }

    private static CffFont Read(CffFile file) => CffFont.Read(file.ToArray())!;

    private static CharstringResult Run(string code) => new CharstringInterpreter(Read(new CffFile { Glyphs = [Code("endchar"), Code(code)] }), 1000).Run(1);

    private static PdfRectangle Box(string numbers)
    {
        var sides = numbers.Split(' ').Select(side => double.Parse(side, CultureInfo.InvariantCulture)).ToArray();
        return new PdfRectangle(sides[0], sides[1], sides[2], sides[3]);
    }
}
