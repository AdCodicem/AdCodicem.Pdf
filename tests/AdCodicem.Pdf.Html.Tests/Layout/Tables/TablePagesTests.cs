using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Tables on pages of 100 pixels: five lines. Each part of a cell with an <c>id</c> has its top and its height.</summary>
public sealed class TablePagesTests
{
    private const string Plain = "<style>table { border-spacing: 0 } td, th, caption { padding: 0 } .t { height: 40px }</style>";

    [Theory]
    [InlineData("<p style='margin: 0; height: 50px'>a</p><table><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table>", "a 50 40 | b 0 40, c 40 40")]
    [InlineData("<table style='border-spacing: 10px'><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table>", "a 10 40, b 60 40 | c 10 40")]
    [InlineData("<table><thead><tr class=t><td id=h>h</thead><tr class=t><td id=a>a<tr class=t><td id=b>b</table>", "h 0 40, a 40 40 | b 0 40")]
    [InlineData("<table><caption><div id=t style='height: 70px'></div></caption><tr class=t><td id=a>a</table>", "t 0 70 | a 0 40")]
    public void A_page_ends_between_two_rows(string body, string expected) => PageBench.Say(Plain + body).Should().Be(expected);

    /// <summary>A cell of two rows holds them together, and the rows that one of these has another cell of.</summary>
    [Theory]
    [InlineData("<table><tr class=t><td id=a>a<td>x<tr class=t><td id=b rowspan=2>b<td>x<tr class=t><td id=c>c</table>", "a 0 40 | b 0 80, c 40 40")]
    [InlineData("<table><tr class=t><td id=a>a<td>x<td>x<tr class=t><td rowspan=2 id=b>b<td>x<td>x<tr><td rowspan=2 id=c>c<td>x<tr><td id=d>d<td>x</table>", "a 0 40 | b 0 60, c 40 40, d 60 20")]
    public void Rows_that_a_cell_goes_through_stay_together(string body, string expected) => PageBench.Say(Plain + body).Should().Be(expected);

    [Fact]
    public void Rows_higher_than_a_page_are_cut_where_it_ends() =>
        PageBench.Say(Plain + "<table><tr><td id=a style='height: 250px'>a<tr class=t><td id=b>b</table>").Should().Be("a 0 250 | a -100 250 | a -200 250, b 50 40");

    [Fact]
    public void A_row_that_is_to_start_a_page_does() =>
        PageBench.Say(Plain + "<table><tr><td id=a>a<tr style='break-before: page'><td id=b>b<tr style='break-after: page'><td id=c>c<tr><td id=d>d</table>").Should().Be("a 0 20 | b 0 20, c 20 20 | d 0 20");

    /// <summary>A box that a cell holds and does not contain goes on from page to page beside the rows, one it contains is cut with it, and a table that floats is cut between its rows.</summary>
    [Theory]
    [InlineData("<div style='position: relative'><table><tr class=t><td id=a>a<div id=x style='position: absolute; top: 60px; height: 70px; width: 9px'></div><tr class=t><td id=b>b<tr class=t><td id=c>c</table></div>", "a 0 40, b 40 40, x 60 40 | c 0 40, x 0 30")]
    [InlineData("<table><tr class=t><td id=a style='position: relative'><div id=x style='position: absolute; top: 30px; height: 90px; width: 9px'></div><tr class=t><td id=b>b<tr class=t><td id=c>c</table>", "a 0 40, x 30 90, b 40 40 | c 0 40")]
    [InlineData("<table><tr class=t><td id=a>a<tr><td id=b style='position: relative; height: 150px'><div id=x style='position: absolute; bottom: 0; height: 10px; width: 9px'></div></table>", "a 0 40 | b 0 150, x 140 10 | b -100 150, x 40 10")]
    [InlineData("<table style='float: left'><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table><p style='margin: 0' id=p></p>", "p 0 0, a 0 40, b 40 40 | c 0 40")]
    [InlineData("<div style='position: relative'><table style='position: absolute'><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table></div>", "a 0 40, b 40 40 | c 0 40")]
    [InlineData("<table><tr class=t><td id=a><div id=x style='float: left; height: 60px; width: 9px'></div><tr class=t><td id=b><div id=y style='float: left; height: 130px; width: 9px'></div></table>", "a 0 60, x 0 60 | b 0 130, y 0 130 | b -100 130, y -100 130")]
    [InlineData("<div style='float: left; height: 70px; width: 50px'></div><table><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table>", "a 0 40, b 40 40 | c 0 40")]
    public void What_is_out_of_the_flow_in_a_table_or_beside_it_takes_pages(string body, string expected) => PageBench.Say(Plain + body).Should().Be(expected);

    /// <summary>What a table contains is where it would be in a block with the same border, on a later page too.</summary>
    [Theory]
    [InlineData("top: 150px; height: 5px")]
    [InlineData("top: 70%; height: 5px")]
    [InlineData("top: 100px; bottom: 0")]
    [InlineData("bottom: 0; height: 5px")]
    public void A_positioned_table_places_what_it_contains_as_a_block_does(string place)
    {
        const string Around = "position: relative; width: 100px; border: 10px solid";
        var box = $"<div id=x style='position: absolute; width: 5px; {place}'></div>";

        var table = PageBench.Say($"{Plain}<table style='{Around}'>{string.Concat(Enumerable.Range(0, 8).Select(row => $"<tr><td style='height: 30px'>{(row == 4 ? box : "")}"))}</table>");

        table.Should().Contain("x ").And.Be(PageBench.Say($"<div style='{Around}'>{string.Concat(Enumerable.Range(0, 8).Select(row => $"<div style='height: 30px; break-inside: avoid'>{(row == 4 ? box : "")}</div>"))}</div>"));
    }

    /// <summary>The last row was tried on the page before: what the rows above it say of the columns is still known.</summary>
    [Fact]
    public void The_last_row_has_the_columns_of_the_others_when_it_goes_to_the_next_page()
    {
        var pages = new PageBench().PagesOf(Plain + "<table><tr class=t><td id=a>aaaaaaaa<td>x<tr class=t><td>b<td>x<tr class=t><td id=c>c<td>x</table>");

        var widths = pages.SelectMany(static page => PageBench.PlacesIn(page.Root!.Value)).Where(static place => place.Name is "a" or "c").Select(static place => place.Part.Width).ToList();

        widths.Should().HaveCount(2).And.AllBeEquivalentTo(widths[0]);
    }

    /// <summary>The border of a row above is over the first of a page where it is the stronger.</summary>
    [Fact]
    public void A_border_shared_with_a_row_of_the_page_before_is_known_on_the_next()
    {
        var pages = new PageBench().PagesOf(Plain + "<table style='border-collapse: collapse'><tr class=t><td>a<tr class=t><td style='border-bottom: 6px solid'>b<tr class=t><td style='border-top: 2px solid'>c<tr class=t><td>d</table>");

        BordersIn(pages[1].Root!.Value.Fragment).Select(static border => border.Height.Pixels).Should().Contain(6).And.NotContain(2);
    }

    /// <summary>The rows were laid out on the page before, where they had no room: the sides of the last of them are not above the first.</summary>
    [Fact]
    public void The_first_rows_have_the_same_borders_when_they_go_to_the_next_page()
    {
        const string Table = "<table style='border-collapse: collapse; width: 90px'><tr><td rowspan=2 style='border: 4px solid blue; height: 50px'>a<td style='border: 4px solid blue'>b<tr><td style='border: 4px solid blue; border-left: 30px solid red'>c<tr><td style='border: 4px solid blue'>d<td style='border: 4px solid blue'>e</table>";

        BordersIn(new PageBench().PagesOf($"<div style='height: 60px'></div>{Table}")[1].Root!.Value.Fragment)
            .Should().Equal(BordersIn(new PageBench().PagesOf(Table)[0].Root!.Value.Fragment)).And.NotBeEmpty();
    }

    private static IEnumerable<ColoredArea> BordersIn(Fragment fragment) => (fragment as BandFragment)?.Borders ?? fragment.Children.SelectMany(static child => BordersIn(child.Fragment));

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void What_many_columns_ask_for_is_not_kept_from_when_the_table_is_measured(int columns, bool isKept)
    {
        var body = new LayoutBench().BodyOf($"<table><tr>{string.Concat(Enumerable.Repeat("<td>a", columns))}</table>");

        new BlockLayout(new PlainLines(), CancellationToken.None).SizesOf(body, height: null);

        (GridIn(body).Widths is not null).Should().Be(isKept);
    }

    [Fact]
    public void What_the_columns_come_to_is_let_go_of_after_the_last_row()
    {
        var body = new LayoutBench().BodyOf("<table style='border-collapse: collapse'><tr><td>a</table>");

        LayoutBench.LayOut(body);

        GridIn(body).Should().Match<TableGrid>(static grid => grid.Widths == null && grid.Places == null);
    }

    /// <summary>The heights found for one size are not those of another: a table laid out again is as one laid out once.</summary>
    [Theory]
    [InlineData(100, 1000)]
    [InlineData(200, 500)]
    public void The_heights_of_the_rows_are_those_of_the_size_asked_for(int width, int height)
    {
        const string Html = "<style>html, body, table { height: 100% }</style><table style='width: 100%'><tr><td><div style='aspect-ratio: 1'></div><tr><td style='height: 20px'>b</table>";
        var size = new ContainingBlock(LayoutUnit.Of(width), LayoutUnit.Of(height));
        var again = new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + Html))!;
        var layout = new BlockLayout(new PlainLines(), CancellationToken.None);
        layout.LayOut(again, new ContainingBlock(LayoutUnit.Of(200), LayoutUnit.Of(1000)));

        HeightsIn(layout.LayOut(again, size)).Should().HaveCountGreaterThan(2).And.Equal(HeightsIn(new BlockLayout(new PlainLines(), CancellationToken.None).LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + Html))!, size)));

        static List<double> HeightsIn(PlacedFragment placed) => [placed.Fragment.Height.Pixels, .. placed.Fragment.Children.SelectMany(HeightsIn)];
    }

    [Fact]
    public void The_heights_of_the_rows_are_found_for_eight_widths_at_most()
    {
        var body = new LayoutBench().BodyOf("<table style='width: 100%; height: 90px'><tr><td>a</table>");
        var layout = new BlockLayout(new PlainLines(), CancellationToken.None);

        for (var width = 100; width < 110; width++)
        {
            layout.LayOut(body, new ContainingBlock(LayoutUnit.Of(width), LayoutUnit.Of(1000)));
        }

        GridIn(body).Heights.Should().HaveCount(8);
    }

    private static TableGrid GridIn(BlockBox body) => (TableGrid)((BlockBox)((BlockBox)body.Blocks!.Single()).Blocks!.Single()).Content.Value!;

    [Fact]
    public void A_table_that_is_to_stay_whole_does() =>
        PageBench.Say(Plain + "<div style='height: 30px'></div><table style='break-inside: avoid'><tr class=t><td id=a>a<tr class=t><td id=b>b</table>").Should().Be(" | a 0 40, b 40 40");

    /// <summary>How high the rows are to be is shared out over those of all the pages.</summary>
    [Fact]
    public void A_table_higher_than_its_rows_shares_it_out_over_the_pages() =>
        PageBench.Say(Plain + "<table style='height: 240px'><tr class=t><td id=a>a<tr class=t><td id=b>b<tr class=t><td id=c>c</table>").Should().Be("a 0 80 | b 0 80 | c 0 80");

    /// <summary>More columns than what is found of them is kept for: each row is laid out alike, on whatever page.</summary>
    [Fact]
    public void The_columns_of_a_wide_table_are_the_same_on_each_page()
    {
        var cells = string.Concat(Enumerable.Range(0, 70).Select(static _ => "<td style='width: 1px'>"));
        var pages = new PageBench().PagesOf($"{Plain}<table><tr class=t>{cells}<td id=a style='width: 20px'>a<tr class=t>{cells}<td id=b>b<tr class=t>{cells}<td id=c>c</table>");

        pages.Should().HaveCount(2);
        pages.SelectMany(static page => PageBench.PlacesIn(page.Root!.Value)).Select(static place => (place.Name, place.Left, Width: place.Part.Width.Pixels)).Should().Equal(("a", 70, 20), ("b", 70, 20), ("c", 70, 20));
    }

    /// <summary>The last row was laid out on the page before, where it had no room: what the cells of the pages written asked for is still known.</summary>
    [Fact]
    public void The_columns_are_the_same_where_the_last_row_is_alone_on_its_page()
    {
        var pages = new PageBench().PagesOf($"{Plain}<table><tr class=t><td style='width: 90px'><td id=a>a{string.Concat(Enumerable.Repeat("<tr class=t><td><td>x", 5))}<tr class=t><td><td id=b>b</table>");

        pages.Should().HaveCount(4);
        pages.SelectMany(static page => PageBench.PlacesIn(page.Root!.Value)).Select(static place => (place.Name, place.Left)).Should().Equal(("a", 90), ("b", 90));
    }

    /// <summary>A table is laid out whole for a few widths: on a page of one more, its rows are at least as high as in the first.</summary>
    [Fact]
    public void The_rows_of_a_table_higher_than_they_are_keep_their_heights_on_pages_of_any_width()
    {
        var rows = string.Concat(Enumerable.Range(1, 11).Select(static row => $"<tr><td id=c{row} style='height: 60px'>a"));
        var bench = new PageBench { WidthOf = static page => page.Number < 12 ? 200 - page.Number : 600 };

        // What is in the last is a tenth as high as it is wide.
        bench.SayAll($"{Plain}<table style='width: 100%; height: 850px'>{rows}<tr style='break-before: page'><td id=c12 style='height: 20px'><div style='aspect-ratio: 10'></div></table>").Should().Be(string.Join(" | ", Enumerable.Range(1, 12).Select(static row => $"c{row} 0 {(row < 12 ? 75 : 60)}")));
    }

    [Theory]
    [InlineData("<table style='border-collapse: collapse'><tr><td style='border: 1px solid'>a</table>")]
    [InlineData("<table><tr><td rowspan=2>a<td>b<tr><td>c</table>")]
    public void A_table_that_is_cancelled_stops(string body)
    {
        var root = new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!;

        FluentActions.Invoking(() => new PageBench().Paginate(root, cancellationToken: new CancellationToken(canceled: true)).ToList()).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void The_boxes_of_a_table_whose_cells_share_their_borders_are_not_built_once_it_is_cancelled()
    {
        var bench = new LayoutBench();

        FluentActions.Invoking(() => bench.BodyOf("<table style='border-collapse: collapse'><tr><td>a</table>", new TableBuilder(bench, TableLimits.None, new CancellationToken(canceled: true)))).Should().Throw<OperationCanceledException>();
    }
}
