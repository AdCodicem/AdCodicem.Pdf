using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Paint;

/// <summary>Draws the backgrounds and the borders of fragments, and cuts what goes out of those that are clipped. It reads places and sizes, and computes none.</summary>
/// <remarks>
/// A box is drawn whole, with all that is in it, before the next one: the order of CSS 2.2, appendix E, which has the backgrounds of all blocks under what is in
/// lines, comes with boxes that float and that are positioned. Its stack is its own, not the thread's.
/// </remarks>
/// <param name="content">What is drawn on.</param>
/// <param name="left">Where the left of the fragments is, in points.</param>
/// <param name="top">Where the top of the fragments is, in points upward.</param>
/// <param name="cancellationToken">Checked as fragments are drawn.</param>
internal sealed class FragmentPainter(PdfContentWriter content, double left, double top, CancellationToken cancellationToken)
{
    /// <summary>The fragments drawn between two checks of the token.</summary>
    private const int FragmentsPerCheck = 4096;

    private const double PointsPerPixel = 0.75;

    private readonly Stack<Step> _steps = [];

    private int _drawn;

    /// <summary>Draws a fragment, and what is in it.</summary>
    /// <param name="root">The fragment.</param>
    internal void Paint(in PlacedFragment root)
    {
        _steps.Push(new Step(root, LayoutUnit.Zero, LayoutUnit.Zero, (LayoutUnit.Zero - LayoutUnit.Max, LayoutUnit.Max)));

        while (_steps.TryPop(out var step))
        {
            // The end of what is clipped.
            if (step.Placed is not { } placed)
            {
                content.Restore();
                continue;
            }

            if (++_drawn % FragmentsPerCheck == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var (x, y, shown) = (step.Left + placed.Left, step.Top + placed.Top, step.Shown);

            if (placed.Fragment is BoxFragment box)
            {
                Paint(box, x, y);
            }
            else if (placed.Fragment is CutFragment cut)
            {
                _steps.Push(default);
                content.Save();
                Trace(new Area(x, y, x + cut.Width, y + cut.Height).Unbounded(across: true, down: false));
                content.Clip().EndPath();
                shown = (y, y + cut.Height);
            }

            var children = placed.Fragment.Children;

            for (var index = children.Count - 1; index >= 0; index--)
            {
                var child = children[index];
                var (first, last) = (y + child.Top + child.Fragment.Reach.Top, y + child.Top + child.Fragment.Reach.Bottom);

                // It is on another of the pages that have a part of what it is in: a text drawn here too would be there to be read, if not to be seen.
                if (first >= shown.Bottom || (last <= shown.Top && first < shown.Top))
                {
                    continue;
                }

                _steps.Push(new Step(child, x, y, shown));
            }
        }
    }

    private void Paint(BoxFragment fragment, LayoutUnit x, LayoutUnit y)
    {
        var style = fragment.Box.Style;
        var border = new Area(x, y, x + fragment.Width, y + fragment.Height);
        var padding = border.Within(fragment.Border);

        if (style.Text.Visibility == Keyword.Visible)
        {
            PaintBackground(style, border, padding, fragment.Padding);
            PaintBorders(style, border, padding);
        }

        if (fragment.Box is BlockBox { IsClipped: true })
        {
            _steps.Push(default);
            content.Save();
            Trace(padding.Unbounded(style.Box.OverflowX == Keyword.Visible, style.Box.OverflowY == Keyword.Visible));
            content.Clip().EndPath();
        }
    }

    private void PaintBackground(ComputedStyle style, in Area border, in Area padding, in BoxEdges inside)
    {
        // The color is under the last of the images, and cut as it is: there are as many layers as images, for which the list is gone through again where it is
        // shorter (CSS Backgrounds 3, sections 2.2 and 3.10).
        var images = style.Background.BackgroundImage is ListValue { Items.Length: var count } ? count : 1;
        var clip = style.Background.BackgroundClip is ListValue { Items: var clips } ? clips[(images - 1) % clips.Length] : style.Background.BackgroundClip;
        var area = ((KeywordValue)clip).Keyword switch
        {
            Keyword.PaddingBox => padding,
            Keyword.ContentBox => padding.Within(inside),
            _ => border,
        };

        if (area.IsEmpty || !TryStart(style.ColorOf(style.Background.BackgroundColor)))
        {
            return;
        }

        Trace(area);
        content.Fill();
        End(style.ColorOf(style.Background.BackgroundColor));
    }

    private void PaintBorders(ComputedStyle style, in Area border, in Area padding)
    {
        if (border == padding)
        {
            return;
        }

        var sides = style.Border;
        var (above, right, below, before) = (style.ColorOf(sides.BorderTopColor), style.ColorOf(sides.BorderRightColor), style.ColorOf(sides.BorderBottomColor), style.ColorOf(sides.BorderLeftColor));

        // In one piece, no line shows where two sides meet.
        if (above == right && right == below && below == before)
        {
            if (TryStart(above))
            {
                Trace(border);

                if (!padding.IsEmpty)
                {
                    Trace(padding);
                }

                content.FillEvenOdd();
                End(above);
            }

            return;
        }

        PaintSide(above, padding.Top > border.Top, (border.Left, border.Top), (border.Right, border.Top), (padding.Right, padding.Top), (padding.Left, padding.Top));
        PaintSide(right, border.Right > padding.Right, (border.Right, border.Top), (border.Right, border.Bottom), (padding.Right, padding.Bottom), (padding.Right, padding.Top));
        PaintSide(below, border.Bottom > padding.Bottom, (border.Right, border.Bottom), (border.Left, border.Bottom), (padding.Left, padding.Bottom), (padding.Right, padding.Bottom));
        PaintSide(before, padding.Left > border.Left, (border.Left, border.Bottom), (border.Left, border.Top), (padding.Left, padding.Top), (padding.Left, padding.Bottom));
    }

    private void PaintSide(ColorValue color, bool isThere, params ReadOnlySpan<(LayoutUnit X, LayoutUnit Y)> corners)
    {
        if (!isThere || !TryStart(color))
        {
            return;
        }

        content.MoveTo(XOf(corners[0].X), YOf(corners[0].Y));

        foreach (var (x, y) in corners[1..])
        {
            content.LineTo(XOf(x), YOf(y));
        }

        content.ClosePath().Fill();
        End(color);
    }

    /// <summary>Sets the color of what is filled next.</summary>
    /// <returns>Whether any of it shows.</returns>
    private bool TryStart(ColorValue color)
    {
        if (color.Alpha <= 0)
        {
            return false;
        }

        if (color.Alpha < 1)
        {
            content.Save().UseGraphicsState(new PdfGraphicsState { FillOpacity = (PdfOpacity)color.Alpha });
        }

        content.SetFillColor(new PdfRgbColor(color.Red / 255d, color.Green / 255d, color.Blue / 255d));

        return true;
    }

    private void End(ColorValue color)
    {
        if (color.Alpha < 1)
        {
            content.Restore();
        }
    }

    private void Trace(in Area area) => content.Rectangle(XOf(area.Left), YOf(area.Bottom), (area.Right.Pixels - area.Left.Pixels) * PointsPerPixel, (area.Bottom.Pixels - area.Top.Pixels) * PointsPerPixel);

    private double XOf(LayoutUnit x) => left + (x.Pixels * PointsPerPixel);

    private double YOf(LayoutUnit y) => top - (y.Pixels * PointsPerPixel);

    /// <summary>What is left to draw: a fragment, where what it is in is, and from where to where the page has a part of that; or the end of what is clipped.</summary>
    private readonly record struct Step(PlacedFragment? Placed, LayoutUnit Left, LayoutUnit Top, (LayoutUnit Top, LayoutUnit Bottom) Shown);

    /// <summary>A rectangle, its top the least.</summary>
    private readonly record struct Area(LayoutUnit Left, LayoutUnit Top, LayoutUnit Right, LayoutUnit Bottom)
    {
        public bool IsEmpty => Right <= Left || Bottom <= Top;

        public Area Within(in BoxEdges edges) => new(Left + edges.Left, Top + edges.Top, Right - edges.Right, Bottom - edges.Bottom);

        /// <summary>Gives the rectangle without an end on the sides that are not clipped.</summary>
        public Area Unbounded(bool across, bool down) =>
            new(across ? LayoutUnit.Zero - LayoutUnit.Max : Left, down ? LayoutUnit.Zero - LayoutUnit.Max : Top, across ? LayoutUnit.Max : Right, down ? LayoutUnit.Max : Bottom);
    }
}
