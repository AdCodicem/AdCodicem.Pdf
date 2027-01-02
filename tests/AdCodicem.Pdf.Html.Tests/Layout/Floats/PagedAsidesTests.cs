using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout.Floats;

/// <summary>Where floats and positioned boxes are on pages of 100 by 100 pixels, those they start on and those after.</summary>
public class PagedAsidesTests
{
    private const string TallAndBeside = "<div style='float: left; width: 9px'><div style='height: 1000px'></div></div><div style='position: absolute; width: 9px; height: 1000px'></div>";

    [Theory]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:30px'></div><div id=n>x</div>", "p 0 80 | n 0 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:30px'>a<br>b</div><div id=n>x</div>", "p 0 80 | n 0 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:130px'></div><div id=n>x</div>", "p 0 80, n 80 20, f 80 20 | f 0 100 | f 0 10")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:130px'></div><div id=g style='float:right;width:20px;height:60px'></div><div id=n>x</div><div id=m style='clear:both'>y</div>", "p 0 80, f 80 20 | n 0 20, g 0 60, f 0 100 | m 10 20, f 0 10")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px'><p id=q style='margin:0;height:50px'></p><p id=r style='margin:0;height:50px;break-inside:avoid'>x</p></div><div id=n style='height:90px'></div><div id=m>y</div>", "p 0 80 | n 0 90, f 0 100, q 0 50, r 50 50 | m 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n>x<i id=f style='float:left;width:20px;height:30px'></i></div>", "p 0 80 | n 0 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:30px;overflow:hidden'></div><div id=g style='float:left;width:20px;height:10px'></div><div id=n>x</div>", "p 0 80 | n 0 20, f 0 30, g 0 10")]
    [InlineData("<div id=f style='float:left;width:20px;height:250px;overflow:hidden'></div><div id=n>x</div>", "n 0 20, f 0 250 | f -100 250 | f -200 250")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:60px'></div><div id=g style='float:left;width:90px;height:60px'></div>", "p 0 80 | f 0 60, g 60 40 | g 0 20")]
    [InlineData("<div id=w style='position:relative;height:30px'><div id=a style='position:absolute;top:80px;height:50px;width:9px'></div></div>", "w 0 30, a 80 20 | a 0 30")]
    [InlineData("<div id=w style='position:relative;height:30px'><div id=a style='position:absolute;top:250px;height:50px;width:9px'>a</div></div>", "w 0 30 | - | a 50 50")]
    [InlineData("<div id=w style='position:relative;height:150px'><div id=a style='position:absolute;bottom:0;height:20px;width:9px'></div><div id=b style='position:absolute;top:90px;width:9px'>a<br>b</div></div>", "w 0 100, a 80 20, b 90 10 | w 0 50, b 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w style='position:relative'><div id=a style='position:absolute;height:250px;width:9px;overflow:hidden'></div>x</div>", "p 0 80, w 80 20, a 80 250 | a -20 250 | a -120 250 | a -220 250")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w style='position:relative'><div id=a style='position:absolute;width:30px'><p id=b style='margin:0;height:70px'></p><p id=c style='margin:0;height:70px'></p></div>x</div>", "p 0 80, w 80 20, a 80 20, b 80 20 | a 0 100, b 0 50, c 50 50 | a 0 20, c 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w>x<br>y<b id=a style='position:absolute'>z</b></div>", "p 0 80, w 80 20 | w 0 20, a 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w style='break-inside:avoid;position:relative'><p id=q style='margin:0;height:40px'></p><div id=a style='position:absolute;top:0;height:10px;width:9px'></div></div>", "p 0 80 | w 0 40, q 0 40, a 0 10")]
    [InlineData("<div id=f style='float:left;width:20px;height:120px'><div id=g style='float:left;width:9px;height:110px'></div><div id=a style='position:absolute;top:105px;height:9px;width:9px'></div></div>x", "f 0 100, g 0 100 | f 0 20, g 0 10, a 5 9")]
    public void What_has_no_room_goes_on_or_over_to_the_next_page(string body, string expected) => PageBench.Say(body).Should().Be(expected);

    /// <summary>They start on the first page, and go on over nine, three to lay out again on each.</summary>
    [Theory]
    [InlineData(27, 10, false)]
    [InlineData(26, 10, true)]
    [InlineData(5, 4, true)]
    public void What_goes_on_from_page_to_page_is_left_out_past_the_limit_which_is_reported_once(int limit, int pages, bool isReported)
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapNodes(limit)).Build());

        bench.PagesOf(TallAndBeside).Count.Should().Be(pages);

        if (isReported)
        {
            var finding = bench.Findings.Should().ContainSingle().Subject;
            finding.Code.Should().Be(PdfDiagnosticCode.LimitNodes);
            finding.Message.Should().Contain($"more than {limit} elements").And.EndWith("PdfRenderLimits.MaxNodes sets the limit.");
        }
        else
        {
            bench.Findings.Should().BeEmpty();
        }
    }
}
