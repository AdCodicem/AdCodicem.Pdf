using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Paint;

/// <summary>Which box is drawn over which (CSS 2.2, appendix E), as Chromium has it for each of these documents.</summary>
public class PaintOrderTests
{
    private const string Over = "position: relative";
    private const string Out = "position: absolute";

    /// <summary>A page that has room for all of it.</summary>
    private static PageBench Large => new() { WidthOf = static _ => 800, HeightOf = static _ => 1000 };

    [Theory]
    [InlineData("<div id=a style='float: left'>a<p id=b></p></div><div id=c></div>", "c a b")]
    [InlineData("<div id=a><div id=b style='float: left'>b</div><div id=c><div id=d style='float: right'>d</div></div><div id=e style='float: left'>e</div></div>", "a c b d e")]
    [InlineData("<div id=a style='float: left'>a<div id=b style='float: left'>b</div><div id=c></div></div><div id=d style='float: left'>d</div>", "a c b d")]
    [InlineData("<div style='display: inline-block' id=a><div id=b style='float: left'>b</div><div id=c></div></div><div id=d></div>", "d a c b")]
    public void A_float_is_drawn_whole_over_the_blocks_and_under_the_lines(string body, string expected) => PaintOrder.Of(body, Large).Should().Be(expected);

    [Theory]
    [InlineData($"<div id=a style='{Over}'><p id=b></p></div><div id=c></div><div id=d style='float: left'>d</div>", "c d a b")]
    [InlineData($"<div id=a style='{Over}'></div><div id=b style='{Out}'></div><div id=c style='position: sticky'></div><div id=d></div>", "d a b c")]
    [InlineData($"<div id=a style='{Over}; z-index: 2'></div><div id=b style='{Over}; z-index: 1'></div><div id=c style='{Over}'></div><div id=d style='{Over}; z-index: 0'></div>", "c d b a")]
    [InlineData($"<div id=a><p id=b></p><p id=c style='{Over}; z-index: -1'></p><p id=d style='{Over}; z-index: -2'></p></div>", "d c a b")]
    [InlineData($"<div id=a style='float: left'>a<p id=b style='{Over}'></p></div><div id=c style='{Over}'></div>", "a b c")]
    [InlineData($"<div id=a style='float: left; {Over}'>a</div><div id=b style='float: left'>b</div>", "b a")]
    [InlineData($"<p id=a style='display: inline-block; {Over}'></p><div id=b></div><p id=c style='display: inline-block'></p>", "b c a")]
    public void What_is_positioned_is_over_the_rest_by_its_level_then_as_the_document_has_it(string body, string expected) => PaintOrder.Of(body, Large).Should().Be(expected);

    [Theory]
    [InlineData($"<div id=a style='{Over}; z-index: 0'><p id=b style='{Over}; z-index: 9'></p></div><div id=c style='{Over}; z-index: 1'></div>", "a b c")]
    [InlineData($"<div id=a style='{Over}'><p id=b style='{Over}; z-index: 9'></p></div><div id=c style='{Over}; z-index: 1'></div>", "a c b")]
    [InlineData($"<div id=a style='{Over}'><p id=b style='{Over}; z-index: -1'></p></div>", "b a")]
    [InlineData($"<div id=a style='{Over}; z-index: 0'><p id=b style='{Over}; z-index: -1'></p><p id=c></p><div id=d style='float: left'>d</div></div>", "a b c d")]
    [InlineData($"<div id=a style='position: sticky'><p id=b style='{Over}; z-index: 9'></p></div><div id=c style='{Over}; z-index: 1'></div>", "a b c")]
    public void A_box_with_a_level_keeps_those_of_what_is_in_it_to_itself(string body, string expected) => PaintOrder.Of(body, Large).Should().Be(expected);

    /// <summary>An item is drawn whole, as a box in a line is, in the order of the items; and has a level of its own with no need to be positioned (CSS Flexible Box Layout 1, sections 4.3 and 5.4).</summary>
    [Theory]
    [InlineData("<div style='display: flex'><div id=a>a<p id=b></p></div><div id=c></div></div>", "a b c")]
    [InlineData("<div style='display: flex'><div id=a style='order: 1'></div><div id=b></div></div>", "b a")]
    [InlineData("<div style='display: flex'><div id=a><div id=b style='float: left'>b</div><p id=c></p></div><div id=d></div></div>", "a c b d")]
    [InlineData("<div style='display: flex'><div id=a style='z-index: 1'></div><div id=b></div><div id=c style='z-index: -1'></div></div><div id=d></div>", "c d b a")]
    [InlineData($"<div style='display: flex'><div id=a style='z-index: 0'><p id=b style='{Over}; z-index: 9'></p></div><div id=c style='z-index: 1'></div></div>", "a b c")]
    [InlineData($"<div style='display: flex'><div id=a><p id=b style='{Over}; z-index: 9'></p></div><div id=c style='z-index: 1'></div></div>", "a c b")]
    public void An_item_is_drawn_whole_at_its_level(string body, string expected) => PaintOrder.Of(body, Large).Should().Be(expected);

    [Theory]
    [InlineData("<div style='overflow: hidden; height: 10px'><p id=a style='position: relative'></p></div>", "0 742.5 600 7.5 re W n")]
    [InlineData("<div style='overflow: hidden; height: 10px'><div style='overflow: hidden; height: 30px; width: 20px'><p id=a style='position: relative'></p></div></div>", "0 742.5 15 7.5 re W n")]
    [InlineData("<div style='overflow: hidden; height: 10px; position: relative; z-index: 0'><p id=a style='position: absolute'></p></div>", "0 742.5 600 7.5 re W n")]
    public void What_is_positioned_is_cut_to_the_boxes_that_hold_it(string body, string expected)
    {
        var content = PaintOrder.Draw(Large.PagesOf(body.Replace("style='position", "style='width: 40px; height: 40px; background: red; position", StringComparison.Ordinal))[0]);

        content.ReplaceLineEndings(" ").Should().Contain(expected);
    }

    [Fact]
    public void What_is_positioned_is_not_cut_to_a_box_that_does_not_contain_it() =>
        PaintOrder.Draw(Large.PagesOf("<div style='overflow: hidden; height: 10px'><p style='position: absolute; height: 40px; background: red'>a</p></div>")[0]).Should().NotContain("W").And.Contain("1 0 0 rg");

    /// <summary>The whole of what is cut is positioned once.</summary>
    [Fact]
    public void A_positioned_box_cut_between_pages_is_drawn_on_each_with_what_is_in_it() =>
        PaintOrder.Of($"<div id=a style='{Over}; overflow: hidden; height: 150px'><p id=b style='{Over}; z-index: -1; height: 120px; margin: 0'></p><p id=c style='height: 30px; margin: 0'></p></div><div id=d style='height: 10px; margin-top: -20px'></div>")
            .Should().Be("b a | b d a c");

    [Fact]
    public void Contexts_in_contexts_are_each_drawn_once_each_over_the_one_it_is_in() =>
        PaintOrder.Of(string.Concat(Enumerable.Range(0, 250).Select(static index => $"<div id=x{index} style='{Over}; z-index: {index % 3}'>"))).Split(' ')
            .Should().Equal(Enumerable.Range(0, 250).Select(static index => $"x{index}"));

    /// <summary>On pages of 100 by 100: what goes on to the next is over and under there what it is over and under here, be what it is in ended.</summary>
    [Theory]
    [InlineData("<div id=w style='position:relative;height:auto'><div id=f style='float:left;height:140px'></div><div id=n style='height:160px'></div></div>", "w n f | w n f")]
    [InlineData("<div id=w style='position:relative;z-index:-1;height:auto'><div id=f style='float:left;height:140px'></div></div><div id=n style='height:160px'></div>", "f n | f n")]
    [InlineData("<div id=w style='position:relative;z-index:1;height:auto'><div id=f style='float:left;height:140px'></div></div><div id=n style='height:160px;position:relative'></div>", "n f | n f")]
    [InlineData("<div id=w style='position:relative;z-index:1;height:160px'><div id=a style='position:absolute;top:0;height:140px'></div></div>", "w a | w a")]
    [InlineData("<div id=b style='position:absolute;z-index:1;top:0;height:160px'></div><div id=w style='position:relative;z-index:0;height:160px'><div id=a style='position:absolute;z-index:5;top:0;height:140px'></div></div>", "w a b | w a b")]
    [InlineData("<div id=w style='position:relative;z-index:0;height:20px'><div id=a style='position:absolute;z-index:5;top:0;height:140px'></div></div><div id=b style='position:absolute;z-index:1;top:0;height:160px'></div>", "w a b | a b")]
    [InlineData("<div id=w style='position:relative;z-index:0;height:160px'><div id=a style='position:absolute;z-index:-1;top:0;height:140px'></div></div>", "w a | w a")]
    [InlineData("<div style='position:relative;z-index:0'><div style='position:relative;z-index:3'><div id=a style='position:absolute;height:140px'></div><div id=b style='position:absolute;height:150px'></div></div></div><div id=c style='position:relative;z-index:1;height:160px'></div>", "a b c | a b c")]
    [InlineData("<div id=a style='position:absolute;z-index:0;height:250px'><div id=b style='position:absolute;z-index:9;height:240px'></div></div><div id=c style='position:absolute;z-index:1;height:260px'></div>", "a b c | a b c | a b c")]
    [InlineData("<ul style='margin:0'><li id=l style='height:auto'><div id=w style='position:relative;z-index:-1;height:150px'><div id=f style='float:left;height:140px'></div></div></li></ul>", "w f l | w f l")]
    public void What_goes_on_to_the_next_page_keeps_its_turn(string body, string expected) => PaintOrder.Of(body).Should().Be(expected);

    /// <summary>A box that cuts at its sides only cuts what goes on to the next page between its borders there too.</summary>
    [Fact]
    public void What_goes_on_is_cut_between_the_borders_of_what_has_ended()
    {
        const string Body = "<div style='overflow-x: clip; border: solid #ccc; border-width: 0 30px; width: 60px'><div style='float: left; width: 120px; height: 150px; background: red'></div></div><div style='height: 160px'></div>";
        var pages = new PageBench().PagesOf(Body);

        pages.Should().HaveCount(2);
        pages.Should().AllSatisfy(static page => PaintOrder.Draw(page).Should().MatchRegex(@"^q\n22\.5 \S+ 45 \S+ re\nW\nn\nq\n1 0 0 rg"));
    }
}
