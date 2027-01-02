using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>What is let go of the sections of a body once a page that ends in it is written.</summary>
public class BreakTokenTests
{
    [Theory]
    [InlineData("before a block", 2)]
    [InlineData("in a block", 3)]
    [InlineData("in what is cut", 2)]
    public void The_blocks_of_the_pages_before_are_let_go(string place, int gone)
    {
        var blocks = ((BlockChildren)new LayoutBench().BodyOf("<p>0<p>1<p>2<p>3").Content.Value!).ToList();
        var sections = new SectionBlocks();
        sections.Add(blocks, before: []);
        var reader = new ChildReader(new BlockChildren(sections));
        reader.TryRead(3, out _).Should().BeTrue();

        new BreakToken(blocks[0], Place(), LayoutUnit.Zero, reader, HasMarkerLeft: false, Marker: null, FirstPage: 1, Floats: []).LetGo();

        sections.First().Should().BeSameAs(blocks[gone]);

        ContentPlace Place() => place switch
        {
            "before a block" => new NextChild(2),
            "in a block" => new InChild(new BreakToken(blocks[2], new NextLine(default, Asides: 0), LayoutUnit.Zero, Children: null, HasMarkerLeft: false, Marker: null, FirstPage: 1, Floats: []), 3),
            _ => new RestOf(default, LayoutUnit.Zero, new NextChild(2), FirstPage: 1),
        };
    }
}
