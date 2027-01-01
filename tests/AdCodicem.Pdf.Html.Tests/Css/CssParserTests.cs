using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Tests;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>
/// What is kept of a stylesheet and what is reported (CSS Syntax 3, section 5). The cases of a <em>wpt</em> name are the behaviors the
/// web platform tests hold browsers to (<c>css/css-syntax</c>), on stylesheets of our own.
/// </summary>
public class CssParserTests
{
    private const string UnfinishedRule = "A rule was dropped: no block follows it.";
    private const string CustomPropertyRule = "A rule was dropped: it starts as a custom property does, which belongs in a block.";
    private const string NoName = "A declaration was dropped: it does not start with a name.";
    private const string NoColon = "A declaration was dropped: no colon follows its name.";
    private const string BracesInValue = "A declaration was dropped: its value has braces beside something else.";
    private const string AtRuleInStyle = "An at-rule was dropped: a list of declarations has none.";

    [Theory]
    [InlineData("", "")]
    [InlineData(" <!-- --> ", "")]
    [InlineData("a{}", "a{}")]
    [InlineData("a { b: c }", "a {b:c}")]
    [InlineData("a{b:c;d:e f ;}", "a{b:c;d:e f}")]
    [InlineData("a{b:c!important;d:e ! IMPORTANT ;f:!important}", "a{b:c!;d:e!;f:!}")]
    [InlineData("a{b:c!important d}", "a{b:c!important d}")]
    [InlineData("a{b:c important}", "a{b:c important}")]
    [InlineData("a{b:}", "a{b:}")]
    [InlineData("a{b: /**/ }", "a{b:}")]
    [InlineData("a{b : c}", "a{b:c}")]
    [InlineData("a{b:c}<!--d{}-->e{}", "a{b:c};d{};e{}")]
    [InlineData("@import 'a';b{}", "@import 'a';b{}")]
    [InlineData("@import 'a'", "@import 'a'")]
    [InlineData("@a", "@a")]
    [InlineData("@a{", "@a{}")]
    [InlineData("@media print{a{b:c}d{e:f}}g{}", "@media print{a{b:c};d{e:f}};g{}")]
    [InlineData("@page :first{margin:1cm;@top-left{content:'a'}size:A4}", "@page :first{margin:1cm;@top-left{content:'a'};size:A4}")]
    [InlineData("a{b:c;& d{e:f}g:h}", "a{b:c;& d{e:f};g:h}")]
    [InlineData("a{@media print{b:c}}", "a{@media print{b:c}}")]
    [InlineData("a{@b c;d:e}", "a{@b c;d:e}")]
    [InlineData("a{@b c}d{}", "a{@b c};d{}")]
    [InlineData("a{b:hover{c:d}}", "a{b:hover{c:d}}")]
    [InlineData("a{b:c d{e:f}g:h}", "a{b:c d{e:f};g:h}")]
    [InlineData("a{b:{c}}", "a{b:{c}}")]
    [InlineData("a{b:{c}!important}", "a{b:{c}!}")]
    [InlineData("a{b:{c} d;e:f}", "a{b:{};e:f}")]
    [InlineData("a{--b:c{d}e}", "a{--b:c{d}e}")]
    [InlineData("a{--b:{c} {d}}", "a{--b:{c} {d}}")]
    [InlineData("a(;){}", "a(;){}")]
    [InlineData("a[{}]{}", "a[{}]{}")]
    [InlineData("a;b{c:d}", "a;b{c:d}")]
    [InlineData("{}", "{}")]
    [InlineData("a{{}}", "a{{}}")]
    public void A_stylesheet_has_the_rules_and_the_declarations_the_specification_reads(string text, string expected)
    {
        using var tree = CssParser.ParseStylesheet(text, new CssSource("a.css"), SilentCssReport.Instance);

        Describe(tree).Should().Be(expected);
    }

    [Theory]
    [InlineData("a{}b", "a{}", "1:4 " + UnfinishedRule)]
    [InlineData("a{}\n b;c", "a{}", "2:2 " + UnfinishedRule)]
    [InlineData("--a:b{c:d}e{}", "e{}", "1:1 " + CustomPropertyRule)]
    [InlineData("--a :b{c:d}e{}", "e{}", "1:1 " + CustomPropertyRule)]
    [InlineData("--a{c:d}", "--a{c:d}", "")]
    [InlineData("a{b c;d:e}", "a{d:e}", "1:3 " + NoColon)]
    [InlineData("a{b}", "a{}", "1:3 " + NoColon)]
    [InlineData("a{b }", "a{}", "1:3 " + NoColon)]
    [InlineData("a{*b:c;d:e}", "a{d:e}", "1:3 " + NoName)]
    [InlineData("a{;;b:c;;}", "a{b:c}", "")]
    [InlineData("a{b:c];d:e}", "a{b:c];d:e}", "")]
    [InlineData("a{b:{c} d;e:f}", "a{b:{};e:f}", "1:6 " + NoColon + "|1:9 " + NoColon)]
    [InlineData("a{1;2{};b:c}", "a{2{};b:c}", "1:3 " + NoName)]
    [InlineData("a{b:{} !important c;d:e}", "a{b:{};d:e}", "1:8 " + NoName)]
    public void What_is_dropped_is_reported_where_it_starts_and_what_follows_is_read(string text, string expected, string findings)
    {
        var report = new CssFindings();
        using var tree = CssParser.ParseStylesheet(text, new CssSource("a.css"), report);

        Describe(tree).Should().Be(expected);
        Findings(report).Should().Be(findings);
        report.All.Should().AllSatisfy(finding =>
        {
            finding.Severity.Should().Be(PdfDiagnosticSeverity.Information);
            finding.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError);
            finding.Source.Should().Be("a.css");
        });
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("a:b", "a:b", "")]
    [InlineData(" a : b ; c:d!important ; ", "a:b;c:d!", "")]
    [InlineData("a:b;@c d;e:f", "a:b;e:f", "1:5 " + AtRuleInStyle)]
    [InlineData("@c{d;e}f:g", "f:g", "1:1 " + AtRuleInStyle)]
    [InlineData("@c", "", "1:1 " + AtRuleInStyle)]
    [InlineData("a b;c:d", "c:d", "1:1 " + NoColon)]
    [InlineData("a:b{c};d:e", "d:e", "1:1 " + BracesInValue)]
    [InlineData("a:{b}c;d:e", "d:e", "1:1 " + BracesInValue)]
    [InlineData("a:{b}c d e;f:g", "f:g", "1:1 " + BracesInValue)]
    [InlineData("&{a:b};c:d", "c:d", "1:1 " + NoName)]
    [InlineData("a:b}c;d:e", "a:b}c;d:e", "")]
    [InlineData("a:(b;c);d:e", "a:(b;c);d:e", "")]
    public void A_style_attribute_has_declarations_alone(string text, string expected, string findings)
    {
        var report = new CssFindings();
        using var tree = CssParser.ParseDeclarations(text, new CssSource("style"), report);

        Describe(tree).Should().Be(expected);
        Findings(report).Should().Be(findings);
    }

    [Theory]
    [InlineData(" a{b:c} ", "a{b:c}")]
    [InlineData("@a;", "@a")]
    [InlineData("@a b{c:d}", "@a b{c:d}")]
    [InlineData("@a", "@a")]
    [InlineData("", "")]
    [InlineData("  ", "")]
    [InlineData("a", "")]
    [InlineData("a{}b", "")]
    [InlineData("a{}b{}", "")]
    [InlineData("@a;b", "")]
    [InlineData("--a:b{}", "")]
    [InlineData("a{", "a{}")]
    public void One_rule_is_read_where_the_text_has_nothing_else(string text, string expected)
    {
        var report = new CssFindings();
        using var tree = CssParser.ParseRule(text, new CssSource("a.css"), report);

        Describe(tree).Should().Be(expected);
        report.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData(" a:b ", "a:b")]
    [InlineData("a:b!important", "a:b!")]
    [InlineData("--a:{b}", "--a:{b}")]
    [InlineData("a:b;", "")]
    [InlineData("a", "")]
    [InlineData("", "")]
    [InlineData("1:b", "")]
    public void One_declaration_is_read_where_the_text_has_nothing_else(string text, string expected)
    {
        using var tree = CssParser.ParseDeclaration(text, new CssSource("a.css"));

        Describe(tree).Should().Be(expected);
    }

    /// <summary><c>custom-property-rule-ambiguity</c>, <c>invalid-nested-rules</c>, <c>trailing-braces</c>, <c>var-with-blocks</c>, <c>charset-is-not-a-rule</c>, <c>at-rule-in-declaration-list</c>.</summary>
    [Theory]
    [InlineData(".a{}--x:hover{}.b{}", ".a{};.b{}")]
    [InlineData(".a{}--x:hover{]}.b{}", ".a{};.b{}")]
    [InlineData("p{.a{}--x:hover{}.b{}}", "p{.a{};--x:hover{}.b{}}")]
    [InlineData("p{.b<::bad::>{}& .c{}}", "p{.b<::bad::>{};& .c{}}")]
    [InlineData("p{color:green;color:red{};color:red {};}", "p{color:green;color:red{};color:red {}}")]
    [InlineData("p{color:var(--x){};top:0}", "p{color:var(--x){};top:0}")]
    [InlineData("p{color:{var(--x)};top:0}", "p{color:{var(--x)};top:0}")]
    [InlineData("p{color:{} var(--x);top:0}", "p{color:{};top:0}")]
    [InlineData("p{color:{var(--x)} A;top:0}", "p{color:{};top:0}")]
    [InlineData("@charset 'utf-8';p{}", "@charset 'utf-8';p{}")]
    [InlineData("@font-face{@at{}src:a}", "@font-face{@at{};src:a}")]
    public void Wpt_ambiguous_braces_read_as_browsers_read_them(string text, string expected)
    {
        using var tree = CssParser.ParseStylesheet(text, new CssSource("a.css"), SilentCssReport.Instance);

        Describe(tree).Should().Be(expected);
    }

    /// <summary><c>unclosed-constructs</c>, <c>escaped-eof</c>, <c>unclosed-url-at-eof</c>: what nothing closes ends with the text, and says so nowhere.</summary>
    [Theory]
    [InlineData("p{color:red", "p{color:red}")]
    [InlineData("@media print{p{color:red", "@media print{p{color:red}}")]
    [InlineData("p{color:rgb(1,2,3", "p{color:rgb(1,2,3}")]
    [InlineData("p{--x:[({a", "p{--x:[({a}")]
    [InlineData("p{content:'a", "p{content:'a}")]
    [InlineData("p{background:url(a", "p{background:url(a}")]
    [InlineData("p{color:red/*", "p{color:red}")]
    [InlineData("p{--x:a\\", "p{--x:a\\}")]
    public void Wpt_what_nothing_closes_ends_with_the_text(string text, string expected)
    {
        var report = new CssFindings();
        using var tree = CssParser.ParseStylesheet(text, new CssSource("a.css"), report);

        Describe(tree).Should().Be(expected);
        report.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData("p{}\nq", 2, 1)]
    [InlineData("p{}\r\nq", 2, 1)]
    [InlineData("p{}\rq", 2, 1)]
    [InlineData("p{}\fq", 2, 1)]
    [InlineData("p{}\n\r\n\r  q", 4, 3)]
    [InlineData("/* a\n b */ q", 2, 7)]
    [InlineData("p{} 'a\\\nb' q", 1, 5)]
    public void A_finding_s_line_is_the_author_s_whatever_ends_lines(string text, int line, int column)
    {
        var report = new CssFindings();
        CssParser.ParseStylesheet(text, new CssSource("a.css"), report).Dispose();

        report.All.Should().ContainSingle().Which.Should().Match<(PdfDiagnosticSeverity, PdfDiagnosticCode, string, string, int Line, int Column)>(finding => finding.Line == line && finding.Column == column);
    }

    [Fact]
    public void A_style_element_s_lines_are_the_document_s()
    {
        var report = new CssFindings();
        using var tree = CssParser.ParseStylesheet("a{b}\nc{d}", new CssSource("invoice.html", Line: 12, Column: 8), report);

        Findings(report).Should().Be($"12:10 {NoColon}|13:3 {NoColon}");
        tree.PositionOf(tree[1]).Should().Be((13, 1));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("a{")]
    [InlineData("(")]
    [InlineData("[")]
    [InlineData("f(")]
    [InlineData("@a{")]
    [InlineData("a:{")]
    [InlineData("a:b{")]
    [InlineData("--a:{")]
    [InlineData("@a(")]
    [InlineData("a{b:c d e f ")]
    [InlineData("{}")]
    [InlineData(";")]
    [InlineData("}")]
    [InlineData("a:b ")]
    [InlineData("a:{}b c d ")]
    [InlineData("a:{}")]
    [InlineData("a:b{}")]
    [InlineData("unicode-range:U+1 ")]
    [InlineData("p{unicode-range:U+1;")]
    [InlineData("'\n")]
    [InlineData("\\")]
    [InlineData("url(a b")]
    [InlineData("/*")]
    [InlineData("-")]
    [InlineData("1e")]
    public void A_text_of_one_piece_repeated_takes_neither_the_stack_nor_more_time_than_its_length(string piece)
    {
        // A time that grew with the square of the length would take minutes here, where the length takes a fraction of a second.
        var text = new StringBuilder().Insert(0, piece, 1_000_000 / piece.Length).ToString();
        var used = ThreadCpuTime.Used;

        foreach (var parse in new[] { CssParser.ParseStylesheet, CssParser.ParseDeclarations, CssParser.ParseRule, ParseInBlock })
        {
            var report = new CssFindings();
            using var tree = parse(text, new CssSource("a.css"), report);
            (tree.Count + report.All.Count).Should().BeLessThanOrEqualTo(text.Length + 2);
        }

        (ThreadCpuTime.Used - used).Should().BeLessThan(TimeSpan.FromSeconds(20));

        static CssSyntaxTree ParseInBlock(string text, CssSource source, ICssReport report) => CssParser.ParseStylesheet("p{" + text, source, report);
    }

    [Fact]
    public void A_tree_is_empty_once_disposed_and_is_disposed_twice_without_harm()
    {
        var tree = CssParser.ParseStylesheet("a{b:c}", new CssSource("a.css"), SilentCssReport.Instance);
        tree.Dispose();
        tree.Dispose();

        tree.Count.Should().Be(0);
        tree.Tokens.Count.Should().Be(0);
    }

    [Theory]
    [InlineData("a:")]
    [InlineData("a: ")]
    [InlineData("a: !important")]
    [InlineData("unicode-range:")]
    [InlineData("unicode-range: ")]
    public void A_declaration_without_a_value_has_none(string text)
    {
        using var tree = CssParser.ParseDeclarations(text, new CssSource("a.css"), SilentCssReport.Instance);

        tree[0].ValueEnd.Should().Be(tree[0].ValueStart);
        tree.ValueOf(tree[0]).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_carriage_return_that_ends_the_text_ends_a_line()
    {
        using var tree = CssParser.ParseStylesheet("a{}\rb{}\r", new CssSource("a.css"), SilentCssReport.Instance);

        tree.PositionOf(tree[1]).Should().Be((2, 1));
    }

    private static string Findings(CssFindings report) => string.Join('|', report.All.Select(finding => $"{finding.Line}:{finding.Column} {finding.Message}"));

    /// <summary>Writes the items as their source is, a block's between braces.</summary>
    private static string Describe(CssSyntaxTree tree)
    {
        var builder = new StringBuilder();
        Describe(tree, tree.Roots, builder);

        return builder.ToString();
    }

    private static void Describe(CssSyntaxTree tree, CssNodeRange items, StringBuilder builder)
    {
        var separator = string.Empty;

        foreach (var index in items)
        {
            var node = tree[index];
            var value = node.ValueEnd > node.ValueStart ? tree.Tokens.Text[tree.Tokens[node.ValueStart].Start..tree.Tokens[node.ValueEnd - 1].End] : string.Empty;
            builder.Append(separator).Append(node.Kind switch
            {
                CssNodeKind.AtRule => '@' + tree.Tokens.ValueOf(tree.NameOf(node)) + value,
                CssNodeKind.QualifiedRule => value,
                _ => tree.Tokens.ValueOf(tree.NameOf(node)) + ':' + value + (node.IsImportant ? "!" : string.Empty),
            });
            separator = ";";

            if (node.HasBlock)
            {
                builder.Append('{');
                Describe(tree, tree.ItemsOf(index), builder);
                builder.Append('}');
            }
        }
    }
}
