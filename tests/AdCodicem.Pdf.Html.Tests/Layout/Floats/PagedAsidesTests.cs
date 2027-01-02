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
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:130px'></div><div id=g style='float:right;width:20px;height:60px'></div><div id=n>x</div><div id=m style='clear:both'>y</div>", "p 0 80 | n 0 20, f 0 100, g 0 60 | m 30 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px'><p id=q style='margin:0;height:50px'></p><p id=r style='margin:0;height:50px;break-inside:avoid'>x</p></div><div id=n style='height:90px'></div><div id=m>y</div>", "p 0 80 | n 0 90, f 0 100, q 0 50, r 50 50 | m 0 20")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n>x<i id=f style='float:left;width:20px;height:30px'></i></div>", "p 0 80 | n 0 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:30px;overflow:hidden'></div><div id=g style='float:left;width:20px;height:10px'></div><div id=n>x</div>", "p 0 80 | n 0 20, f 0 30, g 0 10")]
    [InlineData("<div id=f style='float:left;width:20px;height:250px;overflow:hidden'></div><div id=n>x</div>", "n 0 20, f 0 250 | f -100 250 | f -200 250")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=f style='float:left;width:20px;height:60px'></div><div id=g style='float:left;width:90px;height:60px'></div>", "p 0 80 | f 0 60 | g 0 60")]
    [InlineData("<div id=w style='position:relative;height:30px'><div id=a style='position:absolute;top:80px;height:50px;width:9px'></div></div>", "w 0 30, a 80 20 | a 0 30")]
    [InlineData("<div id=w style='position:relative;height:30px'><div id=a style='position:absolute;top:250px;height:50px;width:9px'>a</div></div>", "w 0 30 | - | a 50 50")]
    [InlineData("<div id=w style='position:relative;height:150px'><div id=a style='position:absolute;bottom:0;height:20px;width:9px'></div><div id=b style='position:absolute;top:90px;width:9px'>a<br>b</div></div>", "w 0 100 | w 0 50, a 30 20, b 0 40")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=w style='position:relative'><div id=a style='position:absolute;height:250px;width:9px;overflow:hidden'></div>x</div>", "p 0 80, w 80 20 | a 0 250 | a -100 250 | a -200 250")]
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
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n><i id=f style='float:left;width:9px;height:9px'></i><i id=g style='float:left;width:95px;height:15px'></i>xxxxxx</div>", "p 0 80, n 80 20, f 80 9 | g 0 15")]
    [InlineData("<div id=n><i id=g style='float:left;width:95px;height:150px'></i>xxxxxx<i id=h style='float:left;width:9px;height:9px'></i></div>", "n 0 100, g 0 100 | n 0 70, g 0 50, h 50 9")]
    [InlineData("<div id=n>x<i id=g style='float:left;width:95px;height:95px'></i><i id=h style='float:left;width:9px;height:9px'></i></div>", "n 0 20, g 20 80 | g 0 15, h 15 9")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div id=n>x<i id=g style='float:left;width:95px;height:95px'></i></div>", "p 0 80 | n 0 20, g 20 80 | g 0 15")]
    [InlineData("<div id=n style='overflow:hidden;height:150px;position:relative'><div id=a style='position:absolute;top:120px;height:90px;width:9px'></div></div>", "n 0 150, a 120 90 | n -100 150, a 20 90")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=g style='float:left;clear:left;width:30px;height:60px'></div><div id=r style='display:flow-root;height:130px'></div>", "r 0 100, f 0 100 | r 0 30, f 0 50 | g 0 60")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='clear:left;height:130px'></div>", "f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w><div id=c style='clear:left;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w style='border-top:1px solid'><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=w style='border-top:1px solid'><div id=c style='clear:left;height:130px'></div></div>", "w 0 100, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=c style='clear:left;height:130px'></div>", "p 0 10, f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=c style='display:flow-root;width:90px;height:130px'></div>", "p 0 10, f 0 100 | c 50 50, f 0 50 | c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=w><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "p 0 10, w 10 90, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><p id=p style='margin:0;height:10px'></p><div id=w style='border-top:1px solid'><div id=c style='display:flow-root;width:90px;height:130px'></div></div>", "p 0 10, w 10 90, f 0 100 | w 0 100, c 50 50, f 0 50 | w 0 80, c 0 80")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='display:flow-root;width:90px;height:30px'></div>", "f 0 100 | c 50 30, f 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:150px'></div><div id=c style='display:flow-root;width:90px;height:30px;overflow:hidden'></div>", "f 0 100 | c 50 30, f 0 50")]
    [InlineData("<div id=f style='float:left;width:30px;height:250px'></div><div id=g style='float:right;clear:left;width:30px;height:60px'></div><div id=c style='clear:both'>x</div>", "f 0 100 | f 0 100 | f 0 50 | c 60 20, g 0 60")]
    [InlineData("<div id=f style='float:left;width:60px;height:110px'></div><div id=g style='float:left;clear:both;width:80px;height:20px'></div><div id=r style='display:flow-root;height:180px'></div>", "r 0 100, f 0 100 | r 0 80, f 0 10, g 10 20")]
    public void What_has_no_room_goes_on_or_over_to_the_next_page(string body, string expected) => PageBench.Say(body).Should().Be(expected);

    /// <summary>It is drawn in a part of what it is in, which its style moves, be it one of no height where that has ended.</summary>
    [Theory]
    [InlineData("<div id=w style='position:relative;left:7px;top:3px'><div id=f style='float:left;width:20px;height:140px'></div><div style='height:150px'></div></div>", "w 3 100, f 3 100 | w 3 50, f 3 40")]
    [InlineData("<div id=w style='position:relative;top:3px'><div id=v style='position:relative;top:4px'><div id=f style='float:left;width:20px;height:140px'></div></div></div>", "w 3 0, v 7 0, f 7 100 | f 7 40")]
    [InlineData("<div id=w style='position:relative;overflow:hidden'><div id=a style='position:absolute;top:80px;width:20px;height:90px'></div><p style='margin:0;height:70px'></p><p style='margin:0;height:70px'></p></div>", "w 0 100, a 80 20 | w 0 40, a 0 70")]
    [InlineData("<div style='overflow:clip;height:20px'><div id=f style='float:left;width:20px;height:140px'></div></div><p id=p style='margin:0;height:130px'></p>", "f 0 140, p 20 80 | p 0 50")]
    [InlineData("<div id=w style='position:relative;height:20px'><div id=f style='float:left;width:50px'><p style='margin:0;height:90px'></p><p id=q style='margin:0'>x<b id=a style='position:absolute;left:5px;top:7px;width:9px;height:9px'></b></p></div></div><p id=n style='margin:0;height:80px'></p>", "w 0 20, f 0 100, n 20 80 | f 0 20, q 0 20, a 0 9")]
    [InlineData("<div id=w style='position:relative;height:20px'><div id=f style='float:left;width:50px'><p style='margin:0;height:90px'></p><p id=q style='margin:0'>x<b id=a style='position:absolute;top:30px;width:9px;height:150px'></b></p></div></div><p id=n style='margin:0;height:80px'></p>", "w 0 20, f 0 100, n 20 80 | f 0 20, q 0 20, a 0 100 | a 0 50")]
    public void What_goes_on_is_in_what_it_is_in(string body, string expected) => PageBench.Say(body).Should().Be(expected);

    /// <summary>As Chromium has them in columns of that size, but for what goes to the next page with what it is beside.</summary>
    [Theory]
    [InlineData("<div style='margin:8px'><div id=c1 style='float:left;width:42px;height:30px'>x</div><div id=c2 style='float:left;width:42px;height:30px'>x</div><div id=c3 style='float:left;width:42px;height:30px'>x</div><div id=c4 style='float:left;width:42px;height:30px'>x</div><div id=c5 style='float:left;width:42px;height:30px'>x</div><div id=c6 style='float:left;width:42px;height:30px'>x</div><div id=c7 style='float:left;width:42px;height:30px'>x</div><div id=c8 style='float:left;width:42px;height:30px'>x</div><div id=k style='clear:both'></div></div>", "c1 8 30, c2 8 30, c3 38 30, c4 38 30, c5 68 30, c6 68 30 | k 30 0, c7 0 30, c8 0 30")]
    [InlineData("<div id=h style='height:10px'></div><div id=w><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d</div><div id=r style='float:right;width:40px'>a<br>b<br>c<br>d<br>e</div><div id=k style='clear:both'></div></div>", "h 0 10 | w 0 100, k 100 0, l 0 80, r 0 100")]
    [InlineData("<div id=h style='height:10px'></div><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d</div><div id=r style='float:right;width:40px'>a<br>b<br>c<br>d<br>e</div><div id=k style='clear:both'></div>", "h 0 10 | k 100 0, l 0 80, r 0 100")]
    [InlineData("<div style='margin-top:30px'><div id=l style='float:left;width:40px;height:30px'></div><div id=r style='float:right;width:40px;height:80px'></div></div>", "l 30 30, r 30 70 | r 0 10")]
    [InlineData("<div style='margin-top:8px'><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d</div><div id=r style='float:right;width:40px'>a<br>b<br>c<br>d<br>e</div><div id=k style='clear:both'></div></div>", "l 8 80, r 8 92 | k 20 0, r 0 20")]
    [InlineData("<div id=h style='height:20px;margin-bottom:10px'></div><div id=w><div id=c1 style='float:left;width:42px;height:30px'>x</div><div id=c2 style='float:left;width:42px;height:30px'>x</div><div id=c3 style='float:left;width:42px;height:30px'>x</div><div id=c4 style='float:left;width:42px;height:30px'>x</div><div id=c5 style='float:left;width:42px;height:30px'>x</div><div id=c6 style='float:left;width:42px;height:30px'>x</div><div id=c7 style='float:left;width:42px;height:30px'>x</div><div id=c8 style='float:left;width:42px;height:30px'>x</div><div id=k style='clear:both'></div></div>", "h 0 20, w 30 70, c1 30 30, c2 30 30, c3 60 30, c4 60 30 | w 0 60, k 60 0, c5 0 30, c6 0 30, c7 30 30, c8 30 30")]
    [InlineData("<div id=h style='height:20px;margin-bottom:10px'></div><div id=w style='break-inside:avoid'><div id=c1 style='float:left;width:42px;height:30px'>x</div><div id=c2 style='float:left;width:42px;height:30px'>x</div><div id=c3 style='float:left;width:42px;height:30px'>x</div><div id=c4 style='float:left;width:42px;height:30px'>x</div><div id=c5 style='float:left;width:42px;height:30px'>x</div><div id=k style='clear:both'></div></div>", "h 0 20 | w 0 90, k 90 0, c1 0 30, c2 0 30, c3 30 30, c4 30 30, c5 60 30")]
    [InlineData("<div id=h style='height:20px'></div><div id=w><div id=c1 style='float:left;width:42px;height:30px'>x</div><div id=c2 style='float:left;width:42px;height:30px'>x</div><div id=c3 style='float:left;width:42px;height:30px'>x</div><div id=c4 style='float:left;width:42px;height:30px'>x</div><div id=c5 style='float:left;width:42px;height:30px'>x</div><div id=c6 style='float:left;width:42px;height:30px'>x</div><div id=c7 style='float:left;width:42px;height:30px'>x</div><div id=c8 style='float:left;width:42px;height:30px'>x</div></div><p id=n style='margin:0'>x</p>", "h 0 20, w 20 0, c1 20 30, c2 20 30, c3 50 30, c4 50 30, n 20 20 | c5 0 30, c6 0 30, c7 30 30, c8 30 30")]
    [InlineData("<div id=c1 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c2 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c3 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c4 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c5 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c6 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c7 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c8 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div>", "c1 0 30, c2 0 30, c3 30 30, c4 30 30, c5 60 30, c6 60 30 | c7 0 30, c8 0 30")]
    [InlineData("<div id=c1 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c2 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c3 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c4 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c5 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c6 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c7 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c8 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c9 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c10 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c11 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c12 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c13 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c14 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c15 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div><div id=c16 style='float:left;width:50px;padding:5px 0;break-inside:avoid'>x</div>", "c1 0 30, c2 0 30, c3 30 30, c4 30 30, c5 60 30, c6 60 30 | c7 0 30, c8 0 30, c9 30 30, c10 30 30, c11 60 30, c12 60 30 | c13 0 30, c14 0 30, c15 30 30, c16 30 30")]
    [InlineData("<div id=p style='height:90px'></div><div id=f style='float:left;width:20px'>x<br>x<br>x<br>x<br>x<br>x</div>", "p 0 90 | f 0 100 | f 0 20")]
    [InlineData("<div id=p style='height:60px'></div><div id=w style='position:relative;height:60px'><div id=a style='position:absolute;top:35px;width:20px'>x</div></div>", "p 0 60, w 60 40 | w 0 20, a 0 20")]
    [InlineData("<div id=f style='float:left;position:relative;left:10px;top:5px;width:50px;height:150px'></div>", "f 5 100 | f 5 50")]
    [InlineData("<div id=w style='position:relative'><div id=a style='position:absolute;bottom:0;right:5px;width:20px;height:10px'></div><div id=p style='height:80px'></div><div id=q style='height:80px'></div></div>", "w 0 100, p 0 80, q 80 20 | w 0 60, q 0 60, a 50 10")]
    [InlineData("<div id=w style='position:relative'><div id=p style='height:80px'></div><div id=a style='position:absolute;bottom:0;width:20px;height:10px'></div><div id=q style='height:80px'></div><div id=b style='position:absolute;bottom:5px;width:20px;height:90px'></div><div id=r style='height:80px'></div></div>", "w 0 100, p 0 80, q 80 20 | w 0 100, q 0 60, r 60 40 | w 0 40, r 0 40, a 30 10, b 0 90")]
    [InlineData("<div id=w style='position:relative;height:150px'><div id=a style='position:absolute;top:50%;width:20px;height:10px'></div><div id=b style='position:absolute;bottom:60px;width:20px;height:10px'></div><div id=c style='position:absolute;bottom:10px;width:20px;height:10px'></div><div id=d style='position:absolute;top:0;bottom:0;width:20px'></div></div>", "w 0 100, a 75 10, b 80 10, d 0 100 | w 0 50, c 30 10, d 0 50")]
    [InlineData("<p id=t style='margin:0'>x</p><div id=c1 style='float:left;width:50px;height:30px'></div><div id=c2 style='float:left;width:50px;height:30px'></div><div id=c3 style='float:left;width:50px;height:30px'></div><div id=c4 style='float:left;width:50px;height:30px'></div><div id=c5 style='float:left;width:50px;height:30px'></div><div id=c6 style='float:left;width:50px;height:30px'></div><div id=c7 style='float:left;width:50px;height:30px'></div>", "t 0 20, c1 20 30, c2 20 30, c3 50 30, c4 50 30 | c5 0 30, c6 0 30, c7 30 30")]
    [InlineData("<p id=t style='margin:0;break-after:avoid'>x</p><div id=l style='float:left;width:40px'>a<br>b<br>c</div><div id=r style='float:right;width:40px'>a<br>b<br>c<br>d<br>e</div>", "t 0 20, l 20 60, r 20 80 | r 0 20")]
    [InlineData("<div id=w style='margin:8px'><div id=f style='float:left;width:30px;height:95px'></div><p id=p>x</p></div>", "w 10 20, p 10 20, f 10 90 | f 0 5")]
    [InlineData("<div id=w style='margin:8px'><div id=f style='float:left;width:30px;height:95px;overflow:hidden'></div><p id=p>x</p></div>", "w 10 20, p 10 20, f 10 95 | f -90 95")]
    [InlineData("<p id=t>x</p><div id=w style='break-before:page;margin-top:10px'><div id=f style='float:left;width:30px;height:95px'></div></div>", "t 10 20 | w 10 0, f 10 90 | f 0 5")]
    [InlineData("<div id=h style='height:90px'></div><div id=f style='float:left;width:80px'><div id=g style='float:left;width:40px'>x<br>x</div><div id=j style='float:left;width:40px'>x<br>x</div><p id=p style='clear:both;margin:0'>a<br>b<br>c<br>d<br>e<br>f</p></div>", "h 0 90 | f 0 100, p 40 60, g 0 40, j 0 40 | f 0 60, p 0 60")]
    [InlineData("<div id=h style='height:50px'></div><div id=w style='position:relative;height:50px'><div id=a style='position:absolute;top:45px;width:40px'><div id=g style='float:left;width:40px'>x<br>x</div></div></div>", "h 0 50, w 50 50 | a 0 40, g 0 40")]
    [InlineData("<div id=f style='float:left;width:30px;height:90px;margin:10px;overflow:hidden'></div>", "f 10 90")]
    [InlineData("<div id=f style='float:left;width:30px;height:190px;margin:10px;overflow:hidden'></div>", "f 10 190 | f -90 190")]
    [InlineData("<div id=f style='float:left;width:30px;height:120px;margin-bottom:-60px;overflow:hidden'></div><div id=k style='clear:both;height:10px'></div>", "k 60 10, f 0 120")]
    [InlineData("<div id=p style='height:60px'></div><div id=f style='float:left;width:30px;height:130px;overflow:hidden'></div>", "p 0 60 | f 0 130 | f -100 130")]
    [InlineData("<div id=f style='float:left;width:30px;height:100px'></div><div id=k style='clear:both;height:10px'></div>", "f 0 100 | k 0 10")]
    [InlineData("<div id=w style='position:relative;overflow-x:clip;width:60px;height:30px'><div id=a style='position:absolute;width:60px;height:150px'></div></div><div id=n style='height:160px'></div>", "w 0 30, a 0 100, n 30 70 | n 0 90, a 0 50")]
    [InlineData("<div id=t style='break-after:avoid'>x</div><div id=f style='float:left;width:50px'><div id=i style='overflow:hidden;height:90px'></div></div><div id=p>a<br>b<br>c</div>", "t 0 20 | p 0 60, f 0 90, i 0 90")]
    [InlineData("<div id=w style='break-inside:avoid'><div id=p>a<br>b<br>c<br>d</div><div id=h style='height:10px'></div><div id=f style='float:left;width:90px'>a<br>b</div></div>", "w 0 100, p 0 80, h 80 10 | w 0 0, f 0 40")]
    [InlineData("<div id=t style='break-after:avoid'>x</div><div id=r><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d<br>e<br>f<br>g</div><div id=k style='clear:both'></div></div>", "t 0 20, r 20 80, l 20 80 | r 0 60, k 60 0, l 0 60")]
    [InlineData("<div id=t style='break-after:avoid'>x</div><div id=r><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d<br>e<br>f<br>g</div><div id=m style='float:right;width:40px'>a<br>b<br>c</div><div id=k style='clear:both'></div></div>", "t 0 20, r 20 80, l 20 80, m 20 60 | r 0 60, k 60 0, l 0 60")]
    [InlineData("<div id=p>a<br>b</div><div id=r><div id=l style='float:left;width:40px'>a<br>b<br>c<br>d<br>e<br>f</div><div id=k style='clear:both'></div></div>", "p 0 40, r 40 60, l 40 60 | r 0 60, k 60 0, l 0 60")]
    [InlineData("<div id=p>x</div><div id=t style='orphans:2;widows:2;break-after:avoid'>a<br>b</div><div id=f style='float:left;width:40px'>a<br>b<br>c<br>d</div>", "p 0 20 | t 0 40, f 40 60 | f 0 20")]
    [InlineData("<div id=p>a<br>b<br>c</div><div id=r><div id=l style='float:left;width:40px'><div style='break-after:avoid'>t</div><p style='margin:0;orphans:2;widows:2'>a<br>b<br>c<br>d<br>e<br>f<br>g</p></div><div id=m style='float:right;width:40px'><div style='break-after:avoid'>t</div><p style='margin:0;orphans:2;widows:2'>a<br>b<br>c<br>d<br>e<br>f</p></div><div id=k style='clear:both'></div></div>", "p 0 60 | r 0 100, l 0 100, m 0 100 | r 0 60, k 60 0, l 0 60, m 0 40")]
    [InlineData("<div id=p>a<br>b<br>c<br>d</div><div id=l style='float:left;width:40px'><div style='break-after:avoid'>t</div><p style='margin:0;orphans:2;widows:2'>a<br>b<br>c<br>d<br>e<br>f<br>g</p></div><div id=m style='float:right;width:40px'><div style='break-after:avoid'>t</div><p style='margin:0;orphans:2;widows:2'>a<br>b<br>c<br>d<br>e<br>f</p></div>", "p 0 80 | l 0 100, m 0 100 | l 0 60, m 0 40")]
    [InlineData("<div id=p>a<br>b<br>c<br>d</div><div id=l style='float:left;width:40px;orphans:2;widows:2'>a<br>b<br>c<br>d<br>e<br>f<br>g</div>", "p 0 80 | l 0 100 | l 0 40")]
    [InlineData("<div id=p>a</div><div id=l style='float:left;width:40px;height:95px;margin:0 0 10px;break-inside:avoid'></div>", "p 0 20 | l 0 95")]
    [InlineData("<div id=w style='position:relative;height:100px'><p id=p style='margin:0'>a<br>b</p><div id=a style='position:absolute;top:60px;width:40px;orphans:2;widows:2'><div style='break-after:avoid'>t</div><p style='margin:0'>a<br>b<br>c</p></div></div>", "w 0 100, p 0 40, a 60 40 | a 0 40")]
    [InlineData("<div id=w style='position:relative'><p id=p style='margin:0'>a<br>b</p><div id=a style='position:absolute;top:40px;width:40px;break-inside:avoid'><p style='margin:0'>a<br>b<br>c<br>d</p></div></div><p id=q style='margin:0'>a<br>b<br>c<br>d</p>", "w 0 40, p 0 40, a 40 60, q 40 60 | q 0 20, a 0 20")]
    [InlineData("<div style='float:left;width:60px;height:0'><div id=c style='overflow:clip;height:0'><div style='margin-top:140px'><div id=f style='float:left;width:20px;height:90px'></div></div></div></div>", " | c 0 0, f 0 90")]
    [InlineData("<div style='float:left;width:60px;height:0'><div id=g style='float:left;width:20px;height:30px'></div><div id=c style='overflow:clip;height:0'><div style='margin-top:140px'><div id=f style='float:left;width:20px;height:90px'></div></div></div></div>", "g 0 30 | c 0 0, f 0 90")]
    [InlineData("<div id=g style='float:left;width:20px;height:30px'></div><div id=c style='overflow:clip;height:0'><div style='margin-top:140px'><div id=f style='float:left;width:20px;height:90px'></div></div></div>", " | c 0 0, f 0 90, g 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div style='margin-top:5px'><div id=f style='float:right;width:20px;height:30px'></div><div id=c style='overflow:clip;height:60px'><div style='height:20px'></div></div></div>", "p 0 80 | c 0 60, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div style='margin-top:5px'><div id=f style='float:right;width:20px;height:30px'></div><div id=c style='overflow:clip;height:60px'><div id=i style='overflow:clip;height:20px'><div style='height:10px'></div></div></div></div>", "p 0 80 | c 0 60, i 0 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:80px'></p><div style='margin-top:5px'><div id=f style='float:right;width:20px;height:30px'></div><div id=c style='overflow:clip;height:60px'><div id=i style='padding-top:1px'>a<br>b</div></div></div>", "p 0 80 | c 0 60, i 0 41, f 0 30")]
    [InlineData("<div id=f style='float:left;width:5px;height:20px'></div><div id=l data-marker='line-height: 260px' style='display:list-item;list-style-type:decimal;line-height:3px'><div id=c style='overflow:clip;height:20px'>x</div></div>", "l 0 0, c 0 20, f 0 20 | l 0 0, c -1 20 | l 0 0, c -2 20 | l 0 0, c -3 20 | l 0 100, c 128.5 20 | l 0 15, c -5 20")]
    [InlineData("<p id=p style='margin:0;height:65px'></p><div id=f data-marker='line-height: 30px' style='display:list-item;list-style-type:decimal;float:right;width:60px'><div id=g style='height:110px;float:left;width:5px'></div>x</div>", "p 0 65, f 65 35, g 70 16.63 | f 0 93.38, g 0 93.38")]
    [InlineData("<p id=p style='margin:0;height:50px'></p><div id=x style='overflow:clip;height:0;break-after:avoid'><div id=f style='float:left;width:9px;height:200px'></div></div><div id=b><div id=c style='clear:left;overflow:clip;height:0'><div id=g style='float:left;width:9px;height:5px'></div></div></div><div id=n>x</div>", "p 0 50 | x 0 0, f 0 200 | b 0 0, c 0 0, g 0 5, n 0 20")]
    [InlineData("<p id=p style='margin:0;height:50px'>t</p><ul style='margin:0'><li id=l style='line-height:130px;height:10px'><div id=f style='float:left;line-height:20px'>f</div></li></ul>", "p 0 50, l 50 10, f 50 20")]
    [InlineData("<div id=a style='float:left;width:5px;height:20px'></div><div id=c style='overflow:clip;height:50px'><div style='position:relative'><div style='float:left;width:5px'><i style='position:absolute'>b</i></div></div><p style='margin-top:3000px'>t</p></div>", "a 0 20 | c 0 50")]
    [InlineData("<div id=w style='width:20px'><div id=f style='float:right;width:90px;height:150px'></div><div id=k style='overflow:hidden'><div id=q style='height:150px'></div></div></div>", "w 0 100, k 0 100, q 0 100, f 0 100 | w 0 50, k 0 50, q 0 50, f 0 50")]
    [InlineData("<div id=w style='width:60px'><div id=f style='float:left;width:60px;height:230px'></div><div id=b><div id=g style='float:right;width:20px;height:80px'></div><div id=c style='clear:left'></div></div></div>", "w 0 100, b 0 100, f 0 100 | w 0 100, b 0 100, f 0 100 | w 0 100, b 0 100, f 0 30 | w 0 0, b 0 0, c 0 0, g 0 80")]
    [InlineData("<div id=w style='width:30px'><div id=f style='float:right;width:20px;height:5px'></div><div id=b><div id=g style='float:left;width:30px;height:80px'></div><div id=k style='overflow:hidden;height:10px'></div></div></div>", "w 0 15, b 0 15, k 5 10, g 5 80, f 0 5")]
    [InlineData("<div id=f style='float:right;width:10px;height:130px'></div><div id=k style='overflow:hidden;margin-left:95px;height:20px'></div>", "f 0 100 | k 30 20, f 0 30")]
    [InlineData("<p id=p style='margin:0;height:50px'></p><div id=w style='position:absolute;width:20px'><div id=f style='float:right;width:20px;height:130px'></div><div id=a style='position:absolute;width:5px;height:5px'></div><div id=g style='float:left;width:50px;height:30px'></div></div>", "p 0 50, w 50 50, f 50 50, a 50 5 | w 0 100, f 0 80, g 80 20 | w 0 10, g 0 10")]
    public void A_page_has_all_it_has_room_for_and_cuts_no_line(string body, string expected) => PageBench.Say(body).Should().Be(expected);

    /// <summary>The top of what contains a box may be on a page before. One whose place is there is where this page starts.</summary>
    [Theory]
    [InlineData("top:130px", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40, a 30 9")]
    [InlineData("top:250px", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40 | a 50 9")]
    [InlineData("top:10px", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40, a 0 9")]
    [InlineData("top:-10px", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40, a -10 9")]
    [InlineData("top:50%", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40, a 0 9")]
    [InlineData("bottom:0", "w 0 100, p 0 70, q 70 30 | w 0 40, q 0 40, a 31 9")]
    public void A_box_written_at_the_end_of_what_contains_it_is_placed_from_the_top_of_that(string place, string expected) =>
        PageBench.Say($"<div id=w style='position:relative'><p id=p style='margin:0;height:70px'></p><p id=q style='margin:0;height:70px;break-inside:auto'></p><div id=a style='position:absolute;width:9px;height:9px;{place}'></div></div>").Should().Be(expected);

    /// <summary>Two images that no page has room for, side by side: neither waits for the other to end.</summary>
    [Fact]
    public void Columns_that_no_page_has_room_for_go_down_together() =>
        PageBench.Say("<div id=f style='float:left;width:40px'><div style='overflow:hidden;height:150px'></div></div><div id=g style='float:right;width:40px'><div style='overflow:hidden;height:150px'></div></div>").Should().Be("f 0 100, g 0 100 | f 0 50, g 0 50");

    /// <summary>What goes on is in blocks that ended above, each made again on every page for it to be in.</summary>
    [Theory]
    [InlineData("float: left")]
    [InlineData("position: absolute")]
    public void The_blocks_made_again_around_what_goes_on_count(string style)
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(static limits => limits.CapNodes(100)).Build());

        bench.PagesOf($"{string.Concat(Enumerable.Repeat("<div style='position: relative; height: 0'>", 20))}<div style='{style}; width: 9px; height: 1000px'>").Count.Should().BeLessThan(10);

        bench.Findings.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitNodes);
    }

    /// <summary>A break, or the name of a page, is asked for by the first block in the flow, which takes the floats above it along, and by no float: as in Chromium.</summary>
    [Theory]
    [InlineData("<p id=a style='margin:0'>a</p><div id=w><div id=f style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;break-before:page'>t</div></div>", "a 0 20 | w 0 20, t 0 20, f 0 9")]
    [InlineData("<div><p id=a style='margin:0'>a</p></div><div id=w><div id=f style='float:right;width:9px;height:9px'></div><div id=g style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;break-before:page'>t</div></div>", "a 0 20 | w 0 20, t 0 20, f 0 9, g 0 9")]
    [InlineData("<p id=a style='margin:0'>a</p><div id=f style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;break-before:page'>t</div>", "a 0 20, f 20 9 | t 0 20")]
    [InlineData("<div id=w><div id=f style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;break-before:page'>t</div></div>", "w 0 20, t 0 20, f 0 9")]
    [InlineData("<p id=a style='margin:0'>a</p><div id=f style='float:right;width:9px;height:9px;break-before:page'></div><div id=t style='margin:0;'>t</div>", "a 0 20, t 20 20, f 20 9")]
    [InlineData("<p id=a style='margin:0'>a</p><div id=f style='float:right;width:9px;height:9px;break-after:page'></div><div id=t style='margin:0;'>t</div>", "a 0 20, t 20 20, f 20 9")]
    [InlineData("<div><p id=a style='margin:0;break-after:page'>a</p><div id=f style='float:right;width:9px;height:9px'></div></div><div id=t style='margin:0;'>t</div>", "a 0 20 | f 0 9, t 0 20")]
    [InlineData("<p id=a style='margin:0'>a</p><div id=w><div id=f style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;page:b'>t</div></div>", "a 0 20 | w 0 20, t 0 20, f 0 9")]
    [InlineData("<p id=a style='margin:0'>a</p><div id=f style='float:right;width:9px;height:9px;page:b'></div><div id=t style='margin:0;'>t</div>", "a 0 20, t 20 20, f 20 9")]
    [InlineData("<p id=a style='margin:0'>a</p><div style='float:right;width:9px;height:9px'><div id=t style='margin:0;break-before:page;font-size:1px;line-height:1px'>t</div></div>x", "a 0 20, t 20 1")]
    [InlineData("<p id=z style='margin:0;height:0;break-after:page'></p><div id=f style='float:right;width:9px;height:9px'></div><div id=t style='margin:0;'>t</div>", "z 0 0 | t 0 20, f 0 9")]
    public void A_break_is_asked_for_by_what_is_in_the_flow(string body, string expected) => PageBench.Say(body).Should().Be(expected);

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
            finding.Count.Should().Be(1);
            finding.Message.Should().Contain($"more than {limit} elements").And.EndWith("PdfRenderLimits.MaxNodes sets the limit.");
        }
        else
        {
            bench.Findings.Should().BeEmpty();
        }
    }
}
