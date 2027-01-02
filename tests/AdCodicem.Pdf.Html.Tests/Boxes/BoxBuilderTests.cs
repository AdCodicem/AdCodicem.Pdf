using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Style;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

public class BoxBuilderTests
{
    [Theory]
    [InlineData("<div>text</div>", "[div[\"text\"]]")]
    [InlineData("text", "[\"text\"]")]
    [InlineData("", "[]")]
    [InlineData("<div></div>", "[div[]]")]
    [InlineData("one<div>two</div>three", "[()[\"one\"] div[\"two\"] ()[\"three\"]]")]
    [InlineData(" <div>one</div> <!-- note --> <div>two</div> ", "[div[\"one\"] div[\"two\"]]")]
    [InlineData("<b>one <i>two</i></b> three", "[b(\"one \"i(\"two\"))\" three\"]")]
    [InlineData("<b></b>", "[b()]")]
    [InlineData("<div style='display: none'>one<p>two</p></div>three", "[\"three\"]")]
    [InlineData("<div style='display: contents'>one<p>two</p></div>three", "[()[\"one\"] p[\"two\"] ()[\"three\"]]")]
    [InlineData("a<div style='display: inline-block'>b<p>c</p></div>d", "[\"a\"*div[()[\"b\"] p[\"c\"]]\"d\"]")]
    [InlineData("a<img>b<video></video><svg><g>c</g></svg>", "[\"a\"<img>\"b\"<video><svg>]")]
    [InlineData("<math><mi>a</mi></math><iframe>b</iframe><audio>c</audio>", "[]")]
    [InlineData("a<img style='display: block'>b", "[()[\"a\"] <img> ()[\"b\"]]")]
    [InlineData("a<img style='display: contents'><img style='display: none'>b", "[\"a\"\"b\"]")]
    [InlineData("a<br>b<wbr>c<br style='display: none'><wbr style='display: none'>d", "[\"a\"\"\\n\"\"b\"\"\u200B\"\"c\"\"d\"]")]
    [InlineData("<ul><li>a</li></ul>", "[ul[li<\"• \">[\"a\"]]]")]
    public void Elements_make_boxes(string body, string expected) => BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    [Theory]
    [InlineData("<b>one<div>two</div>three</b>", "[()[b(\"one\"…)] div[\"two\"] ()[…b(\"three\")]]")]
    [InlineData("<b><i>one<p>two</p></i>three</b>", "[()[b(i(\"one\"…)…)] p[\"two\"] ()[…b(…i()\"three\")]]")]
    [InlineData("<b><p>two</p></b>", "[()[b(…)] p[\"two\"] ()[…b()]]")]
    [InlineData("<b>a<p>b</p> <p>c</p>d</b>", "[()[b(\"a\"…)] p[\"b\"] p[\"c\"] ()[…b(\"d\")]]")]
    [InlineData("<span style='display: inline-block'><b>a<p>b</p></b></span>", "[*span[()[b(\"a\"…)] p[\"b\"] ()[…b()]]]")]
    public void A_block_cuts_the_inline_boxes_it_is_in_and_they_go_on_after_it(string body, string expected) =>
        BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    [Theory]
    [InlineData("", BlockKind.Flow)]
    [InlineData("overflow: clip", BlockKind.Flow)]
    [InlineData("position: relative", BlockKind.Flow)]
    [InlineData("position: sticky", BlockKind.Flow)]
    [InlineData("overflow: hidden", BlockKind.Root)]
    [InlineData("overflow: auto clip", BlockKind.Root)]
    [InlineData("display: flow-root", BlockKind.Root)]
    [InlineData("display: table", BlockKind.Table)]
    [InlineData("display: flex", BlockKind.Root)]
    [InlineData("display: grid", BlockKind.Root)]
    [InlineData("float: left", BlockKind.Root)]
    [InlineData("position: absolute", BlockKind.Root)]
    [InlineData("column-count: 2", BlockKind.Root)]
    [InlineData("column-width: 100px", BlockKind.Root)]
    internal void A_block_makes_a_formatting_context_where_its_style_says(string style, BlockKind kind) =>
        BlocksIn($"<div style='{style}'>a</div>").Single().Kind.Should().Be(kind);

    /// <summary>They are in no flow, and are known before any page is laid out, however deep and however late in the document they are.</summary>
    [Fact]
    public void Boxes_fixed_on_each_page_are_apart_from_the_flow()
    {
        var bench = new LayoutBench();
        var body = bench.BodyOf("a<b style='position: fixed'>1<i style='position: fixed'>2</i></b>b<div><img style='position: fixed'><p style='position: absolute'>c</p></div>");

        BoxTree.Write(body.Content).Should().Be("[()[\"a\"\"b\"] div[*p[\"c\"]]]");
        bench.Fixed.Select(one => one.Box).Select(box => (box.Source.Element.LocalName, (box as BlockBox)?.Kind)).Should().Equal(("b", BlockKind.Root), ("i", BlockKind.Root), ("img", null));
        BoxTree.Write(((BlockBox)bench.Fixed[0].Box).Content).Should().Be("[\"1\"]");

        bench.BodyOf("a");
        bench.Fixed.Should().BeEmpty();
    }

    /// <summary>The root is in no box that it could be fixed in.</summary>
    [Fact]
    public void A_root_that_is_fixed_is_the_root_all_the_same()
    {
        var bench = new LayoutBench();

        bench.Build(LayoutBench.Parse("<html style='position: fixed'>a")).Should().NotBeNull();
        bench.Fixed.Should().BeEmpty();
    }

    [Theory]
    [InlineData("flex")]
    [InlineData("grid")]
    public void So_does_each_child_of_a_flexible_box_or_of_a_grid(string display)
    {
        var box = BlocksIn($"<div style='display: {display}'><p>a</p></div>").Single();

        ((BlockBox)((BlockChildren)box.Content.Value!).Single()).Kind.Should().Be(BlockKind.Root);
    }

    /// <summary>How the root overflows is how the page does, and where the root says nothing of it, how the body does.</summary>
    [Theory]
    [InlineData("overflow: hidden", "", false, BlockKind.Flow)]
    [InlineData("overflow: clip", "overflow: hidden", true, BlockKind.Root)]
    [InlineData("overflow: hidden", "overflow: clip", true, BlockKind.Flow)]
    [InlineData("", "overflow: hidden", false, BlockKind.Flow)]
    internal void The_page_takes_what_the_root_or_else_the_body_does_with_what_overflows(string root, string body, bool isBodyClipped, BlockKind bodyKind)
    {
        var html = (BlockBox)new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><html style='{root}'><body style='{body}'><div style='overflow: hidden'>a</div>"))!;
        var inside = (BlockBox)((BlockChildren)html.Content.Value!).Single();

        html.IsClipped.Should().BeFalse();
        (inside.IsClipped, inside.Kind).Should().Be((isBodyClipped, bodyKind));
        ((BlockBox)((BlockChildren)inside.Content.Value!).Single()).IsClipped.Should().BeTrue();
    }

    [Fact]
    public void A_root_that_is_not_displayed_has_no_box() =>
        new LayoutBench().Build(LayoutBench.Parse("<!doctype html><html style='display: none'><body>a")).Should().BeNull();

    [Theory]
    [InlineData("inline")]
    [InlineData("contents")]
    [InlineData("inline-block")]
    public void A_root_is_a_block_whatever_it_says(string display) =>
        BoxTree.Write(new LayoutBench().Build(LayoutBench.Parse($"<!doctype html><html style='display: {display}'><body>a"))!).Should().Be("*html[body[\"a\"]]");

    [Fact]
    public void A_root_that_is_an_image_is_one() => new LayoutBench().Build(new HtmlParser().ParseDocument("<img>").QuerySelector("img")!).Should().BeOfType<ReplacedBox>();

    [Theory]
    [InlineData("<b data-before=\"content: 'x'\" data-after=\"content: 'y'\">a</b>", "[b(b::before(\"x\")\"a\"b::after(\"y\"))]")]
    [InlineData("<div data-before=\"content: 'x'; display: block\" data-after=\"content: ''; display: block\">a</div>", "[div[div::before[\"x\"] ()[\"a\"] div::after[]]]")]
    [InlineData("<div data-before=\"content: 'x'; display: inline-block\">a</div>", "[div[*div::before[\"x\"]\"a\"]]")]
    [InlineData("<div data-before=\"content: 'x'; display: contents\">a</div>", "[div[\"x\"\"a\"]]")]
    [InlineData("<div data-before=\"content: 'x'; display: none\" data-after=\"content: none\">a</div>", "[div[\"a\"]]")]
    [InlineData("<div data-before=\"content: normal\" data-after=\"color: red\">a</div>", "[div[\"a\"]]")]
    [InlineData("<div style='display: contents' data-before=\"content: 'x'\">a</div>", "[div::before(\"x\")\"a\"]")]
    [InlineData("<div style='display: none' data-before=\"content: 'x'\">a</div>", "[]")]
    [InlineData("<div style='display: flex' data-before=\"content: 'x'; display: block\"></div>", "[*div[*div::before[\"x\"]]]")]
    public void Parts_of_an_element_are_in_it_where_their_style_gives_them_a_content(string body, string expected) =>
        BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    [Theory]
    [InlineData("<b> a  \t\n b </b> c", "[b(\"a b \")\"c\"]")]
    [InlineData("<div>\n a</div>", "[div[\"a\"]]")]
    [InlineData("a <b> </b> c", "[\"a \"b()\"c\"]")]
    [InlineData("a<br> b", "[\"a\"\"\\n\"\"b\"]")]
    [InlineData("<div> </div>", "[div[]]")]
    [InlineData("<div style='display: inline-block'></div> a", "[*div[]\" a\"]")]
    [InlineData("<pre> a\t\n b </pre>", "[pre[\" a\t\\n b \"]]")]
    [InlineData("<pre>a\n<span style='white-space: normal'> b</span></pre>", "[pre[\"a\\n\"span(\"b\")]]")]
    [InlineData("<pre>a <span style='white-space: normal'> b</span></pre>", "[pre[\"a \"span(\" b\")]]")]
    [InlineData("<div style='white-space: pre-line'> a  \n  \n b </div>", "[div[\"a\\n\\nb \"]]")]
    [InlineData("<div style='white-space: pre-line'>a <b> \nb</b></div>", "[div[\"a\"b(\"\\nb\")]]")]
    [InlineData("<div style='white-space: pre-line'><i>a</i><i> </i><b>\nb</b></div>", "[div[i(\"a\")i()b(\"\\nb\")]]")]
    [InlineData("<div style='white-space-collapse: preserve-spaces'>a\n\tb</div>", "[div[\"a  b\"]]")]
    [InlineData("<div style='white-space-collapse: break-spaces'>a \n b</div>", "[div[\"a \\n b\"]]")]
    [InlineData("a\u200B\nb\n\u200Bc d\u200B e", "[\"a\u200Bb\u200Bc d\u200B e\"]")]
    [InlineData("a\n<b>\u200Bb</b>", "[\"a\"b(\"\u200Bb\")]")]
    [InlineData("ab<b>cd \n\u200Be</b>", "[\"ab\"b(\"cd\u200Be\")]")]
    [InlineData("a <b>\n\u200Bb</b>", "[\"a\"b(\"\u200Bb\")]")]
    [InlineData("a\u00A0 \u3000b", "[\"a\u00A0 \u3000b\"]")]
    public void White_space_collapses_across_elements_as_their_styles_say(string body, string expected) => BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    [Fact]
    public void Each_text_has_its_language_as_the_parts_of_its_element_do()
    {
        var content = (InlineContent)new LayoutBench().BodyOf("a<b lang=tr data-before='content: \"b\"'>c<i>d</i><br></b><b lang=''>e</b>").Content.Value!;

        content.Items.OfType<InlineText>().Select(text => (content.Text.Substring(text.Start, text.Length), text.Source.Language))
            .Should().Equal(("a", ""), ("b", "tr"), ("c", "tr"), ("d", "tr"), ("\n", "tr"), ("e", ""));
    }

    [Fact]
    public void Letters_are_those_of_the_document_whatever_their_style_makes_of_them() =>
        ((InlineContent)new LayoutBench().BodyOf("<b style='text-transform: uppercase'>stra\u00DFe</b>").Content.Value!).Text.Should().Be("stra\u00DFe");

    [Fact]
    public void The_text_of_lines_is_what_its_parts_say_it_is()
    {
        var content = (InlineContent)BlocksIn("<p>a <b> \nb</b> <img> c<br> d </p>").Single().Content.Value!;
        var place = 0;

        foreach (var item in content.Items)
        {
            switch (item)
            {
                case InlineText text:
                    text.Start.Should().Be(place);
                    place += text.Length;
                    break;
                case InlineAtomic atomic:
                    atomic.Start.Should().Be(place++);
                    break;
                case InlineAside aside:
                    aside.Start.Should().Be(place);
                    break;
                case InlineClear clear:
                    clear.Start.Should().Be(place);
                    break;
            }
        }

        place.Should().Be(content.Text.Length);
    }

    [Fact]
    public void An_anonymous_block_has_the_style_that_is_inherited_and_no_other()
    {
        var anonymous = (BlockBox)((BlockChildren)BlocksIn("<div style='color: red; margin: 10px; overflow: hidden'>a<p>b</p></div>").Single().Content.Value!).First();

        anonymous.Kind.Should().Be(BlockKind.Anonymous);
        anonymous.Style.Text.Color.Should().Be(new ColorValue(255, 0, 0, 1));
        anonymous.Style.ValueOf("margin-top").Should().Be("0px");
    }

    /// <summary>A block cuts all the inline boxes around it: with a copy of them each time, 5,000 blocks in 500 boxes would take 2.5 million of them, and a document has as many as it likes.</summary>
    [Fact]
    public void Inline_boxes_that_many_blocks_cut_are_not_copied_for_each()
    {
        var html = new StringBuilder().Insert(0, "<b>", 500).Insert(1500, "<p>a</p>b", 5_000).ToString();
        var contents = ((BlockChildren)new LayoutBench().BodyOf(html).Content.Value!).Cast<BlockBox>().Where(box => box.Kind == BlockKind.Anonymous).Select(box => (InlineContent)box.Content.Value!).ToList();

        contents.Should().HaveCount(5_001);
        contents[1].Around.Should().NotBeNull();
        contents.Skip(1).Should().AllSatisfy(content => content.Around.Should().BeSameAs(contents[1].Around));
    }

    [Fact]
    public void Boxes_nested_deep_are_made_on_no_stack_of_the_thread()
    {
        var html = new HtmlParser(new HtmlParserOptions { MaximumDepth = int.MaxValue }).ParseDocument(LayoutBench.Start + new StringBuilder().Insert(0, "<section>", 50_000)).DocumentElement;
        Box? box = null;
        OnSmallStack(() => box = new LayoutBench().Build(html));
        var depth = 0;

        while (box is BlockBox { Content: BlockChildren children })
        {
            (box, depth) = (children.FirstOrDefault(), depth + 1);
        }

        depth.Should().Be(50_002);
    }

    [Fact]
    public void A_build_that_is_cancelled_stops()
    {
        var html = LayoutBench.Parse(LayoutBench.Start + "<p>a");

        FluentActions.Invoking(() => new LayoutBench { Cancellation = new CancellationToken(canceled: true) }.Build(html)).Should().Throw<OperationCanceledException>();
    }

    internal static void OnSmallStack(Action action)
    {
        Exception? thrown = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    thrown = exception;
                }
            },
            256 * 1024);
        thread.Start();
        thread.Join();
        thrown.Should().BeNull();
    }

    private static IEnumerable<BlockBox> BlocksIn(string body) => ((BlockChildren)new LayoutBench().BodyOf(body).Content.Value!).Cast<BlockBox>();
}
