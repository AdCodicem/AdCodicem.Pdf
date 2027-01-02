using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What the pages of a render show beside where its lines are: the lines along a text, what is over what, and what goes on from a section to the next.</summary>
public partial class RenderedPageTests
{
    private const string NoMargins = "<!DOCTYPE html><style>@page { size: 400px 400px; margin: 0 } body { margin: 0; font: 20px/40px serif } p { margin: 0 }</style>";

    [Theory]
    [InlineData("solid", "re f")]
    [InlineData("double", "re re f")]
    [InlineData("dotted", "J d w m l S")]
    [InlineData("dashed", "d w m l S")]
    public async Task A_line_along_a_text_has_the_style_asked_for(string style, string expected)
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline {style} 4px red'>Text");

        rendered.Result.Report.IsEmpty.Should().BeTrue();
        OperatorsOfTheLine(rendered.Content()).Should().Be(expected);
    }

    [Theory]
    [InlineData("i", false)]
    [InlineData("a longer one", true)]
    public async Task A_wave_goes_up_and_down_as_far_as_its_text_does(string text, bool isLong)
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline wavy 4px red'>{text}");

        var operators = OperatorsOfTheLine(rendered.Content());
        operators.Should().MatchRegex("^w m( c)+ S$");
        (operators.Split(" c").Length > 4).Should().Be(isLong);
    }

    /// <summary>A line a thousandth of a pixel thick would be drawn in millions of waves, each written.</summary>
    [Fact]
    public async Task A_wave_that_hardly_shows_has_so_many_arcs_for_each_character_at_most()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p style='text-decoration: underline wavy 0.001px red; white-space: nowrap'>{string.Concat(Enumerable.Repeat("words ", 100))}");

        rendered.Content().Split(" c\n").Length.Should().BeInRange(600, 600 * 9);
    }

    /// <summary>Elements each in the one before have each their lines along the text of the last.</summary>
    [Fact]
    public async Task The_waves_along_one_text_share_the_arcs_it_may_have()
    {
        var nested = string.Concat(Enumerable.Repeat("<u>", 400));

        var rendered = await Rendered.Of($"{NoMargins}<style>u {{ text-decoration: underline overline line-through wavy 1px }}</style><p>{nested}{string.Concat(Enumerable.Repeat("a ", 100))}");

        rendered.Content().Split(" c\n").Length.Should().BeInRange(1_200, 12_000);
    }

    [Fact]
    public async Task A_line_through_a_text_is_over_it_and_the_others_are_under()
    {
        var content = (await Rendered.Of($"{NoMargins}<p style='text-decoration: underline overline line-through red'>Text")).Content();

        content.Split("BT")[0].Split(" re").Should().HaveCount(3);
        content.Split("ET")[1].Split(" re").Should().HaveCount(2);
    }

    [Fact]
    public async Task The_text_of_a_block_is_over_the_background_of_the_one_after_it()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p>Over<div style='background: lime; height: 40px; margin-top: -40px'></div>");

        var content = rendered.Content();
        content.IndexOf(" re", StringComparison.Ordinal).Should().BeInRange(0, content.IndexOf("BT", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_box_in_a_line_is_over_what_comes_before_it_there()
    {
        var content = (await Rendered.Of($"{NoMargins}<p>Under<span style='display: inline-block; background: lime; width: 40px; height: 20px; margin-left: -40px'></span>")).Content();

        content.IndexOf("BT", StringComparison.Ordinal).Should().BeInRange(0, content.IndexOf(" re", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("html { background: lime } body { background: red }", "0 1 0")]
    [InlineData("body { background: lime }", "0 1 0")]
    public async Task The_background_of_the_root_or_else_of_the_body_is_behind_the_whole_page(string css, string color)
    {
        var content = (await Rendered.Of($"{NoMargins}<style>{css}</style><p>Text")).Content();

        content.Should().MatchRegex($@"{Regex.Escape(color)} rg\s+0 0 300 300 re");
    }

    [Theory]
    [InlineData("html")]
    [InlineData("body")]
    public async Task What_gives_the_page_its_background_keeps_its_borders(string element)
    {
        var content = (await Rendered.Of($"{NoMargins}<style>{element} {{ background: lime; border: 4px solid blue }}</style><p>Text")).Content();

        content.Should().MatchRegex(@"0 1 0 rg\s+0 0 300 300 re").And.MatchRegex(@"0 0 1 rg\s+0 \S+ 300 \S+ re");
        content.Split("0 1 0 rg").Should().HaveCount(2);
    }

    [Fact]
    public async Task A_text_that_is_not_to_be_seen_is_there_to_be_read()
    {
        var rendered = await Rendered.Of($"{NoMargins}<p><span style='color: transparent'>Read</span> <span style='visibility: hidden'>not</span> <span style='color: rgb(0 0 0 / 0.5)'>seen");

        rendered.Lines().Should().ContainSingle().Which.Should().Contain("Read").And.Contain("seen").And.NotContain("not");
        rendered.Content().Split(" gs").Should().HaveCount(3);
    }

    [Fact]
    public async Task A_page_has_the_sheet_and_the_way_up_its_rule_gives_it()
    {
        var rendered = await Rendered.Of("<!DOCTYPE html><style>@page { size: A5; margin: 0 } @page wide { size: A5 landscape; page-orientation: rotate-left } div { page: wide }</style><p>One<div>Two</div>");

        using var document = new PdfReader().Open(rendered.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        var (first, second) = (document.Pages[(PdfPageIndex)0], document.Pages[(PdfPageIndex)1]);

        document.Pages.Count.Should().Be(2);
        first.MediaBox.Width.Should().BeApproximately(PdfPageSize.A5.Width, 0.001);
        first.MediaBox.Height.Should().BeApproximately(PdfPageSize.A5.Height, 0.001);
        first.Rotate.Should().Be(PdfPageRotation.None);
        second.MediaBox.Width.Should().BeApproximately(PdfPageSize.A5.Height, 0.001);
        second.Rotate.Should().Be(PdfPageRotation.Clockwise270);
    }

    [Fact]
    public async Task Sections_follow_one_another_on_a_page_and_count_on()
    {
        var head = $"{NoMargins}<style>body {{ counter-reset: c }} p::before {{ counter-increment: c; content: counter(c) '. ' }} body::after {{ content: 'The end' }}</style>";

        var rendered = await Rendered.Of(HtmlSource.FromSections(head, Enumerable.Range(0, 12).Select(index => $"<p>Section {(char)('a' + index)}</p>")));

        rendered.Result.PageCount.Should().Be(2);
        rendered.Lines(0).Should().HaveCount(10).And.StartWith("1. Section a");
        rendered.Lines(1).Should().Equal("11. Section k", "12. Section l", "The end");
    }

    [Theory]
    [InlineData("body::after { content: 'End'; display: block }")]
    [InlineData("html::after { content: 'End'; display: block }")]
    [InlineData("body { display: contents } body::after { content: 'End'; display: block }")]
    public async Task A_block_after_what_the_body_has_is_after_the_last_section(string css)
    {
        var rendered = await Rendered.Of(HtmlSource.FromSections($"{NoMargins}<style>{css}</style><p>Head</p>", ["<p>One</p>", "<p>Two</p>"]));

        rendered.Lines().Should().Equal("Head", "One", "Two", "End");
    }

    [Theory]
    [InlineData("<div style='float: left'>a</div>", "floats")]
    [InlineData("<p style='position: absolute'>a</p>", "position")]
    [InlineData("<p style='position: relative; top: 1px'>a</p>", "position")]
    [InlineData("<table><tr><td>a</table>", "table")]
    [InlineData("<div style='display: table-cell'>a</div>", "table")]
    [InlineData("<div style='display: flex'>a</div>", "flexible")]
    [InlineData("<div style='display: inline-grid'>a</div>", "grid")]
    [InlineData("<div style='columns: 2'>a</div>", "columns")]
    [InlineData("<div style='column-width: 90px'>a</div>", "columns")]
    public async Task A_layout_there_is_not_yet_is_reported_once_at_the_first_that_asks_for_it(string html, string expected)
    {
        var rendered = await Rendered.Of($"<!DOCTYPE html>\n{html}{html}");

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LayoutModeUnsupported);
        finding.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        finding.Message.Should().Contain(expected);
        (finding.Location!.Line, finding.Location.Column).Should().Be((2, 1));
        rendered.Lines().Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("position: relative")]
    [InlineData("position: sticky; top: 0")]
    [InlineData("position: static; top: 1px")]
    [InlineData("position: relative; top: 0")]
    [InlineData("column-count: 1")]
    public async Task What_stays_where_the_flow_has_it_is_reported_by_nothing(string style) =>
        (await Rendered.Of($"<!DOCTYPE html><p style='{style}'>a</p>")).Result.Report.IsEmpty.Should().BeTrue();

    /// <summary>A clearfix.</summary>
    [Fact]
    public async Task A_text_that_is_generated_is_no_table() =>
        (await Rendered.Of("<!DOCTYPE html><style>.c::after { content: ''; display: table; clear: both }</style><p class=c>a</p>")).Result.Report.IsEmpty.Should().BeTrue();

    [Fact]
    public async Task Where_a_page_could_not_end_as_asked_is_reported_in_a_render()
    {
        var kept = await Rendered.Of($"{NoMargins}<div style='break-inside: avoid'>{string.Concat(Enumerable.Repeat("<p>a", 15))}</div>");
        var high = await Rendered.Of($"{NoMargins}<div style='height: 900px; overflow: hidden'>a</div>");

        kept.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.LayoutBreakRuleRelaxed);
        high.Result.Report.Findings.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.LayoutMonolithicOverflow);
    }

    [Fact]
    public async Task A_page_left_out_that_starts_with_a_box_in_a_line_is_placed_at_it()
    {
        var rendered = await Rendered.Of($"{NoMargins}\n<p style='break-after: page'>One</p>\n<p><span style='display: inline-block; width: 9px; height: 9px'></span></p>", options => options.Limit(limits => limits.CapPages(1)));

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Subject;
        finding.Code.Should().Be(PdfDiagnosticCode.LimitPages);
        (finding.Location!.Line, finding.Location.Column).Should().Be((3, 4));
    }

    /// <summary>The operators between the color of the line, which is red, and the end of the state it is drawn in, without their operands.</summary>
    private static string OperatorsOfTheLine(string content)
    {
        var start = content.IndexOf("1 0 0 RG", StringComparison.Ordinal) + 8;

        return string.Join(' ', Operator().Matches(content[start..content.IndexOf('Q', start)]).Select(match => match.Value));
    }

    [GeneratedRegex("[A-Za-z]+")]
    private static partial Regex Operator();
}
