using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Component values read one after the other (CSS Syntax 3, sections 5.4.8 to 5.5.10).</summary>
public class CssComponentValuesTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("a", "[a]")]
    [InlineData("a,b", "[a][b]")]
    [InlineData("a, b", "[a][ b]")]
    [InlineData("a,", "[a]")]
    [InlineData(",a", "[][a]")]
    [InlineData("a,,b", "[a][][b]")]
    [InlineData("f(a,b),[c,d],{e,f},(g,h)", "[f(a,b)][[c,d]][{e,f}][(g,h)]")]
    [InlineData("f(a,b", "[f(a,b]")]
    public void Groups_are_what_the_commas_in_no_block_part(string text, string groups)
    {
        using var tokens = CssTokenList.Read(text);
        var values = new CssComponentValues(tokens, 0, tokens.Count);
        var read = string.Empty;

        while (!values.IsEmpty)
        {
            read += $"[{Text(values.ReadToComma())}]";
        }

        read.Should().Be(groups);
        values.Position.Should().Be(tokens.Count);
    }

    [Theory]
    [InlineData(" f(a b) ", "f(a b)")]
    [InlineData("a", "a")]
    [InlineData("a b", null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    public void One_value_alone_is_read_with_the_white_space_around_it_passed(string text, string? value)
    {
        using var tokens = CssTokenList.Read(text);

        var isOnly = new CssComponentValues(tokens, 0, tokens.Count).TryReadOnly(out var read);

        isOnly.Should().Be(value is not null);
        (isOnly ? Text(read) : null).Should().Be(value);
    }

    [Fact]
    public void What_is_in_a_block_ends_where_the_block_does_or_where_what_it_is_in_does()
    {
        using var tokens = CssTokenList.Read("f(a b) c");
        var values = new CssComponentValues(tokens, 0, tokens.Count);

        Text(values.Inside).Should().Be("a b");
        Text(new CssComponentValues(tokens, 0, 2).Inside).Should().Be("a");
        values.Pass();
        values.PassWhiteSpace().Should().BeTrue();
        values.PassWhiteSpace().Should().BeFalse();
        values.Current.Kind.Should().Be(CssTokenKind.Ident);
        values.Pass();
        values.Kind.Should().Be(CssTokenKind.EndOfText);
    }

    private static string Text(CssComponentValues values)
    {
        if (values.IsEmpty)
        {
            return string.Empty;
        }

        var start = values.Current.Start;
        var end = start;

        for (; !values.IsEmpty; values.Pass())
        {
            var last = values.Tokens.After(values.Position, values.Tokens.Count) - 1;
            end = values.Tokens[last].End;
        }

        return values.Tokens.Text[start..end];
    }

    [Fact]
    public void A_value_ends_where_what_it_is_in_does_be_it_at_its_last_token()
    {
        using var tokens = CssTokenList.Read("f(a b) c");
        var values = new CssComponentValues(tokens, 0, 4);

        values.Pass();

        values.Position.Should().Be(4);
    }
}
