using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Images;

/// <summary>
/// The page made of an image: its size, and where the image stands on it, in units of <see cref="UserUnit"/> points.
/// </summary>
/// <param name="Width">The page's width.</param>
/// <param name="Height">The page's height.</param>
/// <param name="ImageWidth">The width of the image as shown, once turned.</param>
/// <param name="ImageHeight">The height of the image as shown.</param>
/// <param name="UserUnit">How many points a unit is; 1 but for a page past the most units one may have.</param>
/// <param name="Orientation">The orientation the image is drawn in, 1 to 8.</param>
internal readonly record struct ImagePageGeometry(double Width, double Height, double ImageWidth, double ImageHeight, int UserUnit, int Orientation)
{
    /// <summary>The most units a page has on a side (ISO 32000-2, annex C).</summary>
    private const double Most = 14_400;

    /// <summary>The fewest.</summary>
    private const double Fewest = 3;

    /// <summary>How far past an A4 sheet a page still counts as one: half a millimeter, a pixel or two of a scan's.</summary>
    private const double Tolerance = 0.5 / 25.4 * 72;

    /// <summary>Works out the page of <paramref name="frame"/>, frame <paramref name="index"/> of its file.</summary>
    /// <param name="frame">The image.</param>
    /// <param name="index">The frame's index, for what is reported.</param>
    /// <param name="options">The page's size, the image's orientation and its resolution where the file states none.</param>
    /// <param name="findings">Where what the page takes otherwise than the file says goes.</param>
    /// <param name="isDrawn">Whether the page is made to be drawn on another, and is as small or as large as the image: no viewer opens it.</param>
    /// <returns>The geometry.</returns>
    public static ImagePageGeometry Of(ImageFrame frame, int index, PdfImagePageOptions options, List<ImageFinding> findings, bool isDrawn = false)
    {
        var size = options.PageSize;
        var resolution = Resolution(frame, options, out var assumed);

        // A page that takes its size from a box takes nothing from the resolution but the pixels' shape.
        if (assumed && size is not PdfFittedImagePageSize)
        {
            findings.Add(new ImageFinding(
                index,
                PdfOperationCode.ImageResolutionAssumed,
                string.Create(CultureInfo.InvariantCulture, $"The image states {(frame.Resolution is null ? "no resolution" : "a resolution no image has")}: it was sized at {options.FallbackResolution:0.##} dots per inch.")));
        }

        var orientation = options.Orientation == PdfImageOrientation.Exif ? frame.Orientation : 1;
        var width = frame.Width / resolution.X * 72;
        var height = frame.Height / resolution.Y * 72;

        if (orientation >= 5)
        {
            (width, height) = (height, width);
        }

        var page = (Width: width, Height: height);

        var scale = size switch
        {
            PdfFittedImagePageSize fit => Math.Min((fit.Box.Width - (2 * fit.Margin)) / width, (fit.Box.Height - (2 * fit.Margin)) / height),
            PdfA4LimitedImagePageSize => ToA4(width, height),
            PdfTrueImagePageSize => 1,
        };

        if (size is PdfFittedImagePageSize { Box: var box })
        {
            (width, height, page) = (width * scale, height * scale, (box.Width, box.Height));
        }
        else if (scale < 1)
        {
            findings.Add(new ImageFinding(
                index,
                PdfOperationCode.ImageScaledDown,
                string.Create(CultureInfo.InvariantCulture, $"The page was scaled down to an A4 sheet: {width * scale:0.##} by {height * scale:0.##} points, where the image's true size is {width:0.##} by {height:0.##}.")));
            (width, height) = (width * scale, height * scale);
            page = (width, height);
        }

        if (isDrawn)
        {
            return new ImagePageGeometry(page.Width, page.Height, width, height, 1, orientation);
        }

        var unit = (int)Math.Max(1, Math.Ceiling(Math.Max(page.Width, page.Height) / Most));

        if (unit > 1)
        {
            findings.Add(new ImageFinding(
                index,
                PdfOperationCode.ImagePageSizeLimited,
                string.Create(CultureInfo.InvariantCulture, $"The page is {page.Width:0.##} by {page.Height:0.##} points, past the 14,400 units a page may have on a side: it was given a /UserUnit of {unit}.")));
            (width, height, page) = (width / unit, height / unit, (page.Width / unit, page.Height / unit));
        }

        if (page.Width < Fewest || page.Height < Fewest)
        {
            findings.Add(new ImageFinding(
                index,
                PdfOperationCode.ImagePageSizeLimited,
                string.Create(CultureInfo.InvariantCulture, $"The image is {page.Width:0.####} by {page.Height:0.####} units, and a page has 3 on a side at least: the page was widened to them, the image centered.")));
            page = (Math.Max(Fewest, page.Width), Math.Max(Fewest, page.Height));
        }

        return new ImagePageGeometry(page.Width, page.Height, width, height, unit, orientation);
    }

    /// <summary>
    /// Gives the matrix that draws the image, a unit square whose top row is the first the file stores, turned and mirrored as
    /// its orientation asks: the six numbers of <c>cm</c>.
    /// </summary>
    public (double A, double B, double C, double D, double E, double F) Matrix()
    {
        var (w, h) = (ImageWidth, ImageHeight);
        var (x, y) = ((Width - w) / 2, (Height - h) / 2);

        // By the side of the picture each orientation stores first, its first row then its first column (EXIF 3.0, 4.6.5.1).
        return Orientation switch
        {
            2 => (-w, 0, 0, h, x + w, y), // top, right: mirrored left to right
            3 => (-w, 0, 0, -h, x + w, y + h), // bottom, right: turned upside down
            4 => (w, 0, 0, -h, x, y + h), // bottom, left: mirrored top to bottom
            5 => (0, -h, -w, 0, x + w, y + h), // left, top: mirrored across the main diagonal
            6 => (0, -h, w, 0, x, y + h), // right, top: turned a quarter clockwise
            7 => (0, h, w, 0, x, y), // right, bottom: mirrored across the other diagonal
            8 => (0, h, -w, 0, x + w, y), // left, bottom: turned a quarter counterclockwise
            _ => (w, 0, 0, h, x, y),
        };
    }

    /// <summary>Gives how much a page scales to be within an A4 sheet, upright or on its side, whichever leaves it larger; 1 for one within it.</summary>
    private static double ToA4(double width, double height)
    {
        var (narrow, wide) = (PdfRectangle.A4.Width, PdfRectangle.A4.Height);
        var (least, most) = (Math.Min(width, height), Math.Max(width, height));
        return least <= narrow + Tolerance && most <= wide + Tolerance ? 1 : Math.Min(narrow / least, wide / most);
    }

    private static ImageResolution Resolution(ImageFrame frame, PdfImagePageOptions options, out bool assumed)
    {
        if (frame.Resolution is { IsPlausible: true } stated)
        {
            assumed = false;
            return stated;
        }

        // The pixels' shape alone is kept where a pixel has one: a hundred to one is none.
        var fallback = options.FallbackResolution;
        var aspect = frame.PixelAspect is >= 0.01 and <= 100 ? frame.PixelAspect : 1;
        assumed = true;
        return new ImageResolution(fallback, fallback / aspect);
    }
}
