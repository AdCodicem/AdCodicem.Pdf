using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Finds the sheet of a page and what is around its content from its style (CSS Paged Media 3, sections 3 and 7).</summary>
/// <param name="size">The sheet of the options, which <c>size: auto</c> is.</param>
/// <param name="margins">The margins of the options, which a page whose own leave no room has.</param>
/// <param name="report">Receives what of a page cannot be.</param>
internal sealed class PageSheetReader(PdfPageSize size, PdfPageMargins margins, ICssReport report)
{
    private const string NoRoom = "The margins, the border, the padding or the size of the content leave a page of this @page rule no room, or more than a PDF may have: it has the margins of the options in place of them, or none where its sheet has no room for these.";
    private const string TooSmall = "The page this @page rule asks for is shorter or narrower than the 3 points a PDF may have: it has the sheet and the margins of the options.";
    private const string TooLarge = "The page this @page rule asks for is longer or wider than the 14,400 points a PDF may have: it is cut to that.";

    /// <summary>The longest side of a sheet, in CSS pixels.</summary>
    private const double Longest = PdfPageSize.Greatest * CssMedia.PixelsPerPoint;

    /// <summary>The shortest side of a sheet, in CSS pixels.</summary>
    private const double Shortest = PdfPageSize.Least * CssMedia.PixelsPerPoint;

    /// <summary>The least room a content is given, in CSS pixels: with less, a browser leaves what the page asks for too.</summary>
    private const double LeastRoom = 1;

    /// <summary>Gives the sheet of a page.</summary>
    /// <param name="page">Its style.</param>
    /// <returns>The sheet.</returns>
    internal PageSheet Of(PageStyle page)
    {
        var style = page.Context;
        var (width, height) = SheetOf(style.Sheet.Size);
        var isTooLarge = width > Longest || height > Longest;
        (width, height) = (Math.Min(width, Longest), Math.Min(height, Longest));
        var (border, padding) = (StyledLength.BorderOf(style), StyledLength.PaddingOf(style, width, height));
        var edges = border + padding;
        var across = PageSpan.Of(style, width, edges.Across, style.Box.Width, style.Box.MinWidth, style.Box.MaxWidth, style.Box.MarginLeft, style.Box.MarginRight);
        var down = PageSpan.Of(style, height, edges.Down, style.Box.Height, style.Box.MinHeight, style.Box.MaxHeight, style.Box.MarginTop, style.Box.MarginBottom);
        var rotation = style.Sheet.PageOrientation switch
        {
            Keyword.RotateLeft => PdfPageRotation.Clockwise270,
            Keyword.RotateRight => PdfPageRotation.Clockwise90,
            _ => PdfPageRotation.None,
        };

        var sheet = new PageSheet(
            Math.Min(across.Sheet, Longest), Math.Min(down.Sheet, Longest), new EdgeLengths(down.Start, across.End, down.End, across.Start), border, padding, rotation);

        // Asked of what is left once the sheet is cut: a margin may be longer than that.
        if (!HasRoom(sheet))
        {
            sheet = WithRoom(page, width, height, rotation);
        }

        // What is asked for may be too large and come to less, by a width of its own or for want of room.
        if ((isTooLarge || across.Sheet > Longest || down.Sheet > Longest) && (sheet.Width == Longest || sheet.Height == Longest))
        {
            Report(page, TooLarge);
        }

        return sheet;
    }

    private static bool HasRoom(PageSheet sheet) =>
        sheet is { Width: >= Shortest, Height: >= Shortest, Content: { Width: >= LeastRoom and <= Longest, Height: >= LeastRoom and <= Longest } };

    /// <summary>
    /// Gives the sheet of a page whose own leaves its content no room, or endless room, which nothing specifies. A browser takes its own page in place of it; the sheet is kept here
    /// where it can be, since a label is often given a size and no margin, those of the options being then what is too large.
    /// </summary>
    private PageSheet WithRoom(PageStyle page, double width, double height, PdfPageRotation rotation)
    {
        var around = new EdgeLengths(
            margins.Top * CssMedia.PixelsPerPoint, margins.Right * CssMedia.PixelsPerPoint, margins.Bottom * CssMedia.PixelsPerPoint, margins.Left * CssMedia.PixelsPerPoint);

        if (width < Shortest || height < Shortest)
        {
            Report(page, TooSmall);

            return new PageSheet(size.Width * CssMedia.PixelsPerPoint, size.Height * CssMedia.PixelsPerPoint, around, Border: default, Padding: default, rotation);
        }

        var sheet = new PageSheet(width, height, around, Border: default, Padding: default, rotation);
        Report(page, NoRoom);

        return HasRoom(sheet) ? sheet : sheet with { Margins = default };
    }

    private void Report(PageStyle page, string message)
    {
        // The options leave room, and are a page a PDF may have: what does not is some rule's.
        if (page.Place is { } place)
        {
            report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LayoutPageAdjusted, message, place.Source, place.Line, place.Column);
        }
    }

    /// <summary>Gives the sheet <c>size</c> asks for (section 7.1).</summary>
    private (double Width, double Height) SheetOf(StyleValue value)
    {
        var (width, height) = (size.Width * CssMedia.PixelsPerPoint, size.Height * CssMedia.PixelsPerPoint);
        ReadOnlySpan<StyleValue> items = value is ListValue list ? list.Items : [value];

        if (StyledLength.Of(items[0], whole: 0) is { } side)
        {
            return (side, StyledLength.Of(items[^1], whole: 0) ?? side);
        }

        Keyword? turn = null;

        foreach (var item in items)
        {
            switch (((KeywordValue)item).Keyword)
            {
                case Keyword.Auto:
                    break;
                case (Keyword.Portrait or Keyword.Landscape) and var asked:
                    turn = asked;
                    break;
                case var name:
                    (width, height) = SizeOf(name);
                    break;
            }
        }

        return turn switch
        {
            Keyword.Landscape => (Math.Max(width, height), Math.Min(width, height)),
            Keyword.Portrait => (Math.Min(width, height), Math.Max(width, height)),
            _ => (width, height),
        };
    }

    private static (double Width, double Height) SizeOf(Keyword name) => name switch
    {
        Keyword.A5 => Millimeters(148, 210),
        Keyword.A4 => Millimeters(210, 297),
        Keyword.A3 => Millimeters(297, 420),
        Keyword.B5 => Millimeters(176, 250),
        Keyword.B4 => Millimeters(250, 353),
        Keyword.JISB5 => Millimeters(182, 257),
        Keyword.JISB4 => Millimeters(257, 364),
        Keyword.Letter => Inches(8.5, 11),
        Keyword.Legal => Inches(8.5, 14),
        Keyword.Ledger => Inches(11, 17),
        _ => throw new InvalidOperationException($"size takes {name}, which is no size known here."),
    };

    private static (double Width, double Height) Inches(double width, double height) => (width * 96, height * 96);

    private static (double Width, double Height) Millimeters(double width, double height) => Inches(width / 25.4, height / 25.4);
}
