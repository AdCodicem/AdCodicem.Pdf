using System.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Html.Paint;

/// <summary>Draws what is around the content of a page. What its margins hold is no part of what the document says, and is marked so (ISO 32000-2, 14.8.2.2).</summary>
/// <param name="document">The document, which has once what several pages show.</param>
/// <param name="canvas">The page.</param>
/// <param name="sheet">Its sheet.</param>
/// <param name="totals">What draws how many pages there are.</param>
/// <param name="cancellationToken">Checked as fragments are drawn.</param>
internal sealed class MarginPainter(GeneratedDocument document, GeneratedCanvas canvas, PageSheet sheet, PageTotalForms totals, CancellationToken cancellationToken)
{
    private readonly FragmentPainter _painter = PainterOn(canvas, sheet, totals, cancellationToken);

    /// <summary>Draws the background of the page.</summary>
    /// <param name="page">Its style.</param>
    internal void PaintSheet(ComputedStyle page) => _painter.PaintSheet(page, sheet);

    /// <summary>Draws the borders of the page.</summary>
    /// <param name="page">Its style.</param>
    internal void PaintBorders(ComputedStyle page) => _painter.PaintBorders(page, sheet);

    /// <summary>Draws boxes of the margins, one over the other.</summary>
    /// <param name="margins">The boxes.</param>
    internal void Paint(IReadOnlyList<MarginFragment> margins)
    {
        foreach (var (box, placed, isShared) in margins)
        {
            canvas.Shapes.BeginMarkedContent(MarkArtifact.Tag, MarkArtifact.Of(AnchorOf(box)));

            if (isShared)
            {
                canvas.Shapes.DrawForm(document.AddSharedForm(
                    new PdfRectangle(0, 0, sheet.Width / CssMedia.PixelsPerPoint, sheet.Height / CssMedia.PixelsPerPoint),
                    form => PainterOn((GeneratedCanvas)form, sheet, totals, cancellationToken).Paint(placed)));
            }
            else
            {
                _painter.Paint(placed);
            }

            canvas.Shapes.EndMarkedContent();
        }
    }

    private static FragmentPainter PainterOn(GeneratedCanvas canvas, PageSheet sheet, PageTotalForms totals, CancellationToken cancellationToken) =>
        new(canvas, left: 0, sheet.Height / CssMedia.PixelsPerPoint, backdrop: null, totals, cancellationToken);

    private static PdfMarkAnchor AnchorOf(PageMarginBox box) => box switch
    {
        PageMarginBox.TopLeftCorner => PdfMarkAnchor.TopLeft,
        PageMarginBox.TopLeft or PageMarginBox.TopCenter or PageMarginBox.TopRight => PdfMarkAnchor.TopCenter,
        PageMarginBox.TopRightCorner => PdfMarkAnchor.TopRight,
        PageMarginBox.RightTop or PageMarginBox.RightMiddle or PageMarginBox.RightBottom => PdfMarkAnchor.MiddleRight,
        PageMarginBox.BottomRightCorner => PdfMarkAnchor.BottomRight,
        PageMarginBox.BottomRight or PageMarginBox.BottomCenter or PageMarginBox.BottomLeft => PdfMarkAnchor.BottomCenter,
        PageMarginBox.BottomLeftCorner => PdfMarkAnchor.BottomLeft,
        PageMarginBox.LeftBottom or PageMarginBox.LeftMiddle or PageMarginBox.LeftTop => PdfMarkAnchor.MiddleLeft,
        _ => throw new UnreachableException(),
    };
}
