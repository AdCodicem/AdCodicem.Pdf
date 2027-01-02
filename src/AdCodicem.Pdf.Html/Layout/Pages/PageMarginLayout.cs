using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Finds the sizes and the places of the boxes of the margins of a page (CSS Paged Media 3, section 5.3).</summary>
internal static class PageMarginLayout
{
    /// <summary>The boxes along each side of a page, from left to right and from top to bottom.</summary>
    private static readonly (PageMarginBox First, PageMarginBox Middle, PageMarginBox Last)[] Sides =
    [
        (PageMarginBox.TopLeft, PageMarginBox.TopCenter, PageMarginBox.TopRight),
        (PageMarginBox.RightTop, PageMarginBox.RightMiddle, PageMarginBox.RightBottom),
        (PageMarginBox.BottomLeft, PageMarginBox.BottomCenter, PageMarginBox.BottomRight),
        (PageMarginBox.LeftTop, PageMarginBox.LeftMiddle, PageMarginBox.LeftBottom),
    ];

    /// <summary>Lays out the boxes of a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="boxes">The boxes it has, each once.</param>
    /// <param name="contents">Measures what they hold.</param>
    /// <returns>The boxes at their places, in the order they were given in.</returns>
    internal static List<PlacedMarginBox> Place(PageSheet page, IReadOnlyList<PageMarginStyle> boxes, IPageMarginContents contents)
    {
        var laid = new Box?[PageMarginBoxes.Count];

        foreach (var box in boxes)
        {
            laid[(int)box.Box] = new Box(box, page, contents);
        }

        foreach (var (first, middle, last) in Sides)
        {
            Box.Share(page.BorderBox, laid[(int)first], laid[(int)middle], laid[(int)last]);
        }

        List<PlacedMarginBox> placed = new(boxes.Count);

        foreach (var box in boxes)
        {
            placed.Add(laid[(int)box.Box]!.Place());
        }

        return placed;
    }

    /// <summary>Where the margin a box is in is, along one direction.</summary>
    private enum Band
    {
        /// <summary>In the left margin, or in the top one.</summary>
        Start,

        /// <summary>Between the two, which the page's border is around.</summary>
        Middle,

        /// <summary>In the right margin, or in the bottom one.</summary>
        End,
    }

    /// <summary>A box being laid out.</summary>
    private sealed class Box
    {
        private readonly PageMarginStyle _box;
        private readonly IPageMarginContents _contents;
        private readonly Band _across;
        private readonly Band _down;

        /// <summary>What the box is laid out in: a corner, or a margin between two.</summary>
        private readonly PageArea _around;

        private readonly EdgeLengths _border;
        private readonly EdgeLengths _padding;
        private readonly MarginBoxSpan _width;
        private readonly MarginBoxSpan _height;

        /// <summary>Where its margins start.</summary>
        private double _left;
        private double _top;

        internal Box(PageMarginStyle box, PageSheet page, IPageMarginContents contents)
        {
            (_box, _contents) = (box, contents);
            (_across, _down) = BandsOf(box.Box);
            var inner = page.BorderBox;
            var (left, width) = Along(_across, page.Margins.Left, inner.Width, page.Margins.Right);
            var (top, height) = Along(_down, page.Margins.Top, inner.Height, page.Margins.Bottom);
            _around = new PageArea(left, top, width, height);
            (_left, _top) = (left, top);

            var style = box.Style;
            (_border, _padding) = (StyledLength.BorderOf(style), StyledLength.PaddingOf(style, width, height));
            var edges = _border + _padding;
            _width = new MarginBoxSpan(style, width, edges.Across, style.Box.MarginLeft, style.Box.MarginRight);
            _height = new MarginBoxSpan(style, height, edges.Down, style.Box.MarginTop, style.Box.MarginBottom);

            var (least, most) = contents.WidthsOf(box);
            _width.Read(style.Box.Width, style.Box.MinWidth, style.Box.MaxWidth, least, most);

            if (_across != Band.Middle)
            {
                _width.Fill(width, isStartOutside: _across == Band.Start);
                ReadHeight();
            }

            static (double Start, double Size) Along(Band band, double start, double middle, double end) => band switch
            {
                Band.Start => (0, start),
                Band.Middle => (start, middle),
                _ => (start + middle, end),
            };
        }

        /// <summary>Shares a side of the page between the boxes along it.</summary>
        internal static void Share(PageArea page, Box? first, Box? middle, Box? last)
        {
            if ((first ?? middle ?? last) is not { } any)
            {
                return;
            }

            if (any._across == Band.Middle)
            {
                MarginBoxSpan.Share(page.Width, first?._width, middle?._width, last?._width);

                foreach (var box in (ReadOnlySpan<Box?>)[first, middle, last])
                {
                    box?.ReadHeight();
                }

                middle?._left += (page.Width - middle._width.Outer) / 2;
                last?._left += page.Width - last._width.Outer;
            }
            else
            {
                MarginBoxSpan.Share(page.Height, first?._height, middle?._height, last?._height);
                middle?._top += (page.Height - middle._height.Outer) / 2;
                last?._top += page.Height - last._height.Outer;
            }
        }

        internal PlacedMarginBox Place()
        {
            var edges = _border + _padding;

            return new PlacedMarginBox(
                _box.Box,
                _box.Style,
                new PageArea(_left + (_width.Start ?? 0), _top + (_height.Start ?? 0), _width.Content + edges.Across, _height.Content + edges.Down),
                _border,
                _padding);
        }

        /// <summary>Reads the height, which the lines of the content make where it asks for that: with the width known, they are the same with every break taken and with none.</summary>
        private void ReadHeight()
        {
            var style = _box.Style.Box;
            var height = _contents.HeightOf(_box, _width.Content);
            _height.Read(style.Height, style.MinHeight, style.MaxHeight, height, height);

            if (_down != Band.Middle)
            {
                _height.Fill(_around.Height, isStartOutside: _down == Band.Start);
            }
        }

        private static (Band Across, Band Down) BandsOf(PageMarginBox box) => box switch
        {
            PageMarginBox.TopLeftCorner => (Band.Start, Band.Start),
            PageMarginBox.TopLeft or PageMarginBox.TopCenter or PageMarginBox.TopRight => (Band.Middle, Band.Start),
            PageMarginBox.TopRightCorner => (Band.End, Band.Start),
            PageMarginBox.RightTop or PageMarginBox.RightMiddle or PageMarginBox.RightBottom => (Band.End, Band.Middle),
            PageMarginBox.BottomRightCorner => (Band.End, Band.End),
            PageMarginBox.BottomRight or PageMarginBox.BottomCenter or PageMarginBox.BottomLeft => (Band.Middle, Band.End),
            PageMarginBox.BottomLeftCorner => (Band.Start, Band.End),
            _ => (Band.Start, Band.Middle),
        };
    }
}
