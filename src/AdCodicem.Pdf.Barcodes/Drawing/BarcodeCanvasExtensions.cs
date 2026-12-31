using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Draws codes on a page, a form or a stamp.</summary>
/// <remarks>
/// <para>
/// A code is placed by its bottom left corner and its size, its quiet zone, the light margin a scanner needs, included. It is written as
/// rectangles into the content of the canvas, never as an image: the same code, place and style give the same bytes. A form
/// (<see cref="IPdfDocumentWriter.AddForm(PdfRectangle, Action{IPdfCanvas})"/>) writes once a code that many pages show.
/// </para>
/// <para>
/// Nothing is drawn when an argument is refused. Where the canvas refuses the text under the bars, for a character no font has
/// (<see cref="PdfGenerationOptions.MissingCharacters"/>) most often, the background asked for is, and under an EAN or a UPC the groups of
/// digits before the one refused; the bars are not.
/// </para>
/// </remarks>
public static class BarcodeCanvasExtensions
{
    private static readonly LinearBarcodeStyle WithoutText = LinearBarcodeStyle.CreateBuilder().HideText().Build();

    /// <summary>Draws a matrix code.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="code">The code.</param>
    /// <param name="x">Its left edge.</param>
    /// <param name="y">Its bottom edge.</param>
    /// <param name="width">Its width, in points; its height follows (<see cref="MatrixBarcode.HeightForWidth"/>).</param>
    /// <param name="style">How it looks; <see cref="MatrixBarcodeStyle.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds; or <paramref name="width"/> leaves under 0.001 point to
    /// a module, or puts an edge of the code past what a reader holds.
    /// </exception>
    /// <exception cref="InvalidOperationException">The canvas is finished, or its content was left in a path or a text object.</exception>
    [OverloadResolutionPriority(1)]
    public static void DrawBarcode(this IPdfCanvas canvas, MatrixBarcode code, double x, double y, double width, MatrixBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(code);
        Measures.Coordinate(x, nameof(x));
        Measures.Coordinate(y, nameof(y));
        Measures.Coordinate(x + width, nameof(width));
        Measures.Coordinate(y + code.HeightForWidth(width), nameof(width));
        MatrixPainter.Draw(canvas.Content, code.Modules, code.QuietZone, code.RowHeight, x, y, Measures.Module(width, code.WidthInModules, nameof(width)), style ?? MatrixBarcodeStyle.Default);
    }

    /// <summary>Draws a matrix code as <see cref="DrawBarcode(IPdfCanvas, MatrixBarcode, double, double, double, MatrixBarcodeStyle?)"/> does.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="code">The code.</param>
    /// <param name="x">Its left edge.</param>
    /// <param name="y">Its bottom edge.</param>
    /// <param name="width">Its width, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="MatrixBarcodeStyle.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static void DrawBarcode(this IPdfCanvas canvas, MatrixBarcode code, double x, double y, double width, Action<MatrixBarcodeStyleBuilder> style) =>
        canvas.DrawBarcode(code, x, y, width, MatrixBarcodeStyleBuilder.Apply(style));

    /// <summary>Draws a linear code.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="code">The code.</param>
    /// <param name="x">Its left edge.</param>
    /// <param name="y">Its bottom edge, that of the text under its bars.</param>
    /// <param name="width">Its width, in points; <see cref="Barcode.WidthAt"/> gives the one that suits a scanner.</param>
    /// <param name="height">Its height, in points, the text included.</param>
    /// <param name="style">How it looks; <see cref="LinearBarcodeStyle.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds; or <paramref name="width"/> leaves under 0.001 point to
    /// a module, or is not one the standard of an EAN, a UPC or a GS1-128 allows; or <paramref name="height"/> is under 0.001 point.
    /// </exception>
    /// <exception cref="ArgumentException">The text under the bars holds a character no font given has, and the canvas refuses it.</exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    /// <exception cref="InvalidOperationException">The canvas is finished, or its content was left in a path or a text object.</exception>
    [OverloadResolutionPriority(1)]
    public static void DrawBarcode(this IPdfCanvas canvas, LinearBarcode code, double x, double y, double width, double height, LinearBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(code);
        Measures.Coordinate(x, nameof(x));
        Measures.Coordinate(y, nameof(y));
        Measures.Coordinate(x + width, nameof(width));
        Measures.Coordinate(y + height, nameof(height));
        LinearPainter.Draw(canvas, code, x, y, Measures.Module(code, width, nameof(width)), Measures.Size(height, nameof(height)), style ?? LinearBarcodeStyle.Default);
    }

    /// <summary>Draws a linear code as <see cref="DrawBarcode(IPdfCanvas, LinearBarcode, double, double, double, double, LinearBarcodeStyle?)"/> does.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="code">The code.</param>
    /// <param name="x">Its left edge.</param>
    /// <param name="y">Its bottom edge.</param>
    /// <param name="width">Its width, in points.</param>
    /// <param name="height">Its height, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="LinearBarcodeStyle.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static void DrawBarcode(this IPdfCanvas canvas, LinearBarcode code, double x, double y, double width, double height, Action<LinearBarcodeStyleBuilder> style) =>
        canvas.DrawBarcode(code, x, y, width, height, LinearBarcodeStyleBuilder.Apply(style));

    /// <summary>Draws the code of a specification at its size, black.</summary>
    /// <param name="canvas">The page, the form or the stamp.</param>
    /// <param name="specification">The code and its size.</param>
    /// <param name="x">Its left edge.</param>
    /// <param name="y">Its bottom edge.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> or <paramref name="specification"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds, or puts an edge of the code past what one does.</exception>
    /// <exception cref="ArgumentException">The text under the bars holds a character no font given has, and the canvas refuses it.</exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    /// <exception cref="InvalidOperationException">The canvas is finished, or its content was left in a path or a text object.</exception>
    public static void DrawBarcode(this IPdfCanvas canvas, BarcodeSpecification specification, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(specification);

        switch (specification.Code)
        {
            case LinearBarcode linear:
                canvas.DrawBarcode(linear, x, y, specification.Width, specification.Height, specification.ShowsText ? LinearBarcodeStyle.Default : WithoutText);
                break;
            case MatrixBarcode matrix:
                canvas.DrawBarcode(matrix, x, y, specification.Width);
                break;
        }
    }
}
