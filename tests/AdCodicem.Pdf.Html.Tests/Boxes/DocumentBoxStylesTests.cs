using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>The boxes of documents whose styles are those of the cascade, the engine's own stylesheet included, as a render has them.</summary>
public class DocumentBoxStylesTests
{
    [Fact]
    public void Documents_say_what_their_references_do()
    {
        var pairs = WebPlatformTests.Pairs().ToList();

        pairs.Should().HaveCountGreaterThan(300);
        pairs.Select(pair => $"{pair.Name}: {TextOf(pair.Html)}").Should().Equal(pairs.Select(pair => $"{pair.Name}: {TextOf(pair.Reference)}"));

        static string TextOf(string html) => GeneratedTextTests.TextOf(Build(html));
    }

    /// <summary>What is not displayed is passed over with all that is in it, and a part is asked for once what is between is known.</summary>
    [Theory]
    [InlineData("<div><p>a<b hidden><i>x</i></b><p>b</div><p>c", "[div[p[\"a\"] p[\"b\"]] p[\"c\"]]")]
    [InlineData("<style>div::after { content: 'z' } i::after { content: 'y' }</style><div><p>a <i>b</i></p></div>", "[div[p[\"a \"i(\"b\"i::after(\"y\"))] ()[div::after(\"z\")]]]")]
    [InlineData("<ol start=4><li>a<li value=9>b<li>c", "[ol[li<\"4. \">[\"a\"] li<\"9. \">[\"b\"] li<\"10. \">[\"c\"]]]")]
    [InlineData("<style>p::before { content: 'a'; display: list-item; list-style-type: lower-roman } p::before::marker { color: red }</style><p>b", "[p[p::before<\"i. \">[\"a\"] ()[\"b\"]]]")]
    [InlineData("<style>@counter-style x { system: cyclic; symbols: '>'; suffix: ' ' } ul { list-style-type: x }</style><ul><li>a", "[ul[li<\"> \">[\"a\"]]]")]
    [InlineData("<style>@layer a, b; @layer b { @counter-style x { system: cyclic; symbols: b } } @layer a { @counter-style x { system: cyclic; symbols: a } } ul { list-style-type: x }</style><ul><li>a", "[ul[li<\"b. \">[\"a\"]]]")]
    [InlineData("<p lang=fr><q>a</q>", "[p[q(q::before(\"«\")\"a\"q::after(\"»\"))]]")]
    public void Boxes_have_the_styles_of_the_cascade(string body, string expected) =>
        BoxTree.Write(((BlockBox)((BlockChildren)((BlockBox)Build($"<!doctype html>{body}")).Content.Value!).Single()).Content).Should().Be(expected);

    /// <summary>The language is that <c>:lang()</c> asks for: <c>xml:lang</c> in SVG, and what the head says of the document.</summary>
    [Fact]
    public void A_box_has_the_language_selectors_see()
    {
        var bench = new DocumentBench("<!doctype html><meta http-equiv=content-language content=nl><p>a<p lang=de>b<svg xml:lang=fr></svg>");
        var styles = new DocumentBoxStyles(bench.Tree, bench.Styles);

        Enumerable.Range(0, bench.Tree.Count).Select(index => bench.Tree[index].Source).Select(element => $"{element.LocalName} {styles.LanguageOf(element)}")
            .Should().Equal("html nl", "head nl", "meta nl", "body nl", "p nl", "p de", "svg fr");
    }

    /// <summary>What no text inherits is not the marker's, whatever says it, but for its content, its counters and the direction of its text.</summary>
    [Theory]
    [InlineData("width: 1px", "width", "auto")]
    [InlineData("display: none", "display", "inline")]
    [InlineData("margin-inline-start: 5px !important", "margin-left", "0px")]
    [InlineData("all: inherit", "padding-left", "0px")]
    [InlineData("all: inherit", "color", "rgb(0, 128, 0)")]
    [InlineData("--w: 3px; padding: var(--w)", "padding-left", "0px")]
    [InlineData("color: red", "color", "rgb(255, 0, 0)")]
    [InlineData("content: 'x'", "content", "\"x\"")]
    [InlineData("counter-increment: c 2", "counter-increment", "c 2")]
    [InlineData("counter-set: c 2", "counter-set", "c 2")]
    [InlineData("counter-reset: c 2", "counter-reset", "c 2")]
    [InlineData("unicode-bidi: embed", "unicode-bidi", "embed")]
    [InlineData("direction: rtl", "direction", "rtl")]
    [InlineData("", "unicode-bidi", "isolate")]
    [InlineData("", "white-space-collapse", "preserve")]
    public void A_marker_has_what_applies_to_one(string declarations, string property, string expected)
    {
        const string Item = "{ content: 'x'; display: list-item; color: green; padding: 7px }";
        var bench = new DocumentBench($"<!doctype html><style>p, p::before, p::after {Item} p::marker, p::before::marker, p::after::marker {{ {declarations} }}</style><p id=x>a");
        var element = bench.IndexOf("#x");

        bench[element, CssPseudoElement.Marker]!.ValueOf(property).Should().Be(expected);
        bench[element, CssPseudoElement.BeforeMarker]!.ValueOf(property).Should().Be(expected);
        bench[element, CssPseudoElement.AfterMarker]!.ValueOf(property).Should().Be(expected);
    }

    /// <summary>One rule may be of a marker and of another part, which have the same number for it and not the same style.</summary>
    [Fact]
    public void A_rule_of_a_marker_and_of_another_part_gives_each_its_own()
    {
        var bench = new DocumentBench("<!doctype html><style>p { display: list-item } p::before, p::marker { all: unset; content: 'x'; width: 1px }</style><p id=x>a");

        bench[bench.IndexOf("#x"), CssPseudoElement.Before]!.ValueOf("width").Should().Be("1px");
        bench[bench.IndexOf("#x"), CssPseudoElement.Marker]!.ValueOf("width").Should().Be("auto");
    }

    [Fact]
    public void What_is_no_list_item_has_no_marker()
    {
        var bench = new DocumentBench("<!doctype html><style>p::before { content: 'x' } p::marker, p::before::marker { color: red }</style><p id=x>a");

        bench[bench.IndexOf("#x"), CssPseudoElement.Marker].Should().BeNull();
        bench[bench.IndexOf("#x"), CssPseudoElement.BeforeMarker].Should().BeNull();
    }

    [Fact]
    public void A_block_of_no_element_inherits_and_is_made_once()
    {
        var bench = new DocumentBench("<!doctype html><p id=x style='color: red; width: 1px'>a");
        var style = bench.Styles.AnonymousIn(bench["#x"]);

        style.ValueOf("display").Should().Be("block");
        style.ValueOf("color").Should().Be("rgb(255, 0, 0)");
        style.ValueOf("width").Should().Be("auto");
        bench.Styles.AnonymousIn(bench["#x"]).Should().BeSameAs(style);
    }

    private static Box Build(string html)
    {
        var bench = new DocumentBench(html);
        var styles = new DocumentBoxStyles(bench.Tree, bench.Styles);
        var guard = new LimitGuard(PdfRenderOptions.Default, new RenderFindings(100));
        var generated = new GeneratedContent(styles, new CounterStyles(bench.Rules.CounterStyles), guard, _ => new HtmlLocation("test", 1, 1), new CounterScopes());

        return new BoxBuilder(styles, generated, TestContext.Current.CancellationToken).Build(bench.Tree[0].Source)!;
    }
}
