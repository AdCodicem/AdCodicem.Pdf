using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>How a text looks, as far as the element it is in says by its name.</summary>
/// <remarks>A stand-in for the computed style of the element, which takes its place with the cascade.</remarks>
/// <param name="Size">The size, in points.</param>
/// <param name="IsMonospace">Whether it is in the font of code.</param>
/// <param name="IsBold">Whether it is bold.</param>
/// <param name="IsItalic">Whether it is in italics.</param>
internal readonly record struct TextLook(double Size, bool IsMonospace = false, bool IsBold = false, bool IsItalic = false)
{
    /// <summary>The size of a document's text: CSS's <c>medium</c>, 16 pixels.</summary>
    private const double Medium = 12;

    /// <summary>What a code's size is to that of the text around it: 13 pixels to 16, as browsers have it.</summary>
    private const double CodeScale = 13d / 16;

    /// <summary>The least size a nesting of elements that each make the text smaller reaches: the text of a hostile one stays one a PDF holds.</summary>
    private const double Least = 1;

    /// <summary>The most one that makes it larger reaches, higher than any page a printer takes.</summary>
    private const double Most = 10_000;

    /// <summary>Gets the look of a document's text.</summary>
    public static TextLook Initial { get; } = new(Medium);

    /// <summary>Gives the look of the text in an element, from that of the text around it, as the HTML Standard suggests it (15, Rendering).</summary>
    /// <param name="element">The element's name.</param>
    public TextLook In(string element) => element switch
    {
        "h1" => Scaled(2) with { IsBold = true },
        "h2" => Scaled(1.5) with { IsBold = true },
        "h3" => Scaled(1.17) with { IsBold = true },
        "h4" or "b" or "strong" or "th" => this with { IsBold = true },
        "h5" => Scaled(0.83) with { IsBold = true },
        "h6" => Scaled(0.67) with { IsBold = true },
        "i" or "em" or "cite" or "dfn" or "var" or "address" => this with { IsItalic = true },
        "code" or "kbd" or "samp" or "tt" or "pre" => IsMonospace ? this : Scaled(CodeScale) with { IsMonospace = true },
        "small" or "sub" or "sup" => Scaled(1 / 1.2),
        "big" => Scaled(1.2),
        _ => this,
    };

    /// <summary>Gives the style the text is drawn with.</summary>
    public PdfTextStyle ToStyle() => new()
    {
        Font = PdfTextFont.OfFamily(IsMonospace ? PdfFontFamily.Monospace : PdfFontFamily.Serif) with
        {
            Weight = IsBold ? PdfFontWeight.Bold : PdfFontWeight.Regular,
            Slope = IsItalic ? PdfFontSlope.Italic : PdfFontSlope.Upright,
        },
        Size = (PdfLength)Size,
    };

    private TextLook Scaled(double scale) => this with { Size = Math.Clamp(Size * scale, Least, Most) };
}
