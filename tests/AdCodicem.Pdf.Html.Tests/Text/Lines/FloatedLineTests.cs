using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Text.Lines;
using AdCodicem.Pdf.Tests;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>The lines that floats are beside, and what is out of the flow among their words; where Chromium has them is in <see cref="LineBoxTests"/>.</summary>
public sealed class FloatedLineTests
{
    private const string Mono = "font: 20px/20px 'Liberation Mono'";

    private static string Float(int width, int height, string more = "") => $"<i id=f style='float: left; width: {width}px; height: {height}px; {more}'></i>";

    [Theory]
    [InlineData("aaa bbb", "a 20 0", "… 32 0")]
    [InlineData("a<i id=a style='position: absolute'></i>aa bbb<i id=b style='position: absolute'></i>", "a 44 0", "b 44 0", "a 20 0", "… 32 0")]
    public void A_mark_is_where_the_room_beside_a_float_ends(string text, params string[] expected) =>
        PlacesOf($"<div style=\"width: 44px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; {Mono}\">{Float(20, 300)}{text}</div>")
            .Order(StringComparer.Ordinal).Should().Equal(((string[])["f 0 0", .. expected]).Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("aaa bbb ccc", "aaa 20 0", "… 56 0")]
    [InlineData("aaa<br><i id=g style='float: left; width: 5px; height: 5px'></i>", "g 20 20", "aaa 20 0")]
    [InlineData("aaa <i id=g style='float: left; width: 80px; height: 5px'></i>", "g 0 30", "aaa 20 0")]
    public void The_last_line_there_may_be_has_what_comes_after_the_text(string text, params string[] expected) =>
        PlacesOf($"<div style=\"width: 80px; line-clamp: 1; {Mono}\">{Float(20, 30)}{text}</div>").Should().Equal(["f 0 0", .. expected]);

    /// <summary>Of letters that are read from the right, the first to be out of what is shown are the leftmost.</summary>
    [Fact]
    public void A_box_out_of_the_flow_in_what_is_not_shown_is_at_the_end_of_the_line() =>
        PlacesOf($"<div dir=rtl style=\"width: 48px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; {Mono}\">אבגדה<i id=a style='position: absolute; width: 5px'></i>וז</div>")
            .Should().Equal("a -5 0", "… 0 0", "אבג 12 0");

    [Theory]
    [InlineData("aaaaaa bbb <i id=f style='float: left; width: 30px; height: 30px'></i>ccc", "aaaaaa 0 0 | f 0 0, bbb 30 0 | ccc 0 0")]
    [InlineData("aaaa bb<i id=f style='float: left; width: 30px; height: 50px'></i>bb cc", "aaaa 0 0 | f 0 0, bb 30 0, bb 54 0 | f 0 0, cc 30 0")]
    [InlineData("aaaa bbbbbbb <i id=f style='float: left; width: 30px; height: 15px'></i>cc", "aaaa 0 0 | f 0 20, bbbbbbb 0 0, cc 30 20", 42)]
    [InlineData("aaaa<br>bb<i id=f style='float: left; width: 30px; height: 15px'></i><i id=g style='float: left; clear: left; width: 30px; height: 30px'></i>bb cc", "aaaa 0 0 | f 0 0, g 0 20, bb 30 0, bb 54 0, cc 30 20", 50)]
    [InlineData("aaaa <i id=a style='position: absolute; width: 1px; height: 1px'></i>bbbb ccc", "a 48 0, aaaa 0 0 | bbbb ccc 0 0", 35)]
    [InlineData("aaaa bbbb<i id=a style='position: absolute; width: 1px; height: 1px'></i> ccc", "aaaa 0 0 | a 48 0, bbbb 0 0,  ccc 48 0", 35)]
    [InlineData("aaaaaaaaa <i id=f style='float: left; width: 30px; height: 10px'></i>b", "f 0 20, aaaaaaaaa 0 0, b 30 20", 45)]
    [InlineData("<i id=f style='float: left; width: 30px; height: 30px'></i>a<br style='clear: both'>b", "f 0 0, a 30 0 | b 0 0", 45)]
    [InlineData("<i id=f style='float: left; width: 100%; height: 30px'></i>dddd<i id=a style='position: absolute; width: 1px; height: 1px'></i> eee", "f 0 0 | a 48 0, dddd 0 0,  eee 48 0")]
    [InlineData("<i id=f style='float: left; width: 100%; height: 30px'></i>dddd<div id=a style='position: absolute; width: 1px; height: 1px'></div> eee", "f 0 0 | a 0 20, dddd 0 0,  eee 48 0")]
    [InlineData("<i id=f style='float: left; width: 100%; height: 30px'></i>dddd<b style='display: inline-block'><i id=a style='position: absolute; width: 1px; height: 1px'></i></b> eee", "f 0 0 | a 48 15, dddd 0 0,  eee 48 0")]
    [InlineData("aa <i id=f style='float: left; width: 10px; height: 10px'></i><i id=a style='position: absolute; width: 1px; height: 1px'></i><b style='display: inline-block; width: 1px; height: 50px'></b>", "a 46 0, f 0 0, aa 10 35 | aa 10 0")]
    [InlineData("<div style='text-align: right'>aa<br><i id=f style='float: right; width: 30px; height: 30px'></i><i id=a style='position: absolute; width: 1px; height: 1px'></i></div>", "aa 76 0 | a 70 0, f 70 0")]
    public void What_is_with_a_line_goes_with_it_on_the_next_page(string text, string expected, int height = 35) =>
        PagesOf($"<div style=\"{Mono}\">{text}</div>", height).Should().Be(expected);

    /// <summary>The lines beside a float that was put off are not those it was with: it is there once, whichever it is with.</summary>
    [Theory]
    [InlineData("a bcdefg<i id=g style='float: left; width: 40px; height: 99px'></i>", "f 0 0 | g 0 0, a 40 0 | bcdefg 0 0")]
    [InlineData("a bcdefg<i id=g style='float: left; width: 40px; height: 99px'></i><i id=h style='float: left; width: 5px; height: 5px'></i>", "f 0 0 | g 0 0, h 40 0, a 45 0 | bcdefg 0 0")]
    public void A_float_on_the_page_before_its_line_is_there_once(string text, string expected) =>
        PagesOf($"<div style=\"{Mono}\">{Float(100, 100)}{text}</div>", 100).Should().Be(expected);

    /// <summary>Each float asks which are beside the line, and each time the line goes down it meets them again.</summary>
    [Fact]
    public void A_word_of_many_floats_that_goes_down_a_stair_of_others_is_put_in_a_line_in_time()
    {
        using var bench = new LineBench();
        var word = string.Concat(Enumerable.Repeat("<i class=n></i>", 16_000)) + string.Concat(Enumerable.Repeat("<i class=w></i>", 400));
        var root = new LayoutBench().BodyOf($"<style>.n {{ float: left; width: 0 }} .w {{ float: left; width: 30px }}</style><div style=\"{Mono}\">a{word}aaa</div>");
        var content = (InlineContent)((BlockBox)((BlockChildren)root.Content.Value!).Single()).Content.Value!;
        var stair = new Stair();
        var before = ThreadCpuTime.Used;

        var line = bench.Lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(20_000), null), stair, bench.Boxes).Single();

        (ThreadCpuTime.Used - before).Should().BeLessThan(TimeSpan.FromSeconds(10));
        line.Top.Pixels.Should().Be(300);
        stair.Asked.Should().BeGreaterThan(150 * 16_000);
    }

    /// <summary>Thirty more pixels of room a pixel further down, three hundred times, then all of it.</summary>
    private sealed class Stair : ILineSpace
    {
        /// <summary>Gets what is done where the room is asked for.</summary>
        public Action<LayoutUnit>? OnFind { get; init; }

        /// <summary>Gets how many times a float was met.</summary>
        public int Asked { get; private set; }

        public FloatRoom Find(LayoutUnit top, LayoutUnit height)
        {
            OnFind?.Invoke(top);

            return top.Pixels < 300 ? new(LayoutUnit.Zero, LayoutUnit.Of(30 * (Math.Floor(top.Pixels) + 1)), LayoutUnit.Of(Math.Floor(top.Pixels) + 1), IsNarrowed: true) : new(LayoutUnit.Zero, LayoutUnit.Of(20_000), Until: null, IsNarrowed: false);
        }

        public LayoutUnit WidthOf(InlineAside aside)
        {
            Asked++;

            return aside.Box.Style.Box.Width is LengthValue { Pixels: var width } ? LayoutUnit.Of(width) : LayoutUnit.Zero;
        }

        public bool HasFloatsFrom(LayoutUnit top) => true;

        public void Place(InlineAside aside, LayoutUnit top, LayoutUnit left)
        {
        }

        public LayoutUnit Clear(Keyword sides, LayoutUnit top) => top;

        public void End(LayoutUnit top)
        {
        }
    }

    /// <summary>What comes after the text is under the floats that the last line clears, though no line is there.</summary>
    [Fact]
    public void A_last_break_that_clears_floats_has_what_comes_next_under_them() =>
        PlacesOf($"<div style=\"width: 100px; {Mono}\"><div>{Float(20, 70)}aa<br style='clear: both'></div>bb</div>").Should().Equal("f 0 0", "aa 20 0", "bb 0 70");

    /// <summary>Where a line comes out higher than it was, floats further down are beside it too: each time it is made again it is over more of them.</summary>
    [Fact]
    public void A_line_is_beside_all_the_floats_it_is_as_high_as()
    {
        var floats = string.Concat(Enumerable.Range(1, 6).Select(static one => $"<i style='float: left; clear: left; width: {one * 10}px; height: 10px'></i>"));

        PlacesOf($"<div style=\"width: 100px; {Mono}\">{floats}a <b style='display: inline-block; width: 1px; height: 35px'></b> bbb</div>").Should().Equal("a 40 20", "bbb 60 40");
    }

    /// <summary>A text is read again where its line is, not once for each of the floats above it.</summary>
    [Fact]
    public void A_long_word_goes_under_as_many_floats_as_there_are()
    {
        var floats = string.Concat(Enumerable.Range(0, 2_000).Select(static one => $"<i style='float: left; clear: left; width: {90 - (one % 7)}px; height: 1px'></i>"));

        var places = PlacesOf($"<div style=\"width: 100px; {Mono}\">{floats}{new string('a', 20_000)} b</div>");

        places[0].Should().EndWith(" 0 2000");
        places[^1].Should().Be("b 0 2020");
    }

    [Theory]
    [InlineData("float: right", 48)]
    [InlineData("float: left; margin-right: -40px", 48)]
    public void A_block_is_as_wide_as_the_floats_and_the_text_of_a_line(string style, double width)
    {
        using var bench = new LineBench();
        var body = new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><body style=\"margin: 0\"><div id=w style=\"float: left; {Mono}\"><i style=\"width: 24px; height: 9px; {style}\"></i>aa</div>"))!;

        List<(string Name, double Left, double Top, double Width)> said = [];
        Gather(new PlacedFragment(default, default, bench.Boxes.LayOut(body, LayoutBench.Page).Fragment), 0, 0, said);

        said.Single(static one => one.Name == "w").Width.Should().BeApproximately(style.Contains("margin", StringComparison.Ordinal) ? width - 24 : width, 0.1);
    }

    /// <summary>A box that moves is where it was for the line, which is as high, and all that is in it moves with it: once, in however many boxes it is.</summary>
    [Theory]
    [InlineData("<b style='position: relative; top: -30px'>bb</b>", "bb 24 -30")]
    [InlineData("<b style='position: relative; top: 30px'><u>b<b style='position: relative; left: 7px'>b</b></u></b>", "b 24 30", "b 43 30")]
    [InlineData("<b style='position: relative; top: 5px; display: inline-block'>bb</b>", "bb 24 5")]
    public void A_box_that_moves_does_not_move_its_line(string inline, params string[] moved)
    {
        PlacesOf($"<div style=\"{Mono}\">aa{inline}cc<br>dd</div>").Should().BeEquivalentTo(["aa 0 0", "cc 48 0", "dd 0 20", .. moved]);
    }

    /// <summary>Where nothing makes a line, what is out of the flow is where the text would start, and moves with the boxes it is in.</summary>
    [Theory]
    [InlineData("", "", "a 10 0")]
    [InlineData("text-indent: 20px", "", "a 30 0")]
    [InlineData("width: 100px; text-align: right", "", "a 110 0")]
    [InlineData("width: 100px; text-align: right", "<u></u>", "a 110 0")]
    [InlineData("width: 100px; direction: rtl", "", "a 109 0")]
    public void A_box_out_of_the_flow_with_no_line_moves_with_what_it_is_in(string style, string before, string expected) =>
        PlacesOf($"<div style=\"{style}; {Mono}\"><b style='position: relative; left: 10px'>{before}<i id=a style='position: absolute; width: 1px; height: 1px'></i></b></div>").Should().Equal(expected);

    /// <summary>What is beside a line, under it or with the next is told from what is on that line, and from nothing else.</summary>
    [Theory]
    [InlineData("width: 100px", "<b style='padding: 0 4px'> <i id=f style='float: left; width: 100px; height: 20px'></i></b>", "f 0 20")]
    [InlineData("width: 60px", "aaaaaaa <i id=f style='float: left; width: 70px; height: 20px; margin-right: -130px'></i>", "f 0 20, aaaaaaa 0 0")]
    [InlineData("width: 100px; text-align: justify", "a <b id=b style='display: inline-block; width: 10px; height: 10px'></b> b<i id=f style='float: left; width: 10px; height: 5px'></i>bbbbbb", "f 0 20, a 0 0, b 90 5, b 10 20, bbbbbb 22 20")]
    [InlineData("width: 100px", "a bbbbbb<i id=f style='float: left; width: 5px; height: 30px'></i>ccccccc", "f 0 20, a 0 0, bbbbbb 5 20, ccccccc 77 20")]
    [InlineData("width: 100px; text-wrap: balance", "<i id=g style='float: right; width: 60px; height: 30px'></i>aaa<b id=b style='display: inline-block; width: 20px; height: 1px'></b>", "g 40 0, aaa 0 0, b 0 34")]
    [InlineData("width: 100px; text-wrap: balance", "aaaa<i id=f style='float: right; width: 10px; height: 5px'></i> bb cc", "f 90 0, aaaa 0 0,  bb 48 0, cc 0 20")]
    [InlineData("", "<i id=g style='float: left; width: 40px; height: 30px'></i><div style='width: 60px; text-wrap: balance'>aaa<b id=b style='display: inline-block; width: 20px; height: 1px'></b></div>", "g 0 0, aaa 0 30, b 36 44")]
    [InlineData("width: 100px", "<i id=g style='float: right; width: 10px; height: 10px'></i><i id=h style='float: left; width: 10px; height: 20px'></i><i id=i style='float: left; clear: left; width: 60px; height: 30px'></i>aa <b id=b style='display: inline-block; width: 20px; height: 35px'></b>", "g 90 0, h 0 0, i 0 20, aa 60 0, b 60 20")]
    [InlineData("", "<i id=g style='float: right; width: 80px; height: 25px'></i><div style='width: 60px'>aaaaaa</div>", "g 720 0, aaaaaa 0 0")]
    [InlineData("width: 60px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap", "aaa<i id=f style='float: right; width: 5px; height: 70px'></i>bbbb", "f 55 0, aaa 0 0, … 36 0")]
    [InlineData("width: 60px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap", "<b style='direction: rtl; unicode-bidi: isolate'><i id=f style='float: left; width: 90px; height: 5px; margin-left: -20px'></i><div id=a style='position: absolute; width: 1px; height: 1px'></div><b id=b style='display: inline-block; width: 26px; height: 10px'></b>bb</b>", "a 0 0, f -20 0, b 70 0, … 82 0")]
    [InlineData("width: 60px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap", "<b id=b style='display: inline-block; width: 14px; height: 10px'></b><s style='direction: rtl; unicode-bidi: isolate'><i id=a style='position: absolute; width: 1px; height: 1px'></i>bbbbbb</s>", "a 14 0, b 0 5, bb 14 0, … 38 0")]
    [InlineData("float: left", "aaa <i id=f style='float: left; width: 5px; height: 40px; margin-right: -130px'></i> <i id=g style='float: left; clear: right; width: 10px; height: 1px'></i>", "f 0 0, g 0 0, aaa 10 0")]
    [InlineData("width: 100px", "aa <i id=f style='float: left; width: 5px; height: 5px'></i><br>bb <i id=g style='float: right; clear: left; width: 10px; height: 5px'></i>", "f 0 0, g 90 20, aa 5 0, bb 0 20")]
    [InlineData("width: 100px", "aa <i id=f style='float: right; width: 5px; height: 5px'></i><br>bb <i id=g style='float: left; clear: right; width: 10px; height: 5px'></i>", "f 95 0, g 0 20, aa 0 0, bb 10 20")]
    [InlineData("width: 100px", "aa <i id=f style='float: right; width: 5px; height: 5px'></i><i id=g style='float: right; clear: both; width: 10px; height: 5px'></i>", "f 95 0, g 90 20, aa 0 0")]
    [InlineData("width: 100px", "aa <i id=f style='float: left; width: 5px; height: 5px'></i><i id=g style='float: left; clear: both; width: 10px; height: 5px'></i>", "f 0 0, g 0 20, aa 5 0")]
    [InlineData("width: 100px", "aa <i id=f style='float: right; width: 5px; height: 5px'></i><i id=g style='float: left; width: 5px; height: 5px'></i><i id=h style='float: left; clear: right; width: 5px; height: 5px'></i>", "f 95 0, g 0 0, h 0 20, aa 5 0")]
    [InlineData("width: 100px", "aa <i id=f style='float: left; width: 5px; height: 5px'></i><i id=g style='float: right; width: 5px; height: 5px'></i><i id=h style='float: right; clear: left; width: 5px; height: 5px'></i>", "f 0 0, g 95 0, h 95 20, aa 5 0")]
    [InlineData("width: 100px", "<b style='position: relative; left: 7px; top: 3px'>aa<br><i id=f style='float: left; width: 50px; height: 10px'></i></b>", "f 0 20, aa 7 3")]
    [InlineData("width: 100px", "<b style='position: relative; left: 7px; top: 3px'>aa<br></b><i id=a style='position: absolute; width: 1px; height: 1px'></i>", "a 0 20, aa 7 3")]
    [InlineData("width: 100px", "<u>aa<br><i id=f style='float: left; width: 100px; height: 30px'></i></u><div id=a style='position: absolute; width: 1px; height: 1px'></div>bb", "a 0 20, f 0 20, aa 0 0, bb 0 50")]
    [InlineData("width: 100px", "aaaa <u><b><i id=f style='float: right; width: 10px; height: 10px'></i></b>bbbbbb</u>", "f 90 20, aaaa 0 0, bbbbbb 0 20")]
    [InlineData("width: 100px", "aaaa<u> <i id=f style='float: right; width: 5px; height: 5px'></i></u><i id=g style='float: right; width: 5px; height: 5px'></i>bbbbbb", "f 95 0, g 90 0, aaaa 0 0, bbbbbb 0 20")]
    [InlineData("width: 100px", "<b style='padding-right: 10px'>aa<br><i id=g style='float: left; width: 5px; height: 5px'></i></b><i id=f style='float: left; width: 90px; height: 10px'></i>b", "g 0 20, f 0 40, aa 0 0, b 15 20")]
    public void Each_line_has_its_own_floats(string style, string text, string expected) =>
        string.Join(", ", PlacesOf($"<div style=\"{Mono}; {style}\">{text}</div>")).Should().Be(expected);

    /// <summary>What a page before has of the text after its last line is there, and not once more.</summary>
    [Theory]
    [InlineData("padding-top: 40px", "aa<br><i id=a style='position: absolute; width: 1px; height: 1px'></i><i id=f style='float: right; width: 70px; height: 45px'></i>", 60, "aa 0 40 | a 0 0, f 30 0")]
    [InlineData("", "<i id=f style='float: left; width: 70px; height: 70px'></i>aaaaaaaa <i id=g style='float: right; width: 90px; height: 30px'></i> bbbbbb<i id=h style='float: left; clear: left; width: 5px; height: 45px'></i>", 50, "f 0 0 | f 0 0, g 10 20 | aaaaaaaa 0 0 | h 0 0, bbbbbb 5 0")]
    public void What_is_on_a_page_before_is_not_on_the_next(string style, string text, double height, string expected) =>
        PagesOf($"<div style=\"{Mono}; {style}\">{text}</div>", height).Should().Be(expected);

    /// <summary>A margin under a block that holds no line goes through it, and what is out of the flow in it goes down with what comes next.</summary>
    [Fact]
    public void A_box_out_of_the_flow_with_no_line_waits_for_the_margins() =>
        PlacesOf($"<div style=\"{Mono}\"><div><i id=a style='position: absolute; width: 1px; height: 1px'></i><b> <i style='float: left; width: 5px; height: 10px'></i> </b></div><div style='margin-top: 30px'>aa</div></div>").Should().Equal("a 0 30", "aa 5 30");

    /// <summary>A box around the text may have an edge in a block of one width and none in one of another: the pages are not all as wide.</summary>
    [Fact]
    public void What_shows_last_is_found_for_each_width()
    {
        var root = new LayoutBench().BodyOf("<div>aa<b style='padding-right: calc(10% - 10px)'> </b></div>");
        var text = new LineText((InlineContent)((BlockBox)((BlockChildren)root.Content.Value!).Single()).Content.Value!);

        text.LastShownIn(LayoutUnit.Of(200)).Should().BeGreaterThan(text.LastShownIn(LayoutUnit.Of(100)));
        text.LastShownIn(LayoutUnit.Of(200)).Should().BeGreaterThan(text.LastShownIn(LayoutUnit.Of(100)));
    }

    /// <summary>A line may go down beside as many floats as a page holds, and is let go on the way.</summary>
    [Fact]
    public void A_line_that_goes_down_beside_floats_is_stopped_when_asked()
    {
        using var asked = new CancellationTokenSource();
        using var bench = new LineBench(cancellationToken: asked.Token);
        var content = (InlineContent)((BlockBox)((BlockChildren)new LayoutBench().BodyOf($"<div style=\"{Mono}\">{new string('a', 400)}</div>").Content.Value!).Single()).Content.Value!;
        var stair = new Stair { OnFind = top => { if (top.Pixels >= 10) { asked.Cancel(); } } };

        bench.Lines.Invoking(lines => lines.LayOut(content, default, new ContainingBlock(LayoutUnit.Of(20_000), null), stair, bench.Boxes).Count()).Should().Throw<OperationCanceledException>();
    }

    /// <summary>The boxes over the whole of a line move it all the same, each from where the one around it is.</summary>
    [Fact]
    public void Each_line_of_a_box_that_moves_reaches_as_far()
    {
        using var bench = new LineBench();

        var lines = bench.LinesIn($"<div style=\"{Mono}\"><b style='position: relative; top: -50px'><u style='position: relative; top: 90px'>aa<br>bb<br>cc</u></b></div>");

        lines.Should().HaveCount(3).And.AllSatisfy(static line =>
        {
            line.Fragment.Reach.Top.Pixels.Should().BeApproximately(-52, 1);
            line.Fragment.Reach.Bottom.Pixels.Should().BeApproximately(61, 1);
        });
    }

    /// <summary>A page shows what its boxes reach, which a line says of its own.</summary>
    [Theory]
    [InlineData("aa <b style='position: relative; top: -50px'>bb</b>", -52, 21)]
    [InlineData("<b style='position: relative; top: -50px'><u style='position: relative; top: 90px'>bb</u></b>", -52, 61)]
    public void A_line_reaches_as_far_as_what_moves_from_it(string text, double top, double bottom)
    {
        using var bench = new LineBench();

        var line = bench.LinesIn($"<div style=\"{Mono}\">{text}</div>").Single().Fragment;

        line.Reach.Top.Pixels.Should().BeApproximately(top, 1);
        line.Reach.Bottom.Pixels.Should().BeApproximately(bottom, 1);
    }

    /// <summary>Whatever floats, boxes and ends of lines are in a text, all of it is there once and in order, and no text is over a float.</summary>
    [Fact]
    public void All_that_is_in_a_text_is_on_the_pages_once() => Prop.ForAll(Texts.ToArbitrary(), static text =>
    {
        var (body, letters, boxes) = text;
        var parts = new List<(int Page, string Name, double Left, double Top, double Width, double Height)>();

        using var lines = new LineBench();
        var pages = new PageBench { Inline = lines.Lines }.PagesOf(body);

        foreach (var (number, page) in pages.Index())
        {
            if (page.Root is { } root)
            {
                GatherAll(root, 0, 0, number, parts);
            }
        }

        string.Concat(parts.Where(static one => one.Name[0] == '\'').Select(static one => one.Name[1..])).Replace(" ", string.Empty, StringComparison.Ordinal).Should().Be(letters);

        // One that goes on over pages is there once all the same: its parts are as high as it is.
        parts.Where(static one => one.Name[0] != '\'').GroupBy(static one => one.Name).Select(static one => (one.Key, Math.Round(one.Sum(static part => part.Height)))).Should().BeEquivalentTo(boxes);

        foreach (var one in parts.Where(static one => one.Name[0] == 'f'))
        {
            parts.Where(other => other.Name[0] == '\'' && other.Page == one.Page && other.Left + 0.1 < one.Left + one.Width && one.Left + 0.1 < other.Left + other.Width
                && other.Top + 0.1 < one.Top + one.Height && one.Top + 0.1 < other.Top + other.Height).Should().BeEmpty();
        }
    }).Check(Config.QuickThrowOnFailure.WithMaxTest(300));

    private static Gen<(string Body, string Letters, (string, double)[] Boxes)> Texts =>
        from pieces in Gen.NonEmptyListOf(Gen.Frequency(
            (6, Gen.Elements("a", "bb", "ccc", "dddd")),
            (6, Gen.Constant(" ")),
            (1, Gen.Constant("<br>")),
            (1, Gen.Constant("<br style='clear: both'>")),
            (1, Gen.Elements("<b>", "</b>", "<b style='position: relative; z-index: 1'>")),
            (3, from side in Gen.Elements("left", "right", "left; clear: left", "right; clear: both") from width in Gen.Choose(1, 90) from height in Gen.Choose(1, 70) select $" <i id=f# style='float: {side}; width: {width}px; height: {height}px'></i>"),
            (1, Gen.Constant("<i id=a# style='position: absolute; width: 1px; height: 1px'></i>"))))
        from align in Gen.Elements("left", "right", "center", "justify")
        select Made(pieces, align);

    private static (string Body, string Letters, (string, double)[] Boxes) Made(IList<string> pieces, string align)
    {
        var (body, letters, boxes) = (new StringBuilder($"<div style=\"text-align: {align}; {Mono}\">"), new StringBuilder(), new List<(string, double)>());

        foreach (var (index, piece) in pieces.Index())
        {
            body.Append(piece.Replace("#", index.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));

            if (piece.Contains("id=", StringComparison.Ordinal))
            {
                var height = piece.LastIndexOf("height: ", StringComparison.Ordinal) + "height: ".Length;
                boxes.Add(($"{piece[piece.IndexOf('=', StringComparison.Ordinal) + 1]}{index}", double.Parse(piece.AsSpan(height, piece.LastIndexOf("px", StringComparison.Ordinal) - height), CultureInfo.InvariantCulture)));
            }
            else if (!piece.Contains('<', StringComparison.Ordinal))
            {
                letters.Append(piece.Trim());
            }
        }

        return (body.ToString(), letters.ToString(), [.. boxes]);
    }

    /// <summary>Says where each text is and each box that has an id, in the order they are painted in within their block, those out of the flow first.</summary>
    private static List<string> PlacesOf(string body)
    {
        using var bench = new LineBench();
        var root = new LayoutBench().Build(LayoutBench.Parse("<!doctype html><body style=\"margin: 0\">" + body))!;

        return Say(new PlacedFragment(default, default, bench.Boxes.LayOut(root, LayoutBench.Page).Fragment));
    }

    private static string PagesOf(string body, double height)
    {
        using var lines = new LineBench();

        return string.Join(" | ", new PageBench { Inline = lines.Lines, HeightOf = _ => height }.PagesOf(body).Select(static page => page.Root is { } root ? string.Join(", ", Say(root)) : "-"));
    }

    private static List<string> Say(PlacedFragment root)
    {
        List<(string Name, double Left, double Top, double Width)> said = [];
        Gather(root, 0, 0, said);

        return [.. said.Select(static one => string.Create(CultureInfo.InvariantCulture, $"{one.Name} {one.Left:0} {one.Top:0}"))];
    }

    private static void Gather(PlacedFragment placed, double left, double top, List<(string Name, double Left, double Top, double Width)> said)
    {
        List<(int Page, string Name, double Left, double Top, double Width, double Height)> all = [];
        GatherAll(placed, left, top, 0, all);
        said.AddRange(all.Select(static one => (one.Name.TrimStart('\''), one.Left, one.Top, one.Width)));
    }

    private static void GatherAll(PlacedFragment placed, double left, double top, int page, List<(int Page, string Name, double Left, double Top, double Width, double Height)> said)
    {
        (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);
        var (width, height) = (placed.Fragment.Width.Pixels, placed.Fragment.Height.Pixels);

        if (placed.Fragment is TextFragment text)
        {
            // From the top of its line.
            if (text.Run.Shaped.Run.Text.Trim() is { Length: > 0 })
            {
                said.Add((page, "'" + text.Run.Shaped.Run.Text.TrimEnd(' '), left, top + 2, width, height - 4));
            }
        }
        else if (placed.Fragment is BoxFragment { Box: not BlockBox { Kind: BlockKind.Anonymous } and { Source.Element.Id: { Length: > 0 } id } })
        {
            said.Add((page, id, left, top, width, height));
        }

        foreach (var aside in placed.Fragment is BoxFragment { Asides: var asides } ? asides : [])
        {
            if (aside.Placed is { } one)
            {
                GatherAll(one, left, top, page, said);
            }
        }

        foreach (var child in placed.Fragment.Children)
        {
            GatherAll(child, left, top, page, said);
        }
    }
}
