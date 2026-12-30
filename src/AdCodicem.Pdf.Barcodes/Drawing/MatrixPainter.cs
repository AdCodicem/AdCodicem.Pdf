using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Draws the modules of a matrix code: in one path and one fill, which leaves no seam between two of them where a reader smooths edges.</summary>
internal static class MatrixPainter
{
    /// <summary>Gives how many modules high a code is, its quiet zone included.</summary>
    public static int HeightInModules(ModuleMatrix modules, int quietZone, int rowHeight) => (modules.Rows * rowHeight) + (2 * quietZone);

    /// <summary>Draws a code whose measures were checked, under one scale that makes a unit of a module.</summary>
    /// <param name="content">What it is drawn on.</param>
    /// <param name="modules">Its modules.</param>
    /// <param name="quietZone">The margin on each side, in modules.</param>
    /// <param name="rowHeight">How many modules high a row is.</param>
    /// <param name="x">The left edge of its quiet zone.</param>
    /// <param name="y">The bottom edge of its quiet zone.</param>
    /// <param name="module">The size of a module, in points.</param>
    /// <param name="style">How it looks.</param>
    public static void Draw(PdfContentWriter content, ModuleMatrix modules, int quietZone, int rowHeight, double x, double y, double module, MatrixBarcodeStyle style)
    {
        var height = HeightInModules(modules, quietZone, rowHeight);
        content.Save().Transform(module, 0, 0, module, x, y);

        if (style.Background.OnCanvas is { } background)
        {
            content.SetFillColor(background).Rectangle(0, 0, modules.Columns + (2 * quietZone), height).Fill();
        }

        content.SetFillColor(style.Color);
        Rectangles(content, modules, quietZone, height - quietZone, rowHeight, style.Narrowing / 2);
        content.Fill().Restore();
    }

    /// <summary>
    /// Adds the rectangles of the dark modules to the path: each run of a row, and those of the same place in the rows under it with it.
    /// </summary>
    /// <remarks>
    /// Narrowed, the dark areas lose a margin along their edges alone, never between two dark modules. The rows are then cut into bands: the
    /// middle of each row, as dark as the row, and the seam between two, as dark as both, each run losing the margin at its two ends.
    /// </remarks>
    /// <param name="content">Where they are added.</param>
    /// <param name="modules">The modules.</param>
    /// <param name="left">Where the first column starts, in modules.</param>
    /// <param name="top">Where the first row starts, in modules.</param>
    /// <param name="rowHeight">How many modules high a row is.</param>
    /// <param name="margin">What an edge loses, in modules.</param>
    private static void Rectangles(PdfContentWriter content, ModuleMatrix modules, int left, int top, int rowHeight, double margin)
    {
        // Band 2n is row n, and band 2n + 1 the seam under it, which has no height where nothing is narrowed.
        var step = margin > 0 ? 1 : 2;

        for (var band = 0; band < (2 * modules.Rows) - 1; band += step)
        {
            for (var column = 0; modules.TryNextRun(band / 2, (band + 1) / 2, column, out var start, out var end); column = end)
            {
                if (band > 0 && Has(modules, band - step, start, end))
                {
                    continue;
                }

                var last = band;

                while (last + step < (2 * modules.Rows) - 1 && Has(modules, last + step, start, end))
                {
                    last += step;
                }

                var upper = top - Edge(band, rowHeight, margin);
                var lower = top - Edge(last + 1, rowHeight, margin);
                content.Rectangle(left + start + margin, lower, end - start - (2 * margin), upper - lower);
            }
        }
    }

    /// <summary>Tells whether a band has exactly this run.</summary>
    private static bool Has(ModuleMatrix modules, int band, int start, int end) =>
        modules.TryNextRun(band / 2, (band + 1) / 2, int.Max(start - 1, 0), out var first, out var after) && first == start && after == end;

    /// <summary>Gives how far under the top a band starts, where the one before it ends: a row a margin under its edge, a seam as much above its own.</summary>
    private static double Edge(int band, int rowHeight, double margin) =>
        ((band + 1) / 2 * rowHeight) + (band % 2 == 0 ? margin : -margin);
}
