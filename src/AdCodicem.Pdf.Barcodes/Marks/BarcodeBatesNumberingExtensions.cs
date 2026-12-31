using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Adds codes to a Bates numbering.</summary>
/// <remarks>
/// <para>
/// A code is a drawing of the mark, above the number, in the place of the drawing it had. It lies on what the page shows: unless its style says
/// otherwise, white is painted under it, over its quiet zone too. That hides the page only where the mark is opaque and over it: faded, it lets the page
/// through, and under the page, it is what the page covers.
/// </para>
/// <para>
/// The code a page is given is made as the save writes the page: what making or drawing it throws ends the save, and leaves the document as it was.
/// </para>
/// <para>
/// A color that breaks a PDF/A claim ends the save with a <see cref="Diagnostics.PdfConformanceException"/>, or takes the claim out, as any drawing's does.
/// </para>
/// <para>
/// A mark larger than the room its place leaves is scaled down whole (<see cref="PdfStamp"/>), its code with it, whose modules may then be too small for a scanner: give a
/// code a width its pages have room for. The save reports it (<see cref="PdfOperationCode.MarkScaledDown"/>).
/// </para>
/// </remarks>
public static class BarcodeBatesNumberingExtensions
{
    /// <summary>Adds a matrix code on each page numbered.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">The code.</param>
    /// <param name="width">Its width, in points; its height follows (<see cref="MatrixBarcode.HeightForWidth"/>).</param>
    /// <param name="style">How it looks; <see cref="MatrixBarcodeStyle.Default"/>, on white, when null.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> leaves under 0.001 point to a module, or is no number a reader holds.</exception>
    [OverloadResolutionPriority(1)]
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, MatrixBarcode code, double width, MatrixBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var draw = MarkedBarcode.Drawing(code, width, style ?? MatrixBarcodeStyle.Default);
        return builder.Drawing(width, code.HeightForWidth(width), (canvas, _) => draw(canvas));
    }

    /// <summary>Adds a matrix code as <see cref="Barcode(PdfBatesNumberingBuilder, MatrixBarcode, double, MatrixBarcodeStyle?)"/> does.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">The code.</param>
    /// <param name="width">Its width, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="MatrixBarcodeStyle.Default"/>.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, MatrixBarcode code, double width, Action<MatrixBarcodeStyleBuilder> style) =>
        builder.Barcode(code, width, MatrixBarcodeStyleBuilder.Apply(style));

    /// <summary>Adds a matrix code of each page's own, such as its number.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">Gives the code of a page, never null: the save ends with an <see cref="InvalidOperationException"/>.</param>
    /// <param name="width">The width of its place, in points.</param>
    /// <param name="height">The height of its place, in points: the code is as large as fits, in the middle, the longest content with the smallest modules.</param>
    /// <param name="style">How it looks; <see cref="MatrixBarcodeStyle.Default"/>, on white, when null.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is under 0.001 point, or no number a reader holds.</exception>
    [OverloadResolutionPriority(1)]
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, Func<PdfBatesPage, MatrixBarcode> code, double width, double height, MatrixBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Drawing(width, height, MarkedBarcode.Drawing(code, width, height, style ?? MatrixBarcodeStyle.Default));
    }

    /// <summary>Adds a matrix code as <see cref="Barcode(PdfBatesNumberingBuilder, Func{PdfBatesPage, MatrixBarcode}, double, double, MatrixBarcodeStyle?)"/> does.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">Gives the code of a page, never null: the save ends with an <see cref="InvalidOperationException"/>.</param>
    /// <param name="width">The width of its place, in points.</param>
    /// <param name="height">The height of its place, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="MatrixBarcodeStyle.Default"/>.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, Func<PdfBatesPage, MatrixBarcode> code, double width, double height, Action<MatrixBarcodeStyleBuilder> style) =>
        builder.Barcode(code, width, height, MatrixBarcodeStyleBuilder.Apply(style));

    /// <summary>Adds a linear code on each page numbered.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">The code.</param>
    /// <param name="width">Its width, in points; <see cref="Barcode.WidthAt"/> gives the one that suits a scanner.</param>
    /// <param name="height">Its height, in points, the text under its bars included.</param>
    /// <param name="style">How it looks; <see cref="LinearBarcodeStyle.Default"/>, on white, when null.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> leaves under 0.001 point to a module, or is not one the standard of an EAN or a UPC allows; or <paramref name="height"/> is under 0.001 point; or one is no number a reader holds.</exception>
    [OverloadResolutionPriority(1)]
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, LinearBarcode code, double width, double height, LinearBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var draw = MarkedBarcode.Drawing(code, width, height, style ?? LinearBarcodeStyle.Default);
        return builder.Drawing(width, height, (canvas, _) => draw(canvas));
    }

    /// <summary>Adds a linear code as <see cref="Barcode(PdfBatesNumberingBuilder, LinearBarcode, double, double, LinearBarcodeStyle?)"/> does.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">The code.</param>
    /// <param name="width">Its width, in points.</param>
    /// <param name="height">Its height, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="LinearBarcodeStyle.Default"/>.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, LinearBarcode code, double width, double height, Action<LinearBarcodeStyleBuilder> style) =>
        builder.Barcode(code, width, height, LinearBarcodeStyleBuilder.Apply(style));

    /// <summary>Adds a linear code of each page's own, such as its number.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">Gives the code of a page, never null: the save ends with an <see cref="InvalidOperationException"/>.</param>
    /// <param name="width">The width of its place, in points, which it fills: the longest content has the thinnest bars (<see cref="Barcode.WidthAt"/>).</param>
    /// <param name="height">Its height, in points, the text under its bars included.</param>
    /// <param name="style">How it looks; <see cref="LinearBarcodeStyle.Default"/>, on white, when null.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="code"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is under 0.001 point, or no number a reader holds.</exception>
    [OverloadResolutionPriority(1)]
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, Func<PdfBatesPage, LinearBarcode> code, double width, double height, LinearBarcodeStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.Drawing(width, height, MarkedBarcode.Drawing(code, width, height, style ?? LinearBarcodeStyle.Default));
    }

    /// <summary>Adds a linear code as <see cref="Barcode(PdfBatesNumberingBuilder, Func{PdfBatesPage, LinearBarcode}, double, double, LinearBarcodeStyle?)"/> does.</summary>
    /// <param name="builder">The builder of the mark.</param>
    /// <param name="code">Gives the code of a page, never null: the save ends with an <see cref="InvalidOperationException"/>.</param>
    /// <param name="width">Its width, in points.</param>
    /// <param name="height">Its height, in points.</param>
    /// <param name="style">Sets how it looks, from <see cref="LinearBarcodeStyle.Default"/>.</param>
    /// <returns>The builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="code"/> or <paramref name="style"/> is null.</exception>
    public static PdfBatesNumberingBuilder Barcode(this PdfBatesNumberingBuilder builder, Func<PdfBatesPage, LinearBarcode> code, double width, double height, Action<LinearBarcodeStyleBuilder> style) =>
        builder.Barcode(code, width, height, LinearBarcodeStyleBuilder.Apply(style));
}
