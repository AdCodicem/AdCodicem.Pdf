using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Holds the pages of documents to those of the page each is compared with in web-platform-tests: the sheets, and what each has painted on it.</summary>
public sealed partial class PagedDocumentTests
{
    [Fact]
    public void A_document_has_the_pages_of_the_one_it_is_compared_with()
    {
        var pairs = WebPlatformTests.Paged().Where(pair => pair.Name.Contains("-print", StringComparison.Ordinal)).ToList();

        pairs.Should().HaveCountGreaterThan(40);
        pairs.Where(pair => Drawn(pair.Html) is var drawn && (drawn != Drawn(pair.Reference) || !drawn.Any(char.IsLetter))).Select(pair => pair.Name).Should().BeEmpty();
    }

    /// <summary>The suite says with columns what it says of pages too: each is a page here, drawn beside the one before. A test is a green square, where nothing is wrong.</summary>
    [Fact]
    public void Columns_laid_out_as_pages_make_a_green_square()
    {
        var pages = WebPlatformTests.Paged().Where(pair => !pair.Name.Contains("-print", StringComparison.Ordinal)).ToList();

        pages.Should().HaveCountGreaterThan(20);
        pages.Where(page => !GreenSquare().IsMatch(DrawnInColumns(page.Html))).Select(page => page.Name).Should().BeEmpty();
    }

    /// <summary>Its color is the only one there is.</summary>
    [GeneratedRegex("""^ #008000\(8 \d+ 100 100\) [^#]*$""")]
    private static partial Regex GreenSquare();

    [GeneratedRegex("""(?<=break-(before|after):\s*)column|(?<=break-inside:\s*avoid)-column""")]
    private static partial Regex ColumnBreak();

    /// <summary>Draws a document on one sheet, the columns in it as pages side by side.</summary>
    private static string DrawnInColumns(string html)
    {
        var bench = new LayoutBench();
        var pages = new PlainLines { KeepsLetters = true };
        var root = bench.Build(LayoutBench.Parse(ColumnBreak().Replace(html, match => match.Value == "column" ? "page" : string.Empty)))!;
        var placed = LayoutBench.LayOut(root, pages);
        var said = new StringBuilder();
        Draw(placed, new PageSheet(800, 600, default, default, default, Documents.PdfPageRotation.None), pages, said, Columns);

        return said.ToString();

        IEnumerable<PlacedFragment>? Columns(BoxFragment box)
        {
            if (box.Box is not BlockBox { Style: var style } block || style.Page.ColumnCount is not NumberValue { Number: var count })
            {
                return null;
            }

            var edges = box.Border + box.Padding;
            var width = (box.Width - edges.Across).Pixels;
            var gap = style.Flex.ColumnGap is LengthValue length ? length.Pixels : style.Font.FontSize;
            var each = (width - (gap * (count - 1))) / count;
            var content = new BlockBox(bench.AnonymousIn(style), block.Source, BlockKind.Root, block.Content);

            return new PageBench(pages) { WidthOf = _ => each, HeightOf = _ => (box.Height - edges.Down).Pixels }.Paginate(content).Take(50).Select((page, index) =>
                page.Root is { } part ? part with { Left = part.Left + edges.Left + LayoutUnit.Of(index * (each + gap)), Top = part.Top + edges.Top } : default).Where(part => part.Fragment is not null).ToList();
        }
    }

    [GeneratedRegex("""@page\s*(?<name>[\w-]*)\s*(:(?<side>first|left|right|blank))?\s*\{(?<body>[^}]*)\}""")]
    private static partial Regex PageRule();

    [GeneratedRegex("""size:\s*(?<width>[\d.]+)(?<unit>in|px|cm)?(\s+(?<height>[\d.]+)(?<unit2>in|px|cm)?)?""")]
    private static partial Regex Size();

    [GeneratedRegex("""margin:\s*(?<margin>[\d.]+)(?<unit>in|px|cm)?""")]
    private static partial Regex Margin();

    private static string Drawn(string html)
    {
        var bench = new LayoutBench();
        var rules = PageRule().Matches(html).ToList();
        var pages = new PageBench(new PlainLines { KeepsLetters = true }) { WidthOf = page => SheetOf(page).Width, HeightOf = page => SheetOf(page).Height, MarginOf = page => SheetOf(page).Margin };
        var said = new StringBuilder();

        foreach (var page in pages.Paginate(bench.Build(LayoutBench.Parse(html))!).Take(200))
        {
            said.Append(CultureInfo.InvariantCulture, $"{page.Sheet.Width:0.#}x{page.Sheet.Height:0.#}:");

            if (page.Root is { } root)
            {
                Draw(root, page.Sheet, pages.Lines, said);
            }

            said.Append('\n');
        }

        return said.Replace(" \n", "\n").Replace("  ", " ").ToString();

        // The pages are of five inches by three, with margins of half an inch, unless the document says otherwise.
        (double Width, double Height, double Margin) SheetOf(PageTraits page)
        {
            var (width, height, margin) = (480d, 288d, 48d);

            foreach (var rule in rules.OrderBy(rule => (rule.Groups["name"].Length > 0, rule.Groups["side"].Length > 0)))
            {
                var side = rule.Groups["side"].Value;

                if ((rule.Groups["name"].Length > 0 && rule.Groups["name"].Value != page.Name)
                    || (side == "first" && page.Number > 1) || (side == "left" && page.Side != PageSide.Left) || (side == "right" && page.Side != PageSide.Right) || (side == "blank" && !page.IsBlank))
                {
                    continue;
                }

                if (Size().Match(rule.Groups["body"].Value) is { Success: true } size)
                {
                    width = PixelsOf(size.Groups["width"], size.Groups["unit"]);
                    height = size.Groups["height"].Success ? PixelsOf(size.Groups["height"], size.Groups["unit2"]) : width;
                }

                if (Margin().Match(rule.Groups["body"].Value) is { Success: true } around)
                {
                    margin = PixelsOf(around.Groups["margin"], around.Groups["unit"]);
                }
            }

            return (width - (2 * margin), height - (2 * margin), margin);
        }

        static double PixelsOf(Group number, Group unit) =>
            double.Parse(number.Value, CultureInfo.InvariantCulture) * (unit.Value switch { "in" => 96, "cm" => 96 / 2.54, _ => 1 });
    }

    /// <summary>Writes the colors of a page as the rectangles a scan of it finds, then its letters.</summary>
    private static void Draw(PlacedFragment root, PageSheet sheet, PlainLines lines, StringBuilder said, Func<BoxFragment, IEnumerable<PlacedFragment>?>? columns = null)
    {
        var (width, height) = ((int)Math.Ceiling(sheet.Width), (int)Math.Ceiling(sheet.Height));
        var colors = new int[height, width];
        List<string> letters = [];
        var (area, page) = (sheet.Content, (0, 0, width, height));

        // What is behind the root, or the body where the root has nothing, is behind all of the page (CSS Backgrounds 3, section 2.11).
        var canvas = new[] { root.Fragment }.Concat(root.Fragment.Children.Select(child => child.Fragment)).OfType<BoxFragment>().FirstOrDefault(IsColored)?.Box;

        if (canvas is not null)
        {
            Fill(area.Left, area.Top, area.Left + area.Width, area.Top + area.Height, canvas.Style.ColorOf(canvas.Style.Background.BackgroundColor), page);
        }

        Paint(root, area.Left, area.Top, page);

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = colors[y, x];

                if (color == 0 || (color & 0xFFFFFF) == 0xFFFFFF)
                {
                    continue;
                }

                var (right, bottom) = (x, y);

                while (right < width && colors[y, right] == color)
                {
                    right++;
                }

                while (bottom < height && Enumerable.Range(x, right - x).All(at => colors[bottom, at] == color))
                {
                    bottom++;
                }

                said.Append(CultureInfo.InvariantCulture, $" #{color & 0xFFFFFF:X6}({x} {y} {right - x} {bottom - y})");

                for (var row = y; row < bottom; row++)
                {
                    for (var at = x; at < right; at++)
                    {
                        colors[row, at] = 0;
                    }
                }
            }
        }

        said.Append(' ').AppendJoin(' ', letters.Order(StringComparer.Ordinal));

        void Paint(PlacedFragment placed, double left, double top, (double Left, double Top, double Right, double Bottom) clip)
        {
            (left, top) = (left + placed.Left.Pixels, top + placed.Top.Pixels);
            var (right, bottom) = (left + placed.Fragment.Width.Pixels, top + placed.Fragment.Height.Pixels);

            switch (placed.Fragment)
            {
                case BoxFragment box:
                    var (style, border) = (box.Box.Style, box.Border);

                    if (box.Box != canvas)
                    {
                        Fill(left, top, right, bottom, style.ColorOf(style.Background.BackgroundColor), clip);
                    }

                    Fill(left, top, right, top + border.Top.Pixels, style.ColorOf(style.Border.BorderTopColor), clip);
                    Fill(left, bottom - border.Bottom.Pixels, right, bottom, style.ColorOf(style.Border.BorderBottomColor), clip);
                    Fill(left, top, left + border.Left.Pixels, bottom, style.ColorOf(style.Border.BorderLeftColor), clip);
                    Fill(right - border.Right.Pixels, top, right, bottom, style.ColorOf(style.Border.BorderRightColor), clip);

                    if (box.Box is BlockBox { IsClipped: true })
                    {
                        clip = style.Box.OverflowX == Keyword.Visible ? clip : (Math.Max(clip.Left, left), clip.Top, Math.Min(clip.Right, right), clip.Bottom);
                        clip = style.Box.OverflowY == Keyword.Visible ? clip : (clip.Left, Math.Max(clip.Top, top), clip.Right, Math.Min(clip.Bottom, bottom));
                    }

                    break;

                case CutFragment:
                    clip = Within(clip, (clip.Left, top, clip.Right, bottom));
                    break;

                case LineFragment line:
                    foreach (var (letter, at) in lines.Letters[line])
                    {
                        if (!char.IsWhiteSpace(letter) && left + at.Pixels < clip.Right && top < clip.Bottom && bottom > clip.Top)
                        {
                            letters.Add(string.Create(CultureInfo.InvariantCulture, $"{letter}@{left + at.Pixels:0},{top + line.FirstLine!.Value.Baseline.Pixels:0}"));
                        }
                    }

                    break;
            }

            foreach (var child in (placed.Fragment is BoxFragment inside ? columns?.Invoke(inside) : null) ?? placed.Fragment.Children)
            {
                Paint(child, left, top, clip);
            }
        }

        static bool IsColored(BoxFragment box) => box.Box.Style.ColorOf(box.Box.Style.Background.BackgroundColor).Alpha > 0;

        static (double Left, double Top, double Right, double Bottom) Within((double Left, double Top, double Right, double Bottom) one, (double Left, double Top, double Right, double Bottom) other) =>
            (Math.Max(one.Left, other.Left), Math.Max(one.Top, other.Top), Math.Min(one.Right, other.Right), Math.Min(one.Bottom, other.Bottom));

        void Fill(double left, double top, double right, double bottom, ColorValue color, (double Left, double Top, double Right, double Bottom) clip)
        {
            (left, top, right, bottom) = Within((left, top, right, bottom), clip);

            for (var y = (int)Math.Round(top); color.Alpha > 0 && y < (int)Math.Round(bottom); y++)
            {
                for (var x = (int)Math.Round(left); x < (int)Math.Round(right); x++)
                {
                    colors[y, x] = (1 << 24) | ((int)color.Red << 16) | ((int)color.Green << 8) | (int)color.Blue;
                }
            }
        }
    }
}
