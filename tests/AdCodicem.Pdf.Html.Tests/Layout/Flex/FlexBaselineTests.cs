using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.Html.Tests.Layout.Flex;

/// <summary>Where items stand on the line of others, and where flexible boxes do in a text, in Liberation Serif.</summary>
public class FlexBaselineTests
{
    /// <summary>
    /// Items stand on their first or their last line, a box with none on its bottom (CSS Flexible Box Layout 1, section 8.3); a flexible box in a line stands on the first of its items that asks
    /// for it, or on its first item (section 8.5). Each place is the one Chromium 159 has, to a pixel's half.
    /// </summary>
    [Theory]
    [InlineData("<div id=c style='display: flex; align-items: baseline; width: 300px'><div id=a style='width: 50px; padding-top: 10px'>a</div><div id=b style='width: 50px; font-size: 32px; line-height: 40px'>b</div><div id=e style='width: 50px; align-self: flex-start'>e</div></div>",
        "c 0 0 300 40, a 0 6 50 30, b 50 0 50 40, e 100 0 50 20")]
    [InlineData("<div id=c style='display: flex; align-items: baseline; width: 300px'><div id=a style='width: 50px; height: 30px; margin-bottom: 10px'></div><div id=b style='width: 50px; padding-top: 5px'>b</div></div>",
        "c 0 0 300 40, a 0 0 50 30, b 50 10 50 25")]
    [InlineData("<div id=c style='display: flex; align-items: last baseline; width: 300px'><div id=a style='width: 20px'>a<br>a</div><div id=b style='width: 20px; padding-bottom: 5px'>b</div></div>",
        "c 0 0 300 45, a 0 0 20 40, b 20 20 20 25")]
    [InlineData("<div id=c style='display: flex; align-items: last baseline; width: 300px'><div id=a style='width: 20px; height: 50px'></div><div id=b style='width: 20px; padding-bottom: 5px'>b</div></div>",
        "c 0 0 300 60, a 0 0 20 50, b 20 35 20 25")]
    [InlineData("<div id=c style='display: flex; width: 300px'><div id=a style='width: 20px; align-self: baseline; padding-top: 10px'>a</div><div id=b style='width: 20px; align-self: last baseline; padding-bottom: 30px'>b</div><div id=e style='width: 20px; align-self: last baseline'>e</div><div id=f style='width: 20px; align-self: baseline'>f</div></div>",
        "c 0 0 300 50, a 0 0 20 30, b 20 0 20 50, e 40 0 20 20, f 60 10 20 20")]
    [InlineData("<div id=c style='display: flex; flex-wrap: wrap-reverse; align-items: baseline; width: 300px; height: 100px'><div id=a style='width: 20px; padding-top: 10px'>a</div><div id=b style='width: 20px; padding-bottom: 30px'>b</div></div>",
        "c 0 0 300 100, a 0 40 20 30, b 20 50 20 50")]
    [InlineData("<div id=c style='display: flex; flex-wrap: wrap-reverse; align-items: last baseline; width: 300px; height: 100px'><div id=a style='width: 20px; padding-top: 10px'>a</div><div id=b style='width: 20px; padding-bottom: 30px'>b</div></div>",
        "c 0 0 300 100, a 0 0 20 30, b 20 10 20 50")]
    [InlineData("<div id=c style='display: flex; align-items: last baseline; width: 300px'><div id=a style='width: 20px'><div id=x style=''>a<br>a</div><div id=y style='height: 7px'></div></div><div id=b style='width: 20px; display: flex'><div id=z style=''>b</div></div></div>",
        "c 0 0 300 47, a 0 0 20 47, x 0 0 20 40, y 0 40 20 7, b 20 20 20 20, z 20 20 8 20")]
    [InlineData("<div id=c style='display: flex; align-items: baseline; width: 300px'><div id=a style='width: 20px; margin: auto 0; padding-top: 30px'>a</div><div id=b style='width: 20px'>b</div></div>",
        "c 0 0 300 50, a 0 0 20 50, b 20 0 20 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; flex-direction: column'><div id=a style='width: 20px'>a</div><div id=b style='width: 20px'>b</div></div></div>",
        "o 0 0 800 85, p 0 0 10 60, c 10 45 20 40, a 10 45 20 20, b 10 65 20 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; flex-direction: column-reverse'><div id=a style='width: 20px; padding-top: 10px'>a</div><div id=b style='width: 20px'>b</div></div></div>",
        "o 0 0 800 95, p 0 0 10 60, c 10 45 20 50, a 10 65 20 30, b 10 45 20 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; flex-direction: row-reverse; align-items: flex-start'><div id=a style='width: 40px; padding-top: 10px'>a</div><div id=b style='width: 40px'>b</div></div></div>",
        "o 0 0 800 75, p 0 0 10 60, c 10 45 80 30, a 50 45 40 30, b 10 45 40 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; '><div id=a style='width: 40px; padding-top: 10px'>a</div><div id=b style='width: 40px; align-self: baseline; padding-top: 30px'>b</div></div></div>",
        "o 0 0 800 65, p 0 0 10 60, c 10 15 80 50, a 10 15 40 50, b 50 15 40 50")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; flex-wrap: wrap-reverse; width: 50px'><div id=a style='width: 40px'>a</div><div id=b style='width: 40px'>b</div></div></div>",
        "o 0 0 800 85, p 0 0 10 60, c 10 45 50 40, a 10 65 40 20, b 10 45 40 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; overflow: hidden'><div id=a style='width: 40px'>a</div></div></div>",
        "o 0 0 800 65, p 0 0 10 60, c 10 45 40 20, a 10 45 40 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; width: 20px; height: 20px; margin-bottom: 5px'></div></div>",
        "o 0 0 800 65, p 0 0 10 60, c 10 35 20 20")]
    [InlineData("<div id=c style='display: flex; width: 200px'><div id=a style='width: 50px'><i style='position: relative; top: 50%'><b id=x style='display: inline-block; width: 10px; height: 5px'></b></i></div><div id=b style='height: 80px'></div></div>",
        "c 0 0 200 80, a 0 0 50 80, x 0 50 10 5, b 50 0 0 80")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; '><div id=a style='width: 20px; height: 20px'></div></div></div>",
        "o 0 0 800 65, p 0 0 10 60, c 10 40 20 20, a 10 40 20 20")]
    [InlineData("<div id=o style=''><b id=p style='display: inline-block; width: 10px; height: 60px'></b><div id=c style='display: inline-flex; '><div id=a style='width: 20px; height: 5px; overflow: hidden'>a</div></div></div>",
        "o 0 0 800 65, p 0 0 10 60, c 10 55 20 5, a 10 55 20 5")]
    public void Boxes_stand_on_their_lines(string body, string places)
    {
        using var lines = new LineBench();

        string.Join(", ", new LayoutBench().PlacesIn(LayoutBench.Start + body, lines.Lines)).Should().Be(places);
    }
}
