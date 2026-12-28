using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>Draws text under a style and options built in place, by the methods of <see cref="IPdfCanvas"/> that take them.</summary>
public static class PdfCanvasExtensions
{
    /// <summary>Draws a line of text as <see cref="IPdfCanvas.DrawText(string, double, double, PdfTextStyle)"/> does.</summary>
    /// <param name="canvas">The page or the form.</param>
    /// <param name="text">The text.</param>
    /// <param name="x">Where the text starts.</param>
    /// <param name="y">The height of its baseline.</param>
    /// <param name="style">Sets how it looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/>, <paramref name="text"/> or <paramref name="style"/> is null.</exception>
    public static void DrawText(this IPdfCanvas canvas, string text, double x, double y, Action<PdfTextStyleBuilder> style)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.DrawText(text, x, y, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfCanvas.DrawText(string, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="canvas">The page or the form.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="canvas"/>, <paramref name="text"/>, <paramref name="style"/> or <paramref name="block"/> is null.
    /// </exception>
    public static PdfTextFit DrawText(this IPdfCanvas canvas, string text, PdfRectangle rectangle, PdfTextStyle style, Action<PdfTextBlockOptionsBuilder> block)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return canvas.DrawText(text, rectangle, style, PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfCanvas.DrawText(string, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="canvas">The page or the form.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">Sets how the text looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>; not called when null.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/>, <paramref name="text"/> or <paramref name="style"/> is null.</exception>
    public static PdfTextFit DrawText(
        this IPdfCanvas canvas, string text, PdfRectangle rectangle, Action<PdfTextStyleBuilder> style, Action<PdfTextBlockOptionsBuilder>? block = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return canvas.DrawText(
            text, rectangle, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style), block is null ? null : PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfCanvas.DrawText(ReadOnlyMemory{char}, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="canvas">The page or the form.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="canvas"/>, <paramref name="style"/> or <paramref name="block"/> is null.
    /// </exception>
    public static PdfTextFit DrawText(this IPdfCanvas canvas, ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, Action<PdfTextBlockOptionsBuilder> block)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return canvas.DrawText(text, rectangle, style, PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfCanvas.DrawText(ReadOnlyMemory{char}, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="canvas">The page or the form.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">Sets how the text looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>; not called when null.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="canvas"/> or <paramref name="style"/> is null.</exception>
    public static PdfTextFit DrawText(
        this IPdfCanvas canvas, ReadOnlyMemory<char> text, PdfRectangle rectangle, Action<PdfTextStyleBuilder> style, Action<PdfTextBlockOptionsBuilder>? block = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return canvas.DrawText(
            text, rectangle, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style), block is null ? null : PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }
}
