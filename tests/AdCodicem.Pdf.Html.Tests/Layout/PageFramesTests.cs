using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;
using AdCodicem.Pdf.Html.Tests.Text.Lines;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>
/// What is around the content of each page, on a sheet of 400 by 300 CSS pixels with margins of 50: letters are 10 wide, and lines 20 high.
/// </summary>
public sealed class PageFramesTests
{
    private const string Sheet = "size: 400px 300px; margin: 50px; font-size: 10px; line-height: 20px;";

    private static List<PageFrame> FramesOf(string rules, string body = "x", IInlineLayout? lines = null, string page = "")
    {
        var sheets = new PageStyleBench($"@page {{ {Sheet} {page} {rules} }}").Pages;
        var document = new LayoutBench();
        var html = LayoutBench.Parse($"<!doctype html><html><body style=\"margin: 0; font-size: 10px; line-height: 20px\">{body}");
        var root = document.Build(html)!;
        var blocks = new BlockLayout(lines ?? new PlainLines(), TestContext.Current.CancellationToken);
        var totals = document.Totals();
        var frames = new PageFrames(_ => sheets, document.MarginContents(totals), totals, blocks, document, new BoxSource(html, string.Empty));

        return [.. new PageBench().Paginate(root, cancellationToken: TestContext.Current.CancellationToken).Select(laid => frames.Of(laid with { Sheet = sheets.Of(laid.Traits) }))];
    }

    /// <summary>Writes where each box is on the sheet, then where its lines are.</summary>
    private static string Say(IEnumerable<MarginFragment> margins) => string.Join(", ", margins.Select(margin => $"{margin.Box} {Write(margin.Placed, default, default, isBox: true)}"));

    private static string Write(PlacedFragment placed, LayoutUnit left, LayoutUnit top, bool isBox)
    {
        (left, top) = (left + placed.Left, top + placed.Top);
        var said = new StringBuilder();

        if (isBox || placed.Fragment is LineFragment)
        {
            said.Append(CultureInfo.InvariantCulture, $"{(isBox ? string.Empty : " / ")}{left.Pixels:0.##} {top.Pixels:0.##} {placed.Fragment.Width.Pixels:0.##} {placed.Fragment.Height.Pixels:0.##}");
        }

        foreach (var child in placed.Fragment.Children)
        {
            said.Append(Write(child, left, top, isBox: false));
        }

        foreach (var aside in (placed.Fragment as BoxFragment)?.Asides ?? [])
        {
            said.Append(CultureInfo.InvariantCulture, $" + {Write(aside.Placed!.Value, left, top, isBox: true)}");
        }

        return said.ToString();
    }

    /// <summary>Their sizes come from their lines, which are where <c>vertical-align</c> has them: in the middle but for the boxes at either end of a side (section 6.2).</summary>
    [Theory]
    [InlineData("@top-left { content: 'aaa' }", "TopLeft 50 0 300 50 / 50 15 300 20")]
    [InlineData("@top-left { content: 'aaa' } @top-right { content: 'a' }", "TopLeft 50 0 225 50 / 50 15 225 20, TopRight 275 0 75 50 / 275 15 75 20")]
    [InlineData("@top-center { content: 'a'; vertical-align: top }", "TopCenter 50 0 300 50 / 50 0 300 20")]
    [InlineData("@bottom-center { content: 'a'; vertical-align: bottom }", "BottomCenter 50 250 300 50 / 50 280 300 20")]
    [InlineData("@bottom-center { content: 'a'; vertical-align: baseline }", "BottomCenter 50 250 300 50 / 50 250 300 20")]
    [InlineData("@left-top { content: 'a' } @left-bottom { content: 'a' }", "LeftBottom 0 150 50 100 / 0 230 50 20, LeftTop 0 50 50 100 / 0 50 50 20")]
    [InlineData("@top-left-corner { content: 'a' }", "TopLeftCorner 0 0 50 50 / 0 15 50 20")]
    [InlineData("@top-left { content: 'a'; padding: 4px; border: 2px solid; margin: 3px }", "TopLeft 53 3 294 44 / 59 15 282 20")]
    [InlineData("@top-left { content: 'a\\A b\\A c'; white-space: pre }", "TopLeft 50 0 300 50 / 50 -5 300 20 / 50 15 300 20 / 50 35 300 20")]
    [InlineData("@top-left { content: '' }", "TopLeft 50 0 300 50")]
    [InlineData("@top-left { content: none }", "")]
    public void Each_box_has_its_lines_at_their_place(string rules, string expected) => Say(FramesOf(rules).Single().Over).Should().Be(expected);

    /// <summary>A running element is in its box as it would be in a block of its own: as wide as it, unless it says otherwise.</summary>
    [Theory]
    [InlineData("", "TopLeft 50 0 300 50 / 50 15 300 20")]
    [InlineData("width: 100px; margin: 0 0 10px auto", "TopLeft 50 0 300 50 / 250 10 100 20")]
    [InlineData("padding: 10px", "TopLeft 50 0 300 50 / 60 15 280 20")]
    public void A_running_element_is_laid_out_in_its_box(string style, string expected) =>
        Say(FramesOf("@top-left { content: element(h) }", $"<div style='position: running(h); {style}'>A</div>x").Single().Over).Should().Be(expected);

    /// <summary>It contains what is in it: a float makes it as high as it is, and a box with a place of its own is placed from its sides.</summary>
    [Theory]
    [InlineData("float: right; width: 30px; height: 40px", "TopLeft 50 0 300 50 / 50 5 270 20 + 320 5 30 40")]
    [InlineData("position: absolute; right: 5px; bottom: 0; width: 30px; height: 10px", "TopLeft 50 0 300 50 / 50 15 300 20 + 315 25 30 10")]
    public void What_is_out_of_the_flow_of_a_running_element_is_in_its_box(string style, string expected) =>
        Say(FramesOf("@top-left { content: element(h) }", $"<div style='position: running(h)'><b style='{style}'></b>A</div>x").Single().Over).Should().Be(expected);

    /// <summary>Those with a level less than nothing are under the document; the others are over it, by their levels, then clockwise (section 3.1).</summary>
    [Fact]
    public void Boxes_are_drawn_by_their_levels()
    {
        var frame = FramesOf("@bottom-left { content: 'a'; z-index: -1 } @top-left { content: 'a'; z-index: 2 } @top-right { content: 'a' } @right-top { content: 'a'; z-index: 0 } @left-top { content: 'a'; z-index: -3 }").Single();

        frame.Under.Select(margin => margin.Box).Should().Equal(PageMarginBox.LeftTop, PageMarginBox.BottomLeft);
        frame.Over.Select(margin => margin.Box).Should().Equal(PageMarginBox.TopRight, PageMarginBox.RightTop, PageMarginBox.TopLeft);
    }

    [Theory]
    [InlineData("overflow: hidden", true)]
    [InlineData("overflow-x: clip", true)]
    [InlineData("overflow-y: clip", true)]
    [InlineData("", false)]
    public void What_goes_out_of_a_box_is_cut_where_it_says_so(string style, bool isCut)
    {
        var margin = FramesOf($"@top-left {{ content: 'a'; {style} }}").Single().Over.Single();

        ((BlockBox)((BoxFragment)margin.Placed.Fragment).Box).IsClipped.Should().Be(isCut);
    }

    [Fact]
    public void The_page_has_its_own_style()
    {
        var frame = FramesOf(string.Empty, page: "background-color: red; border: 1px solid").Single();

        frame.Context.ValueOf("background-color").Should().Be("rgb(255, 0, 0)");
        frame.Over.Should().BeEmpty();
    }

    /// <summary>The counters of a page are written as letters in what runs, and make its lines as letters do.</summary>
    [Fact]
    public void The_counters_of_a_page_are_part_of_the_lines()
    {
        using var bench = new LineBench();
        var body = """
            <div style="position: running(h)">no <b data-before="content: counter(page) '-' counter(page, lower-roman)"></b> of<ul><li data-marker="content: counter(page) '. '">x <i style="display: inline-block">y <b data-before="content: counter(page)"></b></i> z</ul><table><tr><td rowspan=2>t <b data-before="content: counter(page)"></b><td>u<tr><td>v</table></div>
            <div style="break-after: page">x</div><div>x</div>
            """;

        var pages = FramesOf("@top-left { content: element(h) }", body, bench.Lines);

        pages.Select(page => LineBench.TextsOf(page.Over.Single().Placed)).Should().BeEquivalentTo(
            new string[][] { ["no 1-i of", "1. ", "x # z", "y 1", "t 1", "u", "v"], ["no 2-ii of", "2. ", "x # z", "y 2", "t 2", "u", "v"] }, options => options.WithStrictOrdering());
    }
}
