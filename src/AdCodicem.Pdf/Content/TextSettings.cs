using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>Sets how a text looks in the content that shows it.</summary>
internal static class TextSettings
{
    /// <summary>What an outline, and the edge of a box, is wide: this part of the size.</summary>
    internal const double OutlineRatio = 1 / 30d;

    /// <summary>How much an imitated oblique leans: the tangent of 14 degrees, as CSS has it.</summary>
    internal const double Lean = 0.2493;

    /// <summary>Sets the color, the font and the text state of <paramref name="style"/>.</summary>
    /// <param name="content">The content.</param>
    /// <param name="font">What names the font in it.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="shared">Whether something else may have set what the text does not say: it is then set to what it is by default.</param>
    /// <param name="strokes">Whether lines are drawn besides the text, a box among them.</param>
    public static void Set(PdfContentWriter content, PdfFontReference font, PdfTextStyle style, bool shared, bool strokes)
    {
        if (style.Painting == PdfTextPainting.Filled && (shared || style.Color != PdfColor.Black))
        {
            content.SetFillColor(style.Color);
        }

        if (style.Painting == PdfTextPainting.Outlined || (strokes && style.Painting != PdfTextPainting.Invisible))
        {
            content.SetStrokeColor(style.Color).SetLineWidth(style.Size * OutlineRatio);

            if (shared)
            {
                content.SetDash([]);
            }
        }

        content.SetFont(font, style.Size);

        if (shared || style.CharacterSpacing != 0)
        {
            content.SetCharacterSpacing(style.CharacterSpacing);
        }

        if (shared || style.WordSpacing != 0)
        {
            content.SetWordSpacing(style.WordSpacing);
        }

        if (shared || style.HorizontalScale != 100)
        {
            content.SetHorizontalScaling(style.HorizontalScale);
        }

        if (shared || style.Painting != PdfTextPainting.Filled)
        {
            content.SetTextRenderingMode(style.Painting switch
            {
                PdfTextPainting.Outlined => PdfTextRenderingMode.Stroke,
                PdfTextPainting.Invisible => PdfTextRenderingMode.Invisible,
                _ => PdfTextRenderingMode.Fill,
            });
        }

        if (shared)
        {
            content.SetTextRise(0);
        }
    }

    /// <summary>Starts or ends a bold the face lacks: its letters are stroked as well as filled, or their outline is twice as wide.</summary>
    /// <param name="content">The content, whose stroking color and line width are those <see cref="Set"/> gives a text that strokes.</param>
    /// <param name="style">How the text looks, which shows.</param>
    /// <param name="isBold">Whether it starts.</param>
    public static void SetBold(PdfContentWriter content, PdfTextStyle style, bool isBold)
    {
        if (style.Painting == PdfTextPainting.Outlined)
        {
            content.SetLineWidth(style.Size * OutlineRatio * (isBold ? 2 : 1));
        }
        else
        {
            content.SetTextRenderingMode(isBold ? PdfTextRenderingMode.FillAndStroke : PdfTextRenderingMode.Fill);
        }
    }
}
