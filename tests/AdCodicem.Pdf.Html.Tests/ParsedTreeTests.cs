using System.Reflection;
using System.Text;
using AdCodicem.Pdf.Html.Parsing;
using AdCodicem.Pdf.Html.Rendering;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>Counting what the parser makes, and making elements that do nothing, changes no tree: AngleSharp, left alone, reads the same one.</summary>
public class ParsedTreeTests
{
    /// <summary>Every name the parser knows, but for the one left empty (below), and one it does not.</summary>
    private static readonly string[] Names =
    [
        .. typeof(TagNames).GetFields(BindingFlags.Public | BindingFlags.Static).Select(field => field.GetValue(null)).OfType<string>().Where(name => name.All(char.IsAsciiLetterOrDigit) && name != "selectedcontent"),
        "x-unknown",
    ];

    [Theory]
    [InlineData("<N a=1 src=b href=c srcdoc=d type=hidden>x<p>y</N>z")]
    [InlineData("<!DOCTYPE html><N a=1>x</N><body><N>y<N>z")]
    [InlineData("<head></head><N a=1>x</N><template></template>y")]
    [InlineData("<p><b c=1><i><N a=1>x</b>y<p>z</N>w")]
    [InlineData("<table><N a=1>x</N><tr><N>y<td>z</table>")]
    [InlineData("<table><tr><td><N a=1><table><N>x</table>y</N>")]
    [InlineData("<select><N a=1 disabled>x</N><option selected>y</select>z")]
    [InlineData("<select><button><N a=1>x</N></button><optgroup><option>y<N>z</select>")]
    [InlineData("<svg><N a=1>x</N><foreignObject><N>y</N></foreignObject></svg>z")]
    [InlineData("<math><N a=1><mi><N>x</N></mi><annotation-xml encoding=text/html><N>y</math>z")]
    [InlineData("<template><N a=1>x</N><tr><N>y</template>z")]
    [InlineData("<frameset><N a=1></N><frameset><N></frameset></frameset><N>x")]
    [InlineData("<form><N a=1>x<form>y</N></form><N>z")]
    [InlineData("<button><N a=1>x<button>y</N></button><a b=1><N>z<a>w")]
    [InlineData("<ruby>a<rt>b<N>c<rp>d</N></ruby><ul><li><N><li>x</ul></N>")]
    public async Task A_document_is_read_as_the_parser_alone_reads_it(string shape)
    {
        foreach (var name in Names)
        {
            var html = shape.Replace("N", name, StringComparison.Ordinal);

            (await ReadAsync(html)).Should().Be(ReadAlone(html), "of {0}", html);
        }
    }

    [Fact]
    public async Task What_the_engine_does_not_draw_is_left_out_of_the_tree()
    {
        const string Html = "<select><button><selectedcontent></selectedcontent></button><option selected>a</select>";
        const string Frame = "<frameset><frame src=a name=b></frameset>";

        (await ReadAsync(Html)).Should().NotBe(ReadAlone(Html)).And.Contain("SELECTEDCONTENT");
        (await ReadAsync(Frame)).Should().Contain("name=b");
    }

    private static async Task<string> ReadAsync(string html)
    {
        await foreach (var part in new DocumentReader(new LimitGuard(new PdfRenderOptions(), new RenderFindings(1))).ReadAsync(HtmlSource.FromText(html), TestContext.Current.CancellationToken))
        {
            return Written(part.Nodes);
        }

        throw new InvalidOperationException("A document has a part.");
    }

    private static string ReadAlone(string html) =>
        Written(new HtmlParser(new HtmlParserOptions { SkipComments = true, MaximumDepth = new PdfRenderLimits().MaxBoxDepth + 1 }).ParseDocument(html).ChildNodes);

    /// <summary>Writes nodes with all that the parser, a selector or the layout may ask of them.</summary>
    private static string Written(INodeList nodes)
    {
        var written = new StringBuilder();
        Write(nodes, 0);
        return written.ToString();

        void Write(INodeList children, int depth)
        {
            foreach (var node in children)
            {
                written.Append(' ', depth).Append(node.NodeName).Append(' ').Append(((Node)node).Flags).Append(' ').Append(node is IText ? node.TextContent : string.Empty);

                if (node is IElement element)
                {
                    written.Append(element.NamespaceUri);

                    foreach (var attribute in element.Attributes.Where(attribute => element.LocalName != "frame" || attribute.Name != "src"))
                    {
                        written.Append(' ').Append(attribute.Name).Append('=').Append(attribute.Value);
                    }
                }

                written.AppendLine();
                Write(node is IHtmlTemplateElement template ? template.Content.ChildNodes : node.ChildNodes, depth + 1);
            }
        }
    }
}
