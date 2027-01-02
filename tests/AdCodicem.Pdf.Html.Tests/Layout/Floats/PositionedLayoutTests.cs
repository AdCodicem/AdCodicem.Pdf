using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout.Floats;

/// <summary>Where positioned boxes go. Each place is where Chromium has it, which <c>ChromiumLayoutRefereeTests</c> holds with more.</summary>
public class PositionedLayoutTests
{
    [Theory]
    // Relative.
    [InlineData("<div id=a style='position: relative; top: 5px; left: 10px; height: 20px'></div><div id=b style='height: 10px'></div>", "a 10 5 800 20, b 0 20 800 10")]
    // Relative by the other sides.
    [InlineData("<div id=a style='position: relative; bottom: 5px; right: 10px; height: 20px'></div>", "a -10 -5 800 20")]
    // Relative by both, where the start wins.
    [InlineData("<div id=a style='position: relative; top: 5px; bottom: 9px; left: 10px; right: 3px; height: 20px'></div><div id=w style='direction: rtl'><div id=b style='position: relative; left: 10px; right: 3px; height: 20px'></div></div>", "a 10 5 800 20, w 0 20 800 20, b -3 20 800 20")]
    // Relative by shares.
    [InlineData("<div id=w style='width: 400px; height: 200px'><div id=a style='position: relative; top: 10%; left: 25%; height: 20px'></div></div><div id=v style='width: 400px'><div id=b style='position: relative; top: 10%; left: 25%; height: 20px'></div></div>", "w 0 0 400 200, a 100 20 400 20, v 0 200 400 20, b 100 200 400 20")]
    // Relative moves what is in it, and no one else.
    [InlineData("<div id=a style='position: relative; top: 30px'><div id=b style='height: 10px'></div><div id=f style='float: left; width: 50px; height: 20px'></div></div><div id=c style='display: flow-root; height: 10px'></div>", "a 0 30 800 10, b 0 30 800 10, f 0 40 50 20, c 50 10 750 10")]
    // A relative float.
    [InlineData("<div id=a style='float: left; position: relative; top: 7px; left: 9px; width: 50px; height: 20px'></div><div id=b style='float: left; width: 50px; height: 20px'></div>", "a 9 7 50 20, b 50 0 50 20")]
    // Absolute where it would have been.
    [InlineData("<div id=a style='height: 10px'></div><div id=b style='position: absolute; width: 50px; height: 20px'></div><div id=c style='height: 10px'></div>", "a 0 0 800 10, b 0 10 50 20, c 0 10 800 10")]
    // Under margins.
    [InlineData("<div id=a style='height: 10px; margin-bottom: 15px'></div><div id=b style='position: absolute; width: 50px; height: 20px; margin-top: 3px'></div><div id=c style='height: 10px; margin-top: 25px'></div>", "a 0 0 800 10, b 0 28 50 20, c 0 35 800 10")]
    // In the page.
    [InlineData("<div id=w style='margin: 30px'><div id=b style='position: absolute; top: 10px; left: 20px; width: 50px; height: 20px'></div></div>", "w 30 30 740 0, b 20 10 50 20")]
    // In the one that contains it, its padding box.
    [InlineData("<div id=w style='position: relative; margin: 30px; border: 3px solid; padding: 7px; height: 100px'><div id=a style='margin: 10px; height: 50px'><div id=b style='position: absolute; top: 10px; left: 20px; width: 50px; height: 20px'></div><div id=c style='position: absolute; bottom: 10px; right: 20px; width: 50px; height: 20px'></div></div></div>", "w 30 30 740 120, a 50 50 700 50, b 53 43 50 20, c 697 117 50 20")]
    // From both sides.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; top: 10px; bottom: 15px; left: 20px; right: 25px'></div></div>", "w 0 0 300 100, b 20 10 255 75")]
    // From both sides and a size: margins that take the rest.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; top: 0; bottom: 0; left: 0; right: 0; width: 100px; height: 40px; margin: auto'></div></div>", "w 0 0 300 100, b 100 30 100 40")]
    // One margin that takes the rest.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; top: 0; bottom: 0; left: 0; right: 10px; width: 100px; height: 40px; margin: auto 0 5px auto'></div></div>", "w 0 0 300 100, b 190 55 100 40")]
    // Too much: the end gives way.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; top: 10px; bottom: 10px; left: 20px; right: 20px; width: 400px; height: 200px'></div></div><div id=v style='position: relative; direction: rtl; width: 300px; height: 100px'><div id=c style='position: absolute; left: 20px; right: 20px; width: 100px; height: 20px'></div></div>", "w 0 0 300 100, b 20 10 400 200, v 0 100 300 100, c 180 100 100 20")]
    // Too wide for margins that take the rest.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; left: 0; right: 0; width: 400px; height: 20px; margin: 0 auto'></div></div>", "w 0 0 300 100, b 0 0 400 20")]
    // As wide as its content, and no wider than there is.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; left: 50px'><div id=c style='width: 80px; height: 10px'></div></div><div id=d style='position: absolute; right: 50px; top: 20px'><div id=e style='width: 80px; height: 10px'></div></div></div>", "w 0 0 300 100, b 50 0 80 10, c 50 0 80 10, d 170 20 80 10, e 170 20 80 10")]
    // Its least and most sizes.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px'><div id=b style='position: absolute; left: 0; right: 0; top: 0; bottom: 0; max-width: 100px; min-height: 120px'></div></div>", "w 0 0 300 100, b 0 0 100 120")]
    // Shares of the padding box.
    [InlineData("<div id=w style='position: relative; width: 300px; height: 100px; padding: 50px'><div id=b style='position: absolute; top: 25%; left: 25%; width: 50%; height: 50%'></div></div>", "w 0 0 400 200, b 100 50 200 100")]
    // In one whose height comes of its content.
    [InlineData("<div id=w style='position: relative'><div id=b style='position: absolute; bottom: 0; right: 0; width: 20px; height: 20px'></div><div id=c style='height: 70px'></div></div>", "w 0 0 800 70, b 780 50 20 20, c 0 0 800 70")]
    // One in another.
    [InlineData("<div id=w style='position: absolute; top: 20px; left: 20px; width: 200px; height: 100px'><div id=b style='position: absolute; bottom: 5px; right: 5px; width: 100px; height: 50px'><div id=c style='position: absolute; top: 5px; left: 5px; width: 10px; height: 10px'></div></div></div>", "w 20 20 200 100, b 115 65 100 50, c 120 70 10 10")]
    // After a float.
    [InlineData("<div id=f style='float: left; width: 50px; height: 20px'></div><div id=b style='position: absolute; width: 50px; height: 20px'></div>", "f 0 0 50 20, b 0 0 50 20")]
    // A float is none when absolute.
    [InlineData("<div id=b style='position: absolute; float: right; width: 50px; height: 20px'></div>", "b 0 0 50 20")]
    // In a float, and contained by it.
    [InlineData("<div id=f style='float: right; position: relative; width: 50px; height: 20px'><div id=b style='position: absolute; top: 5px; left: 5px; width: 10px; height: 10px'></div></div>", "f 750 0 50 20, b 755 5 10 10")]
    // Its content has floats of its own.
    [InlineData("<div id=f style='float: left; width: 50px; height: 60px'></div><div id=b style='position: absolute; left: 20px; width: 100px'><div id=c style='float: left; width: 30px; height: 20px'></div><div id=d style='clear: left; height: 5px'></div></div>", "f 0 0 50 60, b 20 0 100 25, c 20 0 30 20, d 20 20 100 5")]
    // Right to left where it would have been.
    [InlineData("<div id=w style='direction: rtl; width: 300px'><div id=b style='position: absolute; width: 50px; height: 20px'></div></div>", "w 0 0 300 0, b 250 0 50 20")]
    // In a line.
    [InlineData("<div id=w><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><span id=b style='position: absolute; width: 50px; height: 20px'></span><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "w 0 0 800 20, i 0 0 60 20, b 60 0 50 20, j 60 0 60 20")]
    // A block in a line, under it.
    [InlineData("<div id=w><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><div id=b style='position: absolute; width: 50px; height: 20px'></div><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "w 0 0 800 20, i 0 0 60 20, b 0 20 50 20, j 60 0 60 20")]
    // Sides that cross.
    [InlineData("<div id=w style='position: relative; width: 100px; height: 50px'><div id=b style='position: absolute; top: 40px; bottom: 40px; left: 80px; right: 80px'></div></div>", "w 0 0 100 50, b 80 40 0 0")]
    // Fixed, in the page.
    [InlineData("<div id=w style='position: relative; margin: 30px; height: 50px'><div id=b style='position: fixed; top: 10px; right: 20px; width: 50px; height: 20px'></div></div>", "w 30 30 740 50, b 730 10 50 20")]
    // Static ignores the sides.
    [InlineData("<div id=a style='position: static; top: 50px; left: 50px; height: 20px'></div>", "a 0 0 800 20")]
    public void Positioned_boxes_go_where_their_sides_say(string body, string expected) => LayoutBench.Say(body).Should().Be(expected);

    /// <summary>Nothing scrolls a page, whatever the side asks. Chromium moves the second down, as at the top of a window that has not scrolled yet, and has the first here too.</summary>
    [Theory]
    [InlineData("top: 0")]
    [InlineData("top: 20px")]
    public void A_sticky_box_is_at_its_place_in_the_flow_and_contains_what_is_absolute(string side) =>
        LayoutBench.Say($"<div id=h style='position: sticky; {side}; height: 20px'><div id=a style='position: absolute; bottom: 0; right: 0; width: 9px; height: 5px'></div></div><div id=b style='height: 10px'></div>")
            .Should().Be("h 0 0 800 20, a 791 15 9 5, b 0 20 800 10");

    /// <summary>A box in a line, which no block has the place of, asks for it by its style alone.</summary>
    [Fact]
    public void A_relative_box_is_moved_by_shares_of_what_it_is_in()
    {
        var box = new LayoutBench().BodyOf("<div style='position: relative; left: 10%; bottom: 25%'>x</div>").Content.Value.Should().BeOfType<BlockChildren>().Subject.First();

        BoxSizing.ShiftOf(box.Style, new ContainingBlock(LayoutUnit.Of(200), LayoutUnit.Of(40))).Should().Be((LayoutUnit.Of(20), LayoutUnit.Of(-10)));
    }
}
