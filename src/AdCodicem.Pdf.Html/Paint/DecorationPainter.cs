using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;

namespace AdCodicem.Pdf.Html.Paint;

/// <summary>Draws the lines along a text, in the styles CSS Text Decoration 3 has (section 2.2).</summary>
internal static class DecorationPainter
{
    /// <summary>How many dashes, or dots, a line has at most: one thinner than a page shows would have a reader draw millions.</summary>
    private const int MostRepeats = 2048;

    /// <summary>How many arcs a wave has for each character at most, each being written: thin lines along short texts would make a document weigh a thousand times its source.</summary>
    private const int ArcsPerCharacter = 8;

    /// <summary>Where the control points of a curve are for an arc of a wave to be round.</summary>
    private const double Roundness = 0.3642;

    /// <summary>Draws a line, in the color that is set.</summary>
    /// <param name="content">What is drawn on.</param>
    /// <param name="style">How it is drawn.</param>
    /// <param name="left">Where it starts.</param>
    /// <param name="top">Where its top is.</param>
    /// <param name="width">How long it is.</param>
    /// <param name="thickness">How thick it is.</param>
    /// <param name="characters">How many characters it goes along.</param>
    internal static void Paint(PdfContentWriter content, Keyword style, double left, double top, double width, double thickness, int characters)
    {
        switch (style)
        {
            case Keyword.Double:
                // The second is as far under the first as they are thick.
                content.Rectangle(left, top - thickness, width, thickness).Rectangle(left, top - (3 * thickness), width, thickness).Fill();
                break;

            case Keyword.Dotted:
                // A line of no length whose ends are round is a dot.
                var step = Math.Max(2 * thickness, width / MostRepeats);
                content.SetLineCap(PdfLineCap.Round).SetDash([0, step]);
                Trace(content, left + (thickness / 2), top - (thickness / 2), width - thickness, thickness);
                break;

            case Keyword.Dashed:
                content.SetDash([Math.Max(3 * thickness, width / MostRepeats), Math.Max(2 * thickness, width / MostRepeats)]);
                Trace(content, left, top - (thickness / 2), width, thickness);
                break;

            case Keyword.Wavy:
                Wave(content, left, top - (thickness / 2), width, thickness, characters);
                break;

            default:
                content.Rectangle(left, top - thickness, width, thickness).Fill();
                break;
        }
    }

    private static void Trace(PdfContentWriter content, double left, double y, double width, double thickness) =>
        content.SetLineWidth(thickness).MoveTo(left, y).LineTo(left + Math.Max(width, 0), y).Stroke();

    private static void Wave(PdfContentWriter content, double left, double y, double width, double thickness, int characters)
    {
        var half = Math.Max(2 * thickness, width / ArcsPerCharacter / Math.Max(characters, 1));
        var height = 1.5 * thickness;
        content.SetLineWidth(thickness).MoveTo(left, y);

        for (var (at, isUp) = (left, true); at < left + width; (at, isUp) = (at + half, !isUp))
        {
            var peak = y + (isUp ? height : -height);
            content.CurveTo(at + (half * Roundness), peak, at + (half * (1 - Roundness)), peak, at + half, y);
        }

        content.Stroke();
    }
}
