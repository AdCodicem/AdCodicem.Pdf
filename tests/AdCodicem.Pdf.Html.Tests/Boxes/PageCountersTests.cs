using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>A running element as it is on a page, with the counters of that one.</summary>
public class PageCountersTests
{
    private const string Counter = "<style>b::after { content: counter(page) }</style>";

    /// <summary>What is out of the flow is after as much more text as the counters before it are longer.</summary>
    [Fact]
    public void Floats_and_absolute_boxes_of_a_line_are_where_they_were_with_their_counters()
    {
        var lines = (InlineContent)Written($"{Counter}<p><b>Page </b>, <b style='float: right'>of </b>x<b style='position: absolute'></b>y<br style='clear: both'>z").Content.Value!;

        lines.Text.Should().Be("Page 120, xy\nz");
        lines.Items.OfType<InlineAside>().Select(static aside => (aside.Start, aside.Box.Placing)).Should().Equal((10, BoxPlacing.Float), (11, BoxPlacing.Absolute));
        lines.Items.OfType<InlineAside>().Select(static aside => ((InlineContent)((BlockBox)aside.Box).Content.Value!).Text).Should().Equal("of 120", "120");
        lines.Items.OfType<InlineClear>().Should().ContainSingle().Which.Start.Should().Be(13);
    }

    [Fact]
    public void A_block_is_placed_and_ordered_as_it_was()
    {
        const string Body = $"{Counter}<section><b style='float: left'>a</b><div>x</div></section>";
        var (before, after) = (Of(Body), Written(Body));

        ((BlockChildren)after.Content.Value!).Select(static box => (box.Placing, box.Order)).Should().Equal(((BlockChildren)before.Content.Value!).Select(static box => (box.Placing, box.Order)))
            .And.Contain(static box => box.Placing == BoxPlacing.Float);
    }

    private static BlockBox Written(string body) => (BlockBox)new PageCounters(static _ => "120", static _ => throw new InvalidOperationException("Nothing here asks how many pages there are.")).In(Of(body));

    /// <summary>The first block in the body.</summary>
    private static BlockBox Of(string body)
    {
        var root = (BlockBox)new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!;

        return (BlockBox)((BlockChildren)((BlockBox)((BlockChildren)root.Content.Value!).Single()).Content.Value!).Single();
    }
}
