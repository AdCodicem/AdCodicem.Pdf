using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>What is still known of a document given whole once the pages before are written, and their elements let go.</summary>
public sealed class ReleasedDocumentTests
{
    [Fact]
    public async Task What_is_found_on_a_late_page_says_where_it_is()
    {
        var rendered = await Rendered.Of("<p>a</p>\n<div><p style='break-before: page'>b</p>\n<p style='break-before: page'>c</p>\n <p style='break-before: page; line-height: 3000px'>d</p></div>");

        var finding = rendered.Result.Report.Findings.Should().ContainSingle().Which;
        (finding.Code, finding.Location).Should().Be((PdfDiagnosticCode.LayoutMonolithicOverflow, new HtmlLocation("document", 4, 2)));
    }

    [Fact]
    public async Task A_page_rule_named_by_what_starts_late_still_holds()
    {
        var rendered = await Rendered.Of("<style>@page wide { size: A4 landscape } .w { page: wide } p { break-before: page }</style><p>a</p><p>b</p><p class=w>c</p><p>d</p>");

        Enumerable.Range(0, 4).Select(page => rendered.MediaBox(page) is var box && box.Right > box.Top).Should().Equal(false, false, true, false);
        rendered.AllLines().Should().Equal("a", "b", "c", "d");
    }

    /// <summary>The height of a page is another than that of the one before, so that the box is measured again by what it had on it.</summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("<section>", "</section>")]
    [InlineData("", "<div style='overflow: hidden; height: 130pt'></div>")]
    public async Task A_box_as_wide_as_its_text_keeps_what_it_is_measured_by(string before, string after)
    {
        var paragraphs = string.Concat(Enumerable.Range(0, 6).Select(part =>
            $"{before}{string.Concat(Enumerable.Range(6 * part, 6).Select(static number => $"<p>{number}</p>"))}{after}"));

        var rendered = await Rendered.Of($"<style>@page {{ size: 300pt 100pt; margin: 0 }} @page :left {{ size: 300pt 200pt }} html, body {{ height: 100% }}</style><div style='width: min-content; height: 50%'>{paragraphs}</div>");

        rendered.Result.PageCount.Should().BeGreaterThan(3);
        rendered.AllLines().Should().Equal(Enumerable.Range(0, 36).Select(static number => $"{number}"));
    }

    /// <summary>A space that is lost in the first lets its line end there, and says nothing of the second.</summary>
    [Fact]
    public async Task Where_the_lines_of_a_paragraph_may_end_is_not_kept_for_the_next()
    {
        var rendered = await Rendered.Of("<style>@page { size: 100pt 200pt; margin: 0 } p { width: 1px } .whole { white-space: nowrap }</style><p><span class=whole>aa </span> bb</p><p class=whole>aa bb</p>");

        rendered.Lines().Should().Equal("aa", "bb", "aa bb");
    }

    [Fact]
    public async Task Each_line_of_a_text_that_goes_on_for_pages_is_there_whatever_is_in_it()
    {
        var words = Enumerable.Range(0, 3_000).Select(static number => number % 7 == 0 ? $"<b>{number}</b>" : $"{number}").ToList();

        var rendered = await Rendered.Of($"<div style='float: left'><pre style='white-space: pre'>{string.Join('\n', words)}</pre></div><p style='clear: both'>end</p>");

        rendered.AllLines().Should().Equal([.. Enumerable.Range(0, 3_000).Select(static number => $"{number}"), "end"]);
    }
}
