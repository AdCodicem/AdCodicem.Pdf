using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Boxes;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Writes what the margins of the pages of a document hold, where each page has room for five lines.</summary>
internal sealed class MarginBench(PdfRenderOptions? options = null)
{
    /// <summary>Gets the boxes and the limits of the document.</summary>
    internal LayoutBench Document { get; } = new(options);

    /// <summary>Gets what gives the declarations of a page, from its number.</summary>
    internal Func<int, string> PageOf { get; init; } = _ => string.Empty;

    /// <summary>Gives what each page has in its margins, the boxes between <c>;</c> and the pages between <c>|</c>.</summary>
    /// <param name="body">What is in the body.</param>
    /// <param name="boxes">The declarations of each box.</param>
    internal static string Say(string body, params string[] boxes) => new MarginBench().SayAll(body, boxes);

    internal string SayAll(string body, params string[] boxes) => string.Join(" | ", PagesOf(body, boxes));

    internal IEnumerable<string> PagesOf(string body, params string[] boxes)
    {
        var root = Document.Build(LayoutBench.Parse($"<!doctype html><html lang=en><body style=\"margin: 0; line-height: 20px; font-size: 10px; orphans: 1; widows: 1\">{body}"))!;
        var margins = Document.MarginContents();

        foreach (var page in new PageBench().Paginate(root))
        {
            var context = Document.StyleOf(PageOf(page.Traits.Number));
            var styles = boxes.Select((box, index) => new PageMarginStyle((PageMarginBox)index, Document.StyleOf(box, context))).ToList();

            yield return string.Join("; ", margins.Of(page.Root, context, styles).Select(content => content switch
            {
                InlineContent lines => Write(lines, margins),
                Box box => $"<{Write(box, margins)}>",
                null => throw new InvalidOperationException(),
            }));
        }
    }

    private static string Write(InlineContent lines, PageMarginContents margins)
    {
        var said = new StringBuilder(lines.Text);

        foreach (var atomic in lines.Items.OfType<InlineAtomic>().Reverse())
        {
            said.Remove(atomic.Start, 1).Insert(
                atomic.Start,
                atomic.Box is PageCounterBox { Counter: var counter } ? GeneratedContent.IsOfAllPages(counter) ? "N" : margins.TextOf(counter) : BoxTree.Write(atomic.Box));
        }

        return said.ToString();
    }

    private static string Write(Box box, PageMarginContents margins) => box switch
    {
        BlockBox { Content: InlineContent lines } => Write(lines, margins),
        BlockBox { Content: BlockChildren children } => string.Join('/', children.Select(child => Write(child, margins))),
        _ => BoxTree.Write(box),
    };
}
