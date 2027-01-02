using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Lays out what is around the content of each page: what the boxes of its margins hold, in lines, and these boxes by what that takes.</summary>
/// <param name="pagesOf">Gives what has the styles of a page.</param>
/// <param name="contents">Gives what the boxes hold.</param>
/// <param name="totals">What keeps room in them for how many pages there are.</param>
/// <param name="blocks">What lays it out.</param>
/// <param name="styles">Gives the style of what has no element.</param>
/// <param name="root">The root of the document, which the boxes are said to be of.</param>
internal sealed class PageFrames(Func<PageTraits, DocumentPages> pagesOf, PageMarginContents contents, PageTotals totals, BlockLayout blocks, IBoxStyles styles, BoxSource root)
{
    /// <summary>Lays out what is around a page. Each page is asked for once, in their order, the blank ones too: the counters follow them.</summary>
    /// <param name="page">The page.</param>
    /// <returns>What is around it.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal PageFrame Of(LaidOutPage page)
    {
        var (context, boxes) = pagesOf(page.Traits).StylesOf(page.Traits);
        totals.Start(page.Traits);
        var held = contents.Of(page.Root, context, boxes);
        var laidOut = new Contents(blocks);

        for (var index = 0; index < boxes.Count; index++)
        {
            laidOut.Add(boxes[index].Box, BlockOf(held[index], boxes[index].Style), held[index]);
        }

        List<MarginFragment> under = [];
        List<MarginFragment> over = [];

        // Those of one level are drawn in the order they are in, clockwise (CSS Paged Media 3, section 3.1).
        foreach (var box in PageMarginLayout.Place(page.Sheet, boxes, laidOut).OrderBy(LevelOf))
        {
            (LevelOf(box) < 0 ? under : over).Add(new MarginFragment(box.Box, Place(box, laidOut), IsShared: laidOut.ContentOf(box.Box) is RunningElement { HasPageCounters: false }));
        }

        return new PageFrame(context, under, over);
    }

    /// <summary>Ends the document: no page is left to ask for.</summary>
    /// <param name="count">How many there are.</param>
    internal void End(int count) => totals.End(count);

    /// <summary>Gives how many pages there are in what has ended since this was asked last: the groups of pages before the one that was asked for last, and the document.</summary>
    /// <returns>The numbers, with the room kept for each.</returns>
    internal IReadOnlyList<EndedTotal> TakeEnded() => totals.TakeEnded();

    /// <summary>Lays out how many pages there are, once that is known.</summary>
    /// <param name="total">The room kept for it, and how many there are.</param>
    /// <returns>The number.</returns>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal FilledTotal Fill(EndedTotal total) => contents.Fill(total);

    private static double LevelOf(PlacedMarginBox box) => box.Style.Box.ZIndex is NumberValue { Number: var level } ? level : 0;

    /// <summary>Gives what a box holds as one block with a flow of its own.</summary>
    private BlockBox BlockOf(PageMarginContent content, ComputedStyle style) => new(styles.AnonymousIn(style), root, BlockKind.Root, content switch
    {
        InlineContent lines => lines,
        RunningElement element => new BlockChildren([element.Box]),
        null => new BlockChildren([]),
    });

    private PlacedFragment Place(PlacedMarginBox box, Contents laidOut)
    {
        var (border, padding) = (Round(box.Border), Round(box.Padding));
        var area = box.Content;
        var inside = laidOut.LayOut(box.Box, area.Width);

        // As in the cell of a table (section 6): what is higher than the box goes out of it on the side it is not put on, or on both.
        var left = LayoutUnit.Of(area.Height) - inside.Height;
        var above = box.Style.Box.VerticalAlign switch
        {
            KeywordValue { Keyword: Keyword.Middle } => new LayoutUnit(left.Count / 2),
            KeywordValue { Keyword: Keyword.Bottom } => left,
            _ => LayoutUnit.Zero,
        };

        var shown = new BlockBox(
            box.Style,
            root,
            BlockKind.Root,
            new BlockChildren([]),
            isClipped: box.Style.Box.OverflowX != Keyword.Visible || box.Style.Box.OverflowY != Keyword.Visible);
        var fragment = new BoxFragment(
            shown,
            LayoutUnit.Of(box.BorderBox.Width),
            LayoutUnit.Of(box.BorderBox.Height),
            border,
            padding,
            [new PlacedFragment(border.Left + padding.Left, border.Top + padding.Top + above, inside)],
            firstLine: null,
            asides: [],
            hasStart: true,
            hasEnd: true);

        // What is at the end of a side stays there to the last unit whatever its size is rounded to, so that it is drawn alike from page to page.
        var outer = box.BorderBox;

        return new PlacedFragment(
            box.Box is PageMarginBox.TopRight or PageMarginBox.BottomRight ? LayoutUnit.Of(outer.Left + outer.Width) - fragment.Width : LayoutUnit.Of(outer.Left),
            box.Box is PageMarginBox.LeftBottom or PageMarginBox.RightBottom ? LayoutUnit.Of(outer.Top + outer.Height) - fragment.Height : LayoutUnit.Of(outer.Top),
            fragment);
    }

    private static BoxEdges Round(EdgeLengths edges) => new(LayoutUnit.Of(edges.Top), LayoutUnit.Of(edges.Right), LayoutUnit.Of(edges.Bottom), LayoutUnit.Of(edges.Left));

    /// <summary>What the boxes of a page hold, laid out as their sizes are looked for.</summary>
    private sealed class Contents(BlockLayout blocks) : IPageMarginContents
    {
        private readonly BlockBox?[] _blocks = new BlockBox?[PageMarginBoxes.Count];

        /// <summary>What each came to last, and the width it was given.</summary>
        private readonly (LayoutUnit Width, Fragment Fragment)?[] _laidOut = new (LayoutUnit Width, Fragment Fragment)?[PageMarginBoxes.Count];

        private readonly PageMarginContent[] _contents = new PageMarginContent[PageMarginBoxes.Count];

        public void Add(PageMarginBox box, BlockBox block, PageMarginContent content) => (_blocks[(int)box], _contents[(int)box]) = (block, content);

        public PageMarginContent ContentOf(PageMarginBox box) => _contents[(int)box];

        /// <inheritdoc/>
        public (double Least, double Most) WidthsOf(in PageMarginStyle box)
        {
            var (least, most) = blocks.SizesOf(_blocks[(int)box.Box]!, height: null);

            return (least.Pixels, most.Pixels);
        }

        /// <inheritdoc/>
        public double HeightOf(in PageMarginStyle box, double width) => LayOut(box.Box, width).Height.Pixels;

        public Fragment LayOut(PageMarginBox box, double width)
        {
            var given = LayoutUnit.Of(width);

            if (_laidOut[(int)box] is not { } laid || laid.Width != given)
            {
                var block = _blocks[(int)box]!;
                _laidOut[(int)box] = laid = (given, blocks.LayOutAlone(block, new ContainingBlock(given, Height: null, block.Style.IsRightToLeft)));
            }

            return laid.Fragment;
        }
    }
}
