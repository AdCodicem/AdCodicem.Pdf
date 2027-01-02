using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Paint;

namespace AdCodicem.Pdf.Html.Tests.Layout.Floats;

/// <summary>Documents that ask for more of what is out of the flow than a page shows: each is laid out in a time that its length bounds.</summary>
public class HostileFloatTests
{
    private const int Many = 100_000;

    [Theory]
    [InlineData("", "<i style='float: left; width: 1px; height: 1px'></i>", "x")]
    [InlineData("<p>x</p>", "<div style='float: left; width: 1px; height: 1px'></div>", "")]
    [InlineData("", "<div style='float: left; width: 30px; height: 1px'></div>", "")]
    [InlineData("<p>x</p>", "<div style='float: left; width: 200%; height: 1px'></div>", "x")]
    [InlineData("<p>x</p>", "<div style='float: left; width: 1px; height: 1px'></div><div style='clear: both'></div>", "")]
    [InlineData("", "<div style='position: absolute'></div>", "")]
    [InlineData("", "<div style='position: relative'><div style='position: absolute'></div></div>", "")]
    [InlineData("x", "<i style='position: absolute'></i>", "")]
    [InlineData("", "<div style='position: relative'><div style='float: left'></div></div>", "")]
    [InlineData("", "<div style='position: relative; z-index: 1; margin-bottom: -1px; height: 1px'></div>", "")]
    public void Many_side_by_side_are_each_laid_out_a_few_times(string before, string one, string after)
    {
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);
        var root = new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + before + string.Concat(Enumerable.Repeat(one, Many)) + after))!;

        blocks.LayOut(root, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().BeInRange(Many, (long)Many * 5);
    }

    /// <summary>Each level would double the cost, were what is in it laid out to know how high it is and then again.</summary>
    [Theory]
    [InlineData("<div style='float: left'><p>x</p>", "</div>")]
    [InlineData("<div style='position: absolute'>", "</div>")]
    [InlineData("<div style='float: left; width: 1px; height: 9px'></div><div style='display: flow-root'>", "</div>")]
    [InlineData("<div style='float: left; width: 1px; height: 9px'></div><div style='float: right; clear: left; width: 1px; height: 9px'></div><div style='display: flow-root'>", "</div>")]
    [InlineData("<div style='float: left; width: 1px; height: 9px'></div><i style='display: inline-block'>", "</i>")]
    [InlineData("<div style='position: relative'><div style='float: left'><div style='position: absolute'></div></div>", "</div>")]
    public void Those_one_in_the_other_do_not_double(string open, string close)
    {
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);
        const int Deep = 200;
        var root = new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + string.Concat(Enumerable.Repeat(open, Deep)) + "x" + string.Concat(Enumerable.Repeat(close, Deep))))!;

        blocks.LayOut(root, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().BeLessThan(Deep * Deep * 10);
    }

    /// <summary>A stair of floats, each lower than the one before, and blocks that go back to its top: each would go through all of it.</summary>
    [Theory]
    [InlineData("-1px")]
    [InlineData("-20001px")]
    public void A_stair_of_floats_is_not_gone_through_for_each_block(string margin)
    {
        var stair = string.Concat(Enumerable.Range(0, 20_000).Select(static index => $"<div style='float: left; width: .01px; height: {20_000 - index}px'></div>"));
        var roots = string.Concat(Enumerable.Repeat($"<div style='display: flow-root; height: 1px; margin-bottom: {margin}; width: 100%'></div>", 20_000));
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);

        blocks.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + "<p>x</p>" + stair + roots))!, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().BeLessThan(20_000 * 10);
    }

    [Fact]
    public void What_is_thousands_of_pages_down_is_on_its_page_alone()
    {
        var pages = new PageBench().PagesOf(string.Concat(Enumerable.Range(0, 2000).Select(static index => $"<div style='position: absolute; top: {index * 200}px'>x</div>")));

        pages.Should().HaveCountGreaterThan(3998);
        pages.Select(static page => page.Root?.Fragment is BoxFragment { Asides: var asides } ? asides.Count(static aside => aside.Placed is not null) : 0).Max().Should().BeLessThanOrEqualTo(1);
    }

    [Fact]
    public void Levels_on_every_element_are_drawn_once_each()
    {
        var body = string.Concat(Enumerable.Range(0, 20_000).Select(static index => $"<div style='position: relative; z-index: {index * 7919 % 20_000}; height: 1px; margin-bottom: -1px; background: red'></div>"));
        var page = new PageBench().PagesOf(body).Should().ContainSingle().Subject;

        PaintOrder.Draw(page).Split(" re").Should().HaveCount(20_001);
    }
}
