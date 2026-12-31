using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The two faces a slip is written in, of one of the families the guidelines permit (3.4), and what a text measures in them.</summary>
internal sealed class SwissQrSlipFonts
{
    private static readonly PdfFontFamily[] Permitted = [.. SwissQrGuidelines.Fonts.Select(PdfFontFamily.Create)];

    private readonly IPdfFontRegistry _registry;
    private readonly PdfTextFont _regular;
    private readonly PdfTextFont _bold;

    private SwissQrSlipFonts(IPdfFontRegistry registry, PdfFontFamily family)
    {
        // Nothing imitated: both faces are there.
        var regular = new PdfFamilyTextFont(family) { SynthesizeStyles = false };
        (_registry, _regular, _bold) = (registry, regular, regular with { Weight = PdfFontWeight.Bold });
    }

    /// <summary>Gives the first permitted family of a registry, in the order its faces were registered, that has a regular and a bold face, both upright.</summary>
    /// <exception cref="InvalidOperationException">No permitted family has both.</exception>
    public static SwissQrSlipFonts Of(IPdfFontRegistry registry)
    {
        foreach (var face in registry.Faces)
        {
            foreach (var family in face.FamilyNames)
            {
                if (Permitted.Contains(family) && Has(registry, family, PdfFontWeight.Regular) && Has(registry, family, PdfFontWeight.Bold))
                {
                    return new(registry, family);
                }
            }
        }

        throw new InvalidOperationException(
            "The slip of a QR-bill is written in the regular and the bold face of Liberation Sans, Arial, Helvetica or Frutiger, and no such family registered has "
            + "both. The package AdCodicem.Pdf.Fonts has Liberation Sans: AddLiberationFonts registers it.");
    }

    /// <summary>Gives the style of a text.</summary>
    public PdfTextStyle Style(double size, bool bold) => new() { Font = bold ? _bold : _regular, Size = (PdfLength)size };

    /// <summary>Gives how wide a text is, in points.</summary>
    public double Measure(string text, double size, bool bold = false) => text.Length == 0 ? 0 : _registry.Measure(text, Style(size, bold));

    /// <summary>Breaks a text into lines, after a word where one ends, within a word that is wider than a line. The spaces a line would start or end with are left out.</summary>
    /// <param name="text">The text.</param>
    /// <param name="size">Its size.</param>
    /// <param name="width">How wide a line is at most, in points.</param>
    public IEnumerable<string> Break(string text, double size, double width)
    {
        text = text.Trim(' ');

        while (Fitting(text, size, width) is var end && end < text.Length)
        {
            var space = text.LastIndexOf(' ', end);
            var length = space > 0 ? space : end;
            yield return text[..length].TrimEnd(' ');
            text = text[length..].TrimStart(' ');
        }

        yield return text;
    }

    /// <summary>Gives a text on one line, its end replaced by an ellipsis where the line is too short, as the guidelines ask (3.5.5).</summary>
    public string Shorten(string text, double size, double width) =>
        Fitting(text, size, width) == text.Length ? text : $"{text.AsSpan(0, Fitting(text, size, width - Measure("…", size)))}…";

    /// <summary>Gives how many characters of a text a line holds: one at least.</summary>
    private int Fitting(string text, double size, double width)
    {
        if (Measure(text, size) <= width)
        {
            return text.Length;
        }

        var (least, most) = (1, text.Length - 1);

        while (least < most)
        {
            var middle = (least + most + 1) / 2;
            (least, most) = Measure(text[..middle], size) <= width ? (middle, most) : (least, middle - 1);
        }

        return least;
    }

    private static bool Has(IPdfFontRegistry registry, PdfFontFamily family, PdfFontWeight weight) =>
        registry.Faces.Any(face => face.Weight == weight && face.Slope is PdfFontSlope.Upright && face.FamilyNames.Contains(family));
}
