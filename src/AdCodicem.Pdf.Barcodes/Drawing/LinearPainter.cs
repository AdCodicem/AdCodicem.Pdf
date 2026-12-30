using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Draws a linear code: its background, its text, then its bars in one path and one fill.</summary>
internal static class LinearPainter
{
    /// <summary>The size of the text, in modules, unless the height or the width leaves less room: that of a retail code's digits, about.</summary>
    private const double TextModules = 10;

    /// <summary>The part of the height the text's size is at most.</summary>
    private const double TextShare = 0.25;

    /// <summary>How high the text's baseline is, as a part of its size: what the letters of common faces go under it by.</summary>
    private const double Baseline = 0.22;

    /// <summary>What the text takes of the height, as a part of its size: up to the top of its capitals, and a gap under the bars.</summary>
    private const double TextRoom = 1.1;

    /// <summary>Draws a code whose measures were checked.</summary>
    /// <param name="canvas">What it is drawn on.</param>
    /// <param name="code">The code.</param>
    /// <param name="x">The left edge of its quiet zone.</param>
    /// <param name="y">Its bottom edge, that of its text where it has one.</param>
    /// <param name="module">The width of a module, in points.</param>
    /// <param name="height">Its height, in points, its text included.</param>
    /// <param name="style">How it looks.</param>
    public static void Draw(IPdfCanvas canvas, LinearBarcode code, double x, double y, double module, double height, LinearBarcodeStyle style)
    {
        // Measured before anything is drawn: a font that can no longer be read leaves the canvas as it was.
        var label = style.Text switch
        {
            BarcodeNoText => default(Label?),
            BarcodeShownText shown => Fit(canvas.Fonts, Printed(code.Text), shown.Font, module, code.Pattern.Width * module, height, style.Color),
        };

        if (style.Background.OnCanvas is { } background)
        {
            canvas.Content.Save().SetFillColor(background).Rectangle(x, y, code.WidthInModules * module, height).Fill().Restore();
        }

        var foot = 0.0;

        if (label is { } printed)
        {
            foot = printed.Style.Size * TextRoom;
            var middle = (code.LeftQuietZone + (code.Pattern.Width / 2.0)) * module;
            canvas.DrawText(printed.Text, x + middle - (printed.Width / 2), y + (printed.Style.Size * Baseline), printed.Style);
        }

        // Modules across, points upward: no bar is wider than another of as many modules.
        canvas.Content.Save().Transform(module, 0, 0, 1, x, y).SetFillColor(style.Color);
        Bars(canvas.Content, code, foot, height - foot, style.Narrowing);
        canvas.Content.Fill().Restore();
    }

    private static void Bars(PdfContentWriter content, LinearBarcode code, double foot, double height, double narrowing)
    {
        var place = code.LeftQuietZone;
        var elements = code.Pattern.Elements;

        for (var index = 0; index < elements.Length; index++)
        {
            if (index % 2 == 0)
            {
                content.Rectangle(place + (narrowing / 2), foot, elements[index] - narrowing, height);
            }

            place += elements[index];
        }
    }

    /// <summary>Gives a text the size it is drawn at, smaller where it would be wider than the bars.</summary>
    private static Label Fit(IPdfFontRegistry fonts, string text, PdfTextFont font, double module, double room, double height, PdfColor color)
    {
        var style = new PdfTextStyle { Font = font, Color = color, Size = double.Min(module * TextModules, height * TextShare) };
        var width = fonts.Measure(text, style);
        return width > room ? new(text, style with { Size = style.Size * room / width }, room) : new(text, style, width);
    }

    /// <summary>Gives a text as it is printed, a control character as a space.</summary>
    private static string Printed(string text) =>
        text.AsSpan().ContainsAnyInRange('\0', '\x1F') || text.Contains('\x7F', StringComparison.Ordinal)
            ? string.Create(text.Length, text, static (room, source) =>
            {
                for (var index = 0; index < room.Length; index++)
                {
                    room[index] = char.IsControl(source[index]) ? ' ' : source[index];
                }
            })
            : text;

    /// <summary>What is printed under the bars.</summary>
    private readonly record struct Label(string Text, PdfTextStyle Style, double Width);
}
