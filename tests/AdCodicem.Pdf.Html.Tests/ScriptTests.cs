using System.Text;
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
    [InlineData("<map><area href='javascript:print()'></map>")]
    [InlineData("<iframe src='javascript:print()'></iframe>")]
    [InlineData("<embed src='javascript:print()'>")]
    [InlineData("<object data='javascript:print()'></object>")]
    [InlineData("<button formaction='javascript:print()'></button>")]
    [InlineData("<svg><a href='javascript:print()'></a></svg>")]
    [InlineData("<svg><a xlink:href='javascript:print()'></a></svg>")]
    [InlineData("<svg><animate onbegin='print()'/></svg>")]
    [InlineData("<svg><animate onend='print()'/></svg>")]
    [InlineData("<svg><animate onrepeat='print()'/></svg>")]
    [InlineData("<p ONCLICK='print()'></p>")]
    [InlineData("<p onabort='print()'></p>")]
    [InlineData("<p onpointerdown='print()'></p>")]
    [InlineData("<p onselectstart='return false'></p>")]
    public async Task A_script_is_reported_where_it_is(string html)
    {
        var rendered = await Rendered.Of($"<p>a</p>\n{html}");

        rendered.Lines().Should().Equal("a");
        rendered.Result.Report.Findings.Should().ContainSingle().Which.Should().Match<PdfRenderFinding>(finding =>
            finding.Code == PdfDiagnosticCode.HtmlScriptIgnored && finding.Severity == PdfDiagnosticSeverity.Information && finding.Location!.Line == 2);
    }

    [Theory]
    [InlineData("a\nb\n<p onclick=a>", 3, 1)]
    [InlineData("a\r\nb\r\n  <p onclick=a>", 3, 3)]
    [InlineData("a\rb\n\r<p onclick=a>", 4, 1)]
    [InlineData("a\r<p onclick=a>\r", 2, 1)]
    [InlineData("a\fb<p onclick=a>", 1, 4)]
    [InlineData("<!-- a\n b --> <p title='\n' onclick=a>", 2, 8)]
    [InlineData("<p onclick=a>", 1, 1)]
    public async Task A_place_is_a_line_and_a_column_whatever_ends_the_lines(string html, int line, int column)
    {
        foreach (var (part, source) in Parts(html))
        {
            (await Rendered.Of(source)).Result.Report.Findings.Should().ContainSingle().Which.Location.Should().Be(new HtmlLocation(part, line, column));
        }
    }

    [Theory]
    [InlineData(65_534)]
    [InlineData(65_535)]
    [InlineData(65_536)]
    [InlineData(70_000)]
    public async Task A_place_is_right_however_long_the_line_and_however_many_there_are(int before)
    {
        foreach (var (part, source) in Parts(new string(' ', before) + "<p onclick=a>" + new string('\n', before) + "<p onclick=b>"))
        {
            (await Rendered.Of(source)).Result.Report.Findings.Select(finding => finding.Location)
                .Should().Equal(new HtmlLocation(part, 1, before + 1), new HtmlLocation(part, before + 1, 1));
        }
    }

    /// <summary>A document as a text, as a stream with a byte order mark, and as a section, with what each is called.</summary>
    private static (string Part, HtmlSource Source)[] Parts(string html) =>
    [
        ("document", HtmlSource.FromText(html)),
        ("document", HtmlSource.FromStream(() => new MemoryStream([.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(html)]))),
        ("section 1", HtmlSource.FromSections("<!DOCTYPE html>", [html])),
    ];

    [Theory]
    [InlineData("<script type='application/ld+json'>{}</script>")]
    [InlineData("<p on='a'></p>")]
    [InlineData("<p one='a'></p>")]
    [InlineData("<p only></p>")]
    [InlineData("<p onstorage='print()'></p>")]
    [InlineData("<a xlink:href='javascript:print()'></a>")]
    [InlineData("<p onbegin='print()' onend='print()' onrepeat='print()'></p>")]
    [InlineData("<p data='javascript:print()' href='javascript:print()' src='javascript:print()' action='javascript:print()'></p>")]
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
    public async Task An_event_of_the_window_is_one_of_the_body() =>
        (await Rendered.Of("<!DOCTYPE html><body onafterprint='print()'><p>a")).Result.Report.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.HtmlScriptIgnored);

    [Fact]
    public async Task Findings_past_the_most_kept_are_counted()
    {
        var rendered = await Rendered.Of("<script>1</script>\n<script>2</script>\n<script>3</script>", options => options.KeepFindings(1));

        rendered.Result.Report.Findings.Should().ContainSingle();
        rendered.Result.Report.SuppressedCount.Should().Be(2);
    }
}
