using System.Globalization;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Each token of CSS Syntax 3 (section 4), beside what css-parsing-tests asserts.</summary>
public class CssTokenizerTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("color", "Ident")]
    [InlineData("--x", "Ident")]
    [InlineData("--", "Ident")]
    [InlineData("-", "Delim")]
    [InlineData("-1", "Number")]
    [InlineData("-.5", "Number")]
    [InlineData("-a", "Ident")]
    [InlineData("-->", "Cdc")]
    [InlineData("--a>", "Ident Delim")]
    [InlineData("<!--", "Cdo")]
    [InlineData("<!-", "Delim Delim Delim")]
    [InlineData("calc(1px)", "Function Dimension CloseParenthesis")]
    [InlineData("@media", "AtKeyword")]
    [InlineData("@-a", "AtKeyword")]
    [InlineData("@--", "AtKeyword")]
    [InlineData("@", "Delim")]
    [InlineData("@ a", "Delim WhiteSpace Ident")]
    [InlineData("@1", "Delim Number")]
    [InlineData("#a", "Hash")]
    [InlineData("#1", "Hash")]
    [InlineData("#", "Delim")]
    [InlineData("# ", "Delim WhiteSpace")]
    [InlineData("#\\", "Hash")]
    [InlineData("#\\\n", "Delim Delim WhiteSpace")]
    [InlineData("\\", "Ident")]
    [InlineData("\\\n", "Delim WhiteSpace")]
    [InlineData("-\\", "Ident")]
    [InlineData("-\\\n", "Delim Delim WhiteSpace")]
    [InlineData("+", "Delim")]
    [InlineData("+1", "Number")]
    [InlineData("+.5", "Number")]
    [InlineData("+.", "Delim Delim")]
    [InlineData("+a", "Delim Ident")]
    [InlineData(".", "Delim")]
    [InlineData(".5", "Number")]
    [InlineData(".a", "Delim Ident")]
    [InlineData("1%", "Percentage")]
    [InlineData("1px", "Dimension")]
    [InlineData("1--", "Dimension")]
    [InlineData("1-", "Number Delim")]
    [InlineData("1.", "Number Delim")]
    [InlineData("1.e2px", "Number Delim Ident")]
    [InlineData("1.5.5", "Number Number")]
    [InlineData("1e3", "Number")]
    [InlineData("1E-3", "Number")]
    [InlineData("1e+3", "Number")]
    [InlineData("1e", "Dimension")]
    [InlineData("1e-", "Dimension")]
    [InlineData("1e+", "Dimension Delim")]
    [InlineData("a b", "Ident WhiteSpace Ident")]
    [InlineData("a/* b c", "Ident")]
    [InlineData("\\0000411 x", "Ident WhiteSpace Ident")]
    [InlineData("a/**/b", "Ident Ident")]
    [InlineData("a /**/ b", "Ident WhiteSpace WhiteSpace Ident")]
    [InlineData("a/*", "Ident")]
    [InlineData("a/*/", "Ident")]
    [InlineData("/", "Delim")]
    [InlineData("/ *", "Delim WhiteSpace Delim")]
    [InlineData(",:;()[]{}", "Comma Colon Semicolon OpenParenthesis CloseParenthesis OpenBracket CloseBracket OpenBrace CloseBrace")]
    [InlineData("a|b", "Ident Delim Ident")]
    [InlineData("U+26", "Ident Number")]
    public void The_tokens_of_a_text_are_those_the_specification_gives(string text, string kinds)
    {
        using var tokens = CssTokenList.Read(text);

        string.Join(' ', Kinds(tokens)).Should().Be(kinds);
    }

    [Theory]
    [InlineData("'a'", "String", "a")]
    [InlineData("\"a'b\"", "String", "a'b")]
    [InlineData("'a", "String", "a")]
    [InlineData("'", "String", "")]
    [InlineData("'a\\", "String", "a")]
    [InlineData("'a\\\nb'", "String", "ab")]
    [InlineData("'a\\\r\nb'", "String", "ab")]
    [InlineData("'a\\\fb'", "String", "ab")]
    [InlineData("'\\27'", "String", "'")]
    [InlineData("'\\'a'", "String", "'a")]
    [InlineData("'\\e9 t\\E9'", "String", "été")]
    [InlineData("'a\0b'", "String", "a\uFFFDb")]
    [InlineData("'\uD83D\uDE00'", "String", "\uD83D\uDE00")]
    [InlineData("'\\1F600'", "String", "\uD83D\uDE00")]
    [InlineData("'\\0'", "String", "\uFFFD")]
    [InlineData("'\\110000'", "String", "\uFFFD")]
    [InlineData("'\\D83D'", "String", "\uFFFD")]
    [InlineData("'\\0000411'", "String", "A1")]
    [InlineData("'\\41\r\nb'", "String", "Ab")]
    [InlineData("'\\41\rb'", "String", "Ab")]
    [InlineData("'\\41  b'", "String", "A b")]
    [InlineData("\\", "Ident", "\uFFFD")]
    [InlineData("a\\", "Ident", "a\uFFFD")]
    [InlineData("\\-a", "Ident", "-a")]
    [InlineData("\\31 a", "Ident", "1a")]
    [InlineData("a\\:b", "Ident", "a:b")]
    [InlineData("a\0", "Ident", "a\uFFFD")]
    [InlineData("é", "Ident", "é")]
    [InlineData("--é", "Ident", "--é")]
    [InlineData("@me\\64ia", "AtKeyword", "media")]
    [InlineData("#\\31", "Hash", "1")]
    [InlineData("r\\67 b(", "Function", "rgb")]
    [InlineData("1p\\78", "Dimension", "px")]
    [InlineData("url(a)", "Url", "a")]
    [InlineData("URL(a)", "Url", "a")]
    [InlineData("u\\72l(a)", "Url", "a")]
    [InlineData("url( a )", "Url", "a")]
    [InlineData("url(a", "Url", "a")]
    [InlineData("url(a ", "Url", "a")]
    [InlineData("url(", "Url", "")]
    [InlineData("url()", "Url", "")]
    [InlineData("url( )", "Url", "")]
    [InlineData("url(a\\)b)", "Url", "a)b")]
    [InlineData("url(a\\", "Url", "a\uFFFD")]
    [InlineData("url(a\0)", "Url", "a\uFFFD")]
    [InlineData("url('a')", "Function", "url")]
    [InlineData("url( 'a')", "Function", "url")]
    [InlineData("url(a'b)", "BadUrl", "url(a'b)")]
    [InlineData("url(a\"b)", "BadUrl", "url(a\"b)")]
    [InlineData("url(a(b)", "BadUrl", "url(a(b)")]
    [InlineData("url(a b)", "BadUrl", "url(a b)")]
    [InlineData("url(a\u0001)", "BadUrl", "url(a\u0001)")]
    [InlineData("url(a\u007F)", "BadUrl", "url(a\u007F)")]
    [InlineData("url(a\\\n)", "BadUrl", "url(a\\\n)")]
    [InlineData("url(a b\\)c)", "BadUrl", "url(a b\\)c)")]
    [InlineData("url(a b", "BadUrl", "url(a b")]
    public void A_token_s_value_is_what_its_escapes_name(string text, string kind, string value)
    {
        using var tokens = CssTokenList.Read(text);

        tokens[0].Kind.ToString().Should().Be(kind);
        tokens.ValueOf(tokens[0]).Should().Be(value);
        tokens.ValueIs(tokens[0], value).Should().BeTrue();
        tokens.ValueIs(tokens[0], value + "x").Should().BeFalse();
        tokens.ValueIs(tokens[0], "y" + value).Should().BeFalse();
    }

    /// <summary>Apart from the theory above, whose arguments the runner writes as UTF-8, which has no half of a pair.</summary>
    [Fact]
    public void Half_a_surrogate_pair_is_the_replacement_character()
    {
        foreach (var (text, value) in new[] { ("'\uD83D'", "\uFFFD"), ("'\uDE00a'", "\uFFFDa"), ("'\uD83Da'", "\uFFFDa"), ("'\\\uD83D'", "\uFFFD"), ("a\uD83D", "a\uFFFD"), ("\uDE00", "\uFFFD"), ("url(\uD83D)", "\uFFFD") })
        {
            using var tokens = CssTokenList.Read(text);

            tokens.Count.Should().Be(1);
            tokens.ValueOf(tokens[0]).Should().Be(value);
            tokens.ValueIs(tokens[0], value).Should().BeTrue();
        }
    }

    [Theory]
    [InlineData("'a\nb'")]
    [InlineData("'a\r\nb'")]
    [InlineData("'a\fb'")]
    public void A_string_a_line_break_ends_is_bad_and_leaves_the_line_break(string text)
    {
        using var tokens = CssTokenList.Read(text);

        Kinds(tokens).Should().Equal("BadString", "WhiteSpace", "Ident", "String");
        tokens[0].Length.Should().Be(2);
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("12", 12)]
    [InlineData("+12", 12)]
    [InlineData("-12.50", -12.5)]
    [InlineData(".1", 0.1)]
    [InlineData("-.3", -0.3)]
    [InlineData("1234567.891", 1234567.891)]
    [InlineData("0.00000000000001", 1e-14)]
    [InlineData("1e3", 1000)]
    [InlineData("1.5E-3", 0.0015)]
    [InlineData("2e+2", 200)]
    [InlineData("123456789012345678901234567890", 1.2345678901234568e29)]
    [InlineData("0.1000000000000000055511151231257827", 0.1)]
    [InlineData("1e999", double.MaxValue)]
    [InlineData("-1e999", double.MinValue)]
    [InlineData("1e-999", 0)]
    [InlineData("1e99999999999", double.MaxValue)]
    public void A_number_is_the_nearest_double_and_is_finite(string text, double number)
    {
        using var tokens = CssTokenList.Read(text);
        using var percentage = CssTokenList.Read(text + "%");
        using var dimension = CssTokenList.Read(text + "px");

        tokens[0].Number.Should().Be(number);
        tokens[0].IsInteger.Should().Be(!text.AsSpan().ContainsAny('.', 'e', 'E'));
        tokens.HasSign(tokens[0]).Should().Be(text[0] is '+' or '-');
        percentage[0].Number.Should().Be(number);
        percentage[0].Kind.Should().Be(CssTokenKind.Percentage);
        dimension[0].Number.Should().Be(number);
        dimension.ValueOf(dimension[0]).Should().Be("px");
    }

    [Fact]
    public void A_number_reads_the_same_in_every_culture()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("fr-FR") { NumberFormat = { NegativeSign = "~", NumberDecimalSeparator = "," } };

        try
        {
            using var tokens = CssTokenList.Read("-1.5 -1.25e1 TITLE");

            tokens[0].Number.Should().Be(-1.5);
            tokens[2].Number.Should().Be(-12.5);
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            tokens.ValueIsKeyword(tokens[4], "title").Should().BeTrue("no culture changes the case of an ASCII letter");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    /// <summary>Section 4.2, <em>non-ASCII ident code point</em>: the first and the last of each range, and their neighbors.</summary>
    [Theory]
    [InlineData("\u00B7\u00C0\u00D6\u00D8\u00F6\u00F8\u037D\u037F\u1FFF\u200C\u200D\u203F\u2040\u2070\u218F\u2C00\u2FEF\u3001\uD7FF\uF900\uFDCF\uFDF0\uFFFD", CssTokenKind.Ident)]
    [InlineData("\u0080\u00B6\u00B8\u00BF\u00D7\u00F7\u037E\u2000\u200B\u200E\u203E\u2041\u206F\u2190\u2BFF\u2FF0\u3000\uE000\uF8FF\uFDD0\uFDEF\uFFFE\uFFFF", CssTokenKind.Delim)]
    internal void A_name_has_the_characters_past_ASCII_the_specification_lists(string characters, CssTokenKind kind)
    {
        foreach (var character in characters)
        {
            using var tokens = CssTokenList.Read(character.ToString());

            tokens[0].Kind.Should().Be(kind, "U+{0:X4} is one", (int)character);
        }
    }

    [Theory]
    [InlineData("U+26", 0x26, 0x26)]
    [InlineData("u+0-7F", 0, 0x7F)]
    [InlineData("U+4??", 0x400, 0x4FF)]
    [InlineData("U+??????", 0, 0xFFFFFF)]
    [InlineData("U+10FFFF", 0x10FFFF, 0x10FFFF)]
    [InlineData("U+7F-0", 0x7F, 0)]
    public void A_unicode_range_is_read_in_its_descriptor_alone(string text, int first, int last)
    {
        using var tree = CssParser.ParseDeclaration("unicode-range:" + text, new CssSource("a.css"));
        using var other = CssParser.ParseDeclaration("color:" + text, new CssSource("a.css"));
        var value = tree.ValueOf(tree[0]);

        value.Kind.Should().Be(CssTokenKind.UnicodeRange);
        (value.Current.RangeStart, value.Current.RangeEnd).Should().Be((first, last));
        value.Pass();
        value.IsEmpty.Should().BeTrue();
        other.ValueOf(other[0]).Kind.Should().Be(CssTokenKind.Ident);
    }

    [Theory]
    [InlineData("U+4?-5", "UnicodeRange Number")]
    [InlineData("U+1-", "UnicodeRange Delim")]
    [InlineData("U+1-g", "UnicodeRange Ident")]
    [InlineData("U+1234567", "UnicodeRange Number")]
    [InlineData("U+???????", "UnicodeRange Delim")]
    [InlineData("U+1-1234567", "UnicodeRange Number")]
    [InlineData("U+g", "Ident Delim Ident")]
    [InlineData("U+", "Ident Delim")]
    [InlineData("U", "Ident")]
    [InlineData("ua", "Ident")]
    public void What_a_unicode_range_has_no_place_for_is_another_token(string text, string kinds)
    {
        using var tree = CssParser.ParseDeclaration("UNICODE-range:" + text, new CssSource("a.css"));
        var read = new List<string>();

        for (var value = tree.ValueOf(tree[0]); !value.IsEmpty; value.Pass())
        {
            read.Add(value.Kind.ToString());
        }

        string.Join(' ', read).Should().Be(kinds);
    }

    [Fact]
    public void What_opens_names_what_closes_it_and_only_its_own_kind_does()
    {
        using var tokens = CssTokenList.Read("{(]a)}[f(");

        tokens[0].Match.Should().Be(5);
        tokens[1].Match.Should().Be(4);
        tokens[2].IsUnmatched.Should().BeTrue();
        tokens[3].IsUnmatched.Should().BeFalse();
        tokens[4].Match.Should().Be(1);
        tokens[5].IsUnmatched.Should().BeFalse();
        tokens[6].Match.Should().Be(CssToken.NothingCloses);
        tokens[7].Match.Should().Be(CssToken.NothingCloses);
        tokens.After(0, tokens.Count).Should().Be(6);
        tokens.After(0, 3).Should().Be(3, "a value ends with what it is in");
        tokens.After(6, tokens.Count).Should().Be(tokens.Count);
    }

    [Theory]
    [InlineData("important", true)]
    [InlineData("IMPORTANT", true)]
    [InlineData("i\\6dportant", true)]
    [InlineData("I\\4DPORTANT", true)]
    [InlineData("importan", false)]
    [InlineData("importan\\74 t", false)]
    [InlineData("\u0131mportant", false)]
    [InlineData("\\131mportant", false)]
    public void A_keyword_is_its_ASCII_letters_in_any_case(string text, bool isKeyword)
    {
        using var tokens = CssTokenList.Read(text);

        tokens.ValueIsKeyword(tokens[0], "important").Should().Be(isKeyword);
    }

    [Theory]
    [InlineData("\\212A ")]
    [InlineData("\\1006B ")]
    public void A_character_that_lowercases_or_narrows_to_a_keyword_s_is_not_it(string text)
    {
        // The sign of the kelvin lowercases to a k; the last sixteen bits of the other are one.
        using var tokens = CssTokenList.Read(text);

        tokens.ValueIsKeyword(tokens[0], "k").Should().BeFalse();
    }

    [Theory]
    [InlineData("--a", true)]
    [InlineData("--", true)]
    [InlineData("-\\-a", true)]
    [InlineData("\\-\\2d", true)]
    [InlineData("-a", false)]
    [InlineData("a", false)]
    [InlineData("\\61", false)]
    [InlineData("-\\61", false)]
    public void A_custom_property_starts_with_two_hyphens_escaped_or_not(string text, bool isCustom)
    {
        using var tokens = CssTokenList.Read(text);

        tokens.IsCustomPropertyName(tokens[0]).Should().Be(isCustom);
    }

    [Fact]
    public void Reading_tokens_allocates_nothing()
    {
        const string text = "@media print{p.a#b>q{c\\6f lor:rgb(1,2.5e1,-3%)!important;src:url(a),'b\\'c'}}/* */<!-- é \0";
        Count(text);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var count = Count(text);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().Be(0);
        count.Should().BeGreaterThan(30);

        static int Count(string text)
        {
            var tokenizer = new CssTokenizer(text);
            var count = 0;

            while (tokenizer.Read().Kind != CssTokenKind.EndOfText)
            {
                count++;
            }

            return count;
        }
    }

    [Fact]
    public void Nothing_is_read_past_the_end()
    {
        var tokenizer = new CssTokenizer("a");

        tokenizer.Read().Kind.Should().Be(CssTokenKind.Ident);
        tokenizer.Read().Kind.Should().Be(CssTokenKind.EndOfText);
        tokenizer.Read().Kind.Should().Be(CssTokenKind.EndOfText);
    }

    [Fact]
    public void A_list_is_empty_once_disposed_and_is_disposed_twice_without_harm()
    {
        var tokens = CssTokenList.Read("a b");
        tokens.Dispose();
        tokens.Dispose();

        tokens.Count.Should().Be(0);
    }

    private static List<string> Kinds(CssTokenList tokens) => [.. Enumerable.Range(0, tokens.Count).Select(index => tokens[index].Kind.ToString())];
}
