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
        sections.Add(blocks, before: [], after: []);
        var reader = new ChildReader(new BlockChildren(sections));
        reader.TryRead(3, out _).Should().BeTrue();

        new BreakToken(blocks[0], Place(), LayoutUnit.Zero, reader, HasMarkerLeft: false, Marker: null, FirstPage: 1, Floats: []).LetGo();

        sections.First().Should().BeSameAs(blocks[gone]);

        ContentPlace Place() => place switch
        {
            "before a block" => new NextChild(2),
            "in a block" => new InChild(new BreakToken(blocks[2], new NextLine(default, Floats: 0, Absolutes: 0), LayoutUnit.Zero, Children: null, HasMarkerLeft: false, Marker: null, FirstPage: 1, Floats: []), 3),
            _ => new RestOf(default, LayoutUnit.Zero, new NextChild(2), FirstPage: 1),
        };
    }

    [Theory]
    [InlineData("before a block", 2)]
    [InlineData("in a block", 3)]
    [InlineData("in what is cut", 2)]
    [InlineData("in what is cut, over", int.MaxValue)]
    [InlineData("over", int.MaxValue)]
    public void The_sections_that_are_on_pages_are_those_up_to_the_place(string place, int started)
    {
        var body = new LayoutBench().BodyOf("<p>0<p>1<p>2<p>3");
        var sections = new SectionBlocks();
        sections.Add([.. (BlockChildren)body.Content.Value!], [], []);
        var given = new BlockBox(body.Style, body.Source, body.Kind, new BlockChildren(sections));

        At(given, Place()).StartedOf(sections).Should().Be(started);
        At(body, new InChild(At(given, Place()), 1)).StartedOf(sections).Should().Be(started, "the body is in the root");
        At(body, new NextChild(1)).StartedOf(sections).Should().Be(0, "it has not started");

        ContentPlace Place() => place switch
        {
            "before a block" => new NextChild(2),
            "in a block" => new InChild(At(body, new NextLine(default, Floats: 0, Absolutes: 0)), 3),
            "in what is cut" => new RestOf(default, LayoutUnit.Zero, new RestOf(default, LayoutUnit.Zero, new NextChild(2), FirstPage: 1), FirstPage: 1),
            "in what is cut, over" => new RestOf(default, LayoutUnit.Zero, new NoMore(default, Last: null), FirstPage: 1),
            _ => new NoMore(default, Last: null),
        };

        static BreakToken At(Box box, ContentPlace at) => new(box, at, LayoutUnit.Zero, Children: null, HasMarkerLeft: false, Marker: null, FirstPage: 1, Floats: []);
    }
}
