using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout.Flex;

/// <summary>What a flexible box costs, counted rather than timed.</summary>
public class FlexNestingTests
{
    private const int Depth = 100;

    /// <summary>
    /// An item is laid out to know its height, and again where it is given another: each level would do so of all those in it, and the time would double. However deep they go, and whatever share
    /// of a height each asks for, one is laid out at most sixteen times.
    /// </summary>
    [Theory]
    [InlineData("display: flex")]
    [InlineData("display: flex; flex-direction: column")]
    [InlineData("display: flex; flex-flow: column wrap")]
    [InlineData("display: flex; height: 90%")]
    [InlineData("display: flex; aspect-ratio: 2")]
    [InlineData("display: flex; flex-wrap: wrap; min-height: 1px; max-height: 50%")]
    [InlineData("display: flex; flex-direction: column; flex: 1 1 50%; height: 100%; min-height: 0")]
    public void The_work_does_not_double_with_the_depth(string style)
    {
        var lines = new PlainLines();
        new LayoutBench().PlacesIn($"<div style='height: 500px'>{string.Concat(Enumerable.Repeat($"<div style='{style}'><b style='display: block'>x</b><b style='display: block; height: 50%'></b>", Depth))}", lines);

        lines.LaidOut.Should().BeInRange(Depth, Depth * ItemLayouts.MostTimes);
        lines.Measured.Should().BeLessThanOrEqualTo(Depth * 2);
    }

    /// <summary>A line that many items are in, which each reach their least or their most one after the other, is shared in as many rounds at most: what is looked at is measured once.</summary>
    [Fact]
    public void Each_item_of_a_long_line_is_measured_once()
    {
        var lines = new PlainLines();
        new LayoutBench().PlacesIn($"<div style='display: flex; width: 100px'>{string.Concat(Enumerable.Range(1, 500).Select(static index => $"<b style='flex: 1 1 {index}px; max-width: {index * 2}px'>x</b>"))}", lines);

        lines.Measured.Should().BeLessThanOrEqualTo(500);
        lines.LaidOut.Should().BeLessThanOrEqualTo(1000);
    }
}
