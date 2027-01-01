using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>What becomes of a declaration: read, without effect by design, or reported as outside the declared level.</summary>
public class DeclarationReaderTests
{
    [Theory]
    [InlineData("colour: red", PdfDiagnosticCodeName.Property)]
    [InlineData("-moz-appearance: none", PdfDiagnosticCodeName.Property)]
    [InlineData("-webkit-font-smoothing: antialiased", PdfDiagnosticCodeName.Property)]
    [InlineData("*zoom: 1", null)]
    [InlineData("color: rouge", PdfDiagnosticCodeName.Value)]
    [InlineData("color: red blue", PdfDiagnosticCodeName.Value)]
    [InlineData("color:", PdfDiagnosticCodeName.Value)]
    [InlineData("color: inherit red", PdfDiagnosticCodeName.Value)]
    [InlineData("color: revert-layer", null)]
    [InlineData("all: red", PdfDiagnosticCodeName.Value)]
    [InlineData("width: var(a)", PdfDiagnosticCodeName.Value)]
    [InlineData("--a: )", PdfDiagnosticCodeName.Value)]
    [InlineData("width: -1px", PdfDiagnosticCodeName.Value)]
    [InlineData("margin: 1px 2px 3px 4px 5px", PdfDiagnosticCodeName.Value)]
    [InlineData("font: 12px", PdfDiagnosticCodeName.Value)]
    [InlineData("grid-column: span 0", PdfDiagnosticCodeName.Value)]
    [InlineData("font-feature-settings: \"liga2\"", PdfDiagnosticCodeName.Value)]
    [InlineData("font-feature-settings: \"lig\u00E9\"", PdfDiagnosticCodeName.Value)]
    [InlineData("font-feature-settings: \"liga\" 2", null)]
    [InlineData("paint-order: fill fill", PdfDiagnosticCodeName.Value)]
    [InlineData("transition: all 1s", null)]
    [InlineData("cursor: pointer", null)]
    [InlineData("cursor: whatever 12", null)]
    [InlineData("WIDTH: 1PX", null)]
    [InlineData("page-break-before: always", null)]
    [InlineData("-webkit-print-color-adjust: exact", null)]
    public void What_the_level_does_not_have_is_reported(string declaration, string? expected)
    {
        var bench = new StyleBench();
        bench.Read($"\n  {declaration}");
        var findings = bench.Findings.All.FindAll(one => one.Code != PdfDiagnosticCode.CssSyntaxError);

        if (expected is null)
        {
            findings.Should().BeEmpty();
            return;
        }

        findings.ConvertAll(one => (one.Code.Value, one.Severity, one.Line, one.Column)).Should().Equal((expected, PdfDiagnosticSeverity.Warning, 2, 3));
    }

    [Theory]
    [InlineData("color: red", true)]
    [InlineData("color: rouge", false)]
    [InlineData("colour: red", false)]
    [InlineData("color: inherit", true)]
    [InlineData("color: var(--x)", true)]
    [InlineData("--x: anything", true)]
    [InlineData("display: grid", true)]
    [InlineData("transition: all 1s", true)]
    [InlineData("cursor: whatever 12", false)]
    [InlineData("all: unset", true)]
    public void A_condition_asks_whether_the_level_has_a_declaration(string declaration, bool expected)
    {
        using var tree = CssParser.ParseDeclaration(declaration, new CssSource("condition"));

        new DeclarationReader(new StyleBench().Findings).Supports(tree, tree[0]).Should().Be(expected);
    }

    [Theory]
    [InlineData("page-break-before: always", "break-before", "page")]
    [InlineData("page-break-after: left", "break-after", "left")]
    [InlineData("page-break-inside: avoid", "break-inside", "avoid")]
    [InlineData("word-wrap: break-word", "overflow-wrap", "break-word")]
    [InlineData("font-stretch: condensed", "font-width", "75")]
    [InlineData("-webkit-print-color-adjust: exact", "print-color-adjust", "exact")]
    [InlineData("grid-gap: 1px 2px", "column-gap", "2px")]
    public void A_legacy_name_is_that_of_todays_property(string declaration, string property, string expected) =>
        StyleBench.Compute(declaration, property).Should().Be(expected);

    [Theory]
    [InlineData("display: -webkit-flex", "display", "flex")]
    [InlineData("display: -webkit-inline-flex", "display", "inline-flex")]
    [InlineData("overflow: overlay", "overflow-x", "auto")]
    [InlineData("overflow-y: overlay", "overflow-y", "auto")]
    public void A_legacy_value_is_that_of_today(string declaration, string property, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve(declaration, bench.Resolve("")).ValueOf(property).Should().Be(expected);
    }

    [Theory]
    [InlineData("leader('.') target-counter(attr(href url), page, decimal)", "leader(\".\") target-counter(attr(href), page, decimal)")]
    [InlineData("target-counters(attr(href url), section, '.')", "target-counters(attr(href), section, \".\")")]
    [InlineData("target-text(attr(href string))", "target-text(attr(href))")]
    [InlineData("target-text(attr(href url, '#a'))", "target-text(attr(href, \"#a\"))")]
    [InlineData("target-text(attr(href), before)", "target-text(attr(href), before)")]
    [InlineData("target-text(url(#a))", "target-text(url(\"#a\"))")]
    public void The_attribute_that_holds_the_address_of_a_target_may_say_that_it_is_one(string content, string expected) =>
        StyleBench.Compute($"content: {content}", "content").Should().Be(expected);

    [Theory]
    [InlineData("'a b' 'a c'", true)]
    [InlineData("'a a .' 'a a ...'", true)]
    [InlineData("'  a\tb  '", true)]
    [InlineData("'é-1 _x'", true)]
    [InlineData("'a b' 'c'", false)]
    [InlineData("'a b' 'b a'", false)]
    [InlineData("'a a' 'a b'", false)]
    [InlineData("'a b' 'c d' 'a b'", false)]
    [InlineData("'a b a'", false)]
    [InlineData("''", false)]
    [InlineData("'a;b'", false)]
    public void The_areas_of_a_grid_are_rectangles_in_rows_as_long_as_each_other(string rows, bool isValid)
    {
        var bench = new StyleBench();

        (bench.Resolve($"grid-template-areas: {rows}").ValueOf("grid-template-areas") != "none").Should().Be(isValid);
        (bench.Resolve($"grid-template: {rows} / auto").ValueOf("grid-template-areas") != "none").Should().Be(isValid);
        bench.Findings.All.Should().HaveCount(isValid ? 0 : 2);
    }

    [Theory]
    [InlineData("margin: 1px", "1px 1px 1px 1px")]
    [InlineData("margin: 1px 2px", "1px 2px 1px 2px")]
    [InlineData("margin: 1px 2px 3px", "1px 2px 3px 2px")]
    [InlineData("margin: 1px 2px 3px 4px", "1px 2px 3px 4px")]
    public void Four_sides_are_given_by_one_to_four_values(string declaration, string expected)
    {
        var style = new StyleBench().Resolve(declaration);

        ValuesOf(style, "margin-top", "margin-right", "margin-bottom", "margin-left").Should().Be(expected);
    }

    [Theory]
    [InlineData("flex: 1", "1 1 0%")]
    [InlineData("flex: 2 3", "2 3 0%")]
    [InlineData("flex: auto", "1 1 auto")]
    [InlineData("flex: none", "0 0 auto")]
    [InlineData("flex: initial", "0 1 auto")]
    [InlineData("flex: 10px", "1 1 10px")]
    [InlineData("flex: 10px 2", "2 1 10px")]
    [InlineData("flex: 1 0 auto", "1 0 auto")]
    public void A_flexible_length_is_given_in_short(string declaration, string expected)
    {
        var style = new StyleBench().Resolve(declaration);

        ValuesOf(style, "flex-grow", "flex-shrink", "flex-basis").Should().Be(expected);
    }

    [Theory]
    [InlineData("a", "a a a a")]
    [InlineData("a / b", "a b a b")]
    [InlineData("1 / 2 / 3 / 4", "1 2 3 4")]
    [InlineData("1 / a", "1 a auto a")]
    [InlineData("span 2", "span 2 auto auto auto")]
    public void The_lines_of_a_grid_area_follow_each_other(string area, string expected)
    {
        var style = new StyleBench().Resolve($"grid-area: {area}");

        ValuesOf(style, "grid-row-start", "grid-column-start", "grid-row-end", "grid-column-end").Should().Be(expected);
    }

    [Theory]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "font-style", "italic")]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "font-variant-caps", "small-caps")]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "font-weight", "700")]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "font-width", "75")]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "line-height", "2")]
    [InlineData("font: italic small-caps bold condensed 12px/2 \"a\", serif", "font-family", "a, serif")]
    [InlineData("font-family: \"\", serif", "font-family", "\"\", serif")]
    [InlineData("font-kerning: none; font: 12px serif", "font-kerning", "auto")]
    [InlineData("background: url(a) left 10px top 5px / 20px no-repeat, red", "background-color", "rgb(255, 0, 0)")]
    [InlineData("background: url(a) left 10px top 5px / 20px no-repeat, red", "background-repeat", "no-repeat no-repeat, repeat repeat")]
    [InlineData("background: url(a) left 10px top 5px / 20px no-repeat, red", "background-position", "10px 5px, 0% 0%")]
    [InlineData("background: url(a) left 10px top 5px / 20px no-repeat, red", "background-size", "20px auto, auto auto")]
    [InlineData("background: content-box red", "background-origin", "content-box")]
    [InlineData("background: content-box red", "background-clip", "content-box")]
    [InlineData("background: padding-box content-box red", "background-clip", "content-box")]
    [InlineData("list-style: none", "list-style-type", "none")]
    [InlineData("list-style: square inside", "list-style-position", "inside")]
    [InlineData("list-style: url(a) none", "list-style-type", "none")]
    [InlineData("text-decoration: underline dotted red", "text-decoration-style", "dotted")]
    [InlineData("white-space: nowrap", "text-wrap-mode", "nowrap")]
    [InlineData("white-space: pre-wrap", "white-space-collapse", "preserve")]
    [InlineData("columns: auto 10em", "column-width", "160px")]
    [InlineData("border-radius: 1px 2px / 3px", "border-top-right-radius", "2px 3px")]
    [InlineData("border: red", "border-top-style", "none")]
    [InlineData("overflow: hidden", "overflow-y", "hidden")]
    [InlineData("place-items: center start", "justify-items", "start")]
    [InlineData("counter-increment: a b 2", "counter-increment", "a 1 b 2")]
    [InlineData("counter-reset: a", "counter-reset", "a 0")]
    [InlineData("box-shadow: 1px 2px red, inset 3px 4px 5px", "box-shadow", "rgb(255, 0, 0) 1px 2px 0px 0px, currentcolor 3px 4px 5px 0px inset")]
    [InlineData("text-shadow: 1px 2px", "text-shadow", "currentcolor 1px 2px 0px")]
    [InlineData("align-items: first baseline", "align-items", "baseline")]
    [InlineData("grid-row-start: span 1 a", "grid-row-start", "span a")]
    [InlineData("grid-auto-flow: row dense", "grid-auto-flow", "dense")]
    [InlineData("stroke-dasharray: 1 2, 3", "stroke-dasharray", "1px, 2px, 3px")]
    [InlineData("rx: 2", "rx", "2px")]
    [InlineData("background-position: right 10px bottom 0", "background-position", "calc(100% + -10px) 100%")]
    public void A_value_has_one_form_however_it_is_written(string declarations, string property, string expected) =>
        StyleBench.Compute(declarations, property).Should().Be(expected);

    private static string ValuesOf(ComputedStyle style, params IEnumerable<string> properties) => string.Join(' ', properties.Select(style.ValueOf));

    private static class PdfDiagnosticCodeName
    {
        internal const string Property = "css.property-unsupported";
        internal const string Value = "css.value-unsupported";
    }

    [Theory]
    [InlineData("block flow", "block")]
    [InlineData("block flow-root", "flow-root")]
    [InlineData("flow", "block")]
    [InlineData("table block", "table")]
    [InlineData("inline flow", "inline")]
    [InlineData("inline flow-root", "inline-block")]
    [InlineData("flex inline", "inline-flex")]
    [InlineData("inline grid", "inline-grid")]
    [InlineData("inline table", "inline-table")]
    [InlineData("block grid", "grid")]
    [InlineData("run-in flow", "run-in")]
    [InlineData("block flow list-item", "list-item")]
    public void A_display_in_two_words_is_the_one_in_one(string display, string expected)
    {
        var bench = new StyleBench();

        bench.Resolve($"display: {display}", bench.Resolve("")).ValueOf("display").Should().Be(expected);
    }

    [Theory]
    [InlineData("\"serif\", 'inherit', Bold, \"Two  words\"", "\"serif\", \"inherit\", Bold, Two\\ \\ words")]
    [InlineData("\"a\\1 b\"", "a\\1 b")]
    public void A_family_named_as_a_keyword_stays_between_quotes(string families, string expected)
    {
        var style = new StyleBench().Resolve($"font-family: {families}");

        style.ValueOf("font-family").Should().Be(expected);
        new StyleBench().Resolve($"font-family: {expected}").Font.FontFamily.Should().Be(style.Font.FontFamily);
    }

    /// <summary>What begins as its property takes it, and goes on as it does not.</summary>
    [Theory]
    [InlineData("border-radius: 1px / red")]
    [InlineData("border-radius: red")]
    [InlineData("border-radius: 1px 2px 3px 4px 5px")]
    [InlineData("font: 12px")]
    [InlineData("font: 12px / red serif")]
    [InlineData("font: bold bold serif")]
    [InlineData("font-variant: small-caps none")]
    [InlineData("font-variant: small-caps petite-caps")]
    [InlineData("font-synthesis: weight weight")]
    [InlineData("list-style: none none none")]
    [InlineData("background: red, blue")]
    [InlineData("background: url(a.png) / 1px")]
    [InlineData("background: left / red")]
    [InlineData("grid-template: 'a' 1px / red")]
    [InlineData("grid-template: 'a' [b] [c] 1px")]
    [InlineData("grid-template: [a] / 1px")]
    [InlineData("grid-template: [a]")]
    [InlineData("grid: auto-flow dense / auto-flow")]
    [InlineData("grid: 1px / auto-flow red")]
    [InlineData("grid: 1px / 1px / 1px")]
    [InlineData("grid-template-columns: [a 1] 1px")]
    [InlineData("grid-template-columns: [span] 1px")]
    [InlineData("background-image: src(a.png)")]
    [InlineData("background-image: url('a.png' 1px)")]
    [InlineData("color: rgb(1, 2)")]
    [InlineData("color: rgb(1, 2, 3, 4, 5)")]
    [InlineData("color: rgb(1 2 3, 4)")]
    [InlineData("color: rgb(1, 2%, 3)")]
    [InlineData("color: rgb(red, 2, 3)")]
    [InlineData("color: hsl(1, 2, 3)")]
    [InlineData("width: calc(1px 2px)")]
    [InlineData("width: calc(1px + )")]
    [InlineData("width: calc(1px * 2px)")]
    [InlineData("width: calc(1px + 2deg)")]
    [InlineData("width: calc(1px + bold)")]
    [InlineData("width: calc(1s)")]
    [InlineData("width: round(bold, 1px, 2px)")]
    [InlineData("width: round(up 1px, 2px)")]
    [InlineData("width: min()")]
    [InlineData("width: min(1px,)")]
    [InlineData("width: atan2(1px)")]
    public void A_value_that_is_wrong_past_its_start_is_not_read(string declaration)
    {
        var bench = new StyleBench();

        bench.Read(declaration).Should().BeEmpty();
        bench.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssValueUnsupported);
    }

    [Theory]
    [InlineData("color: rgb(10%, 20%, 30%)", "color", "rgb(26, 51, 77)")]
    [InlineData("color: rgb(none 20 30)", "color", "rgb(0, 20, 30)")]
    [InlineData("stroke-dasharray: 1 2%, 3px", "stroke-dasharray", "1px, 2%, 3px")]
    [InlineData("x: 4", "x", "4px")]
    [InlineData("line-height: 30px; width: 2lh", "width", "60px")]
    [InlineData("content: \"\\1 b\"", "content", "\"\\1 b\"")]
    [InlineData("width: round( to-zero , 7px, 2px)", "width", "6px")]
    [InlineData("width: round(up, 7px, infinity * 1px)", "width", "33554431px")]
    [InlineData("width: round(7px, infinity * 1px)", "width", "0px")]
    [InlineData("width: round(7px, 0px)", "width", "0px")]
    [InlineData("width: mod(7px, infinity * 1px)", "width", "7px")]
    [InlineData("width: mod(7px, 0px)", "width", "0px")]
    [InlineData("width: mod(-7px, infinity * 1px)", "width", "0px")]
    public void A_value_is_read_in_its_rarer_forms(string declarations, string property, string expected) =>
        StyleBench.Compute(declarations, property).Should().Be(expected);

    /// <summary>Word writes the borders of every table it exports in <c>windowtext</c> (CSS Color 4, section 6.2 and appendix A).</summary>
    [Theory]
    [InlineData("border: solid windowtext 1.0pt", "border-top-color", "rgb(0, 0, 0)")]
    [InlineData("border: solid windowtext 1.0pt", "border-left-style", "solid")]
    [InlineData("background: ButtonFace", "background-color", "rgb(239, 239, 239)")]
    [InlineData("color: INACTIVECAPTIONTEXT", "color", "rgb(128, 128, 128)")]
    public void A_color_of_the_systems_is_that_of_a_light_page(string declarations, string property, string expected) =>
        new StyleBench().Resolve(declarations).ValueOf(property).Should().Be(expected);
}
