using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Where an annotation's appearance goes on its page (ISO 32000-1, 12.5.5).</summary>
internal static class AnnotationPlacement
{
    /// <summary>
    /// Gives what is applied before the form is drawn, so that the smallest upright rectangle around its box, once its own matrix has moved it, covers
    /// the annotation's area; null where one of the two has no surface, or numbers too large to work with, and nothing shows.
    /// </summary>
    /// <param name="box">The form's box.</param>
    /// <param name="matrix">The form's matrix, which drawing the form applies first.</param>
    /// <param name="area">The annotation's area.</param>
    /// <param name="turn">
    /// The rotation of the page where the annotation stays upright whatever it is: the drawing is turned back about the upper-left corner of the area,
    /// from which it hangs. <see cref="PdfPageRotation.None"/> for one that turns with its page.
    /// </param>
    public static PageMatrix? Of(PdfRectangle box, PageMatrix matrix, PdfRectangle area, PdfPageRotation turn)
    {
        Span<(double X, double Y)> corners =
        [
            matrix.Apply(box.Left, box.Bottom), matrix.Apply(box.Right, box.Bottom), matrix.Apply(box.Left, box.Top), matrix.Apply(box.Right, box.Top),
        ];
        var (left, bottom, right, top) = (double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity);

        foreach (var (x, y) in corners)
        {
            (left, bottom, right, top) = (Math.Min(left, x), Math.Min(bottom, y), Math.Max(right, x), Math.Max(top, y));
        }

        var (across, up) = (area.Width / (right - left), area.Height / (top - bottom));
        var placed = new PageMatrix(across, 0, 0, up, area.Left - (left * across), area.Bottom - (bottom * up));

        // Neither infinite, nor none, nor no number: the box has a surface, and so has the area.
        if (!(across > 0 && up > 0 && double.IsFinite(across) && double.IsFinite(up) && double.IsFinite(placed.E) && double.IsFinite(placed.F)))
        {
            return null;
        }

        return turn == PdfPageRotation.None ? placed
            : placed.Then(PageMatrix.Translation(-area.Left, -area.Top)).Then(PageMatrix.Turn((4 - (turn.Value / 90)) % 4)).Then(PageMatrix.Translation(area.Left, area.Top));
    }
}
