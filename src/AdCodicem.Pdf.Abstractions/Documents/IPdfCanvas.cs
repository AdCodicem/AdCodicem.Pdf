using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a page of a new document (<see cref="IPdfPageWriter"/>) and a form several of them show
/// (<see cref="IPdfDocumentWriter.AddForm(PdfRectangle, Action{IPdfCanvas})"/>) are drawn on alike.
/// </summary>
/// <remarks>
/// Coordinates are in points, rightward and upward, from the page's bottom left corner, or, on a form, from the origin its box is given
/// from. What is drawn last covers what was drawn before. A canvas finished refuses every call but <see cref="Fonts"/>.
/// </remarks>
public interface IPdfCanvas
{
    /// <summary>Gets what writes the content operator by operator, for lines, areas and forms.</summary>
    /// <remarks>
    /// It draws the forms the document's <c>AddForm</c> gave; a font or an image of the caller's own has no way into the document yet.
    /// Text is drawn between two of its calls, outside a path or a text object. The transformation, the clipping and the opacity set there
    /// hold for the text drawn after; its colors and its text settings do not. The document finishes it.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The canvas is finished, or its document is; or an asynchronous call is under way.</exception>
    PdfContentWriter Content { get; }

    /// <summary>
    /// Gets the fonts the canvas draws with, beside the 14 standard ones: a drawing measures a text with them (<see cref="IPdfFontRegistry.Measure"/>), and knows which faces
    /// it has (<see cref="IPdfFontRegistry.Faces"/>), before it draws anything.
    /// </summary>
    IPdfFontRegistry Fonts { get; }

    /// <summary>Draws a line of text.</summary>
    /// <param name="text">The text, drawn on one line: a line break or a tab in it is drawn as a space.</param>
    /// <param name="x">Where the text starts.</param>
    /// <param name="y">The height of its baseline, what its letters stand on.</param>
    /// <param name="style">How it looks.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds.</exception>
    /// <exception cref="ArgumentException">
    /// The text holds a character no font given has, and <see cref="PdfGenerationOptions.MissingCharacters"/> refuse it; or the text would reach
    /// farther than the numbers of a PDF file go. Nothing is drawn.
    /// </exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may no longer read the file of a registered font.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">
    /// The file no longer holds the font, or the font has no outline to embed. Where the file was cut since the document opened it, the document
    /// has failed, and refuses every later call.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The file was replaced by a font the guards of its registry refuse.</exception>
    /// <exception cref="InvalidOperationException">
    /// The canvas is finished; or <see cref="Content"/> was left in a path or a text object.
    /// </exception>
    void DrawText(string text, double x, double y, PdfTextStyle style);

    /// <summary>
    /// Draws a text in a rectangle, from its top: on as many lines as it takes, broken at spaces, at its own line breaks, and within a
    /// word wider than the rectangle.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle. A line whose height does not fit in what is left of it is not drawn.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">How it is laid; <see cref="PdfTextBlockOptions.Default"/> when null.</param>
    /// <returns>
    /// The height drawn, and the text left over, which another rectangle, on the next page, takes. A rectangle lower than a line takes none.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="rectangle"/> is no number a reader holds.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="rectangle"/> has no width; or the text drawn holds a character no font given has, and
    /// <see cref="PdfGenerationOptions.MissingCharacters"/> refuse it; or the text would reach
    /// farther than the numbers of a PDF file go. Nothing is drawn.
    /// </exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may no longer read the file of a registered font.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">
    /// The file no longer holds the font, or the font has no outline to embed. Where the file was cut since the document opened it, the document
    /// has failed, and refuses every later call.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The file was replaced by a font the guards of its registry refuse.</exception>
    /// <exception cref="InvalidOperationException">
    /// The canvas is finished; or <see cref="Content"/> was left in a path or a text object.
    /// </exception>
    PdfTextFit DrawText(string text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null);

    /// <summary>
    /// Draws a text in a rectangle as <see cref="DrawText(string, PdfRectangle, PdfTextStyle, PdfTextBlockOptions?)"/> does: what another
    /// rectangle left over (<see cref="PdfTextFit.Remaining"/>), most often.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="rectangle">The rectangle. A line whose height does not fit in what is left of it is not drawn.</param>
    /// <param name="style">How the text looks.</param>
    /// <param name="block">How it is laid; <see cref="PdfTextBlockOptions.Default"/> when null.</param>
    /// <returns>
    /// The height drawn, and the text left over, which another rectangle, on the next page, takes. A rectangle lower than a line takes none.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An edge of <paramref name="rectangle"/> is no number a reader holds.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="rectangle"/> has no width; or the text drawn holds a character no font given has, and
    /// <see cref="PdfGenerationOptions.MissingCharacters"/> refuse it; or the text would reach
    /// farther than the numbers of a PDF file go. Nothing is drawn.
    /// </exception>
    /// <exception cref="IOException">The file of a registered font can no longer be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may no longer read the file of a registered font.</exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">
    /// The file no longer holds the font, or the font has no outline to embed. Where the file was cut since the document opened it, the document
    /// has failed, and refuses every later call.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The file was replaced by a font the guards of its registry refuse.</exception>
    /// <exception cref="InvalidOperationException">
    /// The canvas is finished; or <see cref="Content"/> was left in a path or a text object.
    /// </exception>
    PdfTextFit DrawText(ReadOnlyMemory<char> text, PdfRectangle rectangle, PdfTextStyle style, PdfTextBlockOptions? block = null);

    /// <summary>Draws glyphs already shaped, at the places the shaper gave them.</summary>
    /// <param name="run">The glyphs, the face they are of and the text they draw.</param>
    /// <param name="x">Where the first glyph is.</param>
    /// <param name="y">The height of their baseline.</param>
    /// <param name="style">
    /// How they look: the size, the color, the painting, the spacing, the horizontal scale and the language. The run holds its face: the
    /// style's font is not looked at.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> or <paramref name="style"/> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="x"/> or <paramref name="y"/> is no finite number a reader holds.</exception>
    /// <exception cref="ArgumentException">
    /// The face is not one of the fonts the document was given; or the run draws a character its face lacks, and
    /// <see cref="PdfGenerationOptions.MissingCharacters"/> refuse it; or it reaches farther than the numbers of a PDF file go. Nothing is drawn.
    /// </exception>
    /// <exception cref="Diagnostics.PdfFontFormatException">
    /// What the face was registered from no longer holds it, or it has no outline the library reads. Where the file was cut since the document
    /// opened it, the document has failed, and refuses every later call.
    /// </exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// What the face was registered from was replaced by a font the guards of its registry refuse. Nothing is drawn.
    /// </exception>
    /// <exception cref="IOException">
    /// The font file can no longer be read. Where that is found once the run is begun, the document has failed, and refuses every later call.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The application may no longer read the font file.</exception>
    /// <exception cref="InvalidOperationException">
    /// The canvas is finished; or <see cref="Content"/> was left in a path or a text object.
    /// </exception>
    void DrawGlyphs(PdfGlyphRun run, double x, double y, PdfTextStyle style);
}
