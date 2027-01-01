using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>The rules of a stylesheet, flat and in the order the cascade takes them.</summary>
public class CssRuleReaderTests
{
    [Theory]
    [InlineData("a { color: red; top: 0 } b { color: blue }", "a { color: red; top: 0; }", "b { color: blue; }")]
    [InlineData("a {}")]
    [InlineData("@media print { a { color: red } } @media screen { a { color: blue } }", "a { color: red; }")]
    [InlineData("@media print { @media (color) { a { color: red } } b { color: red } }", "a { color: red; }", "b { color: red; }")]
    [InlineData("@media { a { color: red } }", "a { color: red; }")]
    [InlineData("@media ) { a { color: red } }")]
    [InlineData("@supports (color: red) { a { color: red } }", "a { color: red; }")]
    [InlineData("@supports (top: 0) { a { color: red } }")]
    [InlineData("@supports not (top: 0) { a { color: red } }", "a { color: red; }")]
    [InlineData("@font-face { font-family: a } @keyframes b { from { top: 0 } } a { color: red }", "a { color: red; }")]
    [InlineData("@charset \"utf-8\"; a { color: red }", "a { color: red; }")]
    public void Groups_whose_condition_holds_are_opened(string css, params string[] expected) => CssRules.Of(css).Should().Equal(expected);

    /// <summary>CSS Nesting 1, sections 3.1 to 3.4 and 5.</summary>
    [Theory]
    [InlineData("a { color: red; b { color: blue } }", "a { color: red; }", "a / b { color: blue; }")]
    [InlineData("a { color: red; & b { top: 0 } color: blue; top: 1px }", "a { color: red; }", "a / & b { top: 0; }", "a { color: blue; top: 1px; }")]
    [InlineData("a { b { c, > d { color: red } } }", "a / b / c, > d { color: red; }")]
    [InlineData("a { @media print { color: red; b { color: blue } top: 0 } }", "a { color: red; }", "a / b { color: blue; }", "a { top: 0; }")]
    [InlineData("a { @media screen { color: red } color: blue }", "a { color: blue; }")]
    [InlineData("a { @supports (color: red) { @media print { color: red } } }", "a { color: red; }")]
    [InlineData("a:hover { color: red; span:hover { top: 0 } }", "a:hover { color: red; }", "a:hover / span:hover { top: 0; }")]
    public void What_is_nested_in_a_rule_comes_after_it(string css, params string[] expected) => CssRules.Of(css).Should().Equal(expected);

    [Fact]
    public void Declarations_after_a_nested_rule_select_what_those_before_it_do()
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet("a { color: red; b { top: 0 } color: blue }", new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance).ReadOn(TestContext.Current.CancellationToken);

        rules.Styles[2].Selectors.Should().BeSameAs(rules.Styles[0].Selectors);
        rules.Styles[1].Selectors.Parent.Should().BeSameAs(rules.Styles[0].Selectors);
        rules.Styles[1].Selectors.Node.Should().Be(2);
    }

    /// <summary>Cascade 5, section 6.4: the number is the rank of the layer, the highest winning.</summary>
    [Theory]
    [InlineData("a { top: 0 } @layer b { a { top: 1px } }", "a { top: 0; } 1", "a { top: 1px; } 0")]
    [InlineData("a { top: 0 } @layer b", "a { top: 0; } 1")]
    [InlineData("@layer c, b; @layer b { a { top: 0 } } @layer c { a { top: 1px } }", "a { top: 0; } 1", "a { top: 1px; } 0")]
    [InlineData("@layer b { a { top: 0 } @layer c { a { top: 1px } } } @layer b.c { a { top: 2px } }", "a { top: 0; } 1", "a { top: 1px; } 0", "a { top: 2px; } 0")]
    [InlineData("@layer b.c, d; @layer b { a { top: 0 } @layer e { a { top: 1px } } }", "a { top: 0; } 2", "a { top: 1px; } 1")]
    [InlineData("@layer { a { top: 0 } } @layer { a { top: 1px } }", "a { top: 0; } 0", "a { top: 1px; } 1")]
    [InlineData("@layer { @layer b { a { top: 0 } } @layer b { a { top: 1px } } }", "a { top: 0; } 0", "a { top: 1px; } 0")]
    [InlineData("@layer b { a { top: 0 } } @layer B { a { top: 1px } }", "a { top: 0; } 0", "a { top: 1px; } 1")]
    [InlineData("@media screen { @layer c; } @layer b, c; @layer c { a { top: 0 } }", "a { top: 0; } 1")]
    [InlineData("a { @layer b { top: 0; @layer c { d { top: 1px } } } top: 2px }", "a { top: 0; } 1", "a / d { top: 1px; } 0", "a { top: 2px; } 2")]
    [InlineData("@layer b . c { a { top: 0 } } a { top: 1px }", "a { top: 1px; }")]
    [InlineData("@layer b, c { a { top: 0 } } a { top: 1px }", "a { top: 1px; }")]
    [InlineData("@layer b, inherit; a { top: 1px }", "a { top: 1px; }")]
    [InlineData("@layer b.Revert-Layer {} a { top: 1px }", "a { top: 1px; }")]
    [InlineData("@layer b. ; @layer .b; @layer 1; @layer b,,c; @layer; a { top: 1px }", "a { top: 1px; }")]
    public void Layers_rank_in_the_order_they_are_first_named(string css, params string[] expected) => CssRules.Of(css).Should().Equal(expected);

    [Fact]
    public void Rules_that_define_something_are_given_apart_with_their_layer()
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(
            "@namespace url(a); @page { margin: 0 } @media screen { @page { margin: 1px } } @layer b { @font-face {} @counter-style c {} } @property --d {}", new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance).ReadOn(TestContext.Current.CancellationToken);

        rules.Descriptors.Select(rule => (rule.Tree.Tokens.ValueOf(rule.Tree.NameOf(rule.Tree[rule.Node])), rule.Layer == rules.Layers.None)).Should()
            .Equal(("namespace", true), ("page", true), ("font-face", false), ("counter-style", false), ("property", true));
    }

    [Theory]
    [InlineData("@media print {\n top: 0; a {} top: 0 }", "css.syntax-error 2:2", "css.syntax-error 2:15")]
    [InlineData("a { @page { margin: 0 } }", "css.syntax-error 1:5")]
    [InlineData("a { @import 'b'; @charset 'c'; }", "css.syntax-error 1:5")]
    [InlineData("a {} @import 'b';", "css.syntax-error 1:6")]
    [InlineData("@media print; @supports (color: red);", "css.syntax-error 1:1", "css.syntax-error 1:15")]
    [InlineData("@supports color: red {} @supports {}", "css.syntax-error 1:1", "css.syntax-error 1:25")]
    [InlineData("@layer a b {} @layer 1;", "css.syntax-error 1:1", "css.syntax-error 1:15")]
    [InlineData("@container (width > 1px) { a { top: 0 } } @scope (a) {} @nonsense {}", "css.at-rule-unsupported 1:1", "css.at-rule-unsupported 1:43", "css.at-rule-unsupported 1:57")]
    [InlineData("@-adcp-a {} @-ADCP-a b; @-adcpa {}", "css.at-rule-unsupported 1:1", "css.at-rule-unsupported 1:13")]
    [InlineData("a {} @namespace url(b); @media print { @namespace url(b); }", "css.syntax-error 1:6", "css.syntax-error 1:40")]
    [InlineData("@font-face {} @keyframes a {} @-webkit-keyframes a {} @-moz-keyframes a {} @-o-keyframes a {} @-ms-viewport {} @-moz-document url() { a { top: 0 } } @media screen { @layer 1 {} }")]
    public void What_is_dropped_or_not_applied_is_reported_where_it_is(string css, params string[] expected)
    {
        var findings = new CssFindings();

        CssRules.Of(css, findings).Should().BeEmpty();

        findings.All.Select(finding => $"{finding.Code.Value} {finding.Line}:{finding.Column}").Should().Equal(expected);
        findings.All.Should().AllSatisfy(finding => finding.Severity.Should().Be(finding.Code == PdfDiagnosticCode.CssSyntaxError ? PdfDiagnosticSeverity.Information : PdfDiagnosticSeverity.Warning));
    }

    /// <summary>Cascade 5, section 2; CSS Namespaces 3, section 3.</summary>
    [Theory]
    [InlineData("@charset 'x';", true)]
    [InlineData("@layer b, c;", true)]
    [InlineData("@import 'b';", true)]
    [InlineData("@nonsense {}", true)]
    [InlineData("@-ms-viewport {}", true)]
    [InlineData("@media print;", true)]
    [InlineData("@supports bad {}", true)]
    [InlineData("@layer b c {}", true)]
    [InlineData("@layer 1;", true)]
    [InlineData("@import 'b'; @layer c;", false)]
    [InlineData("@layer b {}", false)]
    [InlineData("@layer {}", false)]
    [InlineData("@media screen {}", false)]
    [InlineData("@supports (top: 0) {}", false)]
    [InlineData("@container (width > 1px) {}", false)]
    [InlineData("@font-face {}", false)]
    [InlineData("@keyframes b {}", false)]
    [InlineData("@namespace url(b);", false)]
    [InlineData("b {}", false)]
    public void An_import_comes_after_no_other_rule_that_reads(string before, bool isImported)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(before + "@import 'last';", new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        var reader = new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance);
        var imported = new List<string>();

        while (reader.ReadOn(TestContext.Current.CancellationToken) is { } import)
        {
            imported.Add(import.Address);
        }

        imported.Contains("last").Should().Be(isImported);
    }

    [Theory]
    [InlineData("a{", "top:0", "}")]
    [InlineData("@media print{", "a{top:0}", "}")]
    [InlineData("@layer a{", "a{top:0}", "}")]
    public void Rules_are_as_deep_as_they_are_written(string open, string inside, string close)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(
            string.Concat(Enumerable.Repeat(open, 100_000)) + inside + string.Concat(Enumerable.Repeat(close, 100_000)), new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance).ReadOn(TestContext.Current.CancellationToken);
        rules.Layers.Rank();

        rules.Styles.Should().ContainSingle().Which.Layer.Rank.Should().Be(0);
    }

    /// <summary>CSS Conditional Rules 3, section 6, and the functions of its levels 4 and 5.</summary>
    [Theory]
    [InlineData("(color: red)", true)]
    [InlineData("( COLOR : red !important )", true)]
    [InlineData("(--a: b)", true)]
    [InlineData("(top: 0)", false)]
    [InlineData("(color)", false)]
    [InlineData("(color: red;)", false)]
    [InlineData("()", false)]
    [InlineData("(/**/)", false)]
    [InlineData("((color: red))", true)]
    [InlineData("(color: red) and (top: 0)", false)]
    [InlineData("(color: red) or (top: 0)", true)]
    [InlineData("(top: 0) or (top: 0)", false)]
    [InlineData("not (top: 0)", true)]
    [InlineData("not (not (color: red))", true)]
    [InlineData("not ((color: red) and (color: red) or (color: red))", true)]
    [InlineData("selector(a > b)", true)]
    [InlineData("selector(a || b)", false)]
    [InlineData("selector( a:has(> b) )", true)]
    [InlineData("selector(a, b)", false)]
    [InlineData("selector(:is(a, :nonsense))", false)]
    [InlineData("selector(::-webkit-nonsense)", false)]
    [InlineData("selector(c|a)", false)]
    [InlineData("selector()", false)]
    [InlineData("(selector(a > b) and (color: red))", true)]
    [InlineData("font-format(woff2) and font-format(WOFF) and font-format(opentype) and font-format(truetype) and font-format(collection)", true)]
    [InlineData("font-format(svg)", false)]
    [InlineData("font-format('woff2')", false)]
    [InlineData("font-format(woff woff2)", false)]
    [InlineData("font-tech(features-opentype)", true)]
    [InlineData("font-tech(color-sbix)", false)]
    [InlineData("font-tech(features-opentype color-sbix)", false)]
    [InlineData("unknown(a)", false)]
    [InlineData("not unknown(a)", true)]
    public void Supports_is_answered_from_what_the_engine_applies(string condition, bool isSupported)
    {
        var findings = new CssFindings();

        CssRules.Of($"@supports {condition} {{ a {{ color: red }} }}", findings).Should().HaveCount(isSupported ? 1 : 0);

        findings.All.Should().BeEmpty();
    }

    /// <summary>CSS Namespaces 3, section 3: a prefix is a stylesheet's own, and one that does not read declares none.</summary>
    [Theory]
    [InlineData("@namespace b url(c);", true)]
    [InlineData("@namespace b 'c';", true)]
    [InlineData("@NAMESPACE /* d */ b url( 'c' ) ;", true)]
    [InlineData("@namespace b '';", true)]
    [InlineData("@namespace B url(c);", false)]
    [InlineData("@namespace url(c);", false)]
    [InlineData("@media screen { @namespace b url(c); }", false)]
    [InlineData("a {} @namespace b url(c);", false)]
    public void A_selector_is_supported_with_the_prefixes_declared(string before, bool isSupported) =>
        CssRules.Of(before + "@supports selector(b|a) { b { color: red } }").Should().HaveCount(isSupported ? 1 : 0);

    [Theory]
    [InlineData("@namespace;")]
    [InlineData("@namespace b;")]
    [InlineData("@namespace b c url(d);")]
    [InlineData("@namespace b url(c) d;")]
    [InlineData("@namespace b url(c) {}")]
    [InlineData("@namespace url(c d);")]
    public void A_namespace_that_does_not_read_is_dropped_and_lets_an_import_come(string css)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var findings = new CssFindings();
        var tree = CssParser.ParseStylesheet(css + "@import 'last';", new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);

        new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, findings).ReadOn(TestContext.Current.CancellationToken)!.Address.Should().Be("last");

        findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSyntaxError);
        rules.Descriptors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("not(color: red)")]
    [InlineData("(color: red) and (color: red) or (color: red)")]
    [InlineData("(color: red) and")]
    [InlineData("not (])")]
    [InlineData("color: red")]
    [InlineData("")]
    public void A_condition_that_does_not_read_drops_its_rule(string condition)
    {
        var findings = new CssFindings();

        CssRules.Of($"@supports {condition} {{ a {{ color: red }} }}", findings).Should().BeEmpty();

        // not(…) reads, as a function nobody knows.
        findings.All.Should().HaveCount(condition.StartsWith("not(", StringComparison.Ordinal) ? 0 : 1);
    }

    [Theory]
    [InlineData("@import 'b.css';", "b.css 1:1")]
    [InlineData("@IMPORT \"b\\2e css\"", "b.css 1:1")]
    [InlineData("@import url(b.css) print;", "b.css 1:1")]
    [InlineData("@import url( 'b.css' ) all, screen;", "b.css 1:1")]
    [InlineData("@import 'b' supports(color: red) print;", "b 1:1")]
    [InlineData("@import 'b' supports((color: red) and (not (top: 0)));", "b 1:1")]
    [InlineData("@import 'b' layer(c.d) supports(color: red) (color);", "b 1:1")]
    [InlineData("@charset 'a'; @layer c, d; @unknown; @import 'b'; \n@import 'c';", "b 1:38", "c 2:1")]
    [InlineData("@import; @import 'b' {} @import b; @import url(b c); @import attr('b'); @import 'c';", "c 1:73")]
    [InlineData("@import 'b' screen; @import 'b' supports(top: 0); @import 'b' supports(); @import 'b' layer(c d); @import 'b' layer(inherit); @import 'b' layer layer; @import 'b' print layer;")]
    [InlineData("@import 'b'; @layer c; @import 'c';", "b 1:1")]
    [InlineData("@layer c {} @import 'b';")]
    [InlineData("@import 'b' supports(")]
    [InlineData("@media screen {} @import 'b';")]
    [InlineData("@namespace url(a); @import 'b';")]
    public void Stylesheets_are_imported_where_every_condition_holds_and_no_rule_is_before(string css, params string[] expected)
    {
        using var rules = new CssRuleSet(new CssLayers());
        var tree = CssParser.ParseStylesheet(css, new CssSource("a.css"), SilentCssReport.Instance);
        rules.Keep(tree);
        var reader = new CssRuleReader(tree, CssRules.Conditions, rules.Layers.None, rules, SilentCssReport.Instance);
        var imports = new List<string>();

        while (reader.ReadOn(TestContext.Current.CancellationToken) is { } import)
        {
            imports.Add($"{import.Address} {import.Line}:{import.Column}");
        }

        imports.Should().Equal(expected);
    }
}
