using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>The values of old attributes, which take the start of a text and leave what they do not know (HTML Standard, section 2.3).</summary>
public class LegacyValuesTests
{
    [Theory]
    [InlineData("100", "100px")]
    [InlineData(" \t100px", "100px")]
    [InlineData("50%", "50%")]
    [InlineData("50.5%", "50.5%")]
    [InlineData("50.", "50px")]
    [InlineData("50.x", "50px")]
    [InlineData("50.%", "50%")]
    [InlineData("50 %", "50px")]
    [InlineData("", null)]
    [InlineData("x", null)]
    [InlineData("-5", null)]
    [InlineData("+5", null)]
    [InlineData(".5", null)]
    [InlineData("0", "0px")]
    public void A_dimension(string text, string? expected) => LegacyValues.ReadDimension(text)?.ToString().Should().Be(expected);

    [Fact]
    public void A_dimension_no_page_has_is_held_to_what_the_layout_counts_in() =>
        ((LengthValue)LegacyValues.ReadDimension(new string('9', 1000))!).Pixels.Should().Be(StyleValue.MaxPixels);

    [Theory]
    [InlineData("0")]
    [InlineData("0%")]
    [InlineData("0.0")]
    [InlineData("x")]
    public void A_dimension_that_is_not_zero(string text) => LegacyValues.ReadNonzeroDimension(text).Should().BeNull();

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" +12x", 12)]
    [InlineData("-12", -12)]
    [InlineData("99999999999", int.MaxValue)]
    [InlineData("-99999999999", -int.MaxValue)]
    [InlineData("x", null)]
    [InlineData("-", null)]
    [InlineData("", null)]
    public void An_integer(string text, int? expected) => LegacyValues.ReadInteger(text).Should().Be(expected);

    [Theory]
    [InlineData("0", 0)]
    [InlineData("-0", 0)]
    [InlineData("-1", null)]
    public void A_count(string text, int? expected) => LegacyValues.ReadCount(text).Should().Be(expected);

    [Theory]
    [InlineData("1", "XSmall")]
    [InlineData("2", "Small")]
    [InlineData("3", "Medium")]
    [InlineData("4", "Large")]
    [InlineData("5", "XLarge")]
    [InlineData("6", "XxLarge")]
    [InlineData("7", "XxxLarge")]
    [InlineData("99999999999", "XxxLarge")]
    [InlineData("0", "XSmall")]
    [InlineData("+1", "Large")]
    [InlineData("-1", "Small")]
    [InlineData("+99999999999", "XxxLarge")]
    [InlineData("-99999999999", "XSmall")]
    [InlineData("+-1", null)]
    [InlineData("+ 1", null)]
    [InlineData("+", null)]
    [InlineData("x", null)]
    public void A_font_size(string text, string? expected) => LegacyValues.ReadFontSize(text)?.ToString().Should().Be(expected);

    [Theory]
    [InlineData("red", "rgb(255, 0, 0)")]
    [InlineData(" Red ", "rgb(255, 0, 0)")]
    [InlineData("#abc", "rgb(170, 187, 204)")]
    [InlineData("#aabbcc", "rgb(170, 187, 204)")]
    [InlineData("aabbcc", "rgb(170, 187, 204)")]
    [InlineData("#ab", "rgb(10, 11, 0)")]
    [InlineData("abc", "rgb(10, 11, 12)")]
    [InlineData("#xyz", "rgb(0, 0, 0)")]
    [InlineData("chucknorris", "rgb(192, 0, 0)")]
    [InlineData("#12345678", "rgb(18, 69, 120)")]
    [InlineData("000000000012000000000034000000000056", "rgb(18, 52, 86)")]
    [InlineData("#", "rgb(0, 0, 0)")]
    [InlineData(" ", "rgb(0, 0, 0)")]
    [InlineData("transparent", null)]
    [InlineData("", null)]
    public void A_color(string text, string? expected) => LegacyValues.ReadColor(text)?.ToString().Should().Be(expected);

    [Fact]
    public void A_color_is_read_from_the_start_of_a_long_text() =>
        LegacyValues.ReadColor(new string('f', 128) + new string('0', 100_000))!.ToString().Should().Be(LegacyValues.ReadColor(new string('f', 128))!.ToString());
}
