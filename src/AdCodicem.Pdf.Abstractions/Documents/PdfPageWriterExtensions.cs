using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>Draws text under a style and options built in place, by the methods of <see cref="IPdfPageWriter"/> that take them.</summary>
public static class PdfPageWriterExtensions
{
    /// <summary>Draws a line of text as <see cref="IPdfPageWriter.DrawText(string, double, double, PdfTextStyle)"/> does.</summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <param name="x">Where the text starts.</param>
    /// <param name="y">The height of its baseline.</param>
    /// <param name="style">Sets how it looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="text"/> or <paramref name="style"/> is null.</exception>
    public static void DrawText(this IPdfPageWriter page, string text, double x, double y, Action<PdfTextStyleBuilder> style)
    {
        ArgumentNullException.ThrowIfNull(page);
        page.DrawText(text, x, y, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfPageWriter.DrawText(string, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page"/>, <paramref name="text"/>, <paramref name="style"/> or <paramref name="block"/> is null.
    /// </exception>
    public static PdfTextFit DrawText(this IPdfPageWriter page, string text, PdfRectangle rectangle, PdfTextStyle style, Action<PdfTextBlockOptionsBuilder> block)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.DrawText(text, rectangle, style, PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfPageWriter.DrawText(string, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">Sets how the text looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>; not called when null.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/>, <paramref name="text"/> or <paramref name="style"/> is null.</exception>
    public static PdfTextFit DrawText(
        this IPdfPageWriter page, string text, PdfRectangle rectangle, Action<PdfTextStyleBuilder> style, Action<PdfTextBlockOptionsBuilder>? block = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.DrawText(
            text, rectangle, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style), block is null ? null : PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfPageWriter.DrawText(ReadOnlyMemory{char}, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="page"/>, <paramref name="style"/> or <paramref name="block"/> is null.
    /// </exception>
    public static PdfTextFit DrawText(this IPdfPageWriter page, ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, Action<PdfTextBlockOptionsBuilder> block)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.DrawText(text, rectangle, style, PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }

    /// <summary>
    /// Draws a text in a rectangle as <see cref="IPdfPageWriter.DrawText(ReadOnlyMemory{char}, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle.</param>
    /// <param name="style">Sets how the text looks, from <see cref="PdfTextStyle.Default"/>.</param>
    /// <param name="block">Sets how it is laid, from <see cref="PdfTextBlockOptions.Default"/>; not called when null.</param>
    /// <returns>The height drawn, and the text left over.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="style"/> is null.</exception>
    public static PdfTextFit DrawText(
        this IPdfPageWriter page, ReadOnlyMemory<char> text, PdfRectangle rectangle, Action<PdfTextStyleBuilder> style, Action<PdfTextBlockOptionsBuilder>? block = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.DrawText(
            text, rectangle, PdfTextStyleBuilder.Apply(PdfTextStyle.Default, style), block is null ? null : PdfTextBlockOptionsBuilder.Apply(PdfTextBlockOptions.Default, block));
    }
}
