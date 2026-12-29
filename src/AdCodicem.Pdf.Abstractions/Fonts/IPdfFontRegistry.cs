using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts;

/// <summary>The fonts an application draws text with, and which of them draws which character (ADR 72).</summary>
/// <remarks>
/// <c>PdfFontRegistry</c> implements it; a caller depends on the interface, which a test substitutes, and registers the implementation
/// as a singleton: it is immutable once built, and serves any number of threads.
/// </remarks>
public interface IPdfFontRegistry
{
    /// <summary>Gets what this registry was built with.</summary>
    PdfFontRegistryOptions Options { get; }

    /// <summary>
    /// Gets the faces registered, in order, each described as <see cref="PdfFontOptions"/> has it where the application said something of
    /// it, and otherwise as it describes itself. Where none is, the library's own, Liberation Sans Regular: there is always one.
    /// </summary>
    IReadOnlyList<PdfFontFace> Faces { get; }

    /// <summary>
    /// Gets what was noticed while the fonts were registered: a file that holds no font, a face left out or that is another's double,
    /// what is wrong with one. Nothing is added to it afterward.
    /// </summary>
    PdfDiagnostics Diagnostics { get; }

    /// <summary>Gives the faces that draw a text, each with the stretch it draws.</summary>
    /// <remarks>
    /// <para>
    /// A face is chosen for each character as a reader sees one — a letter with its accents, an emoji with its modifiers —, which is never
    /// split: from the style's families in order, as CSS matches a weight, a width and a slope (CSS Fonts 4, 5.2); then from those the
    /// options give the character's script; then from every other font, in the order they were registered: the face of each family nearest to the style
    /// first, so that a bold text falls back on a bold face, then every face.
    /// </para>
    /// <para>
    /// Where no font registered answers to it, Arial, Helvetica and sans-serif stand for Liberation Sans, Times New Roman, Times and
    /// serif for Liberation Serif, Courier New, Courier and monospace for Liberation Mono, if that one is registered.
    /// </para>
    /// <para>
    /// A character that no script has to itself, a space, a digit or a comma, stays in the face of the last letter before it where that face
    /// has it, so that a sentence is in one; else it is looked for as any other, and with the first letter after it where none is before. A space of an unusual width takes no other face either: the space of the one it is in is drawn as wide.
    /// </para>
    /// </remarks>
    /// <param name="text">The text.</param>
    /// <param name="style">Its style, which names families.</param>
    /// <returns>The runs: in order, each starting where the one before ends, and covering the whole text.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="style"/> names a standard font, which is no face of the registry.</exception>
    IReadOnlyList<PdfFontRun> Resolve(string text, PdfTextStyle style);

    /// <summary>Gives how wide a text is on one line, a line break in it taken for a space, as the simple path of a page lays it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="style">Its style, which names families or a standard font.</param>
    /// <returns>The width, in points; the room a style adds after each character is not counted after the last.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="IOException">A font file that was registered can no longer be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The application may no longer read a font file that was registered.</exception>
    /// <exception cref="PdfFontFormatException">A font file that was registered has changed, and holds that font no more.</exception>
    /// <exception cref="PdfLimitExceededException">A font file that was registered was replaced by a font the guards of the registry refuse.</exception>
    double Measure(string text, PdfTextStyle style);
}
