using System.Collections;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Text.Lines;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Where pages end, and what each is. They have room for five lines; what is expected is what each has of the elements with an <c>id</c>: where it is, and how high.</summary>
public sealed class PaginatorTests
{
    /// <summary>What is no image, no line and no box that is cut goes across pages (CSS Fragmentation 3, sections 4.1 and 5.3).</summary>
    [Theory]
    [InlineData("<div id=a style='height: 60px'></div><div id=b style='height: 60px'></div>", "a 0 60, b 60 40 | b 0 20")]
    [InlineData("<div id=a style='white-space: pre'>1\n2\n3\n4\n5\n6\n7</div>", "a 0 100 | a 0 40")]
    [InlineData("<div id=a style='padding: 10px; border: 5px solid'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 15 60, c 75 25 | a 0 50, c 0 35")]
    [InlineData("<div id=a style='padding-bottom: 50px'><div id=b style='height: 70px'></div></div><div id=c>x</div>", "a 0 100, b 0 70 | a 0 20, c 20 20")]
    [InlineData("<div id=a style='height: 250px'></div><div id=b>x</div>", "a 0 100 | a 0 100 | a 0 50, b 50 20")]
    [InlineData("<div id=a style='height: 130px'><div id=b style='height: 60px'></div></div><div id=c>x</div>", "a 0 100, b 0 60 | a 0 30, c 30 20")]
    [InlineData("<div id=a style='height: 30px'><div id=b style='height: 130px'></div></div><div id=c>x</div>", "a 0 30, b 0 100 | a 0 0, b 0 30, c 0 20")]
    [InlineData("<div id=a style='min-height: 130px'>x</div><div id=b>x</div>", "a 0 100 | a 0 30, b 30 20")]
    public void A_block_has_the_rest_of_the_page_and_goes_on_on_the_next(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>By one block, or by the first or the last in it, for what comes before it or after (sections 3.1 and 4.3). Where a side is asked for and the next page is the other, that one is blank.</summary>
    [Theory]
    [InlineData("<div id=a>x</div><div id=b style='break-before: page'>x</div>", "a 0 20 | b 0 20")]
    [InlineData("<div id=a style='break-after: always'>x</div><div id=b>x</div>", "a 0 20 | b 0 20")]
    [InlineData("<div id=a>x</div><div id=b style='page-break-before: always'>x</div>", "a 0 20 | b 0 20")]
    [InlineData("<div id=a>x</div><div id=b style='break-before: column'>x</div>", "a 0 20, b 20 20")]
    [InlineData("<div id=a>x</div><div id=b style='break-before: right'>x</div><div id=c style='break-before: left'>x</div><div id=d style='break-before: left'>x</div>", "a 0 20 | - | b 0 20 | c 0 20 | - | d 0 20")]
    [InlineData("<div id=a style='break-after: left'>x</div><div id=b style='break-before: right'>x</div>", "a 0 20 | - | b 0 20")]
    [InlineData("<div id=a style='break-after: right'>x</div><div id=b style='break-before: page'>x</div>", "a 0 20 | - | b 0 20")]
    [InlineData("<div id=a style='break-after: page'>x</div><div id=b style='break-before: avoid'>x</div>", "a 0 20 | b 0 20")]
    [InlineData("<div id=a style='break-before: page'>x</div>", "a 0 20")]
    [InlineData("<div id=a style='break-before: left'>x</div><div id=b style='break-before: right'>x</div>", "a 0 20 | b 0 20")]
    [InlineData("<div id=a>x</div><div id=b><div id=c><div id=d style='break-before: page'>x</div></div></div>", "a 0 20 | b 0 20, c 0 20, d 0 20")]
    [InlineData("<div id=a><div id=b style='break-after: page'>x</div></div><div id=c>x</div>", "a 0 20, b 0 20 | c 0 20")]
    [InlineData("<div id=a style='break-after: page'>x</div>", "a 0 20")]
    [InlineData("<div id=a>x</div><div id=b style='position: absolute; break-before: page'>x</div><div id=c>x</div>", "a 0 20, c 20 20, b 20 20")]
    [InlineData("<div id=a style='break-after: page'>x</div><div id=b style='position: absolute'>x</div><div id=c>x</div>", "a 0 20, b 20 20 | c 0 20")]
    public void A_page_ends_where_it_is_asked_to(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>What <c>avoid</c>, <c>orphans</c> and <c>widows</c> say holds as long as there is another place on the page (section 4.4).</summary>
    [Theory]
    [InlineData("<div id=a style='height: 50px'></div><div id=b style='height: 30px'></div><div id=c style='height: 30px; break-before: avoid'></div>", "a 0 50, b 50 30, c 80 20 | c 0 10")]
    [InlineData("<div id=a style='height: 50px'></div><div id=b style='height: 30px; break-after: avoid'></div><div id=c style='height: 30px'></div>", "a 0 50, b 50 30, c 80 20 | c 0 10")]
    [InlineData("<div id=a style='height: 50px'></div><div id=b style='break-inside: avoid'><div id=c style='height: 30px'></div><div id=d style='height: 30px'></div></div>", "a 0 50 | b 0 60, c 0 30, d 30 30")]
    [InlineData("<div id=a style='height: 50px'></div><div id=b style='break-inside: avoid-page'><div id=c style='height: 30px'></div><div id=d style='height: 30px'></div></div>", "a 0 50 | b 0 60, c 0 30, d 30 30")]
    [InlineData("<div id=a style='height: 50px'></div><div id=b style='break-inside: avoid-column'><div id=c style='height: 30px'></div><div id=d style='height: 30px'></div></div>", "a 0 50, b 50 50, c 50 30, d 80 20 | b 0 10, d 0 10")]
    [InlineData("<div id=a style='height: 70px'></div><div id=b style='white-space: pre; orphans: 2'>1\n2\n3</div>", "a 0 70 | b 0 60")]
    [InlineData("<div id=a style='height: 40px'></div><div id=b style='white-space: pre; widows: 2'>1\n2\n3\n4</div>", "a 0 40, b 40 60 | b 0 40")]
    [InlineData("<div id=a style='height: 40px'></div><div id=b style='white-space: pre; orphans: 2; widows: 2'>1\n2\n3</div>", "a 0 40, b 40 60")]
    [InlineData("<div id=b style='white-space: pre; orphans: 2; widows: 3'>1\n2\n3\n4\n5\n6</div>", "b 0 100 | b 0 60")]
    public void A_page_ends_at_the_last_place_where_nothing_is_asked_against_it(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>Those on both sides of the place come to nothing, and those after a break that was asked for stay (section 5.2).</summary>
    [Theory]
    [InlineData("<div id=a style='height: 80px'></div><div id=b style='margin-top: 30px'>x</div>", "a 0 80 | b 0 20")]
    [InlineData("<div id=a style='height: 90px; margin-bottom: 30px'></div><div id=b>x</div>", "a 0 90 | b 0 20")]
    [InlineData("<div id=a style='height: 90px; margin-bottom: 30px'></div><div id=b style='break-before: page; margin-top: 15px'>x</div>", "a 0 90 | b 15 20")]
    [InlineData("<div id=a style='margin-top: 15px'>x</div>", "a 15 20")]
    [InlineData("<div id=a style='margin-top: 230px'>x</div>", " | a 0 20")]
    public void Margins_end_where_the_page_does_unless_it_was_asked_to_end(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>As <c>box-decoration-break</c> has it (section 5.4).</summary>
    [Theory]
    [InlineData("<div id=a style='padding-top: 230px'>x</div>", "a 0 100 | a 0 100 | a 0 50")]
    [InlineData("<div id=a style='white-space: pre; padding: 10px; box-decoration-break: clone'>1\n2\n3\n4\n5\n6\n7</div><div id=b>x</div>", "a 0 100 | a 0 80, b 80 20")]
    [InlineData("<div id=a style='padding: 60px 0; box-decoration-break: clone'>x</div><div id=b>x</div>", "a 0 100 | a 0 40, b 40 20")]
    [InlineData("<div id=z style='height: 53px'></div><div id=a style='white-space: pre; padding: 24px 0; box-decoration-break: clone'>1\n2\n3</div>", "z 0 53 | a 0 100 | a 0 68")]
    public void Padding_and_borders_are_cut_where_the_page_ends_or_go_around_each_part(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>A line that none of the pages to come has room for is cut on the first of them: none is left with nothing.</summary>
    [Theory]
    [InlineData(10, "", "a 0 100 | a 0 10 | a 0 10")]
    [InlineData(25, "padding: 5px 0; box-decoration-break: clone", "a 0 100 | a 0 25 | a 0 25 | a 0 25 | a 0 15")]
    public void A_line_higher_than_the_pages_after_the_first_is_cut(double height, string style, string pages) =>
        new PageBench { HeightOf = page => page.Number == 1 ? 100 : height }.SayAll($"<div id=a style='white-space: pre; {style}'>1\n2\n3\n4\n5\n6</div>").Should().Be(pages);

    /// <summary>A line that a marker moves down by more than a page is cut by some of it on each: none is left with nothing, and the document ends.</summary>
    [Theory]
    [InlineData("padding-top: 10px")]
    [InlineData("padding-top: 10px; box-decoration-break: clone")]
    public void A_line_under_a_marker_higher_than_pages_comes_to_an_end(string style) =>
        new PageBench().PagesOf($"<div data-marker='line-height: 300px' style='display: list-item; list-style-type: decimal; {style}'>x</div>").Should().HaveCount(16);

    /// <summary>The page ends before all the blocks that start where a margin in them puts them, wherever they were before it.</summary>
    [Theory]
    [InlineData("<div id=a style='margin-top: 10px'><div id=e style='margin-top: 30px'></div><img id=g style='display: block; height: 80px'></div>", " | a 0 80, e 0 0, g 0 80")]
    [InlineData("<div id=a style='margin-top: 10px'><div id=b><div id=e style='margin-top: 30px'></div><img id=g style='display: block; height: 80px'></div></div>", " | a 0 80, b 0 80, e 0 0, g 0 80")]
    [InlineData("<div id=f style='break-inside: avoid; padding-bottom: 60px'><div id=c style='height: 20px'><div id=e style='margin-top: 30px'></div></div></div>", " | f 0 80, c 0 20, e 0 0")]
    [InlineData("<div id=f style='break-inside: avoid; padding-bottom: 60px'><div id=c style='height: 20px'><div id=e style='margin-bottom: 30px'></div></div></div>", " | f 0 80, c 0 20, e 0 0")]
    [InlineData("<div id=a style='margin-top: 30px; display: flow-root'><img id=g style='display: block; height: 80px'></div>", " | a 0 80, g 0 80")]
    public void A_page_ends_before_the_blocks_that_a_margin_in_them_moves(string body, string pages)
    {
        var bench = new PageBench();

        bench.SayAll(body).Should().Be(pages);
        bench.Findings.Should().BeEmpty();
    }

    /// <summary>The marker of a list item with no line is what that of the one around it stands on, and moves it down as a line would be.</summary>
    [Fact]
    public void A_marker_with_no_line_is_moved_down_by_that_of_the_list_item_around() =>
        PageBench.Say("<div data-marker='line-height: 80px' style='display: list-item; list-style-type: decimal'><div id=a data-marker='line-height: 30px' style='display: list-item; list-style-type: decimal; min-height: 110px'></div></div>")
            .Should().Be("a 25 75 | a 0 35");

    /// <summary>A page lower than what a marker moves the one in it by has both, and the next what is left.</summary>
    [Fact]
    public void A_marker_on_a_page_lower_than_it_is_not_on_the_next() =>
        new PageBench { HeightOf = _ => 7 }.SayAll("<div id=o data-marker='line-height: 80px' style='display: list-item; list-style-type: decimal'><div id=a data-marker='line-height: 30px' style='display: list-item; list-style-type: decimal'></div></div>")
            .Should().Be("o 0 7, a 25 0" + string.Concat(Enumerable.Repeat(" | o 0 7, a 0 7", 4)) + " | o 0 2, a 0 2");

    /// <summary>What is after a line whose letters stand under its end is not moved by a marker that does not stand on it.</summary>
    [Fact]
    public void A_line_lower_than_its_letters_leaves_what_is_after_where_it_is() =>
        PageBench.Say("<div style='box-decoration-break: clone; padding-bottom: 70px'><div id=l data-marker='line-height: 80px' style='display: list-item; list-style-type: decimal; font-size: 10px; line-height: 3px'>a</div></div><div id=z style='line-height: 10px'>x</div>").Should().Be("l 0 0 | l 0 30 | l 0 30 | l 0 20, z 90 10");

    /// <summary>A list item: its marker has lines of some height.</summary>
    private static string Item(string id, int marker, string style = "") =>
        $"<div id={id} data-marker='line-height: {marker}px' style='display: list-item; list-style-type: decimal; {style}'>";

    /// <summary>What a marker moves down is what is in its list item: the page ends where it did for what is above.</summary>
    [Fact]
    public void A_marker_moves_nothing_of_what_is_above_it()
    {
        PageBench.Say(Item("a", 260, "padding-top: 10px") + Item("b", 30) + "</div></div><div id=z>z</div>").Should().Be("a 0 100 | a 0 100, b 115 0 | a 0 30, b 0 30, z 30 20");
        PageBench.Say(Item("a", 60, "padding-top: 90px") + Item("b", 30)).Should().Be("a 0 100 | a 0 45, b 15 30");
        PageBench.Say(Item("a", 95, "margin-top: 10px") + "<div id=x style='display: flow-root'></div><div id=e></div></div>").Should().Be(" | a 0 95, x 0 0, e 0 0");
    }

    /// <summary>What is cut, or goes on, may be under the end of a page lower than the one before: it has its next part on one after, and each once.</summary>
    [Theory]
    [InlineData("padding-top: 10px; line-height: 80px", "<div style='padding-top: 5px'>x</div>", 600)]
    [InlineData("padding-top: 10px; line-height: 80px", "x", 300)]
    public void What_goes_on_under_the_end_of_a_lower_page_comes_to_an_end(string style, string body, int marker)
    {
        var pages = new PageBench { HeightOf = page => page.Number % 2 == 1 ? 50 : 10 }.PagesOf(Item("a", marker, style) + body + "</div>");

        pages.Count.Should().BeLessThan(200);
        var cuts = CutsOf(pages.Select(page => page.Root!.Value.Fragment)).Select(cut => cut.Height.Pixels).ToList();
        cuts.Should().AllSatisfy(height => height.Should().BeGreaterThanOrEqualTo(0));
        cuts.Sum().Should().Be(80);

        static IEnumerable<CutFragment> CutsOf(IEnumerable<Fragment> fragments) =>
            fragments.SelectMany(fragment => fragment is CutFragment cut ? [cut] : CutsOf(fragment.Children.Select(child => child.Fragment)));
    }

    /// <summary>A page that is lower than the one before ends where it has to, and none is left with nothing.</summary>
    [Fact]
    public void A_page_lower_than_the_one_before_ends_where_it_is_full()
    {
        Say("x<br>y<div id=a style='padding-top: 10px'>x<br>y<div id=b style='overflow: hidden; height: 5px'>", findings: 0).Should().Be(" | a 0 10 | a 0 45, b 40 5");
        Say(Item("a", 260) + "<div id=b style='padding-top: 10px'>" + Item("c", 95, "margin-top: -10px") + "<div id=d></div>", findings: 1)
            .Should().Be("a 0 50, b 82.5 0, c 82.5 0, d 82.5 0 | a 0 10, b 0 10, c 10 0 | a 0 50, b 0 50, c 0 50 | a 0 10, b 0 10, c 0 10 | a 0 35, b 0 35, c 0 35");
        Say(Item("a", 30) + "<div id=b style='padding-top: 10px; box-decoration-break: clone'><div id=c style='display: flow-root'>" + Item("d", 600, "margin-top: 10px") + Item("e", 95, "margin-top: -10px"), findings: 1)
            .Should().StartWith("a 0 50, b 0 50, c 10 40 | a 0 10, b 0 10, c 0 10, d 0 10, e 252.5 0 | ");
        Say(Item("a", 30) + "</div>" + Item("b", 260, "padding-top: 10px; box-decoration-break: clone") + Item("c", 600, "margin-top: -10px; height: 130px") + Item("d", 260, "height: 0; margin-top: 10px"), findings: 0)
            .Should().StartWith("a 0 30 | b 0 10 | b 0 50, c 10 40, d 180 0 | ");

        static string Say(string body, int findings)
        {
            var bench = new PageBench { HeightOf = page => page.Number % 2 == 1 ? 50 : 10 };
            var pages = bench.SayAll(body);
            bench.Findings.Should().HaveCount(findings);

            return pages;
        }
    }

    /// <summary>Padding that takes the whole of a page, above what is left of a line that a marker moves, is on one page and not on all.</summary>
    [Theory]
    [InlineData(600, "margin-top: -120px; padding-top: 100px", 100, 16)]
    [InlineData(200, "margin-top: -20px; padding-top: 7px", 7, 16)]
    public void Padding_as_high_as_a_page_above_a_cut_line_is_on_one_page(int marker, string style, double height, int pages) =>
        new PageBench { HeightOf = _ => height }.PagesOf(Item("a", marker, style) + "l0<br>").Should().HaveCount(pages);

    /// <summary>What a negative margin puts on the page is there, though the block it is in starts under the end.</summary>
    [Fact]
    public void A_block_under_the_end_may_hold_what_is_on_the_page() =>
        PageBench.Say("<div id=f style='margin-top: 120px; display: flow-root; height: 50px'><img id=g style='display: block; height: 30px; margin-top: -100px'></div>").Should().Be("f 120 0, g 20 30 | f 0 50");

    /// <summary>No page ends before what a page before has a part of, nor before what the page has something of.</summary>
    [Fact]
    public void A_page_does_not_end_before_what_is_under_way()
    {
        PageBench.Say("<div id=x style='display: flow-root'></div>" + Item("f", 85, "margin-top: 10px; padding-top: 10px") + "<div id=c style='height: 20px'></div></div>").Should().Be("x 0 0, f 10 90 | f 0 85, c 0 20");
        new PageBench().PagesOf(Item("a", 600) + Item("b", 260, "height: 0") + "</div>" + Item("c", 600, "padding-top: 10px") + "<div style='height: 30px'>").Should().HaveCount(8);
    }

    /// <summary>A line may be lower than its letters, and what is left of it on a page have no baseline for the marker to stand on.</summary>
    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void A_line_lower_than_its_letters_under_a_high_marker_comes_to_an_end(int height) =>
        new PageBench().PagesOf($"<div style='box-decoration-break: clone; padding-bottom: 70px'><div data-marker='line-height: 80px' style='display: list-item; list-style-type: decimal; font-size: 10px; line-height: {height}px'>a</div></div>").Should().HaveCountLessThan(12);

    /// <summary>A page that has room for more than the one a block starts on has what is left of it, and no more.</summary>
    [Fact]
    public void A_block_cut_to_a_height_goes_on_where_it_stopped_on_a_page_that_is_higher() =>
        new PageBench { HeightOf = page => page.Number == 1 ? 60 : 100 }
            .SayAll("<div id=z>x</div><div id=a style='max-height: 80px; overflow: hidden'><div id=b style='height: 30px'></div><div id=c style='height: 30px'></div><div id=d style='height: 40px'></div></div><div id=e>x</div>")
            .Should().Be("z 0 20, a 20 40, b 20 30, c 50 10 | a 0 40, c 0 20, d 20 40, e 40 20");

    [Theory]
    [InlineData("height: 150px", "1 10 10 1 | 1 10 10 1")]
    [InlineData("padding: 46px 0; border: 0; margin-top: 10px", "0 46 0 0 | 0 46 46 0 | 0 46 46 0 | 0 46 46 0")]
    [InlineData("min-height: 150px", "1 10 10 1 | 1 10 10 1")]
    [InlineData("height: 150px; box-decoration-break: slice", "1 10 0 0 | 0 0 10 1")]
    public void Each_part_has_the_border_and_the_padding_that_are_its_own(string style, string edges)
    {
        var pages = new PageBench().PagesOf($"<div style='padding: 10px; border: 1px solid; box-decoration-break: clone; {style}'>x</div>");

        string.Join(" | ", pages.Select(page => EdgesOf((BoxFragment)page.Root!.Value.Fragment.Children[0].Fragment.Children[0].Fragment))).Should().Be(edges);

        static string EdgesOf(BoxFragment part) => $"{part.Border.Top.Pixels} {part.Padding.Top.Pixels} {part.Padding.Bottom.Pixels} {part.Border.Bottom.Pixels}";
    }

    /// <summary>It is between no two blocks: what they ask of the place between them holds.</summary>
    [Theory]
    [InlineData("<div id=z style='height: 40px'></div><div id=a style='break-after: avoid'>x</div><div style='position: absolute; height: 0'></div><div style='position: absolute; height: 0'></div><div id=b style='height: 50px; overflow: hidden'></div>", "z 0 40 | a 0 20, b 20 50")]
    [InlineData("<div id=z style='height: 40px'></div><div id=a>x</div><div style='position: absolute; height: 0'></div><div id=b style='height: 50px; overflow: hidden'></div>", "z 0 40, a 40 20 | b 0 50")]
    [InlineData("<div id=z style='height: 40px'></div><div><div id=a style='break-after: avoid'>x</div><div style='position: absolute; height: 0'></div></div><div id=b style='height: 50px; overflow: hidden'></div>", "z 0 40 | a 0 20, b 20 50")]
    [InlineData("<div id=a style='page: a'>x</div><div style='position: absolute; height: 0'></div><div id=b style='page: b'>x</div>", "a 0 20 | b 0 20")]
    public void What_is_out_of_the_flow_changes_nothing_of_where_pages_end(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>One that is as high as what it holds is as any block (section 4.1).</summary>
    [Theory]
    [InlineData("<div id=z>x</div><div id=a style='height: 90px; overflow: hidden'></div>", "z 0 20 | a 0 90")]
    [InlineData("<div id=a style='overflow: hidden'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20")]
    [InlineData("<div id=a style='height: 100%; overflow: hidden'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20")]
    [InlineData("<div id=a style='height: calc(50% + 1px); overflow: auto'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20")]
    [InlineData("<div style='height: 99px'><div id=z style='height: 50px'></div><div id=a style='height: calc(50% + 11px); overflow: auto'></div></div>", "z 0 50 | a 0 60.5")]
    [InlineData("<div id=z style='height: 50px'></div><div id=a style='width: 60px; aspect-ratio: 1; overflow: hidden'></div>", "z 0 50 | a 0 60")]
    [InlineData("<div id=z>x</div><div id=a style='max-height: 25px; overflow: hidden; white-space: pre'>1\n2\n3\n4\n5\n6\n7\n8</div><div id=c>x</div>", "z 0 20, a 20 25, c 45 20")]
    [InlineData("<div id=z>x</div><div id=a style='width: 50px; aspect-ratio: 1; overflow: clip; white-space: pre'>1\n2\n3\n4\n5\n6</div>", "z 0 20, a 20 80 | a 0 40")]
    [InlineData("<div id=z style='height: 50px'></div><div style='width: 80px; aspect-ratio: 1'><div id=a style='height: 75%; overflow: hidden; white-space: pre'>1\n2\n3</div></div>", "z 0 50 | a 0 60")]
    [InlineData("<div id=a style='max-height: 50px; overflow: hidden'><div id=b style='page: q; height: 30px'></div></div><div id=c>x</div>", "a 0 30, b 0 30 | c 0 20")]
    [InlineData("<div id=a style='max-height: 125px; overflow: hidden'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20")]
    public void What_is_cut_to_its_height_goes_whole_on_a_page(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary><c>orphans</c> and <c>widows</c> are left aside first, then one <c>avoid</c> rather than two (section 4.4).</summary>
    [Theory]
    [InlineData("<div id=a style='break-inside: avoid'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20", "c")]
    [InlineData("<div id=z>x</div><div id=a style='break-inside: avoid'><div id=b style='height: 60px'></div><div id=c style='height: 60px'></div></div>", "z 0 20 | a 0 100, b 0 60, c 60 40 | a 0 20, c 0 20", "c")]
    [InlineData("<div id=b style='white-space: pre; orphans: 4; widows: 4'>1\n2\n3\n4\n5\n6</div>", "b 0 100 | b 0 20", "b")]
    [InlineData("<div id=b style='white-space: pre; orphans: 9; widows: 9; break-inside: avoid'>1\n2\n3\n4\n5\n6</div>", "b 0 100 | b 0 20", "b")]
    [InlineData("<div style='break-inside: avoid'><div id=a style='height: 60px'></div><div style='break-inside: avoid'><div id=b style='height: 30px'></div><div id=c style='height: 30px'></div></div></div>", "a 0 60 | b 0 30, c 30 30", "div")]
    public void A_page_that_has_no_such_place_ends_against_the_least_and_says_so(string body, string pages, string element)
    {
        var bench = new PageBench();

        bench.SayAll(body).Should().Be(pages);
        var finding = bench.Findings.Should().ContainSingle().Subject;
        (finding.Code, finding.Location!.Source, finding.Count).Should().Be((PdfDiagnosticCode.LayoutBreakRuleRelaxed, element, 1));
    }

    /// <summary>However many pages it takes, each of which has a part of it (section 4.1).</summary>
    [Theory]
    [InlineData("<div id=a style='height: 250px; overflow: hidden'></div><div id=b>x</div>", "a 0 250 | a -100 250 | a -200 250, b 50 20", "a")]
    [InlineData("<div id=z>x</div><img id=a style='display: block; height: 250px; width: 9px'><div id=b>x</div>", "z 0 20 | a 0 250 | a -100 250 | a -200 250, b 50 20", "a")]
    [InlineData("<div id=a style='line-height: 250px'>x</div><div id=b>x</div>", "a 0 100 | a 0 100 | a 0 50, b 50 20", "a")]
    [InlineData("<div id=a><img style='height: 200px; width: 9px'><br>x</div>", "a 0 100 | a 0 100 | a 0 20", "a")]
    [InlineData("<div id=a style='white-space: pre'><img style='height: 190px; width: 9px'>\n2\n3</div>", "a 0 100 | a 0 100 | a 0 40", "a")]
    [InlineData("<div id=z style='padding: 20px 0; box-decoration-break: clone'><img id=a style='display: block; height: 70px; width: 9px'></div>", "z 0 100, a 20 70 | z 0 50, a -40 70", "a")]
    [InlineData("<div id=z style='padding: 20px 0; box-decoration-break: clone'><div><img id=a style='display: block; height: 70px; width: 9px'></div></div>", "z 0 100, a 20 70 | z 0 50, a -40 70", "a")]
    [InlineData("<div id=z style='margin: 8px'><img id=a style='display: block; height: 250px; width: 9px'></div>", "z 8 92, a 8 250 | z 0 100, a -92 250 | z 0 58, a -192 250", "a")]
    public void What_no_page_has_room_for_is_cut_and_said_once(string body, string pages, string element)
    {
        var bench = new PageBench();

        bench.SayAll(body).Should().Be(pages);
        var finding = bench.Findings.Should().ContainSingle().Subject;
        (finding.Code, finding.Location!.Source, finding.Count).Should().Be((PdfDiagnosticCode.LayoutMonolithicOverflow, element, 1));
    }

    /// <summary>What just fits is on the page, and what has just no room is not (CSS Fragmentation 3, section 4.4).</summary>
    [Theory]
    [InlineData("<div id=a style='padding-top: 100px'></div>", "a 0 100")]
    [InlineData("<div id=a style='margin-top: 100px; padding: 5px'>x</div>", " | a 0 30")]
    [InlineData("<div id=a style='margin-top: 100px; height: 10px'></div>", " | a 0 10")]
    [InlineData("<div id=a style='padding-top: 90px'>x</div>", "a 0 100 | a 0 20")]
    [InlineData("<img id=a style='display: block; height: 100px'>", "a 0 100")]
    [InlineData("<img id=a style='display: block; height: 200px'>", "a 0 200 | a -100 200")]
    [InlineData("<img id=a style='display: block; margin-top: 100px; height: 150px'>", " | a 0 150 | a -100 150")]
    [InlineData("<img id=a style='display: block; margin-top: 100px; height: 1px'>", " | a 0 1")]
    [InlineData("<div id=z style='height: 100px'></div><img id=a style='display: block; height: 1px'>", "z 0 100 | a 0 1")]
    [InlineData("<div id=z style='padding-top: 10px'><img id=a style='display: block; height: 100px'></div>", "z 0 100 | z 0 100, a 0 100")]
    [InlineData("<div id=z style='height: 90px'></div><div id=a style='display: flow-root; margin-top: 20px; height: 0'></div>", "z 0 90 | a 0 0")]
    [InlineData("<div id=z>x</div><div id=a style='max-height: 100px; overflow: hidden; white-space: pre'>1\n2\n3\n4\n5\n6</div>", "z 0 20 | a 0 100")]
    [InlineData("<div id=z style='padding: 10px 0; box-decoration-break: clone'><div id=a style='max-height: 90px; overflow: hidden; white-space: pre'>1\n2\n3\n4\n5\n6</div></div>", "z 0 100, a 10 80 | z 0 30, a 10 10")]
    [InlineData("<div id=a style='padding: 49px 0 50px; height: 3px; box-decoration-break: clone'></div>", "a 0 100 | a 0 100 | a 0 100")]
    [InlineData("<div id=a style='padding: 10px 0; height: 165px; box-decoration-break: clone'></div>", "a 0 100 | a 0 100 | a 0 25")]
    [InlineData("<div id=a style='white-space: pre; padding: 10px 0 15px; box-decoration-break: clone'>1\n2\n3\n4\n5</div>", "a 0 100 | a 0 65")]
    [InlineData("<div id=a style='padding: 50px 0; height: 130px; box-decoration-break: clone'></div>", "a 0 100 | a 0 100 | a 0 30")]
    [InlineData("<div style='padding: 10px 0; box-decoration-break: clone'><div id=a style='padding: 42px 0; height: 80px; box-decoration-break: clone'></div></div>", "a 10 80 | a 10 80 | a 10 4")]
    [InlineData("<div style='padding-top: 10px'><div id=a style='padding: 70px 0 25px; height: 10px; box-decoration-break: clone'></div></div>", "a 10 90 | a 0 85")]
    [InlineData("<div id=z>x</div><div data-marker='line-height: 200px' style='display: list-item; list-style-type: decimal'><div id=a style='height: 1px; line-height: 1px; overflow: hidden'>x</div></div>", "z 0 20 | a 0 1 | ")]
    [InlineData("<div id=a style='height: 99.5px; overflow: hidden'></div><img id=g style='display: block; height: 1px'><div id=z>z</div>", "a 0 99.5 | g 0 1, z 1 20")]
    [InlineData("<div id=p style='height: 20px'><div id=a style='height: 99.5px; overflow: hidden'></div><img id=g style='display: block; height: 1px'></div>", "p 0 20, a 0 99.5 | p 0 0, g 0 1")]
    public void What_just_fits_is_on_the_page(string body, string pages) => PageBench.Say(body).Should().Be(pages);

    /// <summary>A margin above the document that takes a page does so once, whatever asks for another page.</summary>
    [Theory]
    [InlineData("margin-top: 100px")]
    [InlineData("margin-top: 130px")]
    public void A_page_that_the_margin_of_the_document_takes_has_nothing(string style) =>
        new PageBench().SayAll("<div id=a>x</div><div id=b style='break-before: page'>x</div>", $"style='{style}'").Should().Be("- | a 0 20 | b 0 20");

    /// <summary>What a place costs is told for four blocks that are to stay whole, one in the other, and no more.</summary>
    [Fact]
    public void Blocks_to_stay_whole_are_told_apart_up_to_four()
    {
        var body = string.Concat(Enumerable.Range(1, 6).Select(level => $"<div style='break-inside: avoid'><div id=l{level} style='height: 10px'></div>"));

        PageBench.Say(body + "<div id=z style='height: 100px; overflow: hidden'></div>").Should().Be("l1 0 10 | l2 0 10 | l3 0 10 | l4 0 10, l5 10 10, l6 20 10 | z 0 100");
    }

    /// <summary>As many as fill a page are as many as <c>widows</c> can have, were it more than can be counted.</summary>
    [Theory]
    [InlineData("<div id=z style='height: 60px'></div><div id=a style='white-space: pre; widows: 6'>1\n2\n3\n4\n5\n6\n7</div>", "z 0 60, a 60 40 | a 0 100 | a 0 20", 1)]
    [InlineData("<div id=a style='white-space: pre; widows: 2147483647'>1\n2\n3\n4\n5\n6\n7\n8\n9\n10\n11\n12</div>", "a 0 100 | a 0 100 | a 0 40", 1)]
    public void Lines_that_fill_a_page_are_enough_for_widows(string body, string pages, int relaxed)
    {
        var bench = new PageBench();

        bench.SayAll(body).Should().Be(pages);
        bench.Findings.Sum(finding => finding.Count).Should().Be(relaxed);
    }

    /// <summary>What may not be cut has no break in it, and asks for none around.</summary>
    [Fact]
    public void What_is_in_a_block_put_whole_asks_nothing_of_pages() =>
        PageBench.Say("<div id=z>x</div><div id=a style='height: 60px; overflow: hidden'><div id=b style='break-before: page'>x</div></div>").Should().Be("z 0 20, a 20 60, b 20 20");

    /// <summary>What a page puts off, and what is read ahead of it, is of no more than a few pages: each line is laid out a few times, whatever asks for more.</summary>
    [Theory]
    [InlineData(40, "break-inside: avoid", "line-height: 0", 7)]
    [InlineData(0, "", "box-decoration-break: clone; padding-top: 90px; widows: 1000000; line-height: 1px", 3)]
    [InlineData(0, "", "widows: 1000000; orphans: 1000000; line-height: 1px", 3)]
    [InlineData(0, "", "widows: 1", 1.25)]
    public void Lines_are_laid_out_a_few_times_whatever_is_asked(int depth, string around, string style, double times)
    {
        const int Count = 1000;
        var bench = new PageBench();

        bench.PagesOf($"{string.Concat(Enumerable.Repeat($"<div style='{around}'><div style='height: 1px'></div>", depth))}<div style='white-space: pre; {style}'>{string.Concat(Enumerable.Repeat("a\n", Count))}</div><div style='height: 100px'></div>");

        bench.Lines.LaidOut.Should().BeInRange(Count, (int)(times * Count));
    }

    /// <summary>However many pages are before the line it stands on.</summary>
    [Fact]
    public void A_marker_is_laid_out_once()
    {
        var bench = new PageBench();

        bench.PagesOf("<div data-marker='white-space: pre' style='display: list-item; list-style-type: decimal'><div style='height: 5000px'></div>x</div>").Should().HaveCount(51);

        // And the line twice: it was tried on the page before.
        bench.Lines.LaidOut.Should().Be(3);
    }

    /// <summary>Each page is told what comes first on it: the blocks before that are out of the flow are not read again for each.</summary>
    [Fact]
    public void The_first_block_in_the_flow_is_looked_for_once()
    {
        var root = (BlockBox)new LayoutBench().Build(LayoutBench.Parse("<html style='padding-top: 5000px'><body style='position: absolute'>"))!;
        var one = ((BlockChildren)root.Content.Value!).Single();
        var read = 0;
        var bench = new PageBench();

        var around = new BlockBox(new LayoutBench().Build(LayoutBench.Parse(string.Empty))!.Style, root.Source, BlockKind.Flow, new BlockChildren(Blocks()));
        bench.Paginate(new BlockBox(root.Style, root.Source, root.Kind, new BlockChildren([around])), cancellationToken: TestContext.Current.CancellationToken).Should().HaveCount(50);

        read.Should().BeLessThanOrEqualTo(300);

        IEnumerable<Box> Blocks()
        {
            for (var index = 0; index < 100; index++)
            {
                read++;

                yield return one;
            }
        }
    }

    /// <summary>A side before all there is moves the first page to it, and no page is left blank before it (CSS Paged Media 3, section 3.3).</summary>
    [Theory]
    [InlineData("x", "", "Right")]
    [InlineData("<div style='break-before: left'>x</div>", "", "Left")]
    [InlineData("<div><div style='break-before: verso'>x</div></div>", "", "Left")]
    [InlineData("<div style='break-before: right'>x</div>", "", "Right")]
    [InlineData("x", "style='direction: rtl'", "Left")]
    [InlineData("<div style='break-before: recto'>x</div>", "style='direction: rtl'", "Left")]
    [InlineData("<div style='break-before: verso'>x</div>", "style='direction: rtl'", "Right")]
    [InlineData("<div style='break-before: right'>x</div>", "style='direction: rtl'", "Right")]
    public void The_first_page_is_on_the_side_that_is_asked_for(string body, string html, string side) =>
        new PageBench().PagesOf(body, html).Should().ContainSingle().Which.Traits.Side.ToString().Should().Be(side);

    [Theory]
    [InlineData("recto", "a 0 20 | - | b 0 20")]
    [InlineData("verso", "a 0 20 | b 0 20")]
    [InlineData("left", "a 0 20 | - | b 0 20")]
    [InlineData("right", "a 0 20 | b 0 20")]
    public void A_document_read_from_right_to_left_has_its_first_page_on_the_left(string side, string pages) =>
        PageBench.Say($"<div id=a>x</div><div id=b style='break-before: {side}'>x</div>", "style='direction: rtl'").Should().Be(pages);

    /// <summary>The name of each page, that of what comes first on it; a page ends between two blocks where it changes (CSS Paged Media 3, section 8.1).</summary>
    [Theory]
    [InlineData("<p>x</p>", "")]
    [InlineData("<p style='page: a'>x</p>", "a")]
    [InlineData("<div><p style='page: a'>x</p></div>", "a")]
    [InlineData("<div style='page: a'><p>x</p></div><p>x</p>", "a | ")]
    [InlineData("<p style='page: a'>x</p><p style='page: b'>x</p><p style='page: b'>x</p>", "a | b")]
    [InlineData("<div><p>x</p><p style='page: a'>x</p></div><p style='page: a'>x</p>", " | a")]
    [InlineData("<div style='page: a'><p>x</p><p style='page: b'>x</p><p>x</p></div>", "a | b | a")]
    [InlineData("<div style='page: a'><p style='page: auto'>x</p></div>", "a")]
    [InlineData("<div style='page: a; height: 250px'></div>", "a | a | a")]
    [InlineData("<p style='page: a'>x</p><p style='page: b; position: absolute'>x</p><p style='page: a'>x</p>", "a")]
    [InlineData("<p>x</p><p style='break-before: right; page: a'>x</p>", " | a | a")]
    [InlineData("<img style='page: a; display: block; height: 250px; width: 10px'>", "a | a | a")]
    public void A_page_has_the_name_of_what_comes_first_on_it(string body, string names) =>
        string.Join(" | ", new PageBench().PagesOf(body).Select(page => page.Traits.Name)).Should().Be(names);

    /// <summary>What has the name of a page and asks for a break starts a group, whatever the group before is; groups are in one another (CSS GCPM 3, section 3.2).</summary>
    [Theory]
    [InlineData("<p style='page: a'>x</p>", "")]
    [InlineData("<p style='break-before: page'>x</p>", "")]
    [InlineData("<div style='page: a; break-after: page; height: 150px'></div><div style='page: a; break-after: page; height: 150px'></div>", "a1 | a2 | a1 | a2")]
    [InlineData("<div style='page: a; break-before: page'><p>x</p><div style='page: b; break-before: page; height: 150px'></div><p>x</p></div>", "a1 | a2 b1 | a3 b2 | a4")]
    [InlineData("<p>x</p><div style='page: a; break-before: right; height: 150px'></div>", " |  | a1 | a2")]
    [InlineData("<div style='page: a; break-before: page'><p>x</p><p style='break-before: right'>x</p></div>", "a1 | a2 | a3")]
    [InlineData("<img style='page: a; break-before: page; display: block; height: 250px; width: 10px'>", "a1 | a2 | a3")]
    public void A_page_has_its_place_in_each_group_it_is_in(string body, string groups) =>
        string.Join(" | ", new PageBench().PagesOf(body).Select(page => string.Join(' ', page.Traits.Groups.Select(group => $"{group.Name}{group.Place}")))).Should().Be(groups);

    [Fact]
    public void Each_of_two_chapters_has_a_first_page()
    {
        var first = new CssPageSelector(string.Empty, CssPageSides.None, [new CssPagePlace(new CssNth(0, 1), "chapter")], default);

        new PageBench().PagesOf("<p>x</p><div style='page: chapter; break-before: page; height: 150px'></div><div style='page: chapter; break-before: page; height: 150px'></div>")
            .Where(page => page.Traits.Matches(first)).Select(page => page.Traits.Number).Should().Equal(2, 4);
    }

    /// <summary>A page that a break leaves blank has the name of what comes after it, and is in none of its groups.</summary>
    [Fact]
    public void A_blank_page_has_a_number_and_a_side()
    {
        var pages = new PageBench().PagesOf("<p>x</p><p style='page: a; break-before: right'>x</p>").ConvertAll(page => page.Traits with { Groups = [] });

        pages.Select(page => (page.Name, page.Number, page.Side, page.IsBlank)).Should().Equal(
            (string.Empty, 1, PageSide.Right, false), ("a", 2, PageSide.Left, true), ("a", 3, PageSide.Right, false));
    }

    /// <summary>Lines and blocks go by the width of the page they are on (CSS Fragmentation 3, section 5.1).</summary>
    [Fact]
    public void A_block_is_as_wide_as_each_page_lets_it_be() =>
        new PageBench { WidthOf = page => 100 * page.Number, HeightOf = page => 30 + (10 * page.Number) }.PagesOf("<div id=a style='height: 120px; padding-left: 10%; border: 1px solid'></div>")
            .SelectMany(page => PageBench.PlacesIn(page.Root!.Value)).Select(place => (place.Part.Width.Pixels, place.Part.Height.Pixels, place.Part.Padding.Left.Pixels))
            .Should().Equal((100, 40, 10), (200, 50, 20), (300, 32, 30));

    /// <summary>A marker stands beside the first line of its item, on the page that has it, and comes once.</summary>
    [Theory]
    [InlineData("<div id=a style='height: 90px'></div><div id=b data-marker='' style='display: list-item; list-style-type: decimal; white-space: pre'>1\n2\n3\n4\n5\n6</div>", " | 0 | ")]
    [InlineData("<div data-marker='line-height: 40px' style='display: list-item; list-style-type: decimal; white-space: pre'>1\n2\n3\n4\n5</div>", "0 | ")]
    [InlineData("<div data-marker='' style='display: list-item; list-style-type: decimal; height: 150px'></div>", "0 | ")]
    public void A_marker_is_on_the_page_of_the_line_it_stands_beside(string body, string tops) =>
        string.Join(" | ", new PageBench().PagesOf(body).Select(page => string.Join(' ', MarkersIn(page.Root!.Value)))).Should().Be(tops);

    [Fact]
    public void A_document_ends_at_the_most_pages_there_may_be()
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapPages(3)).Build());

        bench.SayAll("<div><div id=a style='height: 300px'></div></div>").Should().Be("a 0 100 | a 0 100 | a 0 100");
        bench.Findings.Should().BeEmpty();

        bench.SayAll("<div><div id=a style='height: 301px'></div></div>").Should().Be("a 0 100 | a 0 100 | a 0 100");
        var finding = bench.Findings.Should().ContainSingle().Subject;
        (finding.Code, finding.Severity, finding.Location!.Source).Should().Be((PdfDiagnosticCode.LimitPages, PdfDiagnosticSeverity.Warning, "a"));
        finding.Message.Should().Contain("PdfRenderLimits.MaxPages");
    }

    /// <summary>A blank page is a page. What is said to be left out is what would have come next.</summary>
    [Fact]
    public void A_page_left_blank_counts()
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapPages(2)).Build());

        bench.SayAll("<div id=a>x</div><div id=b style='break-before: right'>x</div>").Should().Be("a 0 20 | -");
        bench.Findings.Should().ContainSingle().Which.Location!.Source.Should().Be("b");
    }

    [Fact]
    public void A_document_that_starts_past_the_most_pages_is_left_out_from_its_root()
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapPages(1)).Build());

        bench.Paginate(new LayoutBench().Build(LayoutBench.Parse("<html style='margin-top: 200px'>x"))!, cancellationToken: TestContext.Current.CancellationToken).Should().ContainSingle().Which.Root.Should().BeNull();
        bench.Findings.Should().ContainSingle().Which.Location!.Source.Should().Be("body");
    }

    [Fact]
    public void Too_many_pages_throw_where_it_is_asked_for() =>
        FluentActions.Invoking(() => new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapPages(2)).ThrowOnLimit().Build()).SayAll("<div style='height: 1000px'></div>"))
            .Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitPages);

    /// <summary>Whatever it is that never fits, each page has a part of it, and there are as many as there may be.</summary>
    [Theory]
    [InlineData("<div style='height: 1e9px'></div>", 100)]
    [InlineData("<div style='height: 1e9px; overflow: hidden'></div>", 100)]
    [InlineData("<div style='line-height: 1e9px'>x</div>", 100)]
    [InlineData("<div style='padding-top: 1e9px'>x</div>", 100)]
    [InlineData("<div style='padding-bottom: 1e9px'>x</div>", 100)]
    [InlineData("<div style='border-top: 1e9px solid; box-decoration-break: clone'>x</div>", 100)]
    [InlineData("<div style='padding: 49px 0; box-decoration-break: clone; height: 1e9px'></div>", 100)]
    [InlineData("<div style='padding: 50px 0; box-decoration-break: clone; height: 1e9px'></div>", 100)]
    [InlineData("<div data-marker='line-height: 1e9px' style='display: list-item; list-style-type: decimal; height: 1e9px; box-decoration-break: clone; padding: 10px'>x</div>", 100)]
    [InlineData("<div style='break-inside: avoid; orphans: 1000000; widows: 1000000; height: 1e9px'>x</div>", 100)]
    [InlineData("<div style='height: 10px; margin-bottom: 1e9px'></div><div>x</div>", 100)]
    [InlineData("<div style='height: 1e9px'></div>", 0.001)]
    [InlineData("<div style='height: 1e9px; overflow: hidden'></div>", 1)]
    [InlineData("<div style='line-height: 1e9px'>x</div>", 1)]
    public void What_never_fits_goes_on_to_the_most_pages_there_may_be(string body, double height)
    {
        var bench = new PageBench(options: PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapPages(500)).Build()) { HeightOf = _ => height };

        var pages = bench.PagesOf(body);

        pages.Count.Should().BeOneOf(2, 500);
        bench.Findings.Any(finding => finding.Code == PdfDiagnosticCode.LimitPages).Should().Be(pages.Count == 500);
        pages.TrueForAll(page => page.Root is not null).Should().BeTrue();
    }

    [Fact]
    public void A_pagination_is_canceled()
    {
        using var source = new CancellationTokenSource();
        var root = new LayoutBench().Build(LayoutBench.Parse(string.Concat(Enumerable.Repeat("<div style='height: 1px'></div>", 20_000))))!;

        FluentActions.Invoking(() =>
        {
            foreach (var page in new PageBench().Paginate(root, cancellationToken: source.Token))
            {
                page.Traits.Number.Should().BeLessThan(60);
                source.Cancel();
            }
        }).Should().Throw<OperationCanceledException>();
    }

    /// <summary>They are gone through on a stack of their own, and each page goes through them once.</summary>
    [Fact]
    public void Blocks_go_across_pages_however_deep_they_are()
    {
        const int Depth = 20_000;
        var root = new LayoutBench(PdfRenderOptions.CreateBuilder().Limit(limits => limits.CapBoxDepth(Depth * 2)).Build())
            .Build(LayoutBench.Parse("<body style='margin: 0; padding-top: 10px'>" + new StringBuilder().Insert(0, "<div>", Depth) + "<p id=a style='height: 250px'></p>"))!;

        var pages = new PageBench().Paginate(root, cancellationToken: TestContext.Current.CancellationToken).Select(page => PageBench.Say(page)).ToList();

        pages.Should().Equal("a 26 74", "a 0 100", "a 0 76");
    }

    /// <summary>The direction of <c>body</c> is that of the document (CSS Writing Modes 3, section 8).</summary>
    [Fact]
    public void The_body_says_which_way_a_document_is_read()
    {
        var root = new LayoutBench().Build(LayoutBench.Parse("<body style='direction: rtl'>x"))!;

        new PageBench().Paginate(root, cancellationToken: TestContext.Current.CancellationToken).Single().Traits.Side.Should().Be(PageSide.Left);
    }

    /// <summary>Boxes are made when a page comes to them, and let go with it, as what was laid out on it is.</summary>
    [Fact]
    public void Nothing_is_kept_of_the_pages_before()
    {
        var model = (BlockBox)new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start))!;
        List<WeakReference> boxes = [], parts = [];
        var count = 0;

        foreach (var page in new PageBench().Paginate(new BlockBox(model.Style, model.Source, BlockKind.Root, new BlockChildren(Made())), cancellationToken: TestContext.Current.CancellationToken))
        {
            parts.Add(new WeakReference(page.Root!.Value.Fragment));

            if (++count % 100 == 0)
            {
                GC.Collect();
                (parts.Count(part => part.IsAlive), boxes.Count(box => box.IsAlive)).Should().Match<(int Parts, int Boxes)>(alive => alive.Parts <= 2 && alive.Boxes <= 12);
            }
        }

        count.Should().Be(1000);

        IEnumerable<Box> Made()
        {
            while (boxes.Count < 5000)
            {
                var box = new BlockBox(model.Style, model.Source, BlockKind.Flow, new InlineContent(model.Style, "a", [new InlineText(0, 1, model.Style, model.Source)], around: null));
                boxes.Add(new WeakReference(box));
                yield return box;
            }
        }
    }

    /// <summary>Where a page ends is looked up among what is in the text, and not gone through to: each page would read all that is before it.</summary>
    [Fact]
    public void A_text_that_goes_on_for_pages_is_not_read_from_its_start_at_each()
    {
        const int Lines = 2_000;
        var bench = new PageBench();
        using var lines = new LineBench();
        var body = new LayoutBench().BodyOf(string.Concat(Enumerable.Repeat("<b>a</b><br>", Lines)));
        var content = (InlineContent)body.Content.Value!;
        var items = new CountedItems(content.Items);
        var box = new BlockBox(body.Style, body.Source, BlockKind.Flow, new InlineContent(content.Style, content.Text, items, around: null));
        var guard = new LimitGuard(PdfRenderOptions.Default, new RenderFindings(0));
        static HtmlLocation Locate(IElement element) => new(element.LocalName, 1, 1);

        var pages = new Paginator(new BlockLayout(lines.Lines, CancellationToken.None), bench, new BreakReport(new RenderFindings(0), Locate), guard, Locate, new FixedBoxes()).Paginate(box).Count();

        pages.Should().BeGreaterThan(Lines / 10);
        (items.Read / items.Count).Should().BeLessThan(50);
    }

    private static IEnumerable<double> MarkersIn(PlacedFragment placed, double top = 0)
    {
        top += placed.Top.Pixels;

        return placed.Fragment is BoxFragment { Box.Source.Part: CssPseudoElement.Marker } ? [top] : placed.Fragment.Children.SelectMany(child => MarkersIn(child, top));
    }

    /// <summary>Counts how many times one of its items is read.</summary>
    private sealed class CountedItems(IReadOnlyList<InlineItem> items) : IReadOnlyList<InlineItem>
    {
        public int Read { get; private set; }

        public int Count => items.Count;

        public InlineItem this[int index]
        {
            get
            {
                Read++;
                return items[index];
            }
        }

        public IEnumerator<InlineItem> GetEnumerator()
        {
            for (var index = 0; index < items.Count; index++)
            {
                yield return this[index];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
