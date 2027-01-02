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
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=r style='display:flow-root;height:130px'></div>", "r 0 100, f 0 100 | r 0 30, f 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=r style='display:flow-root;height:250px'></div>", "r 0 100, f 0 100 | r 0 100, f 0 50 | r 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=r style='display:flow-root;width:90px;height:130px'></div>", "f 0 100 | r 50 50, f 0 50 | r 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=r style='display:flow-root'><p id=p style='margin:0;height:90px'></p><p id=q style='margin:0;height:90px'></p></div>", "r 0 100, p 0 90, q 90 10, f 0 100 | r 0 80, q 0 80, f 0 50")]
    [InlineData("<p id=p style='margin:0;height:90px'></p><div id=f style='float:left;width:80px;height:30px'></div><div id=n>xxxxxxx</div>", "p 0 90 | n 0 50, f 0 30")]
    [InlineData("<div id=f style='float:left;width:95px;height:90px'></div><div id=n>xxxxxxxxx</div>", "f 0 90 | n 0 20")]
    [InlineData("<div id=f style='float:left;width:95px;height:190px'></div><div id=n>xxxxxxxxx</div>", "f 0 100 | f 0 90 | n 0 20")]
    [InlineData("<div style='height:1px'></div><div id=f style='float:left;width:95px;height:190px'></div><div id=n>xxxxxxxxx</div>", "f 1 99 | f 0 91 | n 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w style='padding-top:5px'><div id=f style='float:left;width:9px;height:30px'></div><div id=c style='clear:left;height:5px'></div></div>", "p 0 80 | w 0 40, c 35 5, f 5 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w><div id=f style='float:left;width:9px;height:30px'></div><div id=e></div><div id=c style='clear:left;margin-top:9px;height:5px'></div></div>", "p 0 80 | w 0 35, e 0 0, c 30 5, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w><div id=f style='float:left;width:9px;height:30px'></div><div id=e></div><div id=r style='display:flow-root;height:5px'></div></div>", "p 0 80 | w 0 5, e 0 0, r 0 5, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w><div id=f style='float:left;width:9px;height:30px'></div><div id=b style='padding-top:3px'>x</div></div>", "p 0 80 | w 0 23, b 0 23, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w><div id=f style='float:left;width:9px;height:30px'></div><div id=e></div><div id=b style='break-before:page'>x</div></div>", "p 0 80 | w 0 100, e 0 0, f 0 30 | w 0 20, b 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n>x<i id=f style='float:left;width:9px;height:9px'></i><i id=g style='float:left;width:9px;height:30px'></i><br>y</div>", "p 0 80 | n 0 40, f 0 9, g 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n><i id=f style='float:left;width:9px;height:9px'></i><i id=g style='float:left;width:95px;height:15px'></i>xxxxxx</div>", "p 0 80 | n 0 20, f 0 9, g 20 15")]
    [InlineData("<div id=n><i id=g style='float:left;width:95px;height:150px'></i>xxxxxx<i id=h style='float:left;width:9px;height:9px'></i></div>", "n 0 100, g 0 100 | n 0 70, g 0 50, h 50 9")]
    [InlineData("<div id=n>x<i id=g style='float:left;width:95px;height:95px'></i><i id=h style='float:left;width:9px;height:9px'></i></div>", "n 0 20, g 20 80 | g 0 15, h 15 9")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n>x<i id=g style='float:left;width:95px;height:95px'></i></div>", "p 0 80 | n 0 20, g 20 80 | g 0 15")]
    [InlineData("<div id=n style='overflow:hidden;height:150px;position:relative'><div id=a style='position:absolute;top:120px;height:90px;width:9px'></div></div>", "n 0 150, a 120 90 | n -100 150, a 20 90")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=g style='float:left;clear:left;width:30px;height:60px'></div><div id=r style='display:flow-root;height:130px'></div>", "r 0 100, f 0 100 | r 0 30, f 0 50, g 50 50 | g 0 10")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='clear:left;height:130px'></div>", "f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w><div id=c style='clear:left;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w style='border-top:1px solid'><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w style='border-top:1px solid'><div id=c style='clear:left;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=c style='clear:left;height:130px'></div>", "p 0 10, f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=c style='display:flow-root;width:90px;height:130px'></div>", "p 0 10, f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=w><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "p 0 10, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=w style='border-top:1px solid'><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "p 0 10, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='display:flow-root;width:90px;height:30px'></div>", "f 0 100 | c 50 30, f 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='display:flow-root;width:90px;height:30px;overflow:hidden'></div>", "f 0 100 | c 50 30, f 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:250px'></div><div id=g style='float:right;clear:left;width:30px;height:60px'></div><div id=c style='clear:both'>x</div>", "f 0 100 | f 0 100 | f 0 50, g 50 50 | c 10 20, g 0 10")]
    [InlineData("<div id=f style='float:left;width:60px;height:110px'></div><div id=g style='float:left;clear:both;width:80px;height:20px'></div><div id=r style='display:flow-root;height:180px'></div>", "r 0 100, f 0 100 | r 0 80, f 0 10, g 10 20")]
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
