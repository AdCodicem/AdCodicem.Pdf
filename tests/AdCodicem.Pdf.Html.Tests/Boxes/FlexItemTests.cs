using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>What the items of a flexible box are (CSS Flexible Box Layout 1, section 4).</summary>
public class FlexItemTests
{
    /// <summary>Each element is one, whatever it would be in a text, and so is a text that nothing parts; white space alone is none.</summary>
    [Theory]
    [InlineData("<div style='display: flex'>a <b>b</b> c</div>", "[*div[()[\"a \"] *b[\"b\"] ()[\"c\"]]]")]
    [InlineData("<div style='display: flex'> <b>b</b>\n <i>c</i> </div>", "[*div[*b[\"b\"] *i[\"c\"]]]")]
    [InlineData("<div style='display: flex; white-space: pre'> <b>b</b> </div>", "[*div[*b[\"b\"]]]")]
    [InlineData("<div style='display: flex'>a<br>b</div>", "[*div[()[\"a\"\"\\n\"\"b\"]]]")]
    [InlineData("<div style='display: flex'><br></div>", "[*div[()[\"\\n\"]]]")]
    [InlineData("<div style='display: flex'></div>", "[*div[]]")]
    [InlineData("<div style='display: flex'><img></div>", "[*div[<img>]]")]
    [InlineData("<div style='display: flex'>a<b style='display: contents'>b<i>c</i></b></div>", "[*div[()[\"a\"\"b\"] *i[\"c\"]]]")]
    [InlineData("<div style='display: flex' data-before='content: \"x\"' data-after='content: \"y\"'>a</div>", "[*div[*div::before[\"x\"] ()[\"a\"] *div::after[\"y\"]]]")]
    [InlineData("<div style='display: flex'><b style='float: left'>b</b></div>", "[*div[*b[\"b\"]]]")]
    public void Elements_and_texts_are_items(string body, string expected) => BoxTree.Write(new LayoutBench().BodyOf(body).Content).Should().Be(expected);

    /// <summary>A text of one that floats is white space alone, and is none either.</summary>
    [Fact]
    public void A_box_in_a_text_is_no_white_space() =>
        BoxTree.Write(new LayoutBench().BodyOf("<div style='display: flex'><b style='display: contents'><i style='display: contents'> <u>u</u> </i> </b></div>").Content).Should().Be("[*div[*u[\"u\"]]]");

    /// <summary>A box out of the flow is no item, but parts the text it is in.</summary>
    [Fact]
    public void A_box_out_of_the_flow_parts_a_text()
    {
        var box = new LayoutBench().BodyOf("<div style='display: flex'>a<b style='position: absolute'>b</b>c</div>");
        var children = (BlockChildren)((BlockBox)((BlockChildren)box.Content.Value!).Single()).Content.Value!;

        children.Select(static child => (child.IsItem, child.Placing)).Should().Equal((true, BoxPlacing.InFlow), (true, BoxPlacing.Absolute), (true, BoxPlacing.InFlow));
    }

    /// <summary>The part of an element, which has a text and no more, makes one item of it.</summary>
    [Theory]
    [InlineData("content: \"x\"; display: flex", "[*p[*p::before[()[\"x\"]]]]")]
    [InlineData("content: \" \"; display: flex", "[*p[*p::before[]]]")]
    [InlineData("content: \"\"; display: flex", "[*p[*p::before[]]]")]
    public void A_text_that_is_generated_is_an_item(string before, string expected) =>
        BoxTree.Write(new LayoutBench().BodyOf($"<p style='display: flex; margin: 0' data-before='{before}'></p>").Content).Should().Be(expected);
}
