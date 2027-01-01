using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Which declaration says what an element has, of all that match it (CSS Cascade 5, section 6).</summary>
public class DocumentStylesTests
{
    private const string Doctype = "<!doctype html>";

    [Theory]
    [InlineData("p { width: 1px } p { width: 2px }", "", "2px")]
    [InlineData("p.a { width: 1px } p { width: 2px }", "", "1px")]
    [InlineData("#x { width: 1px } p.a.b { width: 2px }", "", "1px")]
    [InlineData(":where(#x) { width: 1px } p { width: 2px }", "", "2px")]
    [InlineData("p, #x { width: 1px } p.a { width: 2px }", "", "1px")]
    [InlineData("#x, p { width: 1px } p.a { width: 2px }", "", "1px")]
    [InlineData("#x { width: 1px }", "width: 3px", "3px")]
    [InlineData("#x { width: 1px !important }", "width: 3px", "1px")]
    [InlineData("#x { width: 1px !important }", "width: 3px !important", "3px")]
    [InlineData("p { width: 1px !important; width: 2px }", "", "1px")]
    [InlineData("p { width: 1px; width: 2px; width: nonsense }", "", "2px")]
    [InlineData("p { width: 1px !important } #x { width: 2px !important } p { width: 4px !important }", "", "2px")]
    [InlineData("p { width: 1px; all: unset } p { height: 1px }", "", "auto")]
    [InlineData("p { all: unset; width: 1px }", "", "1px")]
    public void The_strongest_declaration_says(string css, string attribute, string expected) =>
        new DocumentBench($"{Doctype}<style>{css}</style><p id=x class='a b' style='{attribute}'>").ValueOf("x", "width").Should().Be(expected);

    [Theory]
    [InlineData("@layer a { #x { width: 1px } } p { width: 2px }", "2px")]
    [InlineData("@layer a, b; @layer b { p { width: 1px } } @layer a { #x { width: 2px } }", "1px")]
    [InlineData("@layer a { #x { width: 1px !important } } p { width: 2px !important }", "1px")]
    [InlineData("@layer a, b; @layer b { p { width: 1px !important } } @layer a { p { width: 2px !important } }", "2px")]
    [InlineData("@layer a { p { width: 1px } @layer b { #x { width: 2px } } }", "1px")]
    [InlineData("@layer a { p { width: 1px !important } @layer b { p { width: 2px !important } } }", "2px")]
    [InlineData("@layer { p { width: 1px } } @layer { p { width: 2px } }", "2px")]
    [InlineData("@layer a { p { width: 1px } } @layer b { p { width: revert-layer } }", "1px")]
    [InlineData("@layer a { p { width: 1px } } p { width: revert }", "auto")]
    [InlineData("@layer a { p { width: 1px !important } } p { width: 2px } @layer b { p { width: 3px !important } }", "1px")]
    public void Importance_turns_the_order_of_layers_round(string css, string expected) =>
        new DocumentBench($"{Doctype}<style>{css}</style><p id=x>").ValueOf("x", "width").Should().Be(expected);

    [Fact]
    public void An_important_declaration_of_a_layer_wins_over_the_attribute_and_not_over_an_important_one()
    {
        const string Css = "<style>@layer a { p { width: 1px !important } }</style>";

        new DocumentBench($"{Doctype}{Css}<p id=x style='width: 2px'>").ValueOf("x", "width").Should().Be("1px");
        new DocumentBench($"{Doctype}{Css}<p id=x style='width: 2px !important'>").ValueOf("x", "width").Should().Be("2px");
    }

    [Theory]
    [InlineData("width: revert-layer", "1px")]
    [InlineData("width: revert", "auto")]
    [InlineData("width: unset", "auto")]
    public void The_style_attribute_is_a_layer_of_its_own(string attribute, string expected) =>
        new DocumentBench($"{Doctype}<style>p {{ width: 1px }}</style><p id=x style='{attribute}'>").ValueOf("x", "width").Should().Be(expected);

    [Fact]
    public void The_stylesheets_of_the_options_come_before_those_of_the_document()
    {
        var bench = new DocumentBench($"{Doctype}<style>p {{ width: 1px }}</style><p id=x>", "p { width: 2px; height: 2px }", "p { height: 3px }");

        bench.ValueOf("x", "width").Should().Be("1px");
        bench.ValueOf("x", "height").Should().Be("3px");
    }

    [Fact]
    public void What_the_engine_says_is_important_no_author_undoes() =>
        new DocumentBench($"{Doctype}<style>input {{ display: block !important }}</style><input id=x type=hidden style='display: block !important'>")
            .ValueOf("x", "display").Should().Be("none");

    [Fact]
    public void An_element_inherits_from_its_parent_and_takes_what_it_is_told_to()
    {
        var bench = new DocumentBench($"{Doctype}<style>div {{ color: red; width: 5px }} #b {{ width: inherit; color: initial }}</style><div><p id=a>x</p><p id=b>x</p></div>");

        bench.ValueOf("a", "color").Should().Be("rgb(255, 0, 0)");
        bench.ValueOf("a", "width").Should().Be("auto");
        bench.ValueOf("b", "color").Should().Be("rgb(0, 0, 0)");
        bench.ValueOf("b", "width").Should().Be("5px");
    }

    [Fact]
    public void Elements_that_everything_says_the_same_of_share_their_style()
    {
        var bench = new DocumentBench(
            $"{Doctype}<style>td {{ padding: 1px }} .b {{ color: red }}</style><table><tr><td id=a class=b><td id=b class=b><tr><td id=c class=b><td id=d><td id=e style='color: red' class=b>"
            + "<td id=f style='color: red' class=b><td id=g width=5><td id=h width=5></table>");

        bench["#b"].Should().BeSameAs(bench["#a"]);
        bench["#c"].Should().BeSameAs(bench["#a"]);
        bench["#d"].Should().NotBeSameAs(bench["#a"]);
        bench["#e"].Should().NotBeSameAs(bench["#a"]);
        bench["#f"].Should().BeSameAs(bench["#e"]);
        bench["#h"].Should().BeSameAs(bench["#g"]);
    }

    [Fact]
    public void Two_rules_that_say_different_things_of_elements_alike_do_not_share()
    {
        var bench = new DocumentBench($"{Doctype}<style>.a {{ width: 1px }} .b {{ width: 2px }} .a::before {{ content: 'x'; width: 3px }}</style><p id=x class=a><p id=y class=b>");

        bench.ValueOf("x", "width").Should().Be("1px");
        bench.ValueOf("y", "width").Should().Be("2px");
        bench[bench.IndexOf("#x"), CssPseudoElement.Before]!.ValueOf("width").Should().Be("3px");
        bench[bench.IndexOf("#y"), CssPseudoElement.Before].Should().BeNull();
    }

    [Theory]
    [InlineData("content: 'x'", true)]
    [InlineData("content: ''", true)]
    [InlineData("content: none", false)]
    [InlineData("content: normal", false)]
    [InlineData("color: red", false)]
    public void A_part_is_there_where_it_has_a_content(string declarations, bool expected)
    {
        var bench = new DocumentBench($"{Doctype}<style>p::before {{ {declarations} }}</style><p id=x>");

        (bench[bench.IndexOf("#x"), CssPseudoElement.Before] is not null).Should().Be(expected);
    }

    [Fact]
    public void The_marker_of_a_part_inherits_from_it_and_is_there_with_it()
    {
        var bench = new DocumentBench(
            $"{Doctype}<style>p::before, p::after {{ content: 'x'; color: red; display: list-item }} p::after {{ color: blue }} #y::before, #y::after {{ content: none }} p::before::marker, p::after::marker {{ width: 1px }}</style><p id=x><p id=y>");
        var (x, y) = (bench.IndexOf("#x"), bench.IndexOf("#y"));

        bench[x, CssPseudoElement.BeforeMarker]!.ValueOf("color").Should().Be("rgb(255, 0, 0)");
        bench[x, CssPseudoElement.AfterMarker]!.ValueOf("color").Should().Be("rgb(0, 0, 255)");
        bench[y, CssPseudoElement.BeforeMarker].Should().BeNull();
        bench[y, CssPseudoElement.AfterMarker].Should().BeNull();
    }

    [Theory]
    [InlineData("@namespace svg url(http://www.w3.org/2000/svg); svg|a { width: 1px }", "auto", "1px")]
    [InlineData("@namespace 'http://www.w3.org/2000/svg'; a { width: 1px }", "auto", "1px")]
    [InlineData("@namespace url('http://www.w3.org/1999/xhtml'); a { width: 1px }", "1px", "auto")]
    [InlineData("@layer b; @namespace 'http://www.w3.org/2000/svg'; a { width: 1px }", "auto", "1px")]
    [InlineData("@namespace 5; @namespace svg; a { width: 1px }", "1px", "1px")]
    [InlineData("p { } @namespace 'http://www.w3.org/2000/svg'; a { width: 1px }", "1px", "1px")]
    public void A_stylesheet_has_the_namespaces_it_declares_first(string css, string html, string svg)
    {
        var bench = new DocumentBench($"{Doctype}<style>{css}</style><a id=h></a><svg><a id=s></a></svg>");

        bench.ValueOf("h", "width").Should().Be(html);
        bench.ValueOf("s", "width").Should().Be(svg);
    }

    [Fact]
    public void Of_two_rules_that_register_a_property_the_one_of_the_strongest_layer_says()
    {
        const string Rule = "@property --l { syntax: '<length>'; inherits: false; initial-value: ";
        var bench = new DocumentBench($"{Doctype}<style>{Rule}1px }} @layer a {{ {Rule}2px }} }} @font-face {{ font-family: x }} p {{ width: var(--l) }}</style><p id=x>");

        bench.ValueOf("x", "width").Should().Be("1px");
    }

    [Fact]
    public void A_rule_with_nothing_to_say_and_one_that_does_not_read_change_nothing()
    {
        var bench = new DocumentBench($"{Doctype}<style>p {{ }} p {{ nonsense: 1 }} p:::x {{ width: 1px }} p {{ height: 2px }}</style><p id=x>");

        bench.ValueOf("x", "width").Should().Be("auto");
        bench.ValueOf("x", "height").Should().Be("2px");
        bench.Findings.All.Should().Contain(one => one.Code == PdfDiagnosticCode.CssPropertyUnsupported);
    }

    [Fact]
    public void A_nested_rule_does_not_match_outside_its_parent() =>
        new DocumentBench($"{Doctype}<style>div {{ width: 1px; p {{ width: 2px }} }}</style><p id=x>").ValueOf("x", "width").Should().Be("auto");

    [Theory]
    [InlineData("div { p { width: 2px } }", "2px")]
    [InlineData("div { & > p { width: 2px } } p { width: 1px }", "2px")]
    [InlineData("div { .a & { width: 2px } p { width: 3px } width: 4px }", "3px")]
    [InlineData("div { :nonsense { p { width: 2px } } }", "auto")]
    [InlineData("div:nonsense { p { width: 2px } }", "auto")]
    [InlineData("div, :is(div, #none) { p { width: 2px } } div p { width: 1px }", "2px")]
    [InlineData("div { @layer a { p { width: 2px } } } p { width: 1px }", "1px")]
    public void A_nested_rule_matches_within_its_parent(string css, string width) =>
        new DocumentBench($"{Doctype}<style>{css}</style><div><p id=x></div>").ValueOf("x", "width").Should().Be(width);

    [Fact]
    public void A_registration_that_does_not_read_is_reported_where_it_is()
    {
        var bench = new DocumentBench($"{Doctype}<style>@property --a {{ syntax: '*'; inherits: false }}\n @property --b {{ inherits: false }}</style><p id=x>");

        var (_, code, _, _, line, column) = bench.Findings.All.Should().ContainSingle().Subject;
        (code, line, column).Should().Be((PdfDiagnosticCode.CssAtRuleUnsupported, 2, 2));
    }

    [Fact]
    public void A_style_attribute_is_told_of_once_for_all_that_have_it()
    {
        var bench = new DocumentBench($"{Doctype}<p style='nonsense: 1'><p style='nonsense: 1'><math style='nonsense: 1'></math><svg style='width: 4px' id=x></svg>");

        bench.Findings.All.Should().ContainSingle().Which.Source.Should().Be("element 3");
        bench.ValueOf("x", "width").Should().Be("4px");
    }

    [Fact]
    public void Style_attributes_and_hints_are_forgotten_once_there_are_too_many()
    {
        var html = string.Concat(Enumerable.Range(1, StyleInterner.MostKept + 1).Select(index => $"<hr width={index} style='height: {index}px'>"));
        var tree = ElementTree.Read(new HtmlParser().ParseDocument($"{Doctype}<body>{html}"), new CssNames());
        var hints = new PresentationalHints(tree, "document");
        var attributes = new StyleAttributes(tree.IsQuirky, new CssFindings());

        AssertKept(hints.Of);
        AssertKept(index => attributes.Of(tree, index, _ => new CssSource("document")));

        void AssertKept(Func<int, DeclarationBlock> read)
        {
            var first = tree.Count - StyleInterner.MostKept - 1;
            var block = read(first);

            for (var index = first; index < tree.Count - 1; index++)
            {
                read(index);
            }

            read(first).Should().BeSameAs(block);
            read(tree.Count - 1).Normal.Should().ContainSingle();
            read(first).Should().NotBeSameAs(block);
        }
    }

    [Fact]
    public void Styles_are_forgotten_once_there_are_too_many()
    {
        var kept = new SharedStyles();
        var bench = new StyleBench();
        var style = bench.Resolve("width: 1px");

        for (var rule = 0; rule < StyleInterner.MostKept; rule++)
        {
            Find(rule).Should().BeNull();
            kept.Add(style);
        }

        Find(0).Should().BeSameAs(style);
        Find(-1).Should().BeNull();
        kept.Add(style);
        Find(0).Should().BeNull();
        Find(-1).Should().BeSameAs(style);

        ComputedStyle? Find(int rule) => kept.Find(parent: null, DeclarationBlock.Empty, DeclarationBlock.Empty, DeclarationBlock.Empty, [rule]);
    }

    [Fact]
    public void As_many_rules_are_kept_as_there_may_be()
    {
        var kept = new SharedStyles();
        var style = new StyleBench().Resolve("width: 1px");
        List<int> many = [.. Enumerable.Range(0, SharedStyles.MostRules - 1)];

        Keep(many);
        Keep([1]);
        Find(many).Should().BeSameAs(style);
        Keep([2]);
        Find(many).Should().BeNull();
        Find([2]).Should().BeSameAs(style);

        ComputedStyle? Find(List<int> rules) => kept.Find(parent: null, DeclarationBlock.Empty, DeclarationBlock.Empty, DeclarationBlock.Empty, rules);

        void Keep(List<int> rules)
        {
            Find(rules).Should().BeNull();
            kept.Add(style);
        }
    }

    [Fact]
    public void Styles_found_by_many_rules_are_forgotten_sooner()
    {
        const int Rules = 20_000;
        const int Until = (SharedStyles.MostRules / Rules) + 1;
        var css = string.Concat(Enumerable.Repeat("p{width:1px}", Rules));
        var html = string.Concat(Enumerable.Range(1, Until).Select(index => $"<p id=i{index} style='height: {index}px'>"));
        var bench = new DocumentBench($"{Doctype}<style>{css}</style>{html}<p id=x style='height: 1px'><p id=y style='height: 1px'>");

        bench["#x"].Should().NotBeSameAs(bench["#i1"]);
        bench["#y"].Should().BeSameAs(bench["#x"]);
        bench.ValueOf("x", "height").Should().Be("1px");
    }

    /// <summary>Past the guard the author's selectors match nothing, and the engine's stylesheet goes on: a script is never shown.</summary>
    [Fact]
    public void What_the_engine_says_applies_past_the_limit_of_matching()
    {
        var options = PdfRenderOptions.Default with { Limits = PdfRenderLimits.Default with { MaxSelectorMatchingSteps = 10 } };
        var bench = new DocumentBench(
            $"{Doctype}<style>div p {{ width: 1px }} div + p {{ height: 1px }}</style>{string.Concat(Enumerable.Repeat("<div><p>x</p></div>", 50))}<script id=x></script><h1 id=y>x</h1><div><p id=z></div>", options);

        bench.ValueOf("z", "width").Should().Be("auto");
        bench.ValueOf("x", "display").Should().Be("none");
        bench.ValueOf("y", "font-weight").Should().Be("700");
        bench.Findings.All.Should().ContainSingle(one => one.Code == PdfDiagnosticCode.LimitSelectorCost);
    }

    [Theory]
    [InlineData("width: 600", "width", "600px")]
    [InlineData("margin: 1 2", "margin-left", "2px")]
    [InlineData("color: 333333", "color", "rgb(51, 51, 51)")]
    [InlineData("color: abc", "color", "rgb(170, 187, 204)")]
    [InlineData("color: 80", "color", "rgb(0, 0, 128)")]
    [InlineData("color: 0f0f0", "color", "rgb(0, 240, 240)")]
    [InlineData("color: 1e3", "color", "rgb(0, 0, 0)")]
    [InlineData("color: -12", "color", "rgb(0, 0, 0)")]
    [InlineData("color: 12.0", "color", "rgb(0, 0, 0)")]
    [InlineData("color: 1234567", "color", "rgb(0, 0, 0)")]
    [InlineData("color: 123456a", "color", "rgb(0, 0, 0)")]
    [InlineData("color: abcd", "color", "rgb(0, 0, 0)")]
    [InlineData("color: 12px", "color", "rgb(0, 0, 0)")]
    [InlineData("border-color: 000080 red", "border-top-color", "rgb(0, 0, 128)")]
    [InlineData("background: 333333", "background-color", "rgba(0, 0, 0, 0)")]
    [InlineData("border: 1 solid", "border-top-width", "0px")]
    [InlineData("width: calc(5)", "width", "auto")]
    [InlineData("width: -5", "width", "auto")]
    [InlineData("clip: rect(1 2px 3 4)", "clip", "rect(1px, 2px, 3px, 4px)")]
    [InlineData("line-height: 20", "line-height", "20")]
    [InlineData("text-indent: 7deg", "text-indent", "0px")]
    [InlineData("--w: 50; width: var(--w)", "width", "50px")]
    public void In_quirks_mode_lengths_go_without_unit_and_colors_without_sign(string declarations, string property, string expected)
    {
        new DocumentBench($"<p id=x style='{declarations}'>").ValueOf("x", property).Should().Be(expected);
        new DocumentBench($"<style>p {{ {declarations} }}</style><p id=x>").ValueOf("x", property).Should().Be(expected);
    }

    [Theory]
    [InlineData("width: 600", "width", "auto")]
    [InlineData("color: 333333", "color", "rgb(0, 0, 0)")]
    [InlineData("clip: rect(1 2px 3 4)", "clip", "auto")]
    public void Elsewhere_they_do_not(string declarations, string property, string expected) =>
        new DocumentBench($"{Doctype}<p id=x style='{declarations}'>").ValueOf("x", property).Should().Be(expected);

    [Fact]
    public void In_quirks_mode_a_table_has_the_color_of_the_body()
    {
        const string Body = "<body text=red><div style='color: blue'><table id=x></table><table id=y style='color: inherit'></table></div>";

        new DocumentBench(Body).ValueOf("x", "color").Should().Be("rgb(255, 0, 0)");
        new DocumentBench(Body).ValueOf("y", "color").Should().Be("rgb(0, 0, 255)");
        new DocumentBench($"{Doctype}{Body}").ValueOf("x", "color").Should().Be("rgb(0, 0, 255)");
    }

    /// <summary>An element under way keeps the rules it was found to match: none matches the next.</summary>
    [Fact]
    public void An_element_the_steps_end_at_keeps_what_it_was_given()
    {
        var options = PdfRenderOptions.Default with { Limits = PdfRenderLimits.Default with { MaxSelectorMatchingSteps = 300 } };
        var bench = new DocumentBench($"{Doctype}<style>p {{ width: 1px; {string.Concat(Enumerable.Range(0, 1_000).Select(index => $"--v{index}: 1;"))} }}</style><p id=x></p><p id=y style='height: 1px'></p>", options);

        bench.ValueOf("x", "width").Should().Be("1px");
        bench.ValueOf("y", "width").Should().Be("auto");
        bench.ValueOf("y", "height").Should().Be("1px");
        bench.Findings.All.Should().ContainSingle(one => one.Code == PdfDiagnosticCode.LimitSelectorCost).Which.Source.Should().Be("document");
    }

    /// <summary>With no selector to name, the element is.</summary>
    [Fact]
    public void Steps_that_style_attributes_alone_take_end_at_an_element()
    {
        var options = PdfRenderOptions.Default with { Limits = PdfRenderLimits.Default with { MaxSelectorMatchingSteps = 300 } };
        var bench = new DocumentBench($"{Doctype}<p><p id=x style='width: 1px; {string.Concat(Enumerable.Range(0, 1_000).Select(index => $"--v{index}: 1;"))}'></p><p id=y style='width: 1px'></p>", options);

        bench.ValueOf("y", "width").Should().Be("1px");
        bench.Findings.All.Should().ContainSingle().Which.Source.Should().Be($"element {bench.IndexOf("#x")}");
    }

    [Fact]
    public void A_finding_goes_to_the_report_of_the_render_with_its_place()
    {
        var findings = new RenderFindings(10);
        var report = new CssFindingReport(findings, new LimitGuard(PdfRenderOptions.Default, findings));

        report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssValueUnsupported, "text", new CssSource("a.css"), 3, 4);
        report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitSelectorCost, "Too many.", new CssSource("b.css"), 5, 6);

        findings.ToReport().Findings.Should().Equal(
            new PdfRenderFinding(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssValueUnsupported, "text", new HtmlLocation("a.css", 3, 4)),
            new PdfRenderFinding(
                PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitSelectorCost, "Too many. PdfRenderLimits.MaxSelectorMatchingSteps sets the limit.", new HtmlLocation("b.css", 5, 6)));
    }

    [Fact]
    public void A_limit_of_the_css_engine_ends_a_render_that_asks_for_it()
    {
        var findings = new RenderFindings(10);
        var report = new CssFindingReport(findings, new LimitGuard(PdfRenderOptions.Default with { ThrowOnLimit = true }, findings));
        var reporting = () => report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitSelectorCost, "Too many.", new CssSource("b.css"), 5, 6);

        reporting.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorCost);
    }

    /// <summary>What a declaration says of a length is the same object for all it applies to, and for an element that inherits it: the two are told apart.</summary>
    [Fact]
    public void The_size_an_element_declares_is_not_taken_for_its_parents()
    {
        const string Styles = "<style>.n{font-size:16px} .s{font-family:Arial} .c{font-family:monospace}</style>";

        new DocumentBench($"{Doctype}{Styles}<div class='n s'>y</div><div class=s><code id=x class=n>x</code></div>").ValueOf("x", "font-size").Should().Be("16px");
        new DocumentBench($"{Doctype}{Styles}<div class='n s'>y</div><div class=s><code id=x>x</code></div>").ValueOf("x", "font-size").Should().Be("13px");
        new DocumentBench($"{Doctype}{Styles}<div class='n s'>y</div><div class=s><code id=x style='font-size: inherit'>x</code></div>").ValueOf("x", "font-size").Should().Be("13px");
    }

    [Theory]
    [InlineData("p { width: 1px; b { } width: 2px }", "2px")]
    [InlineData("p { width: 1px; b { } height: 2px; i { } } p { width: 3px }", "3px")]
    [InlineData("p { width: 1px !important; b { } width: 2px }", "1px")]
    [InlineData("p { height: 1px; b { } width: 2px; b { } height: 3px; b { } height: 4px }", "2px")]
    [InlineData("p { -webkit-appearance: none; b { } width: 2px }", "2px")]
    [InlineData("p { -webkit-appearance: none; b { } -webkit-appearance: none; b { } width: 2px; b { } -webkit-appearance: none }", "2px")]
    [InlineData("#x { width: 1px; b { } height: 1px } p { width: 2px }", "1px")]
    [InlineData("p:is(.a { width: 1px; b { } width: 2px }", "auto")]
    public void Declarations_after_a_nested_rule_apply_as_those_before_it(string css, string expected) =>
        new DocumentBench($"{Doctype}<style>{css}</style><p id=x>").ValueOf("x", "width").Should().Be(expected);

    [Fact]
    public void Elements_whose_attributes_are_in_another_order_share_their_style()
    {
        var bench = new DocumentBench($"{Doctype}<style>[title] {{ width: 1px }} [dir] {{ height: 1px }}</style><p id=x title=a dir=ltr></p><p id=y dir=ltr title=a></p>");

        bench["#x"].Should().BeSameAs(bench["#y"]);
    }

    /// <summary>A rule of the document is not taken for the one of the engine's stylesheets that has its number, here that of the attribute of the line break.</summary>
    [Fact]
    public void A_rule_is_not_that_of_another_stylesheet()
    {
        var css = string.Concat(Enumerable.Range(1, 100).Select(index => $"span.c{index} {{ width: {index}px }}"));
        var bench = new DocumentBench($"{Doctype}<style>{css}</style><p><br clear=left>{string.Concat(Enumerable.Range(1, 100).Select(index => $"<span id=i{index} class=c{index}></span>"))}");

        for (var index = 1; index <= 100; index++)
        {
            bench.ValueOf($"i{index}", "width").Should().Be($"{index}px");
        }
    }

    /// <summary>The same rules match both, and weigh otherwise.</summary>
    [Theory]
    [InlineData(".a, .a.b.b { width: 1px } .c.c { width: 2px }")]
    [InlineData(".a, #x { width: 1px } .c.c { width: 2px }")]
    [InlineData(".a, #x.a { width: 1px } .c.c { width: 2px }")]
    public void Elements_that_the_same_rules_match_by_other_selectors_do_not_share(string css)
    {
        var bench = new DocumentBench($"{Doctype}<style>{css}</style><p id=y class='a c'></p><p id=x class='a b c'></p>");

        bench.ValueOf("y", "width").Should().Be("2px");
        bench.ValueOf("x", "width").Should().Be("1px");
    }

    [Theory]
    [InlineData("p:nope { nope: 1; b { } nope: 2 }", "css.selector-unsupported")]
    [InlineData("p { nope: 1 }", "css.property-unsupported")]
    public void Of_a_rule_that_selects_nothing_the_selectors_alone_are_told_of(string css, string code) =>
        new DocumentBench($"{Doctype}<style>{css}</style><p>").Findings.All.Should().ContainSingle().Which.Code.Value.Should().Be(code);

    /// <summary>The selectors of a rule are in the index once, however many rules are nested in it: one by one they would take a gigabyte.</summary>
    [Theory]
    [InlineData("top:0")]
    [InlineData("nope:0")]
    public void Nested_rules_do_not_multiply_the_selectors_of_what_they_are_in(string declaration)
    {
        var css = $"{string.Join(',', Enumerable.Repeat("p", 20_000))}{{{string.Concat(Enumerable.Repeat($"{declaration};b{{}}", 2_000))}width:1px}}";
        var before = GC.GetAllocatedBytesForCurrentThread();
        var bench = new DocumentBench($"{Doctype}<style>{css}</style><p id=x>");

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200_000_000);
        bench.ValueOf("x", "width").Should().Be("1px");
    }

    /// <summary>Of the selectors of a rule that match a part, the most specific alone weighs, wherever it is among them.</summary>
    [Theory]
    [InlineData("p, #x, .c, .c::before, p::before { width: 1px; content: 'a' }", "1px", "2px")]
    [InlineData(".c, .c.c.c.c, .c::before, .c.c.c.c::before { width: 1px; content: 'a' }", "1px", "1px")]
    [InlineData(".c.c.c.c, .c, .c.c.c.c::before, .c::before { width: 1px; content: 'a' }", "1px", "1px")]
    [InlineData("#x::before, p, .c::before { width: 1px; content: 'a' }", "2px", "1px")]
    [InlineData("p::before, .c, #x::before { width: 1px; content: 'a' }", "2px", "1px")]
    [InlineData("p::before, .c, #x { width: 1px; content: 'a' }", "1px", "2px")]
    public void A_rule_weighs_what_the_most_specific_of_its_selectors_does(string rule, string element, string before)
    {
        var bench = new DocumentBench($"{Doctype}<style>{rule} .c.c.c, .c.c.c::before {{ width: 2px; content: 'b' }}</style><p class=c></p><p id=x class=c>");
        var index = Enumerable.Range(0, bench.Count).Single(one => bench.Tree[one].Source.Id == "x");

        bench.ValueOf("x", "width").Should().Be(element);
        bench[index, CssPseudoElement.Before]!.ValueOf("width").Should().Be(before);
    }

    [Fact]
    public void The_rules_of_a_long_stylesheet_are_no_longer_read_once_the_render_is_cancelled()
    {
        using var source = new CancellationTokenSource();
        using var sheets = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet("a { top: 0 }", new CssSource("a"), new CssFindings());
        sheets.Keep(tree);
        sheets.Styles.Add(new CssStyleRule(new CssRuleSelectors(tree, 0, parent: null), 1, tree[0].End, sheets.Layers.None));
        source.Cancel();

        var read = () => new DocumentRules(new CssNames(), isQuirky: false, sheets, PdfRenderLimits.Default.MaxSelectorDepth, new CssFindings(), source.Token);

        read.Should().Throw<OperationCanceledException>();
    }

    /// <summary>It is asked there whether it is a color without its number sign.</summary>
    [Fact]
    public void A_color_in_quirks_mode_that_is_a_long_name_is_none()
    {
        var bench = new DocumentBench($"<p id=x style='color: \\61 {new string('b', 100)}'>a");

        bench.ValueOf("x", "color").Should().Be("rgb(0, 0, 0)");
        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssValueUnsupported);
    }

    [Fact]
    public void The_names_of_a_section_s_own_stylesheet_are_forgotten_with_it()
    {
        var names = new CssNames();
        using var sheets = new CssRuleSet(new CssLayers());
        var rules = new DocumentRules(names, isQuirky: false, sheets, PdfRenderLimits.Default.MaxSelectorDepth, new CssFindings(), TestContext.Current.CancellationToken);
        var count = names.Count;
        names.NumberOf("a-name-of-the-section");

        rules.With(sheets, TestContext.Current.CancellationToken).EndPart();

        names.Count.Should().Be(count);
    }
}
