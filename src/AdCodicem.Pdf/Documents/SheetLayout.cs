using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>Lays the pages of a document on sheets, under an imposition's options.</summary>
internal static class SheetLayout
{
    /// <summary>The greatest side a page has, in points (<see cref="PdfPageSize"/>).</summary>
    private const double Greatest = 14_400;

    /// <summary>The least side a page has, in points.</summary>
    private const double Least = 3;

    /// <summary>The least side of a cell, in points: less leaves nothing to see.</summary>
    private const double LeastCell = 1;

    /// <summary>Lays <paramref name="pages"/>.</summary>
    /// <param name="pages">What takes each page's default user space to the page as its reader sees it, and that page's size.</param>
    /// <param name="options">The options.</param>
    /// <param name="rightToLeft">Whether the document reads from right to left, which mirrors the sheets.</param>
    /// <param name="check">Called before each sheet, to cancel.</param>
    /// <exception cref="ArgumentException">The margins and the space between the cells leave no room for the pages.</exception>
    public static ImposedPages Lay((ContentMatrix Matrix, double Width, double Height)[] pages, PdfImpositionOptions options, bool rightToLeft, Action check)
    {
        var (columns, rows) = options.Layout switch
        {
            PdfGridLayout grid => (grid.Columns, grid.Rows),
            PdfBookletLayout => (2, 1),
        };
        var taken = (Width: (2 * options.Margin) + ((columns - 1) * options.CellSpacing), Height: (2 * options.Margin) + ((rows - 1) * options.CellSpacing));
        var (size, cell, natural) = options.Sheet switch
        {
            PdfFixedSheet given => Given(given.Size, columns, rows, taken),
            PdfSheetFromPages => Made(pages, columns, rows, taken, options.TurnPages),
        };
        var places = new PdfRectangle[columns * rows];

        for (var i = 0; i < places.Length; i++)
        {
            var (column, row) = options.Layout is PdfGridLayout { Order: PdfGridOrder.Down } ? (i / rows, i % rows) : (i % columns, i / columns);
            var left = options.Margin + ((rightToLeft && options.Layout is PdfGridLayout ? columns - 1 - column : column) * (cell.Width + options.CellSpacing));
            var top = size.Height - options.Margin - (row * (cell.Height + options.CellSpacing));
            places[i] = new PdfRectangle(left, top - cell.Height, left + cell.Width, top);
        }

        var order = options.Layout is PdfBookletLayout ? Folded(pages.Length, rightToLeft) : null;
        var sheets = new PdfImposedSheet[order is null ? ((pages.Length - 1) / places.Length) + 1 : order.Length / 2];
        var sheetOf = new int[pages.Length];
        var placements = new PagePlacement[pages.Length];

        for (var s = 0; s < sheets.Length; s++)
        {
            check();
            var cells = new PdfImposedCell[places.Length];

            for (var c = 0; c < cells.Length; c++)
            {
                var at = (s * cells.Length) + c;
                var index = order is null ? at : order[at];

                if (index >= pages.Length)
                {
                    cells[c] = new PdfBlankCell(places[c]);
                    continue;
                }

                var page = pages[index];
                var placed = Place(places[c], index, page.Width, page.Height, natural, options.TurnPages);
                cells[c] = placed;
                sheetOf[index] = s;
                placements[index] = new PagePlacement(page.Matrix.Then(ImposedPages.Drawing(placed)), placed.Bounds);
            }

            sheets[s] = new PdfImposedSheet(size, Array.AsReadOnly(cells));
        }

        return new ImposedPages(Array.AsReadOnly(sheets), sheetOf, placements, options.Borders, options.FlattenAnnotations);
    }

    /// <summary>Gives a given sheet's cells, and no scale the pages are held to.</summary>
    private static (PdfPageSize Sheet, (double Width, double Height) Cell, double Natural) Given(PdfPageSize size, int columns, int rows, (double Width, double Height) taken)
    {
        var cell = (Width: (size.Width - taken.Width) / columns, Height: (size.Height - taken.Height) / rows);
        return cell is { Width: >= LeastCell, Height: >= LeastCell } ? (size, cell, double.PositiveInfinity) : throw NoRoom();
    }

    /// <summary>Gives the sheet whose cells hold every page at its own size, and the scale the pages have at most: 1, unless the sheet would be too large.</summary>
    private static (PdfPageSize Sheet, (double Width, double Height) Cell, double Natural) Made(
        (ContentMatrix Matrix, double Width, double Height)[] pages, int columns, int rows, (double Width, double Height) taken, bool turns)
    {
        var lying = 0;

        foreach (var (_, width, height) in pages)
        {
            lying += width > height ? 1 : width < height ? -1 : 0;
        }

        // As many lie as stand: the first page says.
        var lies = lying > 0 || (lying == 0 && pages[0].Width > pages[0].Height);
        var cell = (Width: 0d, Height: 0d);

        foreach (var (_, width, height) in pages)
        {
            var (across, up) = turns && (width > height) != lies ? (height, width) : (width, height);
            cell = (Math.Max(cell.Width, Math.Min(across, Greatest)), Math.Max(cell.Height, Math.Min(up, Greatest)));
        }

        var room = (Width: Greatest - taken.Width, Height: Greatest - taken.Height);
        var natural = Math.Min(1, Math.Min(room.Width / (columns * cell.Width), room.Height / (rows * cell.Height)));

        if (room.Width / columns < LeastCell || room.Height / rows < LeastCell)
        {
            throw NoRoom();
        }

        // A sheet no reader takes, of a page of less than three points, is made the least one.
        cell = (Math.Max(cell.Width * natural, (Least - taken.Width) / columns), Math.Max(cell.Height * natural, (Least - taken.Height) / rows));
        var sheet = new PdfPageSize(Side(taken.Width + (columns * cell.Width)), Side(taken.Height + (rows * cell.Height)));
        return (sheet, cell, natural);

        // The last digit of a sum may pass the bound its terms were made for.
        static double Side(double value) => Math.Clamp(value, Least, Greatest);
    }

    /// <summary>Places a page in <paramref name="cell"/>: turned where it lies and the cell stands, or the reverse, as large as <paramref name="most"/> lets it, and centered.</summary>
    private static PdfImposedPage Place(PdfRectangle cell, int index, double width, double height, double most, bool turns)
    {
        var turned = turns && (cell.Width > cell.Height ? width < height : cell.Width < cell.Height && width > height);
        var (across, up) = turned ? (height, width) : (width, height);
        var scale = Math.Min(most, Math.Min(cell.Width / across, cell.Height / up));
        var left = cell.Left + ((cell.Width - (across * scale)) / 2);
        var bottom = cell.Bottom + ((cell.Height - (up * scale)) / 2);
        return new PdfImposedPage(cell, (PdfPageIndex)index, new PdfRectangle(left, bottom, left + (across * scale), bottom + (up * scale)), scale, turned);
    }

    /// <summary>
    /// Gives the page of each half of a booklet's sides, from left to right: the last beside the first, the second beside the one before the last…
    /// An index past the last page is a blank.
    /// </summary>
    private static int[] Folded(int pages, bool rightToLeft)
    {
        // As long as twice a page count, whose list was held already.
        var order = new int[checked((pages + 3) / 4 * 4)];

        for (var side = 0; side < order.Length / 2; side++)
        {
            var other = order.Length - 1 - side;

            // The front of a sheet has its lower page on the right, its back on the left; mirrored where the document reads from right to left.
            (order[2 * side], order[(2 * side) + 1]) = (side % 2 == 0) != rightToLeft ? (other, side) : (side, other);
        }

        return order;
    }

    private static ArgumentException NoRoom() =>
        new("The margins and the space between cells of PdfImpositionOptions leave less than a point for a cell of the sheet.", "document");
}
