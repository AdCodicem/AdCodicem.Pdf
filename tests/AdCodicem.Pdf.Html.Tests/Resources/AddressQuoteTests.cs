using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>What a finding shows of an address a document chose.</summary>
public class AddressQuoteTests
{
    [Theory]
    [InlineData("a/b.css?v=3", "a/b.css?v=3")]
    [InlineData("a b", "a%20b")]
    [InlineData("a\nb\u001F", "a%0Ab%1F")]
    [InlineData("a\u007Fb", "a%7Fb")]
    public void An_address_is_quoted_on_one_line_of_visible_characters(string address, string expected) =>
        AddressQuote.Of(address).Should().Be(expected);

    [Fact]
    public void Two_places_whose_addresses_start_the_same_have_two_names_and_a_short_one_its_own()
    {
        var start = new string('a', 127);

        AddressQuote.NameOf(start).Should().Be(start);
        AddressQuote.NameOf(start + "b").Should().MatchRegex(@"^a{127}\.\.\.\[[0-9a-f]{12}\]$").And.Be(AddressQuote.NameOf(start + "b")).And.NotBe(AddressQuote.NameOf(start + "c"));
    }

    /// <summary>A case of its own: what runs the tests does not keep half a character it passes to one.</summary>
    [Fact]
    public void Half_a_character_at_the_end_is_quoted_as_what_replaces_it() => AddressQuote.Of("a\uD83D").Should().Be("a%EF%BF%BD");
}
