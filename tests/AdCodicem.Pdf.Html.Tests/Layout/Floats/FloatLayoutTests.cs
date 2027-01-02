namespace AdCodicem.Pdf.Html.Tests.Layout.Floats;

/// <summary>Where floats go, and what is beside them. Each place is where Chromium has it, which <c>ChromiumLayoutRefereeTests</c> holds with more.</summary>
public class FloatLayoutTests
{
    [Theory]
    // Left and right, side by side.
    [InlineData("<div id=a style='float: left; width: 100px; height: 20px'></div><div id=b style='float: left; width: 50px; height: 30px'></div><div id=c style='float: right; width: 60px; height: 10px'></div><div id=d style='height: 10px'></div>", "a 0 0 100 20, b 100 0 50 30, c 740 0 60 10, d 0 0 800 10")]
    // One that has no room beside goes under, never above an earlier one.
    [InlineData("<div id=a style='float: left; width: 500px; height: 20px'></div><div id=b style='float: left; width: 400px; height: 30px'></div><div id=c style='float: left; width: 100px; height: 10px'></div>", "a 0 0 500 20, b 0 20 400 30, c 400 20 100 10")]
    // One on the other side goes under too.
    [InlineData("<div id=a style='float: left; width: 500px; height: 20px'></div><div id=b style='float: right; width: 400px; height: 30px'></div><div id=c style='float: left; width: 100px; height: 10px'></div>", "a 0 0 500 20, b 400 20 400 30, c 0 20 100 10")]
    // One wider than the block.
    [InlineData("<div id=w style='width: 200px'><div id=a style='float: left; width: 300px; height: 20px'></div><div id=b style='float: right; width: 300px; height: 20px'></div><div id=c style='float: left; width: 50px; height: 20px'></div></div>", "w 0 0 200 0, a 0 0 300 20, b -100 20 300 20, c 0 40 50 20")]
    // Margins, which touch no other.
    [InlineData("<div id=p style='margin-bottom: 20px; height: 10px'></div><div id=a style='float: left; width: 100px; height: 20px; margin: 10px 5px'></div><div id=b style='float: left; width: 50px; height: 20px; margin: 3px'></div><div id=c style='margin-top: 15px; height: 5px'></div>", "p 0 0 800 10, a 5 40 100 20, b 113 33 50 20, c 0 30 800 5")]
    // Its content has a flow of its own.
    [InlineData("<div id=a style='float: left; width: 100px'><p id=b style='margin: 10px 0; height: 20px'></p></div><p id=c style='margin: 0; height: 5px'></p>", "a 0 0 100 40, b 0 10 100 20, c 0 0 800 5")]
    // As wide as its content.
    [InlineData("<div id=a style='float: left'><div id=b style='width: 120px; height: 10px'></div></div><div id=c style='float: left'><i id=i style='display: inline-block; vertical-align: top; width: 30px; height: 20px'></i><i id=j style='display: inline-block; vertical-align: top; width: 30px; height: 20px'></i></div>", "a 0 0 120 10, b 0 0 120 10, c 120 0 60 20, i 120 0 30 20, j 150 0 30 20")]
    // Lines beside it, then under it.
    [InlineData("<div id=a style='float: left; width: 700px; height: 30px'></div><div id=b><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><br><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><br><i id=k style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "a 0 0 700 30, b 0 0 800 60, i 700 0 60 20, j 700 20 60 20, k 0 40 60 20")]
    // A line with no room beside it goes under.
    [InlineData("<div id=a style='float: left; width: 700px; height: 30px'></div><div id=b><i id=i style='display: inline-block; vertical-align: top; width: 160px; height: 20px'></i></div>", "a 0 0 700 30, b 0 0 800 50, i 0 30 160 20")]
    // Met within a line, beside that line.
    [InlineData("<div id=b><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><span id=a style='float: left; width: 100px; height: 30px'></span><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "b 0 0 800 20, i 100 0 60 20, a 0 0 100 30, j 160 0 60 20")]
    // Met within a line with no room for it, under that line.
    [InlineData("<div id=b><i id=i style='display: inline-block; vertical-align: top; width: 760px; height: 20px'></i><span id=a style='float: left; width: 100px; height: 30px'></span><br><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "b 0 0 800 40, i 0 0 760 20, a 0 20 100 30, j 100 20 60 20")]
    // A right one met within a line.
    [InlineData("<div id=b><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><span id=a style='float: right; width: 100px; height: 30px'></span></div><div id=c style='display: flow-root; height: 10px'></div>", "b 0 0 800 20, i 0 0 60 20, a 700 0 100 30, c 0 20 700 10")]
    // The margins of blocks that touch decide where it is.
    [InlineData("<div id=a style='margin-bottom: 30px; height: 10px'></div><div id=b><div id=f style='float: left; width: 50px; height: 20px'></div><div id=c style='margin-top: 50px; height: 10px'></div></div>", "a 0 0 800 10, b 0 60 800 10, f 0 60 50 20, c 0 60 800 10")]
    // One in an empty block.
    [InlineData("<div id=a style='margin: 20px 0'><div id=f style='float: left; width: 50px; height: 20px'></div></div><div id=b style='margin-top: 40px; height: 10px'></div>", "a 0 40 800 0, f 0 40 50 20, b 0 40 800 10")]
    // A block that holds nothing else is not as high.
    [InlineData("<div id=a style='border: 1px solid'><div id=f style='float: left; width: 50px; height: 20px'></div></div><div id=b style='height: 5px'></div>", "a 0 0 800 2, f 1 1 50 20, b 0 2 800 5")]
    // One with a flow of its own is.
    [InlineData("<div id=a style='display: flow-root; border: 1px solid'><div id=f style='float: left; width: 50px; height: 20px; margin-bottom: 7px'></div></div><div id=b style='height: 5px'></div>", "a 0 0 800 29, f 1 1 50 20, b 0 29 800 5")]
    // Clear, each side.
    [InlineData("<div id=a style='float: left; width: 50px; height: 20px'></div><div id=b style='float: right; width: 50px; height: 40px'></div><div id=c style='clear: left; height: 5px'></div><div id=d style='clear: both; height: 5px'></div>", "a 0 0 50 20, b 750 0 50 40, c 0 20 800 5, d 0 40 800 5")]
    // Clear and the margin, which is not added.
    [InlineData("<div id=a style='float: left; width: 50px; height: 40px'></div><div id=c style='clear: left; margin-top: 15px; height: 5px'></div>", "a 0 0 50 40, c 0 40 800 5")]
    // Clear with a margin that is enough.
    [InlineData("<div id=a style='float: left; width: 50px; height: 40px'></div><div id=b style='height: 5px'></div><div id=c style='clear: left; margin-top: 65px; height: 5px'></div>", "a 0 0 50 40, b 0 0 800 5, c 0 70 800 5")]
    // Clear cuts the margins that touch.
    [InlineData("<div id=a style='float: left; width: 50px; height: 40px'></div><div id=b style='margin-bottom: 20px; height: 10px'></div><div id=c style='clear: both; margin-top: 10px'><div id=d style='margin-top: 25px; height: 5px'></div></div>", "a 0 0 50 40, b 0 0 800 10, c 0 40 800 5, d 0 40 800 5")]
    // The first child clears, and its parent's margin with it.
    [InlineData("<div id=a style='float: left; width: 50px; height: 40px'></div><div id=b style='margin-top: 5px'><div id=c style='clear: both; height: 5px'></div></div>", "a 0 5 50 40, b 0 5 800 45, c 0 45 800 5")]
    // Clear on an empty block.
    [InlineData("<div id=a style='float: left; width: 50px; height: 40px'></div><div id=b style='border: 1px solid'><div id=c style='clear: both'></div></div><div id=d style='height: 5px'></div>", "a 0 0 50 40, b 0 0 800 41, c 1 40 798 0, d 0 41 800 5")]
    // Clear with a negative margin above.
    [InlineData("<div id=a style='height: 30px'></div><div id=f style='float: left; width: 50px; height: 20px'></div><div id=b style='clear: both; margin-top: -40px; height: 5px'></div>", "a 0 0 800 30, f 0 30 50 20, b 0 50 800 5")]
    // A float that clears.
    [InlineData("<div id=a style='float: left; width: 50px; height: 20px'></div><div id=b style='float: left; clear: left; width: 50px; height: 20px'></div><div id=c style='float: right; clear: left; width: 50px; height: 20px'></div>", "a 0 0 50 20, b 0 20 50 20, c 750 40 50 20")]
    // Br that clears.
    [InlineData("<div id=b><span id=a style='float: left; width: 100px; height: 50px'></span><i id=i style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i><br style='clear: both'><i id=j style='display: inline-block; vertical-align: top; width: 60px; height: 20px'></i></div>", "b 0 0 800 70, a 0 0 100 50, i 100 0 60 20, j 0 50 60 20")]
    // A flow of its own beside.
    [InlineData("<div id=a style='float: left; width: 100px; height: 20px'></div><div id=b style='display: flow-root; height: 40px'></div>", "a 0 0 100 20, b 100 0 700 40")]
    // Between two.
    [InlineData("<div id=a style='float: left; width: 100px; height: 20px'></div><div id=c style='float: right; width: 150px; height: 20px'></div><div id=b style='overflow: hidden; height: 40px'></div>", "a 0 0 100 20, c 650 0 150 20, b 100 0 550 40")]
    // A flow of its own with no room, under.
    [InlineData("<div id=a style='float: left; width: 500px; height: 20px'></div><div id=b style='display: flow-root; width: 400px; height: 40px'></div>", "a 0 0 500 20, b 0 20 400 40")]
    // Beside the second step of a stair.
    [InlineData("<div id=a style='float: left; width: 500px; height: 20px'></div><div id=c style='float: left; clear: left; width: 300px; height: 20px'></div><div id=b style='display: flow-root; width: 400px; height: 40px'></div>", "a 0 0 500 20, c 0 20 300 20, b 300 20 400 40")]
    // With margins beside.
    [InlineData("<div id=a style='float: left; width: 100px; height: 20px'></div><div id=b style='display: flow-root; margin-left: 40px; height: 20px'></div><div id=c style='float: left; width: 30px; height: 20px'></div><div id=d style='display: flow-root; margin-left: 40px; height: 20px'></div>", "a 0 0 100 20, b 100 0 700 20, c 0 20 30 20, d 40 20 760 20")]
    // A flow of its own that fits its content.
    [InlineData("<div id=a style='float: left; width: 500px; height: 20px'></div><div id=b style='display: flow-root; width: fit-content'><div id=c style='width: 350px; height: 10px'></div></div>", "a 0 0 500 20, b 0 20 350 10, c 0 20 350 10")]
    // The one that goes under has no more margin above.
    [InlineData("<div id=a style='float: left; width: 500px; height: 30px'></div><div id=b style='display: flow-root; margin-top: 10px; width: 400px; height: 10px'></div>", "a 0 0 500 30, b 0 30 400 10")]
    // One out of the block that has it.
    [InlineData("<div id=w style='height: 10px'><div id=a style='float: left; width: 100px; height: 50px'></div></div><div id=b style='height: 10px'><div id=c style='float: left; width: 20px; height: 20px'></div></div>", "w 0 0 800 10, a 0 0 100 50, b 0 10 800 10, c 100 10 20 20")]
    // Through a margin and a padding.
    [InlineData("<div id=w style='padding: 10px 20px'><div id=a style='float: left; width: 100px; height: 50px'></div><div id=b style='margin: 0 30px'><div id=c style='float: left; width: 20px; height: 20px'></div><div id=d style='float: right; width: 20px; height: 20px'></div></div></div>", "w 0 0 800 20, a 20 10 100 50, b 50 10 700 0, c 120 10 20 20, d 730 10 20 20")]
    // Of no height.
    [InlineData("<div id=a style='float: left; width: 100px; height: 0'></div><div id=b style='float: left; width: 50px; height: 20px'></div><div id=c style='display: flow-root; height: 10px'></div>", "a 0 0 100 0, b 0 0 50 20, c 50 0 750 10")]
    // With a negative margin, over the one before.
    [InlineData("<div id=a style='float: left; width: 100px; height: 20px'></div><div id=b style='float: left; margin-left: -60px; width: 50px; height: 20px'></div><div id=c style='float: left; width: 10px; height: 20px'></div>", "a 0 0 100 20, b 40 0 50 20, c 100 0 10 20")]
    // With a negative margin above.
    [InlineData("<div id=p style='height: 30px'></div><div id=a style='float: left; margin-top: -20px; width: 100px; height: 40px'></div><div id=b style='float: left; width: 50px; height: 20px'></div>", "p 0 0 800 30, a 0 10 100 40, b 100 30 50 20")]
    // Right to left.
    [InlineData("<div id=w style='direction: rtl; width: 300px'><div id=a style='float: inline-start; width: 100px; height: 20px'></div><div id=b style='float: inline-end; width: 50px; height: 20px'></div><div id=c style='display: flow-root; height: 10px'></div></div>", "w 0 0 300 10, a 200 0 100 20, b 0 0 50 20, c 50 0 150 10")]
    // A float in a float.
    [InlineData("<div id=a style='float: left; width: 100px'><div id=b style='float: right; width: 30px; height: 20px'></div><div id=c style='height: 5px'></div></div><div id=d style='float: left; width: 20px; height: 20px'></div>", "a 0 0 100 20, b 70 0 30 20, c 0 0 100 5, d 100 0 20 20")]
    // A height by share.
    [InlineData("<div id=w style='height: 200px'><div id=a style='float: left; width: 50%; height: 25%'></div><div id=b style='float: left; width: 25%; height: 10%'></div></div>", "w 0 0 800 200, a 0 0 400 50, b 400 0 200 20")]
    public void Floats_go_to_their_side_and_what_follows_goes_beside(string body, string expected) => LayoutBench.Say(body).Should().Be(expected);
}
