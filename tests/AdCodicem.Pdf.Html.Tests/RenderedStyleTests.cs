using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What the cascade says reaches the pages, for a document and for each of its sections.</summary>
public class RenderedStyleTests
{
    private const string Doctype = "<!DOCTYPE html>";

    /// <summary>A size in pixels is three quarters of that in points.</summary>
    [Fact]
    public async Task A_text_has_the_size_and_the_font_its_style_says()
    {
        var rendered = await Rendered.Of($"{Doctype}<style>p {{ font: italic bold 40px monospace }}</style><p>a<span style='font-size: 50%; font-weight: 400'>b</span>");

        rendered.Shown().Select(text => (text.Text, text.Font)).Should().Equal(("a", "LiberationMono-BoldItalic"), ("b", "LiberationMono-Italic"));
        rendered.Content().Should().Contain(" 30 Tf").And.Contain(" 15 Tf");
    }

    [Theory]
    [InlineData("div { display: none }", "ac")]
    [InlineData("div { display: inline }", "abc")]
    [InlineData("div { display: inline-block }", "abc")]
    [InlineData("div { display: contents }", "abc")]
    [InlineData("div { display: flex }", "a|b|c")]
    [InlineData("div { display: table-cell }", "a|b|c")]
    [InlineData("div { font-size: 0 }", "a|c")]
    [InlineData("div { display: none } b { display: block }", "ac")]
    [InlineData("body { display: none }", "")]
    [InlineData("html { display: none }", "")]
    public async Task An_element_is_in_the_line_on_its_own_or_not_shown_as_its_display_says(string css, string lines)
    {
        var document = await Rendered.Of($"{Doctype}<style>{css}</style>a<div><b>b</b></div>c");
        var sections = await Rendered.Of(HtmlSource.FromSections($"{Doctype}<style>{css}</style>", ["a<div><b>b</b></div>c"]));

        string.Join('|', document.Lines()).Should().Be(lines);
        string.Join('|', sections.Lines()).Should().Be(lines);
    }

    [Fact]
    public async Task The_stylesheets_of_the_options_come_before_the_document_s_and_its_attributes_after()
    {
        var rendered = await Rendered.Of(
            $"{Doctype}<style>b, i {{ font-size: 20px }}</style><u>a</u><b>b</b><i style='font-size: 40px'>c</i>",
            options => options.AddStylesheet("u, b, i { font-size: 80px }"));

        Sizes(rendered).Should().Equal(60, 15, 30);
    }

    /// <summary>The rules of pages are read with the others, and once for all the sections: what is not known in them is said where it is.</summary>
    [Fact]
    public async Task What_a_page_rule_has_that_is_not_known_is_reported_once()
    {
        const string Head = $"{Doctype}<style>@page {{ size: A6; margin: 1cm; @top-left {{ foo: 1 }} @footnote {{ margin: 0 }} }}</style>";
        var document = await Rendered.Of($"{Head}a");
        var sections = await Rendered.Of(HtmlSource.FromSections(Head, ["a", "<style>@page { bar: 1 }</style>b"]));

        document.Result.Report.Findings.Select(finding => (finding.Code, finding.Count)).Should().Equal(
            (PdfDiagnosticCode.CssValueUnsupported, 1), (PdfDiagnosticCode.CssPropertyUnsupported, 1), (PdfDiagnosticCode.CssAtRuleUnsupported, 1));
        sections.Result.Report.Findings.Select(finding => (finding.Code, finding.Count)).Should().Equal(
            (PdfDiagnosticCode.CssValueUnsupported, 1),
            (PdfDiagnosticCode.CssPropertyUnsupported, 1),
            (PdfDiagnosticCode.CssAtRuleUnsupported, 1),
            (PdfDiagnosticCode.CssPropertyUnsupported, 1));
    }

    [Fact]
    public async Task The_rules_of_the_options_and_of_the_head_hold_for_every_section_and_those_of_a_section_for_it_alone()
    {
        var source = HtmlSource.FromSections(
            $"{Doctype}<html class=h><style>p {{ font-size: 20px }} .h .b i {{ font-size: 40px }}</style><body class=b style='font-size: 60px'>",
            ["<p>a", "<i>b</i><u>c</u>", "<style>p { font-size: 80px }</style><p>d", "<p>e<u>f</u></p>g"]);

        var rendered = await Rendered.Of(source, options => options.AddStylesheet("u { font-size: 100px }"));

        Sizes(rendered).Should().Equal(15, 30, 75, 60, 15, 75, 45);
    }

    /// <summary>The layers are those of the head and of the section: of two, the one named first is the weaker.</summary>
    [Fact]
    public async Task A_layer_a_section_names_is_none_of_the_next_one_s()
    {
        var source = HtmlSource.FromSections(
            $"{Doctype}<style>@layer head {{ p {{ font-size: 20px }} }}</style>",
            [
                "<style>@layer a, b; @layer head.in { p { font-size: 100px } }</style><p>a",
                "<style>@layer b { p { font-size: 40px } } @layer a { p { font-size: 80px } }</style><p>b",
                "<p>c",
            ]);

        Sizes(await Rendered.Of(source)).Should().Equal(15, 60, 15);
    }

    [Fact]
    public async Task What_the_head_has_that_is_not_supported_is_told_once_whatever_the_sections_have()
    {
        const string Css = "p { nonsense: 1 } a:nonsense { top: 0 } @property --a { } @counter-style a { } b { c:nonsense { top: 0 } }";
        var source = HtmlSource.FromSections(
            $"{Doctype}<style>{Css}</style><body style='nonsense: 2'>",
            ["<p>a", "<style>i { nonsense: 3 } i:nonsense { top: 0 } @property --b { } @counter-style b { }</style><p>b", "<p style='nonsense: 2'>c"]);

        var findings = (await Rendered.Of(source)).Result.Report.Findings;

        findings.Should().AllSatisfy(finding => finding.Count.Should().Be(1));
        findings.Select(finding => (finding.Location!.Source, finding.Code)).Should().BeEquivalentTo(new[]
        {
            ("head", PdfDiagnosticCode.CssPropertyUnsupported),
            ("head", PdfDiagnosticCode.CssSelectorUnsupported),
            ("head", PdfDiagnosticCode.CssAtRuleUnsupported),
            ("head", PdfDiagnosticCode.CssAtRuleUnsupported),
            ("head", PdfDiagnosticCode.CssSelectorUnsupported),
            ("head", PdfDiagnosticCode.CssPropertyUnsupported),
            ("section 2", PdfDiagnosticCode.CssPropertyUnsupported),
            ("section 2", PdfDiagnosticCode.CssSelectorUnsupported),
            ("section 2", PdfDiagnosticCode.CssAtRuleUnsupported),
            ("section 2", PdfDiagnosticCode.CssAtRuleUnsupported),
        });
    }

    [Fact]
    public async Task What_a_style_attribute_has_that_is_not_supported_is_told_where_it_is()
    {
        var finding = (await Rendered.Of($"{Doctype}<p>a\n <b style='top: nonsense'>b</b>")).Result.Report.Findings.Should().ContainSingle().Subject;

        (finding.Code, finding.Location).Should().Be((PdfDiagnosticCode.CssValueUnsupported, new HtmlLocation("document", 2, 12)));
    }

    /// <summary>It has more names than the head, which those of the next are numbered from again.</summary>
    [Fact]
    public async Task A_section_is_matched_by_its_own_names_after_one_that_had_others()
    {
        var source = HtmlSource.FromSections(
            $"{Doctype}<style>.x {{ font-size: 20px }} .y .z {{ font-size: 40px }}</style>",
            ["<p class='other names here' id=one>a", "<style>.names { font-size: 80px }</style><p class='names'>b", "<p class='y'><b class='z'>c</b><b class='other'>d</b><b class='x'>e</b>"]);

        Sizes(await Rendered.Of(source)).Should().Equal(12, 60, 30, 12, 15);
    }

    /// <summary>Classes are in any case there, and the size of a text in a table is not that around it.</summary>
    [Theory]
    [InlineData("", 30, 12)]
    [InlineData(Doctype, 15, 15)]
    public async Task A_section_is_in_quirks_mode_where_its_head_has_no_doctype(string doctype, double ofClass, double inTable)
    {
        var source = HtmlSource.FromSections($"{doctype}<style>body {{ font-size: 20px }} .A {{ font-size: 40px }}</style>", ["<p class=a>a</p>", "<table><tr><td>b</table>"]);

        Sizes(await Rendered.Of(source)).Should().Equal(ofClass, inTable);
    }

    [Fact]
    public async Task A_document_and_each_section_have_their_own_steps_to_match_selectors_with()
    {
        var items = string.Concat(Enumerable.Repeat("<i></i>", 400));
        var source = HtmlSource.FromSections($"{Doctype}<style>p b {{ font-size: 40px }} i.a ~ u {{ top: 0 }}</style>", Enumerable.Repeat($"<p>{items}<u></u><b>a</b></p>", 8));
        static Action<PdfRenderOptionsBuilder> Cap(int steps) => options => options.Limit(limits => limits.CapSelectorMatchingSteps(steps));

        var enough = await Rendered.Of(source, Cap(1_000));
        var few = await Rendered.Of(source, Cap(100));

        enough.Result.Report.IsEmpty.Should().BeTrue();
        Sizes(enough).Should().Equal(Enumerable.Repeat(30d, 8));
        few.Result.Report.Findings.Should().ContainSingle(finding => finding.Code == PdfDiagnosticCode.LimitSelectorCost).Which.Count.Should().Be(8);
    }

    [Theory]
    [InlineData(":is(:is(p)) { font-size: 40px }", 1, 12, true)]
    [InlineData(":is(:is(p)) { font-size: 40px }", 2, 30, false)]
    [InlineData("@supports selector(:is(:is(p))) { p { font-size: 40px } }", 1, 12, false)]
    [InlineData("@supports selector(:is(:is(p))) { p { font-size: 40px } }", 2, 30, false)]
    public async Task Selectors_are_within_each_other_as_deep_as_the_caller_allows(string css, int depth, double size, bool isReported)
    {
        void Cap(PdfRenderOptionsBuilder options) => options.Limit(limits => limits.CapSelectorDepth(depth));
        var html = $"{Doctype}<style>{css}</style><p>a";

        var rendered = await Rendered.Of(html, Cap);
        var throwing = async () => await Rendered.Of(html, options =>
        {
            Cap(options);
            options.ThrowOnLimit();
        });

        Sizes(rendered).Should().Equal(size);
        rendered.Result.Report.Findings.Select(finding => (finding.Code, finding.Message.Contains("PdfRenderLimits.MaxSelectorDepth", StringComparison.Ordinal)))
            .Should().Equal(isReported ? [(PdfDiagnosticCode.LimitSelectorDepth, true)] : []);

        if (isReported)
        {
            (await throwing.Should().ThrowAsync<PdfLimitExceededException>()).Which.Code.Should().Be(PdfDiagnosticCode.LimitSelectorDepth);
        }
        else
        {
            await throwing.Should().NotThrowAsync();
        }
    }

    [Fact]
    public async Task A_limit_the_styles_reach_ends_the_render_where_the_caller_asks()
    {
        var variables = string.Concat(Enumerable.Range(1, 20).Select(index => string.Create(CultureInfo.InvariantCulture, $"--v{index}: var(--v{index - 1}) var(--v{index - 1});")));
        var render = () => Rendered.Of($"{Doctype}<style>p {{ --v0: a b; {variables} }}</style><p>a", options => options.ThrowOnLimit());

        (await render.Should().ThrowAsync<PdfLimitExceededException>()).Which.Code.Should().Be(PdfDiagnosticCode.LimitCustomPropertyExpansion);
    }

    [Theory]
    [InlineData("(display: grid)", true)]
    [InlineData("(cursor: pointer)", true)]
    [InlineData("(break-before: page) and (--a: b)", true)]
    [InlineData("(font-size: 1em !important)", true)]
    [InlineData("(font-size: nonsense)", false)]
    [InlineData("(nonsense: 1)", false)]
    [InlineData("selector(a > b) and (not selector(a:nonsense))", true)]
    public async Task A_condition_on_what_is_supported_is_answered_by_what_the_engine_reads(string condition, bool isSupported) =>
        Sizes(await Rendered.Of($"{Doctype}<style>@supports {condition} {{ p {{ font-size: 40px }} }}</style><p>a")).Should().Equal(isSupported ? 30 : 12);

    /// <summary>What is not laid out has elements all the same, which the styles are found by the place of.</summary>
    [Theory]
    [InlineData("<svg><g><text>n</text></g></svg>")]
    [InlineData("<math><mi>n</mi></math>")]
    [InlineData("<template><b>n</b></template>")]
    [InlineData("<noscript><b></b><i></i></noscript>")]
    [InlineData("<iframe><b>n</b></iframe>")]
    [InlineData("<video><b>n</b></video>")]
    public async Task An_element_has_its_own_style_after_one_whose_content_is_not_shown(string before)
    {
        const string Css = $"{Doctype}<style>p {{ font-size: 40px }} u {{ font-size: 80px }}</style>";
        var html = $"{before}<p>a<u>b</u></p>";

        Sizes(await Rendered.Of(Css + html)).Should().Equal(30, 60);
        Sizes(await Rendered.Of(HtmlSource.FromSections(Css, [html, html]))).Should().Equal(30, 60, 30, 60);
    }

    [Fact]
    public async Task A_section_cut_short_or_of_frames_has_the_styles_of_the_head()
    {
        var source = HtmlSource.FromSections(
            $"{Doctype}<style>p {{ font-size: 40px }}</style>",
            ["<p>a<p>b<p>c<p>d<p>e", "<frameset><frame></frameset>", "<p>f"]);

        Sizes(await Rendered.Of(source, options => options.Limit(limits => limits.CapNodes(10)))).Should().NotBeEmpty().And.OnlyContain(size => size == 30);
    }

    /// <summary>It counts for the head and for each section, whose own it is once more, and is not given back while the head's rules are to be read.</summary>
    [Fact]
    public async Task A_stylesheet_that_the_head_and_the_sections_name_holds_for_each()
    {
        const string Link = "<link rel=stylesheet href='data:text/css,p{font-size:40px}'>";
        var source = HtmlSource.FromSections($"{Doctype}{Link}", Enumerable.Repeat($"{Link}<p>a", 5));

        var rendered = await Rendered.Of(source, options => options.Limit(limits => limits.CapTotalStylesheetLength(100)));

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Sizes(rendered).Should().Equal(Enumerable.Repeat(30d, 5));
    }

    [Theory]
    [InlineData("0.001px", 0.0008)]
    [InlineData("1000000px", 7500)]
    public async Task A_size_is_kept_within_what_a_page_can_hold(string size, double expected) =>
        Sizes(await Rendered.Of($"{Doctype}<p style='margin: 0; font-size: {size}'>a")).Should().Equal(expected);

    [Fact]
    public async Task The_stylesheets_of_the_options_and_those_of_the_document_are_each_as_long_as_the_guard_allows()
    {
        var rendered = await Rendered.Of(
            $"{Doctype}<style>p {{ font-size: 40px }}{new string(' ', 60)}</style><p>a",
            options => options.AddStylesheet($"p {{ top: 0 }}{new string(' ', 60)}").Limit(limits => limits.CapTotalStylesheetLength(100)));

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        Sizes(rendered).Should().Equal(30);
    }

    /// <summary>A layer in another is weaker than what that one has of its own, whichever comes first.</summary>
    [Fact]
    public async Task A_property_registered_in_a_layer_of_the_head_is_ranked_with_those_of_the_section()
    {
        static string Register(string layer, int size) =>
            string.Create(CultureInfo.InvariantCulture, $"@layer {layer} {{ @property --x {{ syntax: '<length>'; inherits: false; initial-value: {size}px }} }}");
        var source = HtmlSource.FromSections($"{Doctype}<style>{Register("a", 40)} p {{ font-size: var(--x) }}</style>", [$"<style>{Register("a.b", 80)}</style><p>a"]);

        Sizes(await Rendered.Of(source)).Should().Equal(30);
    }

    [Fact]
    public async Task What_a_style_attribute_has_is_told_once_though_longer_ones_came_before()
    {
        var html = $"{Doctype}<p style='--a: {new string('a', 1_100_000)}'>a<p style='nonsense: 1'>b<p style='top: 0'>c<p style='nonsense: 1'>d";

        (await Rendered.Of(html)).Result.Report.Findings.Should().ContainSingle().Which.Count.Should().Be(1);
    }

    private static List<double> Sizes(Rendered rendered) =>
        [.. Regex.Matches(rendered.Content(), @"([\d.]+) Tf").Select(size => double.Parse(size.Groups[1].Value, CultureInfo.InvariantCulture))];
}
