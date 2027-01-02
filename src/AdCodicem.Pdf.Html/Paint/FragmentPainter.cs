using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Text.Lines;

namespace AdCodicem.Pdf.Html.Paint;

/// <summary>Draws fragments: their backgrounds, their borders and their texts, and cuts what goes out of those that are clipped. It reads places and sizes, and computes none.</summary>
/// <remarks>
/// The order is that of CSS 2.2, appendix E: the backgrounds and the borders of the blocks, the floats, then what is in the lines, where a box is drawn whole as
/// a letter is, and a float too. So two blocks that overlap hide no text of each other. What is positioned is drawn over all of these, by its <c>z-index</c> then in
/// the order of the document, or under the blocks where that is less than 0. Its stack is its own, not the thread's.
/// </remarks>
/// <param name="canvas">What is drawn on.</param>
/// <param name="left">Where the left of the fragments is, in points.</param>
/// <param name="top">Where the top of the fragments is, in points upward.</param>
/// <param name="backdrop">The box whose background is that of all of the page (<see cref="BackdropOf"/>); null where none is.</param>
/// <param name="totals">What draws how many pages there are.</param>
/// <param name="cancellationToken">Checked as fragments are drawn.</param>
internal sealed class FragmentPainter(GeneratedCanvas canvas, double left, double top, Box? backdrop, PageTotalForms totals, CancellationToken cancellationToken)
{
    /// <summary>The fragments, and the lines along texts, drawn between two checks of the token.</summary>
    private const int DrawnPerCheck = 4096;

    private const double PointsPerPixel = 0.75;

    private readonly PdfContentWriter _content = canvas.Shapes;
    private readonly Stack<Step> _steps = [];

    /// <summary>What the fragments under way are cut to. It is written before the first thing drawn in it, and not where nothing is.</summary>
    private readonly List<Area> _clips = [];

    /// <summary>The boxes of the rows of tables that are drawn already, under what is under the rest of these.</summary>
    private readonly HashSet<BoxFragment> _under = new(ReferenceEqualityComparer.Instance);

    private int _clipsWritten;

    private int _drawn;

    /// <summary>The color areas are filled with, in a state that was saved before it was set; null where none is, as a text needs it.</summary>
    private ColorValue? _fill;

    /// <summary>What is drawn of a fragment.</summary>
    private enum Layer
    {
        /// <summary>All of it, in the order of the layers.</summary>
        Whole,

        /// <summary>Its background and its border, and nothing in it.</summary>
        Own,

        /// <summary>The backgrounds and the borders of the blocks in it, and not its own.</summary>
        Inside,

        /// <summary>The backgrounds and the borders of blocks, its own first.</summary>
        Blocks,

        /// <summary>The floats.</summary>
        Floats,

        /// <summary>The borders that the cells of a table share, over those of blocks.</summary>
        Borders,

        /// <summary>What is in lines.</summary>
        Lines,
    }

    /// <summary>Gives the box whose background is behind all of a page: the root, or the <c>body</c> where the root has none (CSS Backgrounds 3, section 2.11).</summary>
    /// <param name="root">The root of the document.</param>
    /// <returns>The box; null where neither has one.</returns>
    internal static Box? BackdropOf(Box root)
    {
        if (HasBackground(root))
        {
            return root;
        }

        return root is BlockBox { Content: BlockChildren { FirstInFlow: { Source: { Part: CssPseudoElement.None, Element.LocalName: "body" } } body } } && HasBackground(body) ? body : null;

        static bool HasBackground(Box box) => box.Style.ColorOf(box.Style.Background.BackgroundColor).Alpha > 0 || box.Style.Background.BackgroundImage is not KeywordValue;
    }

    /// <summary>Draws the background that is behind all of the page.</summary>
    /// <param name="sheet">The sheet of the page, whose border, padding and content the background is cut by, and not by those of its own box (CSS Paged Media 3, section 3.1).</param>
    internal void PaintBackdrop(PageSheet sheet)
    {
        if (backdrop is not null && backdrop.Style.Text.Visibility == Keyword.Visible)
        {
            var (border, content) = (sheet.BorderBox, sheet.Content);
            var area = ClipOf(backdrop.Style) switch
            {
                Keyword.PaddingBox => border.Within(sheet.Border),
                Keyword.ContentBox => content,
                _ => border,
            };

            // From the content of the page, as what is in it is.
            Fill(backdrop.Style.ColorOf(backdrop.Style.Background.BackgroundColor), AreaOf(new PageArea(area.Left - content.Left, area.Top - content.Top, area.Width, area.Height)));
        }

        EndFill();
    }

    /// <summary>Draws the background of a page, which covers its sheet whatever <c>background-clip</c> says (section 3.1).</summary>
    /// <param name="page">The style of the page.</param>
    /// <param name="sheet">The sheet.</param>
    internal void PaintSheet(ComputedStyle page, PageSheet sheet)
    {
        if (page.Text.Visibility == Keyword.Visible)
        {
            Fill(page.ColorOf(page.Background.BackgroundColor), AreaOf(new PageArea(0, 0, sheet.Width, sheet.Height)));
        }

        EndFill();
    }

    /// <summary>Draws the borders of a page.</summary>
    /// <param name="page">The style of the page.</param>
    /// <param name="sheet">The sheet.</param>
    internal void PaintBorders(ComputedStyle page, PageSheet sheet)
    {
        if (page.Text.Visibility == Keyword.Visible)
        {
            PaintBorders(page, AreaOf(sheet.BorderBox), AreaOf(sheet.BorderBox.Within(sheet.Border)));
        }

        EndFill();
    }

    /// <summary>Draws a fragment, and what is in it.</summary>
    /// <param name="root">The fragment.</param>
    internal void Paint(in PlacedFragment root) => Paint(root, [], static _ => throw new InvalidOperationException("Nothing is fixed."));

    /// <summary>Draws what a page has of a document.</summary>
    /// <param name="root">What it has of the flow; null where it has nothing.</param>
    /// <param name="parts">What is at the same place of each page.</param>
    /// <param name="drawingOf">Gives the drawing of such a part, which the pages share.</param>
    internal void Paint(in PlacedFragment? root, IReadOnlyList<FixedPart> parts, Func<FixedPart, PdfFormReference> drawingOf)
    {
        PushContext(root, LayoutUnit.Zero, LayoutUnit.Zero, (LayoutUnit.Zero - LayoutUnit.Max, LayoutUnit.Max), parts);

        while (_steps.TryPop(out var step))
        {
            if (step.Part is { } part)
            {
                StartDrawing();
                _content.DrawForm(drawingOf(part));
                continue;
            }

            // The end of what is clipped.
            if (step.Placed is not { } placed)
            {
                EndClip();
                continue;
            }

            Check();
            var (x, y) = (step.Left + placed.Left, step.Top + placed.Top);

            switch (placed.Fragment)
            {
                case not (LineFragment or TextFragment) when step.Layer == Layer.Whole:
                    if (step.Clip is { } cut)
                    {
                        Clip(cut);
                    }

                    if (placed.Fragment is { IsPositioned: true, BoxStyle: { } style } && StackingOrder.IsContext(style))
                    {
                        PushContext(placed, step.Left, step.Top, step.Shown, []);
                    }
                    else
                    {
                        PushWhole(placed, step.Left, step.Top, step.Shown);
                    }

                    break;

                case BoxFragment box when step.Layer == Layer.Own:
                    PaintBox(box.Box.Style, box, box.Border, box.Padding, x, y, hasBackground: box.Box != backdrop);
                    break;

                case BoxFragment box when step.Layer == Layer.Inside:
                    Clip(box, x, y);
                    PushChildren(step with { Layer = Layer.Blocks }, box, x, y);
                    break;

                case BoxFragment box when step.Layer == Layer.Floats:
                    if ((box.Layers & FragmentLayers.Floats) != 0)
                    {
                        Clip(box, x, y);
                        PushFloats(step, box, x, y);
                    }

                    break;

                case BoxFragment box when step.Layer == Layer.Blocks:
                    if (!_under.Contains(box))
                    {
                        PaintBox(box.Box.Style, box, box.Border, box.Padding, x, y, hasBackground: box.Box != backdrop);
                    }

                    // A block whose lines are all it holds has nothing more in this layer.
                    if (box.Children is [.., { Fragment: not LineFragment }])
                    {
                        Clip(box, x, y);
                        PushChildren(step, box, x, y);
                    }

                    break;

                case BoxFragment box:
                    Clip(box, x, y);
                    PushChildren(step, box, x, y);
                    break;

                case BandFragment band when step.Layer == Layer.Borders:
                    FillAll(band.Borders, x, y, step.Shown);
                    break;

                case BandFragment band:
                    if (step.Layer == Layer.Blocks)
                    {
                        FillAll(band.Backgrounds, x, y, step.Shown);
                        _steps.Push(step with { Layer = Layer.Borders });
                    }

                    PushChildren(step, band, x, y);
                    break;

                case CutFragment area:
                    // What is positioned is, as the whole of it.
                    Clip(AreaOf(area, x, y));
                    PushAlways(step with { Shown = (y, y + area.Height) }, area, x, y);
                    break;

                case LineFragment or InlineBoxFragment or TextFragment when step.Layer != Layer.Lines:
                    break;

                case LineFragment line:
                    PushChildren(step, line, x, y);
                    break;

                case PageTotalFragment total:
                    // Letters of no size show nothing, and a form has an area.
                    if (total.Total.Reserved.Style.Font.FontSize > 0)
                    {
                        StartDrawing();
                        _content.Save().Transform(1, 0, 0, 1, XOf(x), YOf(y)).DrawForm(totals.Of(total)).Restore();
                    }

                    break;

                case InlineBoxFragment box:
                    PaintBox(box.Box.Style, box, box.Border, box.Padding, x, y);
                    PushChildren(step, box, x, y);
                    break;

                case TextFragment text:
                    PaintText(text, x, y + text.Baseline);
                    break;
            }
        }

        EndFill();
    }

    /// <summary>Counts what is drawn, and looks at the token from time to time.</summary>
    private void Check()
    {
        if (++_drawn % DrawnPerCheck == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Has all of a fragment drawn, but what is positioned in it: what it is in has that.</summary>
    private void PushWhole(in PlacedFragment placed, LayoutUnit x, LayoutUnit y, (LayoutUnit Top, LayoutUnit Bottom) shown)
    {
        _steps.Push(new Step(placed, x, y, shown, Layer.Lines));

        if ((placed.Fragment.Layers & FragmentLayers.Floats) != 0)
        {
            _steps.Push(new Step(placed, x, y, shown, Layer.Floats));
        }

        _steps.Push(new Step(placed, x, y, shown, Layer.Blocks));
    }

    /// <summary>Has all of a fragment drawn, and what is positioned in it with it (CSS 2.2, appendix E).</summary>
    private void PushContext(in PlacedFragment? root, LayoutUnit x, LayoutUnit y, (LayoutUnit Top, LayoutUnit Bottom) shown, IReadOnlyList<FixedPart> parts)
    {
        var above = root is { } holder && (holder.Fragment.Layers & FragmentLayers.Positioned) != 0 ? PositionedIn(holder, x, y, shown) : [];

        foreach (var part in parts)
        {
            above.Add(new Positioned(part.Level, part.Order, IsStandIn: false, above.Count, new Step(Placed: null, x, y, shown, Layer.Whole, Part: part)));
        }

        above.Sort(static (one, other) => (one.Level, one.Order, one.IsStandIn, one.Index).CompareTo((other.Level, other.Order, other.IsStandIn, other.Index)));
        var index = above.Count - 1;

        for (; index >= 0 && above[index].Level >= 0; index--)
        {
            _steps.Push(above[index].Step);
        }

        if (root is not { } placed)
        {
            PushUnder(above, index);
            return;
        }

        if (index < 0)
        {
            PushWhole(placed, x, y, shown);
            return;
        }

        _steps.Push(new Step(placed, x, y, shown, Layer.Lines));
        _steps.Push(new Step(placed, x, y, shown, Layer.Floats));
        _steps.Push(new Step(placed, x, y, shown, Layer.Inside));
        PushUnder(above, index);

        // What is seen of a table is the box of its rows: it is under these too.
        if (placed.Fragment is BoxFragment { Box: BlockBox { Kind: BlockKind.Table } } table)
        {
            foreach (var child in table.Children)
            {
                if (child.Fragment is BoxFragment { Box: BlockBox { Content: TableGrid } } rows)
                {
                    _under.Add(rows);
                    _steps.Push(new Step(child, x + placed.Left, y + placed.Top, shown, Layer.Own));
                }
            }
        }

        _steps.Push(new Step(placed, x, y, shown, Layer.Own));
    }

    private void PushUnder(List<Positioned> above, int index)
    {
        for (; index >= 0; index--)
        {
            _steps.Push(above[index].Step);
        }
    }

    /// <summary>Gives what is positioned in a fragment, as deep as it is, but in what has the levels of its own to itself.</summary>
    private List<Positioned> PositionedIn(in PlacedFragment root, LayoutUnit left, LayoutUnit top, (LayoutUnit Top, LayoutUnit Bottom) shown)
    {
        List<Positioned> found = [];
        Stack<Step> within = new([new Step(root, left, top, shown, Layer.Whole)]);

        while (within.TryPop(out var step))
        {
            Check();
            var placed = step.Placed!.Value;
            var fragment = placed.Fragment;
            var (x, y) = (step.Left + placed.Left, step.Top + placed.Top);
            var inside = step with { Left = x, Top = y };

            if (fragment is BoxFragment { Box: BlockBox { IsClipped: true } } clipped)
            {
                inside = inside with { Clip = AreaOf(clipped, x, y).Within(step.Clip) };
            }
            else if (fragment is CutFragment cut)
            {
                inside = inside with { Clip = AreaOf(cut, x, y).Within(step.Clip), Shown = (y, y + cut.Height) };
            }

            for (var index = 0; index < fragment.Children.Count; index++)
            {
                // What is cut is positioned where the whole of it is, which was found.
                Look(fragment.Children[index], inside, isFound: fragment is CutFragment && fragment.IsPositioned);
            }

            for (var index = 0; fragment is BoxFragment box && index < box.Asides.Count; index++)
            {
                if (box.Asides[index].Placed is { } aside)
                {
                    Look(aside, inside, isFound: false);
                }
            }
        }

        return found;

        void Look(in PlacedFragment child, in Step inside, bool isFound)
        {
            if (!Shows(child, inside.Top, inside.Shown))
            {
                return;
            }

            var step = inside with { Placed = child };

            if (child.Fragment is { IsPositioned: true, BoxStyle: { } style } && !isFound)
            {
                found.Add(new Positioned(StackingOrder.LevelOf(style), child.Fragment.Order, child.Fragment is BoxFragment { IsStandIn: true }, found.Count, step));

                if (StackingOrder.IsContext(style))
                {
                    return;
                }
            }

            if ((child.Fragment.Layers & FragmentLayers.Positioned) != 0)
            {
                within.Push(step);
            }
        }
    }

    /// <summary>Gives whether the page has something of a fragment. One may be on another of the pages that have a part of what it is in: a text drawn here too would be there to be read, if not to be seen.</summary>
    private static bool Shows(in PlacedFragment child, LayoutUnit top, (LayoutUnit Top, LayoutUnit Bottom) shown) =>
        top + child.Top + child.Fragment.Reach.Top < shown.Bottom && top + child.Top + child.Fragment.Reach.Bottom > shown.Top;

    private void PushChildren(in Step step, Fragment of, LayoutUnit x, LayoutUnit y)
    {
        var children = of.Children;
        var hasPositioned = (of.Layers & FragmentLayers.Positioned) != 0;

        for (var index = children.Count - 1; index >= 0; index--)
        {
            var child = children[index];

            // What is positioned has its turn of its own.
            if (!Shows(child, y, step.Shown) || (hasPositioned && child.Fragment.IsPositioned))
            {
                continue;
            }

            if (of is LineFragment or InlineBoxFragment && child.Fragment is BoxFragment)
            {
                PushWhole(child, x, y, step.Shown);
            }
            else
            {
                _steps.Push(new Step(child, x, y, step.Shown, step.Layer));
            }
        }
    }

    /// <summary>Has what a page shows of something drawn.</summary>
    private void PushAlways(in Step step, CutFragment cut, LayoutUnit x, LayoutUnit y)
    {
        if (Shows(cut.Children[0], y, step.Shown))
        {
            _steps.Push(new Step(cut.Children[0], x, y, step.Shown, step.Layer));
        }
    }

    /// <summary>Has the floats in a block drawn, each whole, in the order of the document: its own, and those of the blocks in it.</summary>
    private void PushFloats(in Step step, BoxFragment box, LayoutUnit x, LayoutUnit y)
    {
        var (child, aside) = (box.Children.Count - 1, box.Asides.Count - 1);

        while (child >= 0 || aside >= 0)
        {
            if (aside >= 0 && box.Asides[aside] is not { IsFloat: true, Placed.Fragment.IsPositioned: false })
            {
                aside--;
            }
            else if (child >= 0 && ((box.Children[child].Fragment.Layers & FragmentLayers.Floats) == 0 || box.Children[child].Fragment is LineFragment || box.Children[child].Fragment.IsPositioned))
            {
                child--;
            }
            else
            {
                var isAside = child < 0 || (aside >= 0 && box.Asides[aside].Placed!.Value.Fragment.Order > box.Children[child].Fragment.Order);
                var next = isAside ? box.Asides[aside--].Placed!.Value : box.Children[child--];

                if (Shows(next, y, step.Shown))
                {
                    _steps.Push(new Step(next, x, y, step.Shown, isAside ? Layer.Whole : Layer.Floats));
                }
            }
        }
    }

    private static Area AreaOf(BoxFragment fragment, LayoutUnit x, LayoutUnit y)
    {
        var box = fragment.Box.Style.Box;

        return new Area(x, y, x + fragment.Width, y + fragment.Height).Within(fragment.Border).Unbounded(box.OverflowX == Keyword.Visible, box.OverflowY == Keyword.Visible);
    }

    private static Area AreaOf(CutFragment cut, LayoutUnit x, LayoutUnit y) => new Area(x, y, x + cut.Width, y + cut.Height).Unbounded(across: true, down: false);

    private void Clip(BoxFragment fragment, LayoutUnit x, LayoutUnit y)
    {
        if (fragment.Box is BlockBox { IsClipped: true })
        {
            Clip(AreaOf(fragment, x, y));
        }
    }

    private void Clip(in Area area)
    {
        _steps.Push(default);
        _clips.Add(area);
    }

    private void EndClip()
    {
        if (_clipsWritten == _clips.Count)
        {
            EndFill();
            _content.Restore();
            _clipsWritten--;
        }

        _clips.RemoveAt(_clips.Count - 1);
    }

    /// <summary>Gets ready to draw what is not filled with the color that is set.</summary>
    private void StartDrawing()
    {
        EndFill();

        for (; _clipsWritten < _clips.Count; _clipsWritten++)
        {
            _content.Save();
            Trace(_clips[_clipsWritten]);
            _content.Clip().EndPath();
        }
    }

    private void PaintBox(ComputedStyle style, Fragment fragment, in BoxEdges edges, in BoxEdges inside, LayoutUnit x, LayoutUnit y, bool hasBackground = true)
    {
        if (style.Text.Visibility != Keyword.Visible)
        {
            return;
        }

        var border = new Area(x, y, x + fragment.Width, y + fragment.Height);
        var padding = border.Within(edges);

        if (hasBackground)
        {
            PaintBackground(style, border, padding, inside);
        }

        PaintBorders(style, border, padding);
    }

    /// <summary>Draws a text, over the lines under it and above it, and under the one through it (CSS Text Decoration 3, section 2).</summary>
    private void PaintText(TextFragment text, LayoutUnit x, LayoutUnit baseline)
    {
        if (text.Style.Text.Visibility != Keyword.Visible)
        {
            return;
        }

        var decorations = text.ReadDecorations();
        PaintDecorations(text, decorations, isOver: false, x, baseline);
        StartDrawing();
        var color = text.Style.ColorOf(text.Style.Text.Color);

        if (color.Alpha < 1)
        {
            // A text that is not to be seen is there to be read all the same.
            _content.Save().UseGraphicsState(new PdfGraphicsState { FillOpacity = (PdfOpacity)color.Alpha });
        }

        text.Run.Draw(canvas, XOf(x), YOf(baseline), PdfColorOf(color));

        if (color.Alpha < 1)
        {
            _content.Restore();
        }

        PaintDecorations(text, decorations, isOver: true, x, baseline);
    }

    private void PaintDecorations(TextFragment text, IReadOnlyList<TextDecoration> decorations, bool isOver, LayoutUnit x, LayoutUnit baseline)
    {
        var mostArcs = DecorationPainter.ArcsFor(text.Run.Length, decorations);

        for (var index = 0; index < decorations.Count; index++)
        {
            Check();
            var line = decorations[index];

            if (line.Kind == Keyword.LineThrough != isOver || line.Thickness <= 0 || text.Width <= LayoutUnit.Zero || line.Color.Alpha <= 0)
            {
                continue;
            }

            StartDrawing();
            _content.Save();
            SetColor(line.Color, strokes: true);
            DecorationPainter.Paint(_content, line.Style, XOf(x), YOf(baseline) - (line.Top * PointsPerPixel), text.Width.Pixels * PointsPerPixel, line.Thickness * PointsPerPixel, mostArcs);
            _content.Restore();
        }
    }

    private void PaintBackground(ComputedStyle style, in Area border, in Area padding, in BoxEdges inside)
    {
        var area = ClipOf(style) switch
        {
            Keyword.PaddingBox => padding,
            Keyword.ContentBox => padding.Within(inside),
            _ => border,
        };

        Fill(style.ColorOf(style.Background.BackgroundColor), area);
    }

    /// <summary>
    /// Gives the box the color of a background is cut by. It is under the last of the images, and cut as it is: there are as many layers as images, for which the
    /// list is gone through again where it is shorter (CSS Backgrounds 3, sections 2.2 and 3.10).
    /// </summary>
    private static Keyword ClipOf(ComputedStyle style)
    {
        var images = style.Background.BackgroundImage is ListValue { Items.Length: var count } ? count : 1;
        var clip = style.Background.BackgroundClip is ListValue { Items: var clips } ? clips[(images - 1) % clips.Length] : style.Background.BackgroundClip;

        return ((KeywordValue)clip).Keyword;
    }

    private void Fill(ColorValue color, in Area area)
    {
        if (!area.IsEmpty && TryFillWith(color))
        {
            Trace(area);
            _content.Fill();
        }
    }

    private void FillAll(IReadOnlyList<ColoredArea> areas, LayoutUnit x, LayoutUnit y, (LayoutUnit Top, LayoutUnit Bottom) shown)
    {
        foreach (var area in areas)
        {
            Check();
            var (top, bottom) = (y + area.Top, y + area.Top + area.Height);

            // Rows cut over many pages have theirs on each: only what is seen of them is written.
            if (top < shown.Bottom && bottom > shown.Top)
            {
                Fill(area.Color, new Area(x + area.Left, top, x + area.Left + area.Width, bottom));
            }
        }
    }

    private void PaintBorders(ComputedStyle style, in Area border, in Area padding)
    {
        // Readers draw a thin line where a shape has no area.
        if (border == padding || border.IsEmpty)
        {
            return;
        }

        var sides = style.Border;
        var (above, right, below, before) = (style.ColorOf(sides.BorderTopColor), style.ColorOf(sides.BorderRightColor), style.ColorOf(sides.BorderBottomColor), style.ColorOf(sides.BorderLeftColor));

        // In one piece, no line shows where two sides meet.
        if (above == right && right == below && below == before)
        {
            if (TryFillWith(above))
            {
                FillSides(border, padding);
            }

            return;
        }

        PaintSide(above, padding.Top > border.Top, (border.Left, border.Top), (border.Right, border.Top), (padding.Right, padding.Top), (padding.Left, padding.Top));
        PaintSide(right, border.Right > padding.Right, (border.Right, border.Top), (border.Right, border.Bottom), (padding.Right, padding.Bottom), (padding.Right, padding.Top));
        PaintSide(below, border.Bottom > padding.Bottom, (border.Right, border.Bottom), (border.Left, border.Bottom), (padding.Left, padding.Bottom), (padding.Right, padding.Bottom));
        PaintSide(before, padding.Left > border.Left, (border.Left, border.Bottom), (border.Left, border.Top), (padding.Left, padding.Top), (padding.Left, padding.Bottom));
    }

    /// <summary>Fills what is between two rectangles. A side there is none on is no part of what is filled: readers draw a thin line where a shape has no width.</summary>
    private void FillSides(in Area border, in Area padding)
    {
        if (padding.IsEmpty)
        {
            Trace(border);
            _content.Fill();
            return;
        }

        if (padding.Left > border.Left && padding.Top > border.Top && padding.Right < border.Right && padding.Bottom < border.Bottom)
        {
            Trace(border);
            Trace(padding);
            _content.FillEvenOdd();
            return;
        }

        ReadOnlySpan<Area> sides =
        [
            border with { Bottom = padding.Top },
            border with { Top = padding.Bottom },
            new Area(border.Left, padding.Top, padding.Left, padding.Bottom),
            new Area(padding.Right, padding.Top, border.Right, padding.Bottom),
        ];

        foreach (ref readonly var side in sides)
        {
            if (!side.IsEmpty)
            {
                Trace(side);
            }
        }

        _content.Fill();
    }

    private void PaintSide(ColorValue color, bool isThere, params ReadOnlySpan<(LayoutUnit X, LayoutUnit Y)> corners)
    {
        if (!isThere || !TryFillWith(color))
        {
            return;
        }

        _content.MoveTo(XOf(corners[0].X), YOf(corners[0].Y));

        foreach (var (x, y) in corners[1..])
        {
            _content.LineTo(XOf(x), YOf(y));
        }

        _content.ClosePath().Fill();
    }

    /// <summary>Sets the color of what is filled next, unless it is set.</summary>
    /// <returns>Whether any of it shows.</returns>
    private bool TryFillWith(ColorValue color)
    {
        if (color.Alpha <= 0)
        {
            return false;
        }

        if (_fill != color || _clipsWritten < _clips.Count)
        {
            StartDrawing();
            _content.Save();
            SetColor(color, strokes: false);
            _fill = color;
        }

        return true;
    }

    private void EndFill()
    {
        if (_fill is not null)
        {
            _content.Restore();
            _fill = null;
        }
    }

    private void SetColor(ColorValue color, bool strokes)
    {
        if (color.Alpha < 1)
        {
            _content.UseGraphicsState(strokes
                ? new PdfGraphicsState { FillOpacity = (PdfOpacity)color.Alpha, StrokeOpacity = (PdfOpacity)color.Alpha }
                : new PdfGraphicsState { FillOpacity = (PdfOpacity)color.Alpha });
        }

        _content.SetFillColor(PdfColorOf(color));

        if (strokes)
        {
            _content.SetStrokeColor(PdfColorOf(color));
        }
    }

    private static PdfColor PdfColorOf(ColorValue color) => color is { Red: 0, Green: 0, Blue: 0 } ? PdfColor.Black : new PdfRgbColor(color.Red / 255d, color.Green / 255d, color.Blue / 255d);

    private static Area AreaOf(in PageArea area) => new(LayoutUnit.Of(area.Left), LayoutUnit.Of(area.Top), LayoutUnit.Of(area.Left + area.Width), LayoutUnit.Of(area.Top + area.Height));

    private void Trace(in Area area) => _content.Rectangle(XOf(area.Left), YOf(area.Bottom), (area.Right.Pixels - area.Left.Pixels) * PointsPerPixel, (area.Bottom.Pixels - area.Top.Pixels) * PointsPerPixel);

    private double XOf(LayoutUnit x) => left + (x.Pixels * PointsPerPixel);

    private double YOf(LayoutUnit y) => top - (y.Pixels * PointsPerPixel);

    /// <summary>What is left to draw: a fragment, or the end of what is clipped.</summary>
    /// <param name="Placed">The fragment; null where it is none.</param>
    /// <param name="Left">Where the left of what it is in is.</param>
    /// <param name="Top">Where the top of that is.</param>
    /// <param name="Shown">From where to where the page has a part of that.</param>
    /// <param name="Layer">What of the fragment is drawn.</param>
    /// <param name="Clip">What the fragment is cut to, where it is drawn apart from what it is in; null where it is cut to nothing, or is not.</param>
    /// <param name="Part">What the pages share, in place of a fragment.</param>
    private readonly record struct Step(PlacedFragment? Placed, LayoutUnit Left, LayoutUnit Top, (LayoutUnit Top, LayoutUnit Bottom) Shown, Layer Layer, Area? Clip = null, FixedPart? Part = null);

    /// <summary>What is positioned, with what its turn comes from. What stands in for a box is over what the page has of that one, whose background is under all that is in it.</summary>
    private readonly record struct Positioned(double Level, int Order, bool IsStandIn, int Index, Step Step);

    /// <summary>A rectangle, its top the least.</summary>
    private readonly record struct Area(LayoutUnit Left, LayoutUnit Top, LayoutUnit Right, LayoutUnit Bottom)
    {
        public bool IsEmpty => Right <= Left || Bottom <= Top;

        public Area Within(in BoxEdges edges) => new(Left + edges.Left, Top + edges.Top, Right - edges.Right, Bottom - edges.Bottom);

        /// <summary>Gives what is in another too.</summary>
        public Area Within(Area? other) => other is { } area
            ? new(LayoutUnit.Longer(Left, area.Left), LayoutUnit.Longer(Top, area.Top), LayoutUnit.Shorter(Right, area.Right), LayoutUnit.Shorter(Bottom, area.Bottom))
            : this;

        /// <summary>Gives the rectangle without an end on the sides that are not clipped.</summary>
        public Area Unbounded(bool across, bool down) =>
            new(across ? LayoutUnit.Zero - LayoutUnit.Max : Left, down ? LayoutUnit.Zero - LayoutUnit.Max : Top, across ? LayoutUnit.Max : Right, down ? LayoutUnit.Max : Bottom);
    }
}
