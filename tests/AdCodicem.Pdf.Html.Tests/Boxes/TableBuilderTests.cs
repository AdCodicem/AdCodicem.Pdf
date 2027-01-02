using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>The boxes of tables. Each group of rows is in parentheses, each row in braces, and each cell has the number of its column before it, with what it takes where that is more than one column and one row.</summary>
public sealed class TableBuilderTests
{
    private const string Parts = "<style>u { display: table-cell } i { display: table-row } b { display: table-row-group } s { display: table } dfn { display: table-caption }</style>";

    [Theory]
    [InlineData("<table><tr><td>a<td>b<tr><td>c</table>", "[table[*table({0 td[\"a\"] 1 td[\"b\"]} {0 td[\"c\"]})]]")]
    [InlineData("<table><tr><td rowspan=2>a<td colspan=2>b<tr><td>c<td>d<td>e</table>", "[table[*table({0+1x2 td[\"a\"] 1+2x1 td[\"b\"]} {1 td[\"c\"] 2 td[\"d\"] 3 td[\"e\"]})]]")]
    [InlineData("<table><tr><td>a<td rowspan=0>b<tr><td>c<tr><td>d<tbody><tr><td>e<td>f</table>", "[table[*table({0 td[\"a\"] 1+1x3 td[\"b\"]} {0 td[\"c\"]} {0 td[\"d\"]})({0 td[\"e\"] 1 td[\"f\"]})]]")]
    [InlineData("<table><tr><td rowspan=9>a<td>b<tr><td colspan=0>c</table>", "[table[*table({0+1x2 td[\"a\"] 1 td[\"b\"]} {1 td[\"c\"]})]]")]
    [InlineData("<table><tr><td rowspan=3>a<td>b<td rowspan=2>c<tr><td>d<tr><td>e<td>f</table>", "[table[*table({0+1x3 td[\"a\"] 1 td[\"b\"] 2+1x2 td[\"c\"]} {1 td[\"d\"]} {1 td[\"e\"] 2 td[\"f\"]})]]")]
    [InlineData("<table></table>", "[table[*table]]")]
    [InlineData("<table><tr></table>", "[table[*table({})]]")]
    public void A_cell_is_in_the_first_column_that_is_free(string body, string expected) => Write(body).Should().Be(expected);

    /// <summary>CSS 2.2, section 17.2: what the first header holds is above all, and what the first footer does is below.</summary>
    [Fact]
    public void A_header_comes_first_and_a_footer_last() =>
        Write("<table><tfoot><tr><td>z</tfoot><tbody><tr><td>a</tbody><thead><tr><td>h</thead><thead><tr><td>b</thead><tfoot><tr><td>c</tfoot></table>").Should().Be("[table[*table({0 td[\"h\"]})({0 td[\"a\"]})({0 td[\"b\"]})({0 td[\"c\"]})({0 td[\"z\"]})]]");

    [Fact]
    public void A_caption_is_on_its_side_of_the_rows() =>
        Write("<table><caption>a</caption><tr><td>x</table><table><caption style='caption-side: bottom'>b</caption><tr><td>x</table>").Should().Be("[table[*table[*caption[\"a\"]] *table({0 td[\"x\"]})] table[*table({0 td[\"x\"]}) *table[*caption[\"b\"]]]]");

    /// <summary>CSS 2.2, section 17.2.1.</summary>
    [Theory]
    [InlineData("<s>a</s>", "[s[*s({0 s[\"a\"]})]]")]
    [InlineData("<s><i>a</i></s>", "[s[*s({0 i[\"a\"]})]]")]
    [InlineData("<s><b>a</b></s>", "[s[*s({0 b[\"a\"]})]]")]
    [InlineData("<s><i></i></s>", "[s[*s({})]]")]
    [InlineData("<s><u>a</u><u>b</u></s>", "[s[*s({0 u[\"a\"] 1 u[\"b\"]})]]")]
    [InlineData("<s><i>a<u>b</u> c</i></s>", "[s[*s({0 i[\"a\"] 1 u[\"b\"] 2 i[\"c\"]})]]")]
    [InlineData("<s><b><u>a</u></b><i>b</i></s>", "[s[*s({0 u[\"a\"]})({0 i[\"b\"]})]]")]
    [InlineData("<div><u>a</u><u>b</u></div>c", "[div[div[*div({0 u[\"a\"] 1 u[\"b\"]})]] ()[\"c\"]]")]
    [InlineData("<div>a<div><i>b</i></div></div>", "[div[()[\"a\"] div[div[*div({0 i[\"b\"]})]]]]")]
    [InlineData("<div><dfn>a</dfn><p>b</p><i>c</i></div>", "[div[div[*div[*dfn[\"a\"]] *div] p[\"b\"] div[*div({0 i[\"c\"]})]]]")]
    [InlineData("<em>a<u>b</u>c</em>", "[em(\"a\"body[*body({0 u[\"b\"]})]\"c\")]")]
    [InlineData("<s><u><u>a</u></u></s>", "[s[*s({0 u[u[*u({0 u[\"a\"]})]]})]]")]
    [InlineData("<s><s><u>a</u></s></s>", "[s[*s({0 s[s[*s({0 u[\"a\"]})]]})]]")]
    [InlineData("<s> <i> <u>a</u> </i> </s>", "[s[*s({0 u[\"a\"]})]]")]
    [InlineData("<s><p>a</p><p>b</p></s>", "[s[*s({0 s[p[\"a\"] p[\"b\"]]})]]")]
    public void What_a_table_lacks_is_there(string body, string expected) => Write(Parts + body).Should().Be(expected);

    [Theory]
    [InlineData("table", "[p[()[\"a\"] p::after[*p::after({0 p::after[\"z\"]})]]]")]
    [InlineData("table-row", "[p[()[\"a\"] p[*p({0 p::after[\"z\"]})]]]")]
    [InlineData("table-cell", "[p[()[\"a\"] p[*p({0 p::after[\"z\"]})]]]")]
    [InlineData("table-caption", "[p[()[\"a\"] p[*p[*p::after[\"z\"]] *p]]]")]
    [InlineData("inline-table", "[p[\"a\"p::after[*p::after({0 p::after[\"z\"]})]]]")]
    public void A_text_that_is_generated_may_be_a_part_of_a_table(string display, string expected) =>
        Write($"<style>p::after {{ content: 'z'; display: {display} }}</style><p>a</p>").Should().Be(expected);

    [Theory]
    [InlineData("<table><tr><td>a<td>b<td>c<td>d<tr><td>e</table>", "[table[*table({0 td[\"a\"] 1 td[\"b\"] 2 td[\"c\"]} {0 td[\"e\"]})]]")]
    [InlineData("<table><tr><td>a<td colspan=9>b<td>c</table>", "[table[*table({0 td[\"a\"] 1+2x1 td[\"b\"]})]]")]
    [InlineData("<table><col span=9><tr><td>a</table>", "[table[*table({0 td[\"a\"]})]]")]
    public void The_columns_past_the_last_a_table_may_have_are_left_out_and_reported(string body, string expected)
    {
        var bench = new LayoutBench();
        var told = new List<string>();

        BoxTree.Write(bench.BodyOf(body, new(bench, TableLimits.None with { MaxColumns = 3, TooWide = table => told.Add(table.LocalName) }, CancellationToken.None)).Content).Should().Be(expected);
        told.Should().NotBeEmpty().And.OnlyContain(static name => name == "table");
    }

    /// <summary>Five places: those cells from above go through, and those of columns where borders are collapsed.</summary>
    [Theory]
    [InlineData("<table><tr><td rowspan=9>a<td rowspan=3>b<tr><td>c<tr><td>d<tr><td>e</table>", "[table[*table({0+1x4 td[\"a\"] 1+1x3 td[\"b\"]} {2 td[\"c\"]} {2 td[\"d\"]} {1 td[\"e\"]})]]", false)]
    [InlineData("<table><tr><td rowspan=9>a<td rowspan=3>b<tr><td>c<tr><td>d<tr><td>e<tr><td>f<tr><td>g</table>", "[table[*table({0+1x4 td[\"a\"] 1+1x3 td[\"b\"]} {2 td[\"c\"]} {2 td[\"d\"]} {1 td[\"e\"]})]]", true)]
    [InlineData("<table><tr><td rowspan=9>a<td rowspan=9>b<tr><tr><tr><tr></table><table><tr><td>c</table><table><tr><td rowspan=2>d<tr></table>", "[table[*table({0+1x3 td[\"a\"] 1+1x3 td[\"b\"]} {} {})] table[*table({0 td[\"c\"]})] table[*table({0 td[\"d\"]})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td>a<tr><td>b<tr><td>c<tr><td>d</table>", "[table[*table({0 td[\"a\"]} {0 td[\"b\"]} {0 td[\"c\"]})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td colspan=3>a<tr><td colspan=3>b<tr><td colspan=3>c</table>", "[table[*table({0+3x1 td[\"a\"]} {0+3x1 td[\"b\"]} {0+3x1 td[\"c\"]})]]", false)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td rowspan=3 colspan=2>a<td>b<tr><td>c<tr><td>d</table>", "[table[*table({0+2x3 td[\"a\"] 2 td[\"b\"]} {2 td[\"c\"]} {2 td[\"d\"]})]]", false)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td>a<td rowspan=5>b<tr><td colspan=2 rowspan=4>c<tr><tr><tr></table>", "[table[*table({0 td[\"a\"] 1+1x3 td[\"b\"]} {0+2x2 td[\"c\"]} {})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td>a<td rowspan=3>b<tr><td colspan=2>c<tr><td colspan=3>d</table>", "[table[*table({0 td[\"a\"] 1+1x3 td[\"b\"]} {0+2x1 td[\"c\"]} {0+3x1 td[\"d\"]})]]", false)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><col><tr><td colspan=3>a<td colspan=9 rowspan=5>b<tr><tr></table>", "[table[*table({0+3x1 td[\"a\"] 3+9x3 td[\"b\"]} {} {})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tbody><tr><td rowspan=9>a<tr><tr><tr><tbody><tr><td>b<td>c<td>d</table>", "[table[*table({0+1x2 td[\"a\"]} {})({0 td[\"b\"] 1 td[\"c\"] 2 td[\"d\"]})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td rowspan=2 colspan=3>a<tr><tr><tr></table>", "[table[*table({0+3x2 td[\"a\"]} {} {} {})]]", true)]
    [InlineData("<table style='border-collapse: collapse'><col span=3><tr><td rowspan=2 colspan=2>a<td rowspan=9>b<tr><tr><td colspan=2>c<tr><td colspan=2>d</table>", "[table[*table({0+2x2 td[\"a\"] 2+1x4 td[\"b\"]} {} {0+2x1 td[\"c\"]} {0+2x1 td[\"d\"]})]]", false)]
    [InlineData("<table style='border-collapse: collapse'><col><tr><td>a<td rowspan=9>b<tr><td colspan=2>c<tr><td colspan=2>d<tr><td colspan=2>e</table>", "[table[*table({0 td[\"a\"] 1+1x4 td[\"b\"]} {0+2x1 td[\"c\"]} {0+2x1 td[\"d\"]} {0+2x1 td[\"e\"]})]]", false)]
    [InlineData("<table><col span=3><tr><td>a<tr><td>b<tr><td>c<tr><td>d</table>", "[table[*table({0 td[\"a\"]} {0 td[\"b\"]} {0 td[\"c\"]} {0 td[\"d\"]})]]", false)]
    public void The_rows_past_the_places_without_a_cell_there_may_be_are_left_out_and_reported(string body, string expected, bool isTold)
    {
        var bench = new LayoutBench();
        var told = new List<string>();

        BoxTree.Write(bench.BodyOf(body, new(bench, TableLimits.None with { MaxSlots = 5, TooLong = table => told.Add(table.LocalName) }, CancellationToken.None)).Content).Should().Be(expected);
        (told.Count > 0).Should().Be(isTold);
    }

    /// <summary>A cell of fewer rows over one of more leaves that one its columns (HTML Standard, 4.9.12).</summary>
    [Fact]
    public void A_cell_that_another_is_over_keeps_its_columns_to_its_last_row() =>
        Write("<table><tr><td>a<td rowspan=5>b<tr><td colspan=2 rowspan=2>c<tr><tr><td>d<td>e</table>").Should().Be("[table[*table({0 td[\"a\"] 1+1x4 td[\"b\"]} {0+2x2 td[\"c\"]} {} {0 td[\"d\"] 2 td[\"e\"]})]]");

    /// <summary>The most columns a cell may ask for (HTML Standard, 4.9.11).</summary>
    [Theory]
    [InlineData(999, 999)]
    [InlineData(1_000, 1_000)]
    [InlineData(1_001, 1_000)]
    [InlineData(70_000, 1_000)]
    public void A_cell_takes_a_thousand_columns_at_most(int asked, int taken) => GridOf($"<table><tr><td colspan={asked}>a</table>").ColumnCount.Should().Be(taken);

    [Fact]
    public void A_column_past_those_there_may_be_is_not_kept()
    {
        var bench = new LayoutBench();

        GridIn(bench.BodyOf("<table><col span=3><col><tr><td>a</table>", new(bench, TableLimits.None with { MaxColumns = 3 }, CancellationToken.None))).Columns.Should().ContainSingle();
    }

    [Theory]
    [InlineData("empty-cells: hide", true)]
    [InlineData("empty-cells: show", false)]
    [InlineData("empty-cells: hide; border-collapse: collapse", false)]
    public void A_cell_with_nothing_in_it_is_hidden_where_it_is_asked(string style, bool isHidden)
    {
        var grid = GridOf($"<table style='{style}'><tr><td></td><td>a</td><td> </td></tr></table>");

        grid.Rows[0].Cells.Select(static cell => cell.IsHidden).Should().Equal(isHidden, false, isHidden);
    }

    [Fact]
    public void A_column_has_the_style_of_its_own_and_of_its_group()
    {
        var grid = GridOf("<table><colgroup style='width: 9px'><col span=2><col style='width: 1px'></colgroup><colgroup span=2></colgroup><col><tr><td>a</table>");

        grid.ColumnCount.Should().Be(6);
        grid.Columns.Select(static column => $"{column.Start}+{column.Count} of {column.Group?.Start}+{column.Group?.Count}").Should().Equal("0+2 of 0+3", "2+1 of 0+3", "3+2 of 3+2", "5+1 of 5+1");
        grid.ColumnAt(1).Should().Be(grid.Columns[0]);
        grid.ColumnAt(4).Should().Be(grid.Columns[2]);
        grid.ColumnAt(6).Should().BeNull();
    }

    /// <summary>One that is in no group, which HTML never gives.</summary>
    [Fact]
    public void A_column_may_be_of_a_table_alone()
    {
        var grid = GridOf("<s><p style='display: table-column' span=2></p><u>a</u></s>".Insert(0, Parts));

        grid.Columns.Select(static column => (column.Start, column.Count, column.Group)).Should().Equal((0, 1, null));
    }

    [Fact]
    public void Cells_that_share_a_border_have_half_of_it_each()
    {
        var grid = GridOf("<table style='border-collapse: collapse; border: 2px solid'><tr><td style='border: 8px solid'><td style='border: 4px solid'><tr><td><td style='border-left: 6px hidden'></table>");

        grid.Rows.SelectMany(static row => row.Cells).Select(static cell => string.Join(' ', new[]
        {
            cell.Box.Style.Border.BorderTopWidth, cell.Box.Style.Border.BorderRightWidth, cell.Box.Style.Border.BorderBottomWidth, cell.Box.Style.Border.BorderLeftWidth,
        })).Should().Equal("4 4 4 4", "2 2 2 4", "4 0 1 1", "2 1 1 0");
    }

    private static string Write(string body) => BoxTree.Write(new LayoutBench().BodyOf(body).Content);

    private static TableGrid GridOf(string body) => GridIn(new LayoutBench().BodyOf(body));

    private static TableGrid GridIn(BlockBox body) => (TableGrid)((BlockBox)((BlockBox)body.Blocks!.Single()).Blocks!.Single()).Content.Value!;
}
