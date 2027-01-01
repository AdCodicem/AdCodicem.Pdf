using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>The scripts of a document, which nothing runs: each is reported, and what only looks like one is not.</summary>
public class ScriptTests
{
    [Theory]
    [InlineData("<script>document.write('b')</script>")]
    [InlineData("<script src='a.js'></script>")]
    [InlineData("<script type=''>1</script>")]
    [InlineData("<script type=' Text/JavaScript '>1</script>")]
    [InlineData("<script type=module>1</script>")]
    [InlineData("<p onclick='print()'></p>")]
    [InlineData("<div hidden><p onclick='print()'></p></div>")]
    [InlineData("<a href='javascript:print()'></a>")]
    [InlineData("<a href='&#1; java\nscr&#9;ipt:print()'></a>")]
    [InlineData("<form action='JavaScript:print()'></form>")]
    public async Task A_script_is_reported_where_it_is(string html)
    {
        var rendered = await Rendered.Of($"<p>a</p>\n{html}");

        rendered.Lines().Should().Equal("a");
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(finding =>
            finding.Code == PdfDiagnosticCode.HtmlScriptIgnored && finding.Severity == PdfDiagnosticSeverity.Information && finding.Location!.Line == 2);
    }

    [Theory]
    [InlineData("<script type='application/ld+json'>{}</script>")]
    [InlineData("<p on='a'></p>")]
    [InlineData("<a href='java'></a>")]
    [InlineData("<a href=''></a>")]
    [InlineData("<a href='https://example.com/?javascript:'></a>")]
    [InlineData("<a title='javascript:print()'></a>")]
    public async Task What_runs_nothing_is_not_reported(string html)
    {
        var rendered = await Rendered.Of(html);

        rendered.Result.Report.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task Findings_past_the_most_kept_are_counted()
    {
        var rendered = await Rendered.Of("<script>1</script>\n<script>2</script>\n<script>3</script>", options => options.KeepFindings(1));

        rendered.Result.Report.Findings.Should().ContainSingle();
        rendered.Result.Report.SuppressedCount.Should().Be(2);
    }
}
