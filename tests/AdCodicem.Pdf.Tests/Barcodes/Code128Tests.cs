using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The bars of a Code 128 say its text, in the fewest symbol characters, by one rule where several would do.</summary>
public class Code128Tests
{
    /// <summary>Texts of pieces that make an encoder change sets: digits, odd and even, capitals, small letters and controls.</summary>
    private static Gen<string> Texts(int pieces) =>
        from count in Gen.Choose(1, pieces)
        from parts in Gen.Elements("1", "23", "0000", "A", "Z", "a", "~", "\n", "\0", "\x7F", " ", "-").ArrayOf(count)
        select string.Concat(parts);

    [Theory]
    [InlineData("A", new[] { 104, 33, 34, 106 })]                                       // B before A.
    [InlineData("12", new[] { 105, 12, 14, 106 })]                                      // C before both.
    [InlineData("1", new[] { 104, 17, 18, 106 })]
    [InlineData("123", new[] { 104, 17, 18, 19, 8, 106 })]                              // As long in C and B, with a change more.
    [InlineData("AB1234", new[] { 104, 33, 34, 99, 12, 34, 102, 106 })]                 // Four digits at the end are worth the change.
    [InlineData("A12", new[] { 104, 33, 17, 18, 19, 106 })]                             // Two are not: B goes on rather than change.
    [InlineData("a\nb", new[] { 104, 65, 98, 74, 66, 27, 106 })]                        // One control among small letters: a shift.
    [InlineData("\0\0", new[] { 103, 64, 64, 89, 106 })]
    [InlineData("a\n\n", new[] { 104, 65, 101, 74, 74, 65, 106 })]                      // Two controls: a change costs as much as two shifts, and less.
    public void A_text_is_encoded_in_the_sets_the_rule_chooses(string text, int[] values)
    {
        Code128Symbol.Values(Code128.Create(text).Pattern).Should().Equal(values);
    }

    /// <summary>
    /// The worked examples of Wikipedia's "Code 128" (read on 2026-12-30). Its check digit's, PJJ123C, starts in set A, whose value is one less
    /// than B's, and so is its check, 54. Those of its choice of sets are given by their lengths.
    /// </summary>
    [Fact]
    public void The_public_worked_examples_are_encoded_as_published()
    {
        Code128Symbol.Values(Code128.Create("PJJ123C").Pattern).Should().Equal(104, 48, 42, 42, 17, 18, 19, 35, 54 + 1, 106);
        Code128.Create("A").Pattern.Elements[..12].ToArray().Should().Equal(2, 1, 1, 2, 1, 4, 1, 1, 1, 3, 2, 3);
        Code128.Create("A").Pattern.Elements[^7..].ToArray().Should().Equal(2, 3, 3, 1, 1, 1, 2);
        Code128Symbol.Values(Code128.Create("X00Y").Pattern).Should().Equal(104, 56, 16, 16, 57, (104 + 56 + (2 * 16) + (3 * 16) + (4 * 57)) % 103, 106);
        Code128Symbol.Values(Code128.Create("098x1234567y23").Pattern).Should().HaveCount(16);
    }

    [Fact]
    public void Any_ascii_text_reads_back_from_its_bars()
    {
        Prop.ForAll(Texts(60).ToArbitrary(), text => Code128Symbol.Text(Code128.Create(text).Pattern) == text).Check(PropertyTests.Settings);
        var all = string.Concat(Enumerable.Range(0, 128).Select(value => (char)value));

        foreach (var half in new[] { all[..64], all[64..] })
        {
            Code128Symbol.Text(Code128.Create(half).Pattern).Should().Be(half);
        }

        for (var pair = 0; pair < 100; pair++)
        {
            var digits = pair.ToString("D2", CultureInfo.InvariantCulture);
            Code128Symbol.Values(Code128.Create(digits).Pattern)[1].Should().Be(pair);
        }
    }

    [Theory]
    [InlineData("0109506000134352", new[] { 105, 102, 1, 9, 50, 60, 0, 13, 43, 52, 94, 106 })]   // FNC1 is of every set, C among them.
    [InlineData("10AB\u001D2112", new[] { 104, 102, 17, 16, 33, 34, 102, 99, 21, 12, 8, 106 })]                 // As long from C, with a change more.
    public void Gs1_data_starts_with_fnc1_and_has_it_for_each_separator(string elements, int[] values)
    {
        var pattern = Code128Encoder.EncodeGs1(elements);

        Code128Symbol.Values(pattern).Should().Equal(values);
        Code128Symbol.Text(pattern).Should().Be("\x1D" + elements);
    }

    [Fact]
    public void Any_gs1_data_reads_back_and_no_choice_of_sets_is_shorter()
    {
        var elements = from count in Gen.Choose(1, 6)
                       from parts in Gen.Elements("1", "23", "0000", "A", "a", "-", "\x1D").ArrayOf(count)
                       select string.Concat(parts);
        Prop.ForAll(elements.Where(text => text.Length <= 11).ToArbitrary(), text =>
        {
            var pattern = Code128Encoder.EncodeGs1(text);
            return Code128Symbol.Text(pattern) == "\x1D" + text && Code128Symbol.Values(pattern).Length == Code128Symbol.Fewest("\x80" + text.Replace('\x1D', '\x80'));
        }).Check(PropertyTests.Settings);
    }

    [Fact]
    public void Gs1_data_no_code_holds_is_refused()
    {
        foreach (var text in new[] { "", "é", "\x80", new string('1', 251), new string('1', 250), new string('a', 125) })
        {
            FluentActions.Invoking(() => Code128Encoder.EncodeGs1(text)).Should().Throw<ArgumentException>().WithParameterName("text");
        }

        Code128Symbol.Values(Code128Encoder.EncodeGs1(new string('1', 248))).Should().HaveCount(Code128.MaximumSymbolCharacters);
    }

    [Fact]
    public void No_choice_of_sets_is_shorter()
    {
        Prop.ForAll(Texts(7).Where(text => text.Length <= 12).ToArbitrary(), text => Code128Symbol.Values(Code128.Create(text).Pattern).Length == Code128Symbol.Fewest(text))
            .Check(PropertyTests.Settings);
    }

    [Theory]
    [InlineData('7', 250)]
    [InlineData('a', 125)]
    [InlineData('\n', 125)]
    public void A_code_holds_128_symbol_characters_and_no_more(char character, int most)
    {
        var code = Code128.Create(new(character, most));

        Code128Symbol.Values(code.Pattern).Should().HaveCount(Code128.MaximumSymbolCharacters);
        code.WidthAt(1).Should().Be((128 * 11) + 2 + 20);
        FluentActions.Invoking(() => Code128.Create(new(character, most + 1))).Should().Throw<ArgumentException>()
            .WithParameterName("text").WithMessage("A Code 128 holds *at most*");
    }

    [Fact]
    public void A_text_longer_than_any_code_is_refused_for_its_length()
    {
        FluentActions.Invoking(() => Code128.Create(new('7', 251))).Should().Throw<ArgumentException>().WithMessage("*250 characters, all digits,*251*");
    }

    [Fact]
    public void A_text_no_code_128_holds_is_refused_and_a_huge_one_before_any_work()
    {
        FluentActions.Invoking(() => Code128.Create(null!)).Should().Throw<ArgumentNullException>().WithParameterName("text");
        FluentActions.Invoking(() => Code128.Create(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*none was given*");
        FluentActions.Invoking(() => Code128.Create("café")).Should().Throw<ArgumentException>().WithParameterName("text").WithMessage("*U+00E9 at 3*");
        FluentActions.Invoking(() => Code128.Create("a\uD800")).Should().Throw<ArgumentException>().WithMessage("*U+D800 at 1*");
        FluentActions.Invoking(() => Code128.Create("\x80")).Should().Throw<ArgumentException>();

        var huge = new string('1', 1_000_000);
        var refuse = () =>
        {
            try
            {
                Code128.Create(huge);
                return false;
            }
            catch (ArgumentException)
            {
                return true;
            }
        };
        Allocations.Least(refuse, out var refused).Should().BeLessThan(16_000);
        refused.Should().BeTrue();
    }

    [Fact]
    public void Gs1_data_starts_with_fnc1_and_is_printed_with_its_identifiers_in_parentheses()
    {
        var data = Gs1Data.Parse("(01)09506000134352(10)ABC123(17)201231");
        var code = Code128.Create(data);

        code.Text.Should().Be("(01)09506000134352(10)ABC123(17)201231");
        Code128Symbol.Text(code.Pattern).Should().Be("\u001D010950600013435210ABC123\u001D17201231");
        Code128Symbol.Values(code.Pattern)[..2].Should().Equal(105, 102);
        Code128.Create(data).Should().Be(code);
        Code128.Create(data.ElementString).Should().NotBe(code, "a Code 128 of the same characters is not a GS1-128");
        FluentActions.Invoking(() => Code128.Create((Gs1Data)null!)).Should().Throw<ArgumentNullException>().WithParameterName("data");
    }

    [Fact]
    public void Gs1_data_has_48_characters_at_most_its_separators_among_them()
    {
        // 16 for the GTIN, 2 and 20 for the batch, its separator, 2 and 7 for the serial number.
        Code128.Create(Gs1Data.Parse("(01)09506000134352(10)ABCDEFGHIJKLMNOPQRST(21)1234567")).Should().NotBeNull();
        FluentActions.Invoking(() => Code128.Create(Gs1Data.Parse("(01)09506000134352(10)ABCDEFGHIJKLMNOPQRST(21)12345678"))).Should().Throw<ArgumentException>()
            .WithParameterName("data").WithMessage("A GS1-128 holds 48 characters at most, and the data has 49.*");
    }

    [Fact]
    public void Codes_of_the_same_text_are_equal_and_encoding_allocates_the_code_alone()
    {
        var code = Code128.Create("ABC-000123");

        Code128.Create("ABC-000123").Should().Be(code);
        Code128.Create("ABC-000123").GetHashCode().Should().Be(code.GetHashCode());
        Code128.Create("ABC-000124").Should().NotBe(code);
        code.Pattern.Equals((object)"ABC").Should().BeFalse();
        code.Text.Should().Be("ABC-000123");

        // The record, its pattern and the array of its widths.
        Allocations.Least(() => Code128.Create("ABC-000123"), out _).Should().BeLessThan(40 + 40 + 24 + (6 * 12) + 8 + 1);
        code.Pattern.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_width_follows_from_the_module_quiet_zones_included()
    {
        // Ten modules, the start, one letter, the check, the stop and ten modules.
        Code128.Create("A").WidthAt(0.5).Should().Be((10 + 11 + 11 + 11 + 13 + 10) * 0.5);

        foreach (var module in new[] { 0, -1, 0.0009, double.NaN, double.PositiveInfinity, 1e39 })
        {
            FluentActions.Invoking(() => Code128.Create("A").WidthAt(module)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("module");
        }
    }
}
