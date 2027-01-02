using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Tests.Boxes;
using AngleSharp.Html.Parser;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Where blocks go. <c>ChromiumLayoutRefereeTests</c> holds many more to what a browser says.</summary>
public class BlockLayoutTests
{
    [Theory]
    [InlineData("<p id=a>x</p><p id=b>y</p>", "a 0 16 800 20, b 0 52 800 20")]
    [InlineData("<div id=a style='margin: 20px 0'><p id=b style='margin: 30px 0'>x</p></div><p id=c style='margin: 10px 0'>y</p>", "a 0 30 800 20, b 0 30 800 20, c 0 80 800 20")]
    [InlineData("<div id=a style='padding: 1px 0'><p id=b>x</p></div>", "a 0 0 800 54, b 0 17 800 20")]
    [InlineData("<div id=a style='overflow: hidden'><p id=b>x</p></div>", "a 0 0 800 52, b 0 16 800 20")]
    [InlineData("<p id=a style='margin-bottom: 40px'>x</p><p id=b style='margin-top: -25px'>y</p>", "a 0 16 800 20, b 0 51 800 20")]
    [InlineData("<p id=a>x</p><div id=b style='margin: 30px 0 50px'></div><p id=c>y</p>", "a 0 16 800 20, b 0 66 800 0, c 0 86 800 20")]
    [InlineData("<div id=a style='display: flow-root'><div id=b style='margin: -20px 0 -30px'></div></div>", "a 0 0 800 0, b 0 -20 800 0")]
    public void Margins_that_touch_are_one(string body, string expected) => LayoutBench.Say(body).Should().Be(expected);

    [Theory]
    [InlineData("height: 60px", "a 0 40 800 60, b 0 40 800 20, c 0 116 800 20")]
    [InlineData("min-height: 60px", "a 0 40 800 60, b 0 40 800 20, c 0 116 800 20")]
    [InlineData("min-height: 10px", "a 0 40 800 20, b 0 40 800 20, c 0 130 800 20")]
    [InlineData("max-height: 10px", "a 0 40 800 10, b 0 40 800 20, c 0 66 800 20")]
    [InlineData("aspect-ratio: 20", "a 0 40 800 40, b 0 40 800 20, c 0 96 800 20")]
    public void A_height_that_is_not_that_of_the_content_keeps_the_last_margin_in(string style, string expected) =>
        LayoutBench.Say($"<div id=a style='{style}'><p id=b style='margin: 40px 0 70px'>x</p></div><p id=c>y</p>").Should().Be(expected);

    /// <summary>A place is a count of 64ths of a pixel, cut and not rounded: three thirds of a width, worked out or not, fit in it.</summary>
    [Theory]
    [InlineData("10.03px", "10.02")]
    [InlineData("calc(10.03px)", "10.02")]
    [InlineData("calc(100px / 3)", "33.33")]
    [InlineData("calc(100% / 3)", "266.66")]
    [InlineData("33.33333333%", "266.66")]
    public void What_is_worked_out_has_the_place_of_what_is_written(string width, string expected) =>
        LayoutBench.Say($"<div id=a style='width: {width}'></div>").Should().Be($"a 0 0 {expected} 0");

    [Theory]
    [InlineData("width: 50%", 400, 20)]
    [InlineData("width: 50%; padding: 10px; border: 1px solid", 422, 42)]
    [InlineData("width: 50%; padding: 10px; border: 1px solid; box-sizing: border-box", 400, 42)]
    [InlineData("width: 5px; padding: 10px; box-sizing: border-box", 20, 40)]
    [InlineData("width: fit-content", 48, 20)]
    [InlineData("width: fit-content; padding: 0 5px", 58, 20)]
    [InlineData("width: max-content; max-width: 30px", 30, 20)]
    [InlineData("width: min-content; min-width: 90px", 90, 20)]
    [InlineData("width: fit-content(30px)", 48, 20)]
    [InlineData("width: fit-content(50%)", 48, 20)]
    [InlineData("width: 10px; min-width: max-content", 48, 20)]
    [InlineData("width: 10px; min-width: 20px; max-width: 15px", 20, 20)]
    [InlineData("width: calc(50% + 10px)", 410, 20)]
    [InlineData("height: 50%", 800, 20)]
    [InlineData("height: calc(50% + 1px)", 800, 20)]
    [InlineData("min-height: 50%; max-height: 50%", 800, 20)]
    [InlineData("height: 100px; max-height: 50px; min-height: 70px", 800, 70)]
    [InlineData("height: 10px; padding: 10px; box-sizing: border-box", 800, 20)]
    [InlineData("width: 100px; aspect-ratio: 2", 100, 50)]
    [InlineData("width: 100px; aspect-ratio: 4 / 2", 100, 50)]
    [InlineData("width: 100px; aspect-ratio: 20", 100, 20)]
    [InlineData("width: 100px; aspect-ratio: 20; min-height: 0", 100, 5)]
    [InlineData("width: 100px; aspect-ratio: 20; overflow: hidden", 100, 5)]
    [InlineData("width: 100px; aspect-ratio: 0", 100, 20)]
    [InlineData("width: 100px; aspect-ratio: 1 / 0", 100, 20)]
    [InlineData("width: 100px; aspect-ratio: 1 / 0; overflow: hidden", 100, 20)]
    [InlineData("width: 100px; aspect-ratio: auto", 100, 20)]
    [InlineData("width: 100px; padding: 10px; aspect-ratio: 2; box-sizing: border-box", 100, 50)]
    [InlineData("width: 100px; padding: 10px; aspect-ratio: auto 2; box-sizing: border-box", 100, 60)]
    [InlineData("width: 100px; padding: 10px; aspect-ratio: 2 auto", 120, 70)]
    [InlineData("height: 50px; aspect-ratio: 2", 100, 50)]
    [InlineData("height: 20px; aspect-ratio: 1", 48, 20)]
    [InlineData("height: 20px; aspect-ratio: 1; overflow: hidden", 20, 20)]
    [InlineData("height: 20px; aspect-ratio: 1; overflow: clip", 48, 20)]
    [InlineData("height: 50px; padding: 10px; aspect-ratio: 2; box-sizing: border-box", 100, 50)]
    [InlineData("height: 50px; padding: 10px; aspect-ratio: auto 2; box-sizing: border-box", 80, 50)]
    [InlineData("height: 20px; aspect-ratio: 1; max-width: 30px", 30, 20)]
    [InlineData("height: 50px; max-height: 30px; aspect-ratio: 2", 60, 30)]
    [InlineData("max-height: 30px; aspect-ratio: 2", 60, 30)]
    [InlineData("min-height: 500px; aspect-ratio: 2", 1000, 500)]
    [InlineData("width: max-content; height: 50px; aspect-ratio: 2", 100, 50)]
    public void A_block_is_as_large_as_its_style_says(string style, double width, double height)
    {
        var place = new LayoutBench().PlacesIn($"{LayoutBench.Start}<div style='font-size: 16px; {style}'>abc</div>").Single();

        (place.Width, place.Height).Should().Be((width, height));
    }

    [Theory]
    [InlineData("<div id=a style='width: fit-content'><div id=b style='aspect-ratio: 1; min-width: 50%; height: 20px'><div style='width: 90px'></div></div></div>", "a 0 0 20 20, b 0 0 20 20, div 0 0 90 0")]
    [InlineData("<div id=a style='width: fit-content; height: 60px'><div id=b style='max-height: 30%; aspect-ratio: 3'><div style='width: 100px'></div></div></div>", "a 0 0 54 60, b 0 0 54 18, div 0 0 100 0")]
    [InlineData("<div id=a style='width: fit-content; height: 60px'>a<b id=b style='display: inline-block; height: 50%; aspect-ratio: 2'></b></div>", "a 0 0 76 60, b 16 0 60 30")]
    [InlineData("<div id=a style='height: 100px'><div id=b style='height: 50%'></div></div>", "a 0 0 800 100, b 0 0 800 50")]
    [InlineData("<div id=a style='height: 100px; padding: 10px; box-sizing: border-box'><div id=b style='height: 50%'></div></div>", "a 0 0 800 100, b 10 10 780 40")]
    [InlineData("<div id=a style='height: 200px; max-height: 100px'><div id=b style='height: 50%'></div></div>", "a 0 0 800 100, b 0 0 800 50")]
    [InlineData("<div id=a style='min-height: 100px'><div id=b style='height: 50%'></div></div>", "a 0 0 800 100, b 0 0 800 0")]
    [InlineData("<div id=a style='height: 100px'><b>x<div id=b style='height: 50%'></div></b></div>", "a 0 0 800 100, b 0 20 800 50")]
    [InlineData("<div id=a style='height: 100px'>x<span><div id=b style='display: inline-block; height: 50%; width: 10px'></div></span><div></div></div>", "a 0 0 800 100, b 16 0 10 50, div 0 50 800 0")]
    public void Shares_of_a_height_are_of_one_that_is_known(string body, string expected) => LayoutBench.Say(body).Should().Be(expected);

    [Theory]
    [InlineData("", 300, "margin: 0 auto", 250)]
    [InlineData("", 300, "margin-left: auto", 500)]
    [InlineData("", 300, "margin: 0 auto 0 50px", 50)]
    [InlineData("", 900, "margin: 0 auto", 0)]
    [InlineData("", 300, "margin: 0 20px 0 10px", 10)]
    [InlineData("direction: rtl", 300, "margin: 0 20px 0 10px", 480)]
    [InlineData("direction: rtl", 900, "", -100)]
    [InlineData("direction: rtl", 300, "margin: 0 auto", 250)]
    public void A_block_is_where_its_margins_put_it(string around, int width, string style, double left) =>
        new LayoutBench().PlacesIn($"{LayoutBench.Start}<div style='{around}'><p style='{style}; width: {width}px'>x</p></div>")[1].Left.Should().Be(left);

    /// <summary>
    /// Margins and a width that do not come to the width of the block around go by the direction of that block (CSS 2.2, section 10.3.3), not by that of the inline
    /// box that is cut, as web-platform-tests' <c>block-in-inline-margins-001b.xht</c> says; Chromium 159 has it otherwise.
    /// </summary>
    [Fact]
    public void A_block_in_an_inline_box_goes_by_the_direction_of_the_block_around() =>
        LayoutBench.Say("<div id=a style='width: 100px'><b style='direction: rtl'><p id=b style='width: 50px; margin: 0'>x</p></b></div>").Should().Be("a 0 0 100 20, b 0 0 50 20");

    [Theory]
    [InlineData("<div id=a style='width: fit-content'><p id=b style='width: 120px; margin: 0 10px'></p><p id=c style='margin: 0'></p></div>", "a 0 0 140 0, b 10 0 120 0, c 0 0 140 0")]
    [InlineData("<div id=a style='width: fit-content'><p id=b style='width: 120px; margin: 0 -40px 0 0'></p></div>", "a 0 0 80 0, b 0 0 120 0")]
    [InlineData("<div id=a style='width: fit-content'><p id=b style='width: 10px; margin: 0 -40px 0 0'></p></div>", "a 0 0 0 0, b 0 0 10 0")]
    [InlineData("<div id=a style='width: fit-content'><p id=b style='width: 50%; padding: 0 10%; margin: 0'>x</p></div>", "a 0 0 16 20, b 0 0 11.19 20")]
    [InlineData("<div id=a style='width: fit-content'><p id=b style='width: fit-content(50%); margin: 0'>x</p></div>", "a 0 0 16 20, b 0 0 16 20")]
    [InlineData("<div id=a style='width: fit-content'><img id=b style='display: block'></div>", "a 0 0 0 0, b 0 0 0 0")]
    [InlineData("<div id=a><img id=b style='display: block; width: 30px; height: 20px; margin: 5px'></div><img id=c style='display: block'>", "a 0 5 800 20, b 5 5 30 20, c 0 30 0 0")]
    public void A_block_that_fits_its_content_is_as_wide_as_what_it_holds(string body, string expected) => LayoutBench.Say(body).Should().Be(expected);

    [Fact]
    public void A_box_in_a_line_has_its_margins_around_it() =>
        LayoutBench.Say("<div id=a>x<p id=b style='display: inline-block; width: 50%; margin: 5px 10px 15px 20px; padding: 1px'>y</p></div>").Should().Be("a 0 0 800 42, b 36 5 402 22");

    /// <summary>Boxes may be made when the layout comes to them: each is asked for once the one before is laid out, and no list of them is made.</summary>
    [Fact]
    public void Blocks_are_taken_one_at_a_time()
    {
        var model = (BlockBox)new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start))!;
        var (made, lines) = (0, new CountingLines());
        var box = new BlockBox(model.Style, model.Source, BlockKind.Root, new BlockChildren(Made()));

        LayoutBench.LayOut(box, lines).Fragment.Children.Should().HaveCount(100);
        made.Should().Be(100);

        IEnumerable<Box> Made()
        {
            while (made < 100)
            {
                lines.LaidOut.Should().Be(made++);
                yield return new BlockBox(model.Style, model.Source, BlockKind.Flow, new InlineContent(model.Style, "a", [new InlineText(0, 1, model.Style, model.Source)], around: null));
            }
        }
    }

    /// <summary>Each box that fits its content asks for the widths of all that is in it: with no memory of it, the cost would double at each of these levels.</summary>
    [Fact]
    public void A_content_is_measured_once_however_many_boxes_fit_it()
    {
        var lines = new PlainLines();
        var html = LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, "<div style='width: fit-content; min-width: min-content; max-width: max-content'>", 200) + "a");

        LayoutBench.LayOut(new LayoutBench().Build(html)!, lines);

        lines.Measured.Should().Be(1);
    }

    /// <summary>A height that comes of a width is known as a box is laid out, not before: what is a share of it is measured again, and no more than that.</summary>
    [Fact]
    public void A_content_is_measured_twice_where_the_height_around_it_is_known_late()
    {
        var lines = new PlainLines();
        var html = LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, "<div style='width: fit-content; aspect-ratio: 1'><div style='width: fit-content; height: 100%'>", 50) + "a");

        LayoutBench.LayOut(new LayoutBench().Build(html)!, lines);

        lines.Measured.Should().Be(2);
    }

    /// <summary>A padding that is a share of a width is known once that width is: where the height has it in, each box around gives another to what is in it.</summary>
    [Fact]
    public void A_content_is_measured_eight_times_at_most()
    {
        Measured(3).Should().Be(3);
        Measured(200).Should().Be(8);

        static int Measured(int depth)
        {
            var lines = new PlainLines();
            var html = LayoutBench.Parse(LayoutBench.Start + "<div style='height: 100000px'>"
                + new StringBuilder().Insert(0, "<div style='width: fit-content; height: 100%; box-sizing: border-box; padding-top: 1%'>", depth) + "a");

            LayoutBench.LayOut(new LayoutBench().Build(html)!, lines);

            return lines.Measured;
        }
    }

    /// <summary>A box in a line that is less than nothing wide takes from what is beside it.</summary>
    [Fact]
    public void A_box_with_margins_under_its_width_contributes_less_than_nothing() =>
        LayoutBench.Say("<div id=a style='width: max-content'>ab<b id=b style='display: inline-block; margin-left: -10px'></b></div>").Should().Be("a 0 0 22 20, b 22 0 0 0");

    /// <summary>Blocks that cut an inline box are beside the lines around them, as if that box were not there (CSS 2.2, section 9.2.1.1): what comes next goes up with the last of them.</summary>
    [Theory]
    [InlineData("<b>", "</b>")]
    [InlineData("", "")]
    public void Blocks_in_an_inline_box_are_laid_out_as_without_it(string start, string end) =>
        LayoutBench.Say($"{start}<div id=a style='height: 2px'></div><div id=b style='height: 14px; margin-top: -20px'></div>{end}<div id=c style='height: 5px'></div>")
            .Should().Be("a 0 0 800 2, b 0 -18 800 14, c 0 -4 800 5");

    [Theory]
    [InlineData("")]
    [InlineData("width: fit-content")]
    public void Blocks_nested_deeper_than_the_stack_of_a_thread_are_laid_out(string style)
    {
        var box = NestedIn(100_000, $"<section style='{style}'>");
        var height = 0d;

        BoxBuilderTests.OnSmallStack(() => height = LayoutBench.LayOut(box).Fragment.Height.Pixels);

        height.Should().Be(20);
    }

    /// <summary>Were a thread taken where a stack ends, each of the boxes side by side there would start its own.</summary>
    [Fact]
    public void Blocks_are_all_laid_out_on_one_thread_however_deep_and_whatever_the_stack_of_the_caller()
    {
        var box = NestedIn(600, "<section style='width: fit-content'><p>a</p>");
        var lines = new ThreadsOfLines();

        BoxBuilderTests.OnSmallStack(() => new BlockLayout(lines, TestContext.Current.CancellationToken).LayOut(box, LayoutBench.Page));

        lines.Threads.Should().ContainSingle();
    }

    [Theory]
    [InlineData("")]
    [InlineData("width: fit-content")]
    public void A_layout_that_is_cancelled_stops(string style)
    {
        var box = new LayoutBench().Build(LayoutBench.Parse($"{LayoutBench.Start}<div style='{style}'>{new StringBuilder().Insert(0, "<p>", 5_000)}"))!;

        FluentActions.Invoking(() => new BlockLayout(new PlainLines(), new CancellationToken(canceled: true)).LayOut(box, LayoutBench.Page)).Should().Throw<OperationCanceledException>();
        FluentActions.Invoking(() => new BlockLayout(new PlainLines(), new CancellationToken(canceled: true)).ContributionOf(box, height: null)).Should().Throw<OperationCanceledException>();
    }

    [Theory]
    [InlineData("width: 1e30px; height: 1e30px; padding: 1e30px; margin: 1e30px; border: 1e30px solid")]
    [InlineData("width: fit-content; margin: -1e30px; aspect-ratio: 1e30; height: 1e30px")]
    [InlineData("width: fit-content; padding: 1e30%; aspect-ratio: 1e-30; min-height: 1e30%; font-size: 1e30px")]
    public void Lengths_past_what_a_layout_holds_stay_at_its_ends(string style) =>
        LayoutBench.Say($"<div style='{style}'>a<div style='{style}'>b</div></div><div style='{style}'></div>").Should().NotBeEmpty();

    /// <summary>However margins collapse, blocks in a flow of their own go down by what the largest and the smallest of those that touch come to, and none overlaps another where no margin is negative.</summary>
    [Fact]
    public void Blocks_follow_each_other() => Prop.ForAll<byte[]>(margins =>
    {
        var body = string.Concat(margins.Select((margin, index) => $"<p id=p{index} style='margin: {margin % 50}px 0 {margin / 5}px; height: {(margin % 3 == 0 ? 0 : 10)}px'></p>"));
        var places = new LayoutBench().PlacesIn($"{LayoutBench.Start}<div style='display: flow-root'>{body}</div>");
        var (end, pending) = (0d, 0d);

        foreach (var (margin, place) in margins.Zip(places.Skip(1)))
        {
            pending = Math.Max(pending, margin % 50);
            place.Top.Should().Be(end + pending);

            if (margin % 3 != 0)
            {
                (end, pending) = (place.Top + 10, 0);
            }

            pending = Math.Max(pending, margin / 5);
        }

        places[0].Height.Should().Be(end + pending);
    }).QuickCheckThrowOnFailure();

    private sealed class CountingLines : IInlineLayout
    {
        public int LaidOut { get; private set; }

        public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes) => default;

        public IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, BlockLayout boxes)
        {
            LaidOut++;

            return [];
        }
    }

    private static Box NestedIn(int levels, string level)
    {
        var body = new StringBuilder(LayoutBench.Start).Insert(LayoutBench.Start.Length, level, levels).Append('a').ToString();

        return new LayoutBench().Build(new HtmlParser(new HtmlParserOptions { MaximumDepth = int.MaxValue }).ParseDocument(body).DocumentElement)!;
    }

    /// <summary>Notes the threads that lines are asked on.</summary>
    private sealed class ThreadsOfLines : IInlineLayout
    {
        private readonly PlainLines _lines = new();

        public HashSet<int> Threads { get; } = [];

        public IntrinsicSizes Measure(InlineContent content, LayoutUnit? height, BlockLayout boxes)
        {
            Threads.Add(Environment.CurrentManagedThreadId);

            return _lines.Measure(content, height, boxes);
        }

        public IEnumerable<PlacedLine> LayOut(InlineContent content, InlinePlace from, ContainingBlock around, BlockLayout boxes)
        {
            Threads.Add(Environment.CurrentManagedThreadId);

            return _lines.LayOut(content, from, around, boxes);
        }
    }

    /// <summary>A marker is beside the border of its list item, on the side the text starts, and stands on the line that comes first in it.</summary>
    [Theory]
    [InlineData("<li>x</li>", "0 20 at -32 0, 32 20")]
    [InlineData("<li style='padding: 5px 7px; border: 1px solid'>x</li>", "0 32 at -32 6, 32 20")]
    [InlineData("<li style='direction: rtl; width: 100px'>x</li>", "0 20 at 100 0, 32 20")]
    [InlineData("<li style='direction: rtl; width: 100px; padding: 5px'>x</li>", "0 30 at 110 5, 32 20")]
    [InlineData("<li><p style='margin: 10px 0'>x</p></li>", "0 20 at -32 0, 32 20")]
    [InlineData("<li><div style='height: 5px'></div><div style='padding: 3px'>x</div></li>", "0 31 at -32 8, 32 20")]
    [InlineData("<li></li>", "0 20 at -32 0, 32 20")]
    [InlineData("<li style='height: 5px'></li>", "0 5 at -32 0, 32 20")]
    [InlineData("<li><div style='height: 5px'></div></li>", "0 20 at -32 0, 32 20")]
    [InlineData("<li><div style='height: 50px'></div></li>", "0 50 at -32 0, 32 20")]
    [InlineData("<li data-marker='line-height: 40px'>x</li>", "0 30 at -32 0, 32 40")]
    [InlineData("<li data-marker='line-height: 40px'><div style='height: 4px'></div>x</li>", "0 30 at -32 0, 32 40")]
    [InlineData("<li data-marker='line-height: 40px'><div style='height: 15px'></div>x</li>", "0 35 at -32 5, 32 40")]
    [InlineData("<li data-marker='line-height: 10px'>x</li>", "0 20 at -32 5, 32 10")]
    [InlineData("<li data-marker='content: none'>x</li>", "0 20 alone")]
    [InlineData("<li style='padding-top: 30px'><div style='margin-top: -10px'>x</div></li>", "0 40 at -32 20, 32 20")]
    [InlineData("<li style='padding-top: 30px' data-marker='line-height: 30px'><div style='margin-top: -20px'>x</div></li>", "0 35 at -32 10, 32 30")]
    [InlineData("<li style='padding: 1px 0'><div style='height: 5px; margin-bottom: 20px'></div></li>", "0 27 at -32 1, 32 20")]
    public void A_marker_is_beside_its_list_item_on_its_first_line(string item, string expected)
    {
        var list = LayoutBench.LayOut(new LayoutBench().BodyOf($"<ul style='margin: 0; padding: 0'>{item}</ul>")).Fragment.Children.Single();
        var (_, top, placed) = ((Fragment)list.Fragment).Children.Single();
        var fragment = (BoxFragment)placed;
        var marker = fragment.Children.FirstOrDefault(child => child.Fragment is BoxFragment { Box: BlockBox box } && box == ((BlockBox)fragment.Box).Marker);

        $"{(list.Top + top).Pixels} {fragment.Height.Pixels} {(marker.Fragment is { } beside ? $"at {marker.Left.Pixels} {marker.Top.Pixels}, {beside.Width.Pixels} {beside.Height.Pixels}" : "alone")}".Should().Be(expected);
    }

    /// <summary>What comes after a list item is under it, however high its marker is; and the line in it is the first of the one around.</summary>
    [Fact]
    public void A_marker_higher_than_its_line_moves_what_is_in_the_item_down() =>
        LayoutBench.Say("<ul style='margin: 0; padding: 0'><li id=a data-marker='line-height: 40px'><div id=b>x</div><div id=c>y</div></li><li id=d>z</li></ul>")
            .Should().Be("ul 0 0 800 70, a 0 0 800 50, b 0 10 800 20, c 0 30 800 20, d 0 50 800 20");

    [Fact]
    public void Markers_of_lists_that_start_together_stand_on_one_line() =>
        LayoutBench.Say("<ul style='margin: 0; padding: 0'><li id=a><ul style='margin: 0; padding: 0'><li id=b data-marker='line-height: 40px'><div id=c>x</div></li></ul></li></ul>")
            .Should().Be("ul 0 0 800 30, a 0 0 800 30, ul 0 0 800 30, b 0 0 800 30, c 0 10 800 20");
}
