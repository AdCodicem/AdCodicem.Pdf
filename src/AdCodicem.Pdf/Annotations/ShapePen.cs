using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What a shape is drawn with: its line and what is painted inside.</summary>
/// <param name="Width">The line's width; 0 for no line.</param>
/// <param name="Color">The line's color; null for no line.</param>
/// <param name="Fill">The color inside; null for none.</param>
/// <param name="Dashes">The lengths of the dashes and of the gaps, in turn; none for a line without a break.</param>
internal sealed record ShapePen(double Width, PdfColor? Color, PdfColor? Fill, IReadOnlyList<double> Dashes)
{
    /// <summary>Gets a value indicating whether there is a line.</summary>
    public bool Strokes => Color is not null && Width > 0;

    /// <summary>Takes the pen up: its colors, its width and its dashes.</summary>
    public void Take(PdfContentWriter content)
    {
        if (Fill is { } fill)
        {
            _ = content.SetFillColor(fill);
        }

        if (Strokes)
        {
            _ = content.SetStrokeColor(Color!).SetLineWidth(Width);

            if (Dashes.Count > 0)
            {
                _ = content.SetDash([.. Dashes]);
            }
        }
    }

    /// <summary>Paints the closed path traced: its inside, its line, or nothing where the pen has neither.</summary>
    public void PaintClosed(PdfContentWriter content) => _ = (Fill, Strokes) switch
    {
        (null, false) => content.EndPath(),
        (null, true) => content.Stroke(),
        (_, false) => content.Fill(),
        (_, true) => content.FillAndStroke(),
    };
}
