using System.Text.Json;
using System.Text.Json.Nodes;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>
/// Simon Sapin's css-parsing-tests (CC0), at the commit its <c>SOURCE</c> names, held whole. It follows the candidate recommendation of 2021-12-24; where the
/// editor's draft of 2026-12-30 says otherwise, the draft wins, and the answer it gives is listed here with the section that says so.
/// Its <c>color_*.json</c> files are held by <see cref="Style.CssColorConformanceTests"/>.
/// </summary>
public class CssSyntaxConformanceTests
{
    private static readonly CssSource Source = new("suite.css");

    /// <summary>The cases the draft answers otherwise, by file and input. One that no longer differs fails the test.</summary>
    private static readonly Dictionary<(string File, string Input), string> Departures = new()
    {
        // 4.2: U+0080 and U+0081 are no longer characters of a name.
        [("component_value_list.json", "\\- red0 -red --red -\\-red\\ blue 0red -0red \0red _Red .red rêd r\\êd \u007F\u0080\u0081")] =
            """
            [["ident", "-"], " ", ["ident", "red0"], " ", ["ident", "-red"], " ", ["ident", "--red"], " ", ["ident", "--red blue"], " ",
             ["dimension", "0", 0, "integer", "red"], " ", ["dimension", "-0", 0, "integer", "red"], " ", ["ident", "\uFFFDred"], " ", ["ident", "_Red"], " ",
             ".", ["ident", "red"], " ", ["ident", "rêd"], " ", ["ident", "rêd"], " ", "\u007F", "\u0080", "\u0081"]
            """,

        // 4: an operator of an attribute selector, and the column combinator, are two tokens.
        [("component_value_list.json", "~=|=^=$=*=||<!------> |/**/| ~/**/=")] =
            """["~", "=", "|", "=", "^", "=", "$", "=", "*", "=", "|", "|", "<!--", ["ident", "----"], ">", " ", "|", "|", " ", "~", "="]""",
        [("component_value_list.json", "a:not([href^=http\\:],  [href ^=\t'https\\:'\n]) { color: rgba(0%, 100%, 50%); }")] =
            """
            [["ident", "a"], ":", ["function", "not", ["[]", ["ident", "href"], "^", "=", ["ident", "http:"]], ",", " ",
                ["[]", ["ident", "href"], " ", "^", "=", " ", ["string", "https:"], " "]], " ",
             ["{}", " ", ["ident", "color"], ":", " ", ["function", "rgba", ["percentage", "0", 0, "integer"], ",", " ",
                ["percentage", "100", 100, "integer"], ",", " ", ["percentage", "50", 50, "integer"]], ";", " "]]
            """,

        // 5.5.6: the white space around a declaration's value is not of it, and 5.4.7: a semicolon ends a declaration, and is something beside it.
        [("one_declaration.json", "\n/**/ foo: ")] = """["declaration", "foo", [], false]""",
        [("one_declaration.json", "foo:;")] = """["error", "invalid"]""",
        [("one_declaration.json", "foo:;bar:;")] = """["error", "invalid"]""",
        [("one_declaration.json", "foo: 9000  !Important")] = """["declaration", "foo", [["number", "9000", 9000, "integer"]], true]""",
        [("one_declaration.json", "foo: 9000  ! /**/\t IMPORTant /**/\f")] = """["declaration", "foo", [["number", "9000", 9000, "integer"]], true]""",
        [("one_declaration.json", "foo: 9000  /* Dotted capital I */!İmportant")] =
            """["declaration", "foo", [["number", "9000", 9000, "integer"], " ", "!", ["ident", "İmportant"]], false]""",
        [("one_declaration.json", "foo: 9000  !important!")] =
            """["declaration", "foo", [["number", "9000", 9000, "integer"], " ", "!", ["ident", "important"], "!"], false]""",
        [("one_declaration.json", "foo: 9000  important")] =
            """["declaration", "foo", [["number", "9000", 9000, "integer"], " ", ["ident", "important"]], false]""",

        // 5.4.5: a list of declarations has no at-rule; each is dropped, as what starts as none is.
        [("declaration_list.json", "@import 'foo.css'; a:b; @import 'bar.css'")] =
            """[["error", "invalid"], ["declaration", "a", [["ident", "b"]], false], ["error", "invalid"]]""",
        [("declaration_list.json", "@media screen { div{;}} a:b;; @media print{div{")] =
            """[["error", "invalid"], ["declaration", "a", [["ident", "b"]], false], ["error", "invalid"]]""",
        [("declaration_list.json", "@ media screen { div{;}} a:b;; @media print{div{")] = """[["error", "invalid"], ["error", "invalid"]]""",
    };

    /// <summary>The files, each with what parses its input.</summary>
    private static readonly Dictionary<string, Func<JsonNode, JsonNode?>> Files = new()
    {
        ["component_value_list.json"] = input => Values(Text(input)),
        ["one_component_value.json"] = input => OnlyValue(Text(input)),
        ["declaration_list.json"] = input => Roots(Text(input), CssParser.ParseDeclarations),
        ["one_declaration.json"] = input => Only(Text(input), (text, source, _) => CssParser.ParseDeclaration(text, source)),
        ["one_rule.json"] = input => Only(Text(input), CssParser.ParseRule),
        ["stylesheet.json"] = input => Roots(Text(input), CssParser.ParseStylesheet),
        ["stylesheet_bytes.json"] = input => Roots(Decode(input.AsObject()), CssParser.ParseStylesheet),

        // What was an entry point of its own is the block of a rule.
        ["blocks_contents.json"] = input => Block(Text(input)),
        ["rule_list.json"] = input => Block(Text(input)),
        ["An+B.json"] = input => Nth(Text(input)),
    };

    [Fact]
    public void Css_parsing_tests_pass_whole()
    {
        var folder = Path.Combine(Corpus.Root, "sources", "third-party", "css-parsing-tests");
        var differing = new List<string>();
        var departed = new HashSet<(string, string)>();

        Directory.GetFiles(folder, "*.json").Select(Path.GetFileName).Where(name => !name!.StartsWith("color_", StringComparison.Ordinal)).Should().BeEquivalentTo(Files.Keys, "every file is run");

        foreach (var (file, parse) in Files)
        {
            var cases = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, file)))!.AsArray();
            cases.Count.Should().BePositive();

            for (var i = 0; i < cases.Count; i += 2)
            {
                var input = cases[i]!;
                var key = (file, input is JsonValue ? Text(input) : string.Empty);

                // The bytes' cases have the encoding beside the rules.
                var expected = file == "stylesheet_bytes.json" ? cases[i + 1]![0] : cases[i + 1];

                if (Departures.TryGetValue(key, out var departure))
                {
                    AreSame(expected, JsonNode.Parse(departure)).Should().BeFalse($"{key} departs from the suite");
                    departed.Add(key);
                    expected = JsonNode.Parse(departure);
                }

                var actual = parse(input);

                if (!AreSame(expected, actual))
                {
                    differing.Add($"{file}: {input.ToJsonString()}\n  expected {expected?.ToJsonString()}\n  actual   {actual?.ToJsonString()}");
                }
            }
        }

        differing.Should().BeEmpty();
        departed.Should().BeEquivalentTo(Departures.Keys, "a departure that has no case is removed");
    }

    private static string Text(JsonNode input) => input.GetValue<string>();

    /// <summary>A range of characters is a token in the value of a descriptor alone (4.3.1 and 5.5.11): the cases that have some are read there.</summary>
    private static JsonArray Values(string text)
    {
        if (!text.Contains("U+1", StringComparison.Ordinal))
        {
            using var tokens = CssTokenList.Read(text);

            return CssTrees.Values(new CssComponentValues(tokens, 0, tokens.Count));
        }

        using var tree = CssParser.ParseDeclaration("unicode-range:" + text, Source);

        return CssTrees.Values(tree.ValueOf(tree[0]));
    }

    private static JsonNode OnlyValue(string text)
    {
        using var tokens = CssTokenList.Read(text);
        var values = new CssComponentValues(tokens, 0, tokens.Count);

        return values.TryReadOnly(out var value) ? CssTrees.Value(value) : CssTrees.Error(value.IsEmpty ? "empty" : "extra-input");
    }

    private static JsonArray Roots(string text, Func<string, CssSource, ICssReport, CssSyntaxTree> parse)
    {
        var findings = new CssFindings();
        using var tree = parse(text, Source, findings);

        return CssTrees.Items(tree, tree.Roots, findings);
    }

    private static JsonArray Block(string text)
    {
        var findings = new CssFindings();
        using var tree = CssParser.ParseStylesheet("x{" + text, Source, findings);

        return CssTrees.Items(tree, tree.ItemsOf(0), findings);
    }

    /// <summary>The suite names the reason a text is not one item, which nothing asks for: the three are one.</summary>
    private static JsonNode Only(string text, Func<string, CssSource, ICssReport, CssSyntaxTree> parse)
    {
        using var tree = parse(text, Source, new CssFindings());

        return tree.Count == 0 ? CssTrees.Error("invalid") : CssTrees.Item(tree, tree[0]);
    }

    private static JsonArray? Nth(string text)
    {
        using var tokens = CssTokenList.Read(text);
        var values = new CssComponentValues(tokens, 0, tokens.Count);
        var isOne = CssNth.TryRead(ref values, out var nth);
        values.PassWhiteSpace();

        return isOne && values.IsEmpty ? new JsonArray(nth.Step, nth.Offset) : null;
    }

    private static string Decode(JsonObject input)
    {
        var bytes = input["css_bytes"]!.GetValue<string>().Select(character => (byte)character).ToArray();

        return CssEncoding.Decode(bytes, input["protocol_encoding"]?.GetValue<string>() ?? "", input["environment_encoding"]?.GetValue<string>() ?? "");
    }

    /// <summary>Compares two results, numbers by value and the reasons of a refusal as one.</summary>
    private static bool AreSame(JsonNode? expected, JsonNode? actual) => (expected, actual) switch
    {
        (null, null) => true,
        (JsonArray left, JsonArray right) when IsRefusal(left) && IsRefusal(right) => true,
        (JsonArray left, JsonArray right) => left.Count == right.Count && left.Zip(right).All(pair => AreSame(pair.First, pair.Second)),
        (JsonValue left, JsonValue right) when left.GetValueKind() == JsonValueKind.Number && right.GetValueKind() == JsonValueKind.Number =>
            double.Parse(left.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) == double.Parse(right.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture),
        (JsonValue left, JsonValue right) => left.ToJsonString() == right.ToJsonString(),
        _ => false,
    };

    private static bool IsRefusal(JsonArray node) =>
        node is [JsonValue first, JsonValue second] && first.ToJsonString() == "\"error\"" && second.ToJsonString() is "\"invalid\"" or "\"empty\"" or "\"extra-input\"";
}
