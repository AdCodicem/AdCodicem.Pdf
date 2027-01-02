using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Boxes side by side that go on from a page to the next, each by itself: what the cells of a row and the items of a line have in common. Lines are 20 pixels high, and pages 100.</summary>
public sealed class SideBySideTests
{
    private const string Lines = "<br>x<br>x<br>x<br>x<br>x<br>x";

    private static readonly LayoutUnit Page = LayoutUnit.Of(100);

    /// <summary>Each is written with its top and its height where it has an <c>id</c>, then how high the row is on the page.</summary>
    [Theory]
    [InlineData("<div id=a>x<br>x</div><div id=b>x</div>", 100, "a 0 40, b 0 20 = 40")]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b>x</div>", 100, "a 0 100, b 0 20 = 100 | a 0 40 = 40")]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b>x" + Lines + "<br>x</div>", 60, "a 0 60, b 0 60 = 60 | a 0 80, b 0 100 = 100")]
    [InlineData("<div id=a>x" + Lines + Lines + "</div><div id=b>x" + Lines + "</div><div id=c>x</div>", 100, "a 0 100, b 0 100, c 0 20 = 100 | a 0 100, b 0 40 = 100 | a 0 60 = 60")]
    public void Each_goes_on_by_itself(string boxes, double room, string expected) => Say(boxes, room).Should().Be(expected);

    [Theory]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b style='break-inside: avoid'>x<br>x<br>x<br>x</div>", "a 0 60 = 60 | a 0 80, b 0 80 = 80")]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b><p style='margin: 0; break-inside: avoid'>x<br>x<br>x<br>x</p></div>", "a 0 60 = 60 | a 0 80, b 0 80 = 80")]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b style='height: 80px; overflow: hidden'></div>", "a 0 60 = 60 | a 0 80, b 0 80 = 80")]
    [InlineData("<div id=a>x" + Lines + "</div><div id=b style='margin: 70px 0 0'>x</div>", "a 0 60 = 60 | a 0 80, b 0 20 = 80")]
    public void One_that_has_too_little_room_is_all_on_the_next_page_while_the_others_go_on(string boxes, string expected) => Say(boxes, 60).Should().Be(expected);

    /// <summary>A page with nothing else has no more room: to put the box off would go on for ever.</summary>
    [Theory]
    [InlineData("<div id=a>x</div><div id=b style='height: 250px; overflow: hidden'></div>", "a 0 20, b 0 250 = 100 | b -100 250 = 100 | b -200 250 = 50")]
    [InlineData("<div id=a>x</div><div id=b style='break-inside: avoid'>x" + Lines + "</div>", "a 0 20, b 0 100 = 100 | b 0 40 = 40")]
    public void One_that_no_page_has_room_for_is_cut(string boxes, string expected) => Say(boxes, 100).Should().Be(expected);

    /// <summary>The margin above is kept under a break that is asked for, and not under another.</summary>
    [Theory]
    [InlineData("<div id=a>x<br>x</div><div><p id=b style='margin: 0'>x</p><p id=c style='break-before: page; margin: 10px 0 0'>x</p></div>", "a 0 40, b 0 20 = 100 | c 10 20 = 30")]
    [InlineData("<div id=a>x" + Lines + "</div><div><p id=b style='margin: 0; break-after: page'>x</p><p id=c style='margin: 10px 0 0'>x</p></div>", "a 0 100, b 0 20 = 100 | a 0 40, c 10 20 = 40")]
    [InlineData("<div><p id=b style='height: 90px; margin: 0'>x</p><p id=c style='margin: 10px 0 0'>x</p></div>", "b 0 90 = 100 | c 0 20 = 20")]
    public void A_break_asked_for_in_one_is_for_that_one_alone(string boxes, string expected) => Say(boxes, 100).Should().Be(expected);

    [Theory]
    [InlineData(0, 30, "a 0 20 = 30")]
    [InlineData(0, 130, "a 0 20 = 100 |  = 30")]
    [InlineData(70, 0, "a 70 20 = 90")]
    [InlineData(90, 0, " = 100 | a 0 20 = 20")]
    [InlineData(130, 0, " = 100 | a 30 20 = 50")]
    public void The_row_is_as_high_as_it_is_to_be_and_each_as_low(double top, double least, string expected) => Say("<div id=a>x</div>", 100, least, top).Should().Be(expected);

    [Theory]
    [InlineData("<div>x</div><div>x</div>", 60, 0, (int)BreakRank.Allowed)]
    [InlineData("<div>x" + Lines + "</div><div>x</div>", 60, 0, (int)BreakRank.Allowed)]
    [InlineData("<div style='widows: 2'>x<br>x<br>x<br>x</div><div>x" + Lines + "</div>", 60, 0, (int)BreakRank.Allowed)]
    [InlineData("<div style='widows: 4'>x<br>x<br>x<br>x</div><div>x" + Lines + "</div>", 40, 0, (int)BreakRank.FewLines)]
    [InlineData("<div style='break-inside: avoid'>x<br>x<br>x<br>x</div>", 60, 0, (int)BreakRank.Avoided)]
    [InlineData("<div style='height: 80px; overflow: hidden'></div><div>x</div>", 60, 0, (int)BreakRank.Edge)]
    [InlineData("<div>x</div><div>x</div>", 10, 0, (int)BreakRank.Edge)]
    [InlineData("<div style='height: 180px; overflow: hidden'></div>", 100, 0, (int)BreakRank.CutAtTop)]
    [InlineData("<div>x<p style='margin: 0; height: 70px; overflow: hidden'></p></div>", 80, 0, (int)BreakRank.Allowed)]
    [InlineData("<div><p style='margin: 0; height: 180px; overflow: hidden'></p></div>", 100, 0, (int)BreakRank.CutAtTop)]
    [InlineData("<div>x</div>", 60, 80, (int)BreakRank.Allowed)]
    public void What_ending_the_page_in_them_goes_against_is_the_most_of_any(string boxes, double room, double least, int expected)
    {
        var (layout, sides) = Read(boxes, LayoutUnit.Zero);

        layout.LayOutBeside(sides, LayoutUnit.Of(least), LayoutUnit.Of(room), Page, NewPage(1), BreakRank.Edge).Rank.Should().Be((BreakRank)expected);
    }

    /// <summary>Where the row may as well start there, no box of it is there against what it asks.</summary>
    [Fact]
    public void One_is_put_off_rather_than_end_against_what_the_caller_takes()
    {
        const string Boxes = "<div id=a>x" + Lines + "</div><div id=b style='break-inside: avoid'>x<br>x<br>x<br>x</div>";

        Say(Boxes, 60, putOff: BreakRank.Avoided).Should().Be("a 0 60, b 0 60 = 60 | a 0 80, b 0 20 = 80");
    }

    [Fact]
    public void A_size_that_is_given_holds_on_each_page()
    {
        var (layout, sides) = Read("<div id=a>x</div><div id=b style='overflow: hidden; height: 50px'></div>", LayoutUnit.Zero);
        sides = [.. sides.Select(static side => side with { Given = new AbsoluteSize(LayoutUnit.Of(30), LayoutUnit.Of(140)) })];

        var first = layout.LayOutBeside(sides, LayoutUnit.Zero, Page, Page, NewPage(1), BreakRank.Edge);
        var next = layout.LayOutBeside(Next(sides, first), first.Least!.Value, Page, Page, NewPage(2), BreakRank.Edge);

        first.Boxes.Select(static box => (box.Shown!.Value.Fragment.Width.Pixels, box.Shown.Value.Fragment.Height.Pixels)).Should().Equal((30, 100), (30, 50));
        (next.Boxes[0].Shown!.Value.Fragment.Width.Pixels, next.Boxes[0].Shown!.Value.Fragment.Height.Pixels, next.Height.Pixels).Should().Be((30, 40, 40));
        next.Boxes[1].Shown.Should().BeNull();
    }

    /// <summary>They are as many times pages as a document likes: past the limit nothing is left of any, and the row ends.</summary>
    [Fact]
    public void What_goes_on_counts_on_each_page_until_it_is_too_much()
    {
        var boxes = "<div>x" + string.Concat(Enumerable.Repeat("<br>x", 99)) + "</div>" + string.Concat(Enumerable.Repeat("<div>x</div>", 9));
        var (layout, sides) = Read(boxes, LayoutUnit.Zero, most: 35);

        var pages = PagesOf(layout, sides, 100, 10_000, BreakRank.Edge).ToList();

        layout.LaidOutAgain.Should().BeInRange(36, 50);
        pages.Should().HaveCount(6);
        pages[^1].GoesOn.Should().BeFalse();
    }

    private static string Say(string boxes, double room, double least = 0, double top = 0, BreakRank putOff = BreakRank.Allowed)
    {
        var (layout, sides) = Read(boxes, LayoutUnit.Of(top));

        return string.Join(
            " | ",
            PagesOf(layout, sides, room, least, putOff).Select(static row => $"{string.Join(", ", row.Boxes.Where(static box => box.Shown is not null).SelectMany(static box => PageBench.PlacesIn(box.Shown!.Value)))} = {row.Height.Pixels}"));
    }

    private static IEnumerable<SideRow> PagesOf(BlockLayout layout, IReadOnlyList<SideBox> sides, double room, double least, BreakRank putOff)
    {
        for (var number = 1; ; number++)
        {
            var row = layout.LayOutBeside(sides, LayoutUnit.Of(least), number == 1 ? LayoutUnit.Of(room) : Page, Page, NewPage(number), putOff);

            yield return row;

            if (row.Least is not { } left)
            {
                yield break;
            }

            number.Should().BeLessThan(200, "each page has more of the boxes than the one before");
            (sides, least) = (Next(sides, row), left.Pixels);
        }
    }

    private static List<SideBox> Next(IReadOnlyList<SideBox> sides, SideRow row) => [.. sides.Zip(row.Boxes, static (side, shown) => side with { Part = shown.Next })];

    private static PageRun NewPage(int number) => new(number, isForced: false, isRightToLeft: false, Page);

    private static (BlockLayout Layout, IReadOnlyList<SideBox> Sides) Read(string boxes, LayoutUnit top, long most = long.MaxValue)
    {
        var root = new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><body style='margin: 0; line-height: 20px; font-size: 10px; orphans: 1; widows: 1'>{boxes}"))!;
        var body = (BlockBox)((BlockBox)root).Blocks!.First();
        var around = new ContainingBlock(Page, Height: null);

        return (new BlockLayout(new PlainLines(), TestContext.Current.CancellationToken) { MostAgain = most }, [.. body.Blocks!.Select(box => new SideBox(box, around, new SideStart(top)))]);
    }
}
