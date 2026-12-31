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

    /// <summary>The sizes a text has at least and at most, in points (<see cref="PdfLength"/>).</summary>
    private const double SmallestText = 0.0001;
    private const double LargestText = 1e9;

    /// <summary>How high the text's baseline is, as a part of its size: what the letters of common faces go under it by.</summary>
    private const double Baseline = 0.22;

    /// <summary>What the text takes of the height, as a part of its size: up to the top of its capitals, and a gap under the bars.</summary>
    private const double TextRoom = 1.1;

    /// <summary>How far the guards of a retail code go down between its digits, as a part of the text's size: five modules at its full size.</summary>
    private const double GuardDrop = 0.5;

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
        ReadOnlySpan<Label> labels = style.Text switch
        {
            BarcodeNoText => [],
            BarcodeShownText shown when code.Layout is { } layout => Fit(canvas.Fonts, code.Text, layout, shown.Font, module, height, style.Color),
            BarcodeShownText shown => [Fit(canvas.Fonts, Printed(code.Text), code.LeftQuietZone, code.Pattern.Width, shown.Font, module, height, style.Color)],
        };

        if (style.Background.OnCanvas is { } background)
        {
            canvas.Content.Save().SetFillColor(background).Rectangle(x, y, code.WidthInModules * module, height).Fill().Restore();
        }

        var size = 0.0;

        foreach (var label in labels)
        {
            size = double.Max(size, label.Style.Size);
        }

        foreach (var label in labels)
        {
            canvas.DrawText(label.Text, x + label.Left, y + (size * Baseline), label.Style);
        }

        // Modules across, points upward: no bar is wider than another of as many modules.
        canvas.Content.Save().Transform(module, 0, 0, 1, x, y).SetFillColor(style.Color);
        Bars(canvas.Content, code, size * TextRoom, size * GuardDrop, height, style.Narrowing);
        canvas.Content.Fill().Restore();
    }

    /// <summary>Gives the height, its text included, of a code whose bars have a height, or more where its text is written smaller to be no wider than they are.</summary>
    /// <param name="bars">The height of the bars, in points.</param>
    /// <param name="module">The width of a module, in points.</param>
    public static double HeightOver(double bars, double module) =>
        double.Min(bars + (module * TextModules * TextRoom), bars / (1 - (TextShare * TextRoom)));

    /// <summary>Adds the bars to the path.</summary>
    /// <param name="content">Where they are added.</param>
    /// <param name="code">The code.</param>
    /// <param name="foot">Where they start.</param>
    /// <param name="drop">How far under it the guards of a retail code do.</param>
    /// <param name="top">Where they end.</param>
    /// <param name="narrowing">What each loses, in modules.</param>
    private static void Bars(PdfContentWriter content, LinearBarcode code, double foot, double drop, double top, double narrowing)
    {
        var place = code.LeftQuietZone;
        var elements = code.Pattern.Elements;

        for (var index = 0; index < elements.Length; index++)
        {
            if (index % 2 == 0)
            {
                var start = code.Layout is { } layout && layout.IsGuard(index, elements.Length) ? foot - drop : foot;
                content.Rectangle(place + (narrowing / 2), start, elements[index] - narrowing, top - start);
            }

            place += elements[index];
        }
    }

    /// <summary>Gives the size a text is drawn at, the nearest a text has: bars go larger than a text does, and a font wide enough has its text brought under the least.</summary>
    private static PdfLength SizeOf(double points) => (PdfLength)double.Clamp(points, SmallestText, LargestText);

    /// <summary>Gives a text the size it is drawn at, smaller where it would be wider than the bars, in their middle.</summary>
    private static Label Fit(IPdfFontRegistry fonts, string text, int left, int modules, PdfTextFont font, double module, double height, PdfColor color)
    {
        var style = new PdfTextStyle { Font = font, Color = color, Size = SizeOf(double.Min(module * TextModules, height * TextShare)) };
        var room = modules * module;
        var width = fonts.Measure(text, style);
        (style, width) = width > room ? (style with { Size = SizeOf(style.Size * room / width) }, room) : (style, width);
        return new(text, style, (left * module) + ((room - width) / 2));
    }

    /// <summary>Gives the digits of a retail code their places, and one size, which the group with the least room for its digits sets.</summary>
    internal static Label[] Fit(IPdfFontRegistry fonts, string digits, DigitLayout layout, PdfTextFont font, double module, double height, PdfColor color)
    {
        var style = new PdfTextStyle { Font = font, Color = color, Size = SizeOf(double.Min(module * TextModules, height * TextShare)) };
        var shrink = 1.0;

        foreach (var group in layout.Groups)
        {
            shrink = double.Min(shrink, Room(group) / Width(group));
        }

        var labels = new Label[layout.Groups.Length];

        for (var index = 0; index < labels.Length; index++)
        {
            var group = layout.Groups[index];
            var left = (group.Left * module) + ((Room(group) - (Width(group) * shrink)) * group.Side);
            labels[index] = new(digits[group.Digits], style with { Size = SizeOf(style.Size * shrink * group.Scale) }, left);
        }

        return labels;

        double Room(DigitGroup group) => (group.Right - group.Left) * module;

        double Width(DigitGroup group) => fonts.Measure(digits[group.Digits], style) * group.Scale;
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
    /// <param name="Text">The characters.</param>
    /// <param name="Style">How they are drawn.</param>
    /// <param name="Left">Where they start, in points from the left edge of the quiet zone.</param>
    internal readonly record struct Label(string Text, PdfTextStyle Style, double Left);
}
