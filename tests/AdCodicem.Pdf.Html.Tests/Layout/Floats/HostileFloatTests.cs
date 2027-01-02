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

    /// <summary>Three deep they are laid out to know how high they are, and then again: each would otherwise be twice as often as the one it is in.</summary>
    [Fact]
    public void Few_one_in_the_other_are_laid_out_no_more_than_three_deep_to_know_their_height()
    {
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);
        var body = string.Concat(Enumerable.Repeat("<div style='float: left; width: 1px; height: 9px'></div><div style='float: right; clear: left; width: 1px; height: 9px'></div><div style='display: flow-root'>", 6)) + "x";

        blocks.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().BeLessThan(2_000);
    }

    /// <summary>At the last box that may be laid out to know how high it is, that is done: with one less, it would not be.</summary>
    [Fact]
    public void As_many_as_may_be_are_laid_out_to_know_their_height()
    {
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);
        var body = string.Concat(Enumerable.Repeat("<div style='float: left; width: 1px; height: 9px'></div><div style='float: right; clear: left; width: 1px; height: 9px'></div><div style='display: flow-root'>", 4)) + string.Concat(Enumerable.Repeat("<p></p>", 152));

        blocks.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().Be(4_840);
    }

    /// <summary>A stair of floats, each lower than the one before, and blocks that go back to its top: each would go through all of it.</summary>
    [Theory]
    [InlineData("-1px")]
    [InlineData("-20001px")]
    public void A_stair_of_floats_is_not_gone_through_for_each_block(string margin)
    {
        var stair = string.Concat(Enumerable.Range(0, 20_000).Select(static index => $"<div style='float: left; width: .02px; height: {20_000 - index}px'></div>"));
        var roots = string.Concat(Enumerable.Repeat($"<div style='display: flow-root; height: 1px; margin-bottom: {margin}; width: 100%'></div>", 20_000));
        var blocks = new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken);

        blocks.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + "<p>x</p>" + stair + roots))!, new ContainingBlock(LayoutUnit.Of(800), LayoutUnit.Of(1000)));

        blocks.LaidOut.Should().BeLessThan(20_000 * 10);
    }

    /// <summary>A row that has no room, and one that is not to be cut, is laid out again on the page it goes to, and no more.</summary>
    [Theory]
    [InlineData("<div style='margin: 8px'>", "<div style='float: left; width: 42px; height: 30px'>x</div>")]
    [InlineData("<div>", "<div style='float: left; width: 42px; height: 30px; break-inside: avoid'>x</div>")]
    [InlineData("<div>", "<div style='float: left; width: 42px; height: 90px'>x</div>")]
    [InlineData("<div>y", "<i style='float: left; width: 42px; height: 30px'>x</i>")]
    [InlineData("<div style='position: relative'>", "<div style='position: absolute; bottom: 0'>x</div><div style='height: 50px'></div>")]
    [InlineData("<div style='position: relative; left: 1px'>", "<div style='position: relative'><div style='float: left; width: 9px; height: 150px'>x<b style='position: absolute'>y</b></div></div>")]
    public void Many_over_pages_are_each_laid_out_a_few_times(string open, string one)
    {
        const int Count = 4_000;
        var bench = new PageBench();

        bench.PagesOf(open + string.Concat(Enumerable.Repeat(one, Count)) + "</div>").Should().HaveCountGreaterThan(50);

        bench.Lines.LaidOut.Should().BeInRange(Count, Count * 5);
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
