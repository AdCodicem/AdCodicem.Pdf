using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

public class CssNamesTests
{
    [Theory]
    [InlineData("Ab")]
    [InlineData("ab")]
    [InlineData("\u00C9A", "\u00C9a")]
    [InlineData("", "")]
    public void A_name_in_lowercase_has_the_number_of_that_name(string name, string lowercase = "ab")
    {
        var names = new CssNames();
        var number = names.LowercaseNumberOf(name);

        names[number].Should().Be(lowercase);
        names.NumberOf(lowercase).Should().Be(number);
    }

    [Theory]
    [InlineData(CssTokenList.NameLength)]
    [InlineData(CssTokenList.NameLength + 1)]
    [InlineData(100_000)]
    public void A_name_in_lowercase_may_have_any_length(int length)
    {
        var names = new CssNames();

        names[names.LowercaseNumberOf(new string('A', length))].Should().Be(new string('a', length));
    }
}
