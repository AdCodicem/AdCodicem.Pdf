using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>An+B (CSS Syntax 3, section 6), beside what css-parsing-tests asserts of its writing.</summary>
public class CssNthTests
{
    [Theory]
    [InlineData(0, 3, "3")]
    [InlineData(0, 0, "")]
    [InlineData(0, -1, "")]
    [InlineData(1, 0, "1 2 3 4 5 6 7 8")]
    [InlineData(2, 0, "2 4 6 8")]
    [InlineData(2, 1, "1 3 5 7")]
    [InlineData(3, -1, "2 5 8")]
    [InlineData(-1, 3, "1 2 3")]
    [InlineData(-2, 5, "1 3 5")]
    [InlineData(-2, 0, "")]
    [InlineData(5, 20, "")]
    public void The_places_are_A_times_n_and_B(int step, int offset, string places)
    {
        var nth = new CssNth(step, offset);

        string.Join(' ', Enumerable.Range(1, 8).Where(nth.Includes)).Should().Be(places);
    }

    [Fact]
    public void The_greatest_numbers_do_not_overflow()
    {
        new CssNth(int.MinValue, int.MinValue).Includes(1).Should().BeFalse();
        new CssNth(-1, int.MaxValue).Includes(1).Should().BeTrue();
        new CssNth(1, int.MinValue).Includes(int.MaxValue).Should().BeTrue();
        new CssNth(-1, int.MinValue).Includes(1).Should().BeFalse();
    }

    [Theory]
    [InlineData("99999999999999999999", 0, int.MaxValue)]
    [InlineData("-99999999999999999999n", int.MinValue, 0)]
    [InlineData("n-99999999999999999999", 1, int.MinValue)]
    [InlineData("n + 99999999999999999999", 1, int.MaxValue)]
    [InlineData("E\\76 EN", 2, 0)]
    [InlineData("\\6e-\\31", 1, -1)]
    public void An_integer_is_held_to_32_bits_and_a_name_is_what_its_escapes_name(string text, int step, int offset)
    {
        Read(text, out var nth, out _).Should().BeTrue();

        nth.Should().Be(new CssNth(step, offset));
    }

    [Theory]
    [InlineData("2n of a", 1)]
    [InlineData("2n+1 of a", 2)]
    [InlineData("2n + 1 of a", 5)]
    [InlineData("even of a", 1)]
    [InlineData(" 3 of a", 2)]
    public void What_follows_is_left_to_be_read_with_its_white_space(string text, int position)
    {
        Read(text, out _, out var left).Should().BeTrue();

        left.Should().Be(position);
    }

    [Theory]
    [InlineData("")]
    [InlineData("+")]
    [InlineData("+ n")]
    [InlineData("+ 2n")]
    [InlineData("+even")]
    [InlineData("-")]
    [InlineData("--n")]
    [InlineData("\\2d")]
    [InlineData("a")]
    [InlineData("nn")]
    [InlineData("n-a")]
    [InlineData("n-1a")]
    [InlineData("n- -1")]
    [InlineData("n + -1")]
    [InlineData("n +1.5")]
    [InlineData("n + a")]
    [InlineData("1.5")]
    [InlineData("1.5n")]
    [InlineData("1px")]
    [InlineData("(n)")]
    public void Anything_else_is_none(string text) => Read(text, out _, out _).Should().BeFalse();

    private static bool Read(string text, out CssNth nth, out int position)
    {
        using var tokens = CssTokenList.Read(text);
        var values = new CssComponentValues(tokens, 0, tokens.Count);
        var isRead = CssNth.TryRead(ref values, out nth);
        position = values.Position;

        return isRead;
    }
}
