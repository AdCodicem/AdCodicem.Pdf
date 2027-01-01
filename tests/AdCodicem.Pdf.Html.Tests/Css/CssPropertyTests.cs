using System.Text.Json.Nodes;
using AdCodicem.Pdf.Html.Css;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>What holds of the tokenizer and the parser over any text.</summary>
public class CssPropertyTests
{
    private static readonly CssSource Source = new("any.css");

    /// <summary>Pieces of CSS that change how what is around them reads.</summary>
    private static readonly string[] Pieces =
    [
        "a", "b", "color", "--x", "--", "-", "\\", "\\\n", "\\41 ", "\\30", "\\0", "\\110000 ", "\\d800", "é", "\0", "\uD83D", "\uDE00", "\uD83D\uDE00", "\u00A0",
        " ", "\n", "\r\n", "\r", "\f", "\t", "/*", "*/", "/**/", "/", "*", ":", ";", ",", ".", "#", "#a", "#1", "@", "@media", "@a", "!", "!important", "important", "! IMPORTANT",
        "{", "}", "(", ")", "[", "]", "{}", "a:b;", "a:b{}", "a:{}", "a:{};", "&{", "\"", "'", "\"s\"", "'s", "url(", "url(a)", "url( a )", "url(a b)", "url('a')", "URL(", "calc(", "u+1?", "unicode-range:",
        "0", "1", "1.5", "-1", "+.5", "1e3", "1e", "1e-", "%", "50%", "2cm", "1e3em", "1\\65 3", "<!--", "-->", "<", ">", "+", "~", "|", "=", "$", "^", "?",
    ];

    private static readonly Gen<string> Texts = Gen.OneOf(
        Gen.Elements(Pieces).ListOf().Select(string.Concat),
        Gen.Elements(Pieces).ListOf(40).Select(string.Concat),
        Gen.Choose(0, 0xFFFF).Select(code => (char)code).ListOf().Select(characters => new string([.. characters])));

    [Fact]
    public void The_tokens_of_any_text_follow_each_other_to_its_end_with_comments_alone_between_them() =>
        Check.One(Campaign.Properties, Prop.ForAll(Texts.ToArbitrary(), text =>
        {
            using var tokens = CssTokenList.Read(text);
            var end = 0;

            for (var i = 0; i < tokens.Count; i++)
            {
                var token = tokens[i];

                if (!IsComments(text[end..token.Start]) || token.Length < 1 || token.ValueStart < token.Start || token.ValueEnd < token.ValueStart || token.ValueEnd > token.End)
                {
                    return false;
                }

                end = token.End;

                // What opens and what closes name each other, and a value is never longer than it is written.
                if (tokens.ValueOf(token).Length > token.Length
                    || (token.IsOpening && (token.Match <= i || (token.Match != CssToken.NothingCloses && tokens[token.Match].Match != i)))
                    || (token.Kind is CssTokenKind.Number or CssTokenKind.Percentage or CssTokenKind.Dimension && !double.IsFinite(token.Number)))
                {
                    return false;
                }
            }

            return IsComments(text[end..]);
        }));

    [Fact]
    public void Any_text_parses_as_the_specification_says()
    {
        Check.One(Campaign.Properties, Prop.ForAll(Texts.ToArbitrary(), text => Parses(text, CssParser.ParseStylesheet, parser => parser.Stylesheet())));
        Check.One(Campaign.Properties, Prop.ForAll(Texts.ToArbitrary(), text => Parses(text, CssParser.ParseDeclarations, parser => parser.Declarations())));
    }

    [Fact]
    public void What_was_parsed_is_written_as_what_parses_to_the_same()
    {
        Check.One(Campaign.Properties, Prop.ForAll(Texts.ToArbitrary(), text => RoundTrips(text, CssParser.ParseStylesheet)));
        Check.One(Campaign.Properties, Prop.ForAll(Texts.ToArbitrary(), text => RoundTrips(text, CssParser.ParseDeclarations)));
    }

    private static bool Parses(string text, Func<string, CssSource, ICssReport, CssSyntaxTree> parse, Func<SpecifiedParser, JsonArray> specified)
    {
        using var tree = parse(text, Source, new CssFindings());

        Collapsed(Tree(tree, tree.Roots, skipsRanges: true)).Should().Be(Collapsed(specified(new SpecifiedParser(text))), "{0} was parsed", JsonValue.Create(text).ToJsonString());

        return true;
    }

    private static bool RoundTrips(string text, Func<string, CssSource, ICssReport, CssSyntaxTree> parse)
    {
        using var tree = parse(text, Source, new CssFindings());
        var findings = new CssFindings();
        var written = CssWriter.Write(tree, out var dropped);
        using var again = parse(written, Source, findings);

        findings.All.Should().HaveCount(dropped, "{0} is written from what was kept", JsonValue.Create(written).ToJsonString());
        Collapsed(Tree(again, again.Roots)).Should().Be(Collapsed(Tree(tree, tree.Roots)), "{0} was written from {1}", JsonValue.Create(written).ToJsonString(), JsonValue.Create(text).ToJsonString());

        return true;
    }

    /// <summary>Writes the items, those of blocks too.</summary>
    private static JsonArray Tree(CssSyntaxTree tree, CssNodeRange items, bool skipsRanges = false)
    {
        var array = new JsonArray();

        foreach (var index in items)
        {
            var node = tree[index];
            var isRange = skipsRanges && node.Kind == CssNodeKind.Declaration && tree.Tokens.ValueIsKeyword(tree.NameOf(node), "unicode-range");
            var value = isRange ? [] : CssTrees.Values(tree.ValueOf(node));
            JsonArray? block = node.HasBlock ? Tree(tree, tree.ItemsOf(index), skipsRanges) : null;
            array.Add((JsonNode)(node.Kind switch
            {
                CssNodeKind.AtRule => new JsonArray("at-rule", tree.Tokens.ValueOf(tree.NameOf(node)), value, block),
                CssNodeKind.QualifiedRule => new JsonArray("qualified rule", value, block),
                _ => new JsonArray("declaration", tree.Tokens.ValueOf(tree.NameOf(node)), value, node.IsImportant),
            }));
        }

        return array;
    }

    /// <summary>White space beside white space is one to every grammar (section 9), and how a text was ended is not in its tokens.</summary>
    private static string Collapsed(JsonArray tree)
    {
        var text = tree.ToJsonString().Replace(",[\"error\",\"eof-in-string\"]", "", StringComparison.Ordinal).Replace(",[\"error\",\"eof-in-url\"]", "", StringComparison.Ordinal)
            .Replace("[\"{}\"", "[\"{\"", StringComparison.Ordinal).Replace("[\"()\"", "[\"(\"", StringComparison.Ordinal).Replace("[\"[]\"", "[\"[\"", StringComparison.Ordinal);

        while (text.Contains("\" \",\" \"", StringComparison.Ordinal))
        {
            text = text.Replace("\" \",\" \"", "\" \"", StringComparison.Ordinal);
        }

        return text;
    }

    private static bool IsComments(string text)
    {
        while (text.StartsWith("/*", StringComparison.Ordinal))
        {
            var end = text.IndexOf("*/", 2, StringComparison.Ordinal);
            text = end < 0 ? string.Empty : text[(end + 2)..];
        }

        return text.Length == 0;
    }
}
