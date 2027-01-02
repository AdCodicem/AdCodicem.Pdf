using System.Buffers;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Tests.Boxes;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text;
using AdCodicem.Pdf.Html.Tests.Text.Lines;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Paint;

/// <summary>What a fragment draws, with the top left of the page at 0, 750 points: 1000 CSS pixels up.</summary>
public class FragmentPainterTests
{
    [Theory]
    [InlineData("background: red", "q / 1 0 0 rg / 0 675 600 75 re / f / Q")]
    [InlineData("background: red; margin: 20px; width: 40px", "q / 1 0 0 rg / 15 660 30 75 re / f / Q")]
    [InlineData("background: rgb(255 0 0 / 0)", "")]
    [InlineData("background: red; visibility: hidden; border: 1px solid blue", "")]
    [InlineData("background: red; height: 0", "")]
    [InlineData("background: red; padding: 20px; border: 4px solid transparent; width: 100px; background-clip: border-box", "q / 1 0 0 rg / 0 639 111 111 re / f / Q")]
    [InlineData("background: red; padding: 20px; border: 4px solid transparent; width: 100px; background-clip: padding-box", "q / 1 0 0 rg / 3 642 105 105 re / f / Q")]
    [InlineData("background: red; padding: 20px; border: 4px solid transparent; width: 100px; background-clip: content-box", "q / 1 0 0 rg / 18 657 75 75 re / f / Q")]
    [InlineData("background: none red; padding: 20px; width: 100px; background-clip: border-box, content-box", "q / 1 0 0 rg / 0 645 105 105 re / f / Q")]
    [InlineData("background: red; padding: 20px; width: 100px; background-image: none, none; background-clip: border-box, content-box", "q / 1 0 0 rg / 15 660 75 75 re / f / Q")]
    [InlineData("background: red; padding: 20px; width: 100px; background-image: none, none, none; background-clip: border-box, content-box", "q / 1 0 0 rg / 0 645 105 105 re / f / Q")]
    public void A_background_covers_what_it_is_cut_to(string style, string expected) => DrawnBy($"<div style='height: 100px; {style}'></div>").Should().Be(expected);

    [Fact]
    public void A_color_seen_through_is_drawn_so_and_changes_nothing_after()
    {
        var drawn = DrawnBy("<div style='height: 100px; background: rgb(255 0 0 / 0.5)'></div><div style='height: 4px; background: blue'></div>");

        drawn.Should().MatchRegex(@"^q / /\S+ gs / 1 0 0 rg / 0 675 600 75 re / f / Q / q / 0 0 1 rg / 0 672 600 3 re / f / Q$");
    }

    [Theory]
    [InlineData("border: 4px solid blue", "q / 0 0 1 rg / 0 669 81 81 re / 3 672 75 75 re / f* / Q")]
    [InlineData("border: 4px solid blue; width: 0; height: 0", "q / 0 0 1 rg / 0 744 6 6 re / f / Q")]
    [InlineData("border: 4px solid blue; border-width: 0 0 4px", "q / 0 0 1 rg / 0 672 75 3 re / f / Q")]
    [InlineData("border: 4px solid blue; border-width: 4px 0 4px 8px", "q / 0 0 1 rg / 0 747 81 3 re / 0 669 81 3 re / 0 672 6 75 re / f / Q")]
    [InlineData("border: 4px solid blue; border-width: 4px 8px 0 0", "q / 0 0 1 rg / 0 747 81 3 re / 75 672 6 75 re / f / Q")]
    [InlineData("border: 4px solid blue; border-width: 0 4px; height: 0", "")]
    [InlineData("border-left: 4px solid blue; height: 0", "")]
    [InlineData("border-top: 4px solid blue; width: 0", "")]
    [InlineData("border: 4px solid transparent", "")]
    [InlineData("border-bottom: 4px solid blue", "q / 0 0 1 rg / 75 672 m / 0 672 l / 0 675 l / 75 675 l / h / f / Q")]
    [InlineData("border-top: 4px solid blue; border-left: 8px solid red", "q / 0 0 1 rg / 0 750 m / 81 750 l / 81 747 l / 6 747 l / h / f / Q / q / 1 0 0 rg / 0 672 m / 0 750 l / 6 747 l / 6 672 l / h / f / Q")]
    [InlineData("border-right: 4px solid blue", "q / 0 0 1 rg / 78 750 m / 78 675 l / 75 675 l / 75 750 l / h / f / Q")]
    [InlineData("border: 4px solid blue; border-top-color: transparent; border-width: 4px 0", "q / 0 0 1 rg / 75 669 m / 0 669 l / 0 672 l / 75 672 l / h / f / Q")]
    public void Borders_are_drawn_side_by_side_or_in_one_piece_where_they_are_alike(string style, string expected) =>
        DrawnBy($"<div style='width: 100px; height: 100px; {style}'></div>").Should().Be(expected);

    [Theory]
    [InlineData("overflow: hidden", "q / 3 672 75 75 re / W / n / q / 1 0 0 rg / 3 597 150 150 re / f / Q / Q")]
    [InlineData("overflow: clip visible", "q / 3 -25165073.9883 75 50331647.9766 re / W / n / q / 1 0 0 rg / 3 597 150 150 re / f / Q / Q")]
    [InlineData("overflow: visible clip", "q / -25165823.9883 672 50331647.9766 75 re / W / n / q / 1 0 0 rg / 3 597 150 150 re / f / Q / Q")]
    [InlineData("overflow: visible", "q / 1 0 0 rg / 3 597 150 150 re / f / Q")]
    public void What_goes_out_of_a_box_is_cut_on_the_sides_it_says(string style, string expected) =>
        DrawnBy($"<div style='width: 100px; height: 100px; border: 4px solid transparent; {style}'><div style='width: 200px; height: 200px; background: red'></div></div>").Should().Be(expected);

    [Fact]
    public void Boxes_are_drawn_in_the_order_of_the_document_each_under_what_is_in_it() =>
        DrawnBy("<div style='height: 20px; background: red'><p style='height: 8px; margin: 0; background: blue'></p></div><div style='overflow: hidden'><p style='height: 4px; margin: 0; background: blue'></p></div><p style='height: 4px; margin: 0; background: red'></p>")
            .Should().Be("q / 1 0 0 rg / 0 735 600 15 re / f / Q / q / 0 0 1 rg / 0 744 600 6 re / f / Q / q / 0 732 600 3 re / W / n / q / 0 0 1 rg / 0 732 600 3 re / f / Q / Q / q / 1 0 0 rg / 0 729 600 3 re / f / Q");

    /// <summary>A box that no page has room for is cut where each ends; a page draws what of it is there, and nothing that is on another.</summary>
    [Fact]
    public void A_box_cut_between_pages_is_drawn_on_each_with_what_is_there()
    {
        var pages = new PageBench().PagesOf("""
            <div style='width: 80px; height: 250px; overflow: hidden; background: red'><p style='height: 100px; margin: 0; background: blue'></p><p style='height: 0; margin: 0'></p>
            <div style='height: 10px'><p style='height: 60px; margin: 0; background: lime'></p></div><p style='height: 100px; margin: -210px 0 0; background: gray'></p></div>
            """);

        pages.ConvertAll(page => Draw(page.Root!.Value)).Should().Equal(
            "q / -25165823.9883 675 50331647.9766 75 re / W / n / q / 1 0 0 rg / 0 562.5 60 187.5 re / f / Q / q / 0 562.5 60 187.5 re / W / n / q / 0 0 1 rg / 0 675 60 75 re / f / Q / Q / Q",
            "q / -25165823.9883 675 50331647.9766 75 re / W / n / q / 1 0 0 rg / 0 637.5 60 187.5 re / f / Q / q / 0 637.5 60 187.5 re / W / n / q / 0 1 0 rg / 0 705 60 45 re / f / Q / Q / Q",
            "q / -25165823.9883 712.5 50331647.9766 37.5 re / W / n / q / 1 0 0 rg / 0 712.5 60 187.5 re / f / Q / Q");
    }

    [Fact]
    public void Boxes_in_lines_are_drawn_where_they_are() =>
        DrawnBy("<div>a<p style='display: inline-block; width: 4px; height: 8px; margin: 4px; background: red'></p></div>").Should().Be("q / 1 0 0 rg / 15 741 3 6 re / f / Q");

    [Fact]
    public void Boxes_nested_deep_are_drawn_on_no_stack_of_the_thread()
    {
        var html = LayoutBench.Start + new StringBuilder().Insert(0, "<section style='overflow: hidden'>", 20_000) + "<p style='height: 1px; background: red'>";
        var placed = LayoutBench.LayOut(new LayoutBench().Build(new HtmlParser(new HtmlParserOptions { MaximumDepth = int.MaxValue }).ParseDocument(html).DocumentElement)!);
        var drawn = "";
        BoxBuilderTests.OnSmallStack(() => drawn = Draw(placed));

        drawn.Split(" / ").Count(one => one == "q").Should().Be(20_001);
        drawn.Split(" / ").Count(one => one == "Q").Should().Be(20_001);
    }

    /// <summary>The root, the body and each block are gone through twice: for what is under, and for what is in lines.</summary>
    [Theory]
    [InlineData(2_046, true)]
    [InlineData(2_045, false)]
    public void A_drawing_that_is_cancelled_stops_within_4096_fragments(int blocks, bool stops)
    {
        var placed = LayoutBench.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, "<div></div>", blocks)))!);
        var drawing = FluentActions.Invoking(() => Draw(placed, new CancellationToken(canceled: true)));

        if (stops)
        {
            drawing.Should().Throw<OperationCanceledException>();
        }
        else
        {
            drawing.Should().NotThrow();
        }
    }

    /// <summary>One more time, to find what is positioned.</summary>
    [Theory]
    [InlineData(681, false)]
    [InlineData(682, true)]
    public void A_drawing_stops_as_it_looks_for_what_is_positioned(int blocks, bool stops)
    {
        var placed = LayoutBench.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, "<div><div style='position: relative'></div></div>", blocks)))!);
        var isStopped = false;

        try
        {
            Draw(placed, new CancellationToken(canceled: true));
        }
        catch (OperationCanceledException)
        {
            isStopped = true;
        }

        isStopped.Should().Be(stops);
    }

    [Fact]
    public void A_drawing_of_many_lines_along_a_few_texts_stops_too()
    {
        const string Lines = "<u style='text-decoration: underline overline line-through'>";
        using var bench = new LineBench();
        var placed = LayoutBench.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + new StringBuilder().Insert(0, Lines, 500) + "a<b>b</b>"))!, bench.Lines);

        FluentActions.Invoking(() => Draw(placed, new CancellationToken(canceled: true))).Should().Throw<OperationCanceledException>();
    }

    private static string DrawnBy(string body) => Draw(LayoutBench.LayOut(new LayoutBench().Build(LayoutBench.Parse(LayoutBench.Start + body))!));

    private static string Draw(PlacedFragment placed, CancellationToken cancellation = default)
    {
        var output = new ArrayBufferWriter<byte>();
        using var document = (GeneratedDocument)new PdfGenerator(fonts: ShapingBench.Fonts).Begin(Stream.Null);
        new FragmentPainter(new GeneratedPage(document, output, PdfPageSize.A4, PdfPageRotation.None), left: 0, top: 750, backdrop: null, new PageTotalForms(document), cancellation).Paint(placed);

        return Encoding.Latin1.GetString(output.WrittenSpan).Trim().Replace("\n", " / ", StringComparison.Ordinal);
    }
}
