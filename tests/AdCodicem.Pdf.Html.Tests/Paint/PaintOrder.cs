using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Paint;
using AdCodicem.Pdf.Html.Tests.Layout;
using AdCodicem.Pdf.Html.Tests.Text;

namespace AdCodicem.Pdf.Html.Tests.Paint;

/// <summary>Draws the pages of a document whose elements with an <c>id</c> each have a background of their own, to read which is drawn after which.</summary>
internal static partial class PaintOrder
{
    /// <summary>Writes the order of the backgrounds on each page, <c>a b | c</c>, of boxes of 40 by 40 pixels unless they say otherwise. At most 255 have one.</summary>
    /// <param name="body">What is in the body.</param>
    /// <param name="bench">What makes the pages.</param>
    internal static string Of(string body, PageBench? bench = null)
    {
        var root = LayoutBench.Parse($"<!doctype html><body style='margin: 0; line-height: 20px; font-size: 10px'>{body}");
        var elements = root.QuerySelectorAll("[id]");

        for (var index = 0; index < elements.Length; index++)
        {
            elements[index].SetAttribute("style", string.Create(CultureInfo.InvariantCulture, $"width: 40px; height: 40px; margin: 0; background: rgb({index + 1}, 0, 0); {elements[index].GetAttribute("style")}"));
        }

        return string.Join(" | ", (bench ?? new PageBench()).PagesOf(root).Select(page => string.Join(' ', Color().Matches(Draw(page)).Select(color => elements[IndexOf(color)].Id))));
    }

    /// <summary>Gives the operators of a page, those of what is on every page where it is drawn.</summary>
    internal static string Draw(LaidOutPage page)
    {
        var drawn = new List<FixedPart>();
        using var document = (GeneratedDocument)new PdfGenerator(fonts: ShapingBench.Fonts).Begin(Stream.Null);
        var content = DrawOn(painter => painter.Paint(page.Root, page.Fixed, part =>
        {
            drawn.Add(part);

            return document.AddForm(new PdfRectangle(0, 0, 1, 1), static _ => { });
        }));
        var next = 0;

        return Drawing().Replace(content, _ => DrawOn(painter =>
        {
            foreach (var box in drawn[next].Boxes)
            {
                painter.Paint(box);
            }

            next++;
        }));

        string DrawOn(Action<FragmentPainter> draw)
        {
            var output = new ArrayBufferWriter<byte>();
            draw(new FragmentPainter(new GeneratedPage(document, output, PdfPageSize.A4, PdfPageRotation.None), left: 0, top: 750, backdrop: null, new PageTotalForms(document), CancellationToken.None));

            return Encoding.Latin1.GetString(output.WrittenSpan);
        }
    }

    private static int IndexOf(Match color) => (int)Math.Round(double.Parse(color.Groups[1].Value, CultureInfo.InvariantCulture) * 255) - 1;

    [GeneratedRegex("([0-9.]+) 0 0 rg")]
    private static partial Regex Color();

    [GeneratedRegex("/[^ ]+ Do")]
    private static partial Regex Drawing();
}
