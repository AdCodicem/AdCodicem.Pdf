using System.Globalization;
using System.Text;
using System.Xml;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Says how a free text looks to the viewers that edit it (ISO 32000-2, 12.5.6.6 and 12.7.4): its default appearance, its default style, and its rich
/// text, a body of XHTML with a paragraph a line. The text we draw is in our own fonts, whatever these say.
/// </summary>
internal static class FreeTextFormat
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName BaseFont = PdfName.Get("BaseFont");
    private static readonly PdfName DR = PdfName.Get("DR");
    private static readonly PdfName Font = PdfName.Get("Font");

    /// <summary>How many fonts of a form are looked at for the one a text names: past them, it is named as viewers know it.</summary>
    private const int MostFonts = 256;

    /// <summary>How long a font's name in a form may be for a text to say it, as ISO 32000-1's Annex C holds a name to: each text would hold it again.</summary>
    private const int LongestName = 127;

    /// <summary>The standard fonts named, as Acrobat names them in a form, which viewers know where no form says them.</summary>
    private static readonly (string Family, string Standard, string Name)[] Known =
    [
        ("Helvetica", "Helvetica", "Helv"),
        ("Times", "Times-Roman", "TiRo"),
        ("Courier", "Courier", "Cour"),
        ("Symbol", "Symbol", "Symb"),
        ("ZapfDingbats", "ZapfDingbats", "ZaDb"),
    ];

    /// <summary>Gives the default appearance: the color, and a standard font by its name in the document's form, or by the one viewers know.</summary>
    public static PdfString AppearanceOf(PdfTextStyle style, PdfDocument document)
    {
        var components = string.Join(' ', AnnotationWriter.ComponentsOf(style.Color).Select(static amount => Number(amount.AsNumber()!.Value)));
        var painted = style.Color switch
        {
            PdfGrayColor => "g",
            PdfRgbColor => "rg",
            PdfCmykColor => "k",
        };
        var (_, standard, name) = StandardOf(style.Font);
        return new PdfString(Encoding.ASCII.GetBytes($"{components} {painted} /{NameIn(document, standard, name)} {Number(style.Size)} Tf"));
    }

    /// <summary>Gives the default style, in the properties of CSS 2 that ISO 32000 lists.</summary>
    public static string StyleOf(PdfFreeText text)
    {
        var style = text.Style;
        var said = new StringBuilder()
            .Append("font-family:").Append(FamiliesOf(style.Font))
            .Append(";font-size:").Append(Number(style.Size)).Append("pt")
            .Append(";text-align:").Append(text.Alignment switch
            {
                PdfTextAlignment.Center => "center",
                PdfTextAlignment.Right => "right",
                _ => "left",
            })
            .Append(";color:").Append(ColorOf(style.Color));
        var (weight, slope) = style.Font switch
        {
            PdfFamilyTextFont font => (font.Weight, font.Slope),
            PdfStandardTextFont { Font.Value: var name } => (
                name.Contains("Bold", StringComparison.Ordinal) ? PdfFontWeight.Bold : PdfFontWeight.Regular,
                name.Contains("Oblique", StringComparison.Ordinal) ? PdfFontSlope.Oblique : name.Contains("Italic", StringComparison.Ordinal) ? PdfFontSlope.Italic : PdfFontSlope.Upright),
        };

        if (weight != PdfFontWeight.Regular)
        {
            _ = said.Append(";font-weight:").Append(weight == PdfFontWeight.Bold ? "bold" : weight.ToString());
        }

        if (slope != PdfFontSlope.Upright)
        {
            _ = said.Append(";font-style:").Append(slope == PdfFontSlope.Italic ? "italic" : "oblique");
        }

        return said.ToString();
    }

    /// <summary>Gives the rich text.</summary>
    public static string MarkupOf(PdfFreeText text)
    {
        var markup = new StringBuilder(
            """<?xml version="1.0"?><body xmlns="http://www.w3.org/1999/xhtml" xmlns:xfa="http://www.xfa.org/schema/xfa-data/1.0/" xfa:spec="2.0.2" style=" """.TrimEnd());
        Escape(markup, StyleOf(text));
        _ = markup.Append("\">");
        var said = text.Contents.AsSpan();

        while (true)
        {
            var end = said.IndexOfAny('\r', '\n');
            _ = markup.Append("<p>");
            Paragraph(markup, end < 0 ? said : said[..end]);
            _ = markup.Append("</p>");

            if (end < 0)
            {
                return markup.Append("</body>").ToString();
            }

            said = said[(end + (said[end..].StartsWith("\r\n") ? 2 : 1))..];
        }
    }

    /// <summary>Writes a line. Spaces XHTML would leave out are said not to break, in a span that tells the viewers of XFA they are spaces.</summary>
    private static void Paragraph(StringBuilder markup, ReadOnlySpan<char> line)
    {
        while (!line.IsEmpty)
        {
            var words = line.IndexOf("  ");
            words = line[0] == ' ' ? 0 : words >= 0 ? words : line[^1] == ' ' ? line.Length - 1 : line.Length;
            Escape(markup, line[..words]);
            line = line[words..];

            if (line.IsEmpty)
            {
                return;
            }

            var spaces = line.IndexOfAnyExcept(' ');
            spaces = spaces < 0 ? line.Length : spaces;
            _ = markup.Append("<span style=\"xfa-spacerun:yes\">").Insert(markup.Length, "&#xA0;", spaces).Append("</span>");
            line = line[spaces..];
        }
    }

    /// <summary>Writes text in XML, without the characters it cannot hold.</summary>
    private static void Escape(StringBuilder markup, ReadOnlySpan<char> text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            _ = rune.Value switch
            {
                '<' => markup.Append("&lt;"),
                '>' => markup.Append("&gt;"),
                '&' => markup.Append("&amp;"),
                '"' => markup.Append("&quot;"),
                < 0x7F and var ascii => XmlConvert.IsXmlChar((char)ascii) ? markup.Append((char)ascii) : markup,

                // In ASCII alone: pdf.js gives the string to its parser as it is written, before any encoding of text is read.
                var character => rune.IsBmp && !XmlConvert.IsXmlChar((char)character) ? markup : markup.Append(CultureInfo.InvariantCulture, $"&#x{character:X};"),
            };
        }
    }

    /// <summary>Gives the families a viewer looks for, the last a generic one.</summary>
    private static string FamiliesOf(PdfTextFont font)
    {
        var (family, _, _) = StandardOf(font);
        var generic = family switch
        {
            "Times" => ",serif",
            "Courier" => ",monospace",
            "Helvetica" => ",sans-serif",
            _ => "",
        };

        return font switch
        {
            PdfStandardTextFont => family + generic,
            PdfFamilyTextFont { Families: var families } =>
                string.Concat(families.TakeWhile(static named => !IsGeneric(named)).Select(static named => $"'{named.Value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("'", "\\'", StringComparison.Ordinal)}',")) + family + generic,
        };
    }

    /// <summary>Gives the standard font nearest to <paramref name="font"/>: its own, or that of the generic family it falls back to.</summary>
    private static (string Family, string Standard, string Name) StandardOf(PdfTextFont font) => font switch
    {
        PdfStandardTextFont { Font.Value: var name } => Array.Find(Known, known => name.StartsWith(known.Family, StringComparison.Ordinal)),
        PdfFamilyTextFont { Families: var families } => families.FirstOrDefault(IsGeneric) switch
        {
            var family when family == PdfFontFamily.Serif => Known[1],
            var family when family == PdfFontFamily.Monospace => Known[2],
            _ => Known[0],
        },
    };

    private static bool IsGeneric(PdfFontFamily family) => family == PdfFontFamily.Serif || family == PdfFontFamily.SansSerif || family == PdfFontFamily.Monospace;

    /// <summary>
    /// Gives the name of <paramref name="standard"/> in the document's form. No form is made to hold it: one without a field changes what the document is.
    /// </summary>
    private static string NameIn(PdfDocument document, string standard, string name)
    {
        var fonts = document.Catalog?.GetDictionary(AcroForm)?.GetDictionary(DR)?.GetDictionary(Font);

        if (fonts is null || fonts.ContainsKey(PdfName.Get(name)))
        {
            return name;
        }

        foreach (var key in fonts.Keys.Take(MostFonts))
        {
            if (key.Value.Length is > 0 and <= LongestName && key.Value.All(char.IsAsciiLetterOrDigit) && fonts.GetDictionary(key)?.GetName(BaseFont)?.Value == standard)
            {
                return key.Value;
            }
        }

        return name;
    }

    /// <summary>Gives a color as CSS writes it, in 8 bits for each amount of a screen.</summary>
    internal static string ColorOf(PdfColor color)
    {
        var (red, green, blue) = BytesOf(color);
        return string.Create(CultureInfo.InvariantCulture, $"#{red:X2}{green:X2}{blue:X2}");
    }

    /// <summary>Gives the amounts of red, green and blue a screen shows a color with, in 255ths.</summary>
    internal static (int Red, int Green, int Blue) BytesOf(PdfColor color)
    {
        var (red, green, blue) = color switch
        {
            PdfGrayColor gray => (gray.Level, gray.Level, gray.Level),
            PdfRgbColor rgb => (rgb.Red, rgb.Green, rgb.Blue),
            PdfCmykColor ink => ((1 - ink.Cyan) * (1 - ink.Black), (1 - ink.Magenta) * (1 - ink.Black), (1 - ink.Yellow) * (1 - ink.Black)),
        };
        return (Byte(red), Byte(green), Byte(blue));

        static int Byte(double amount) => (int)Math.Round(amount * 255);
    }

    private static string Number(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
