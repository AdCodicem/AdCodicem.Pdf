using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

public class TokenTemplateTests
{
    /// <summary>A value without a variable, what is kept of it, and what it weighs: its tokens, and one for sixteen characters.</summary>
    [Theory]
    [InlineData("  a", "a", 1)]
    [InlineData("a , 1px 50% 2 #b", "a , 1px 50% 2 #b", 12)]
    [InlineData("a/* kept as it is */b", "a/* kept as it is */b", 3)]
    [InlineData("'s' a", "'s' a", 3)]
    [InlineData("'s", "'s'", 2)]
    [InlineData("url(a", "url(a)", 2)]
    [InlineData("a b\\", "a b\\\uFFFD", 4)]
    [InlineData("f(a", "f(a)", 3)]
    [InlineData("a+b", "a+b", 3)]
    public void A_value_without_a_variable_is_kept_as_it_is_and_ended_where_it_is_not(string css, string text, int weight)
    {
        using var tokens = CssTokenList.Read(css);

        var template = TokenTemplate.Read(new CssComponentValues(tokens, 0, tokens.Count));

        template!.HasReference.Should().BeFalse();
        template.IsReference.Should().BeFalse();
        template.PartCount.Should().Be(1);
        var value = template.Expand(new Nothing(), limit: 0, out var work, out var isOverLimit);
        (value!.Text, value.Weight, work, isOverLimit).Should().Be((text, weight, 0, false));
    }

    [Fact]
    public void A_value_of_nothing_is_an_empty_text()
    {
        using var tokens = CssTokenList.Read("  ");

        var template = TokenTemplate.Read(new CssComponentValues(tokens, 0, tokens.Count));

        template!.PartCount.Should().Be(0);
        template.Expand(new Nothing(), limit: 0, out _, out _)!.Text.Should().BeEmpty();
    }

    private sealed class Nothing : ICustomProperties
    {
        public CustomPropertyValue? Find(CustomPropertyName name) => null;
    }
}
