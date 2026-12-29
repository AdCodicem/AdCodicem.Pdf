using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>A face a document draws with: its font, one whatever is drawn, and the characters it lacked.</summary>
/// <param name="face">The face.</param>
/// <param name="opened">Its program, open until this is disposed of.</param>
internal sealed class EmbeddedFace(PdfFontFace face, OpenedFont opened) : IDisposable
{
    /// <summary>Gets the face.</summary>
    public PdfFontFace Face { get; } = face;

    /// <summary>Gets the font.</summary>
    public PdfFontResource Font { get; } = new(face, opened.Program);

    /// <summary>Gets the characters drawn by the glyph a face has for those it lacks.</summary>
    public MissingCharacters Missing { get; } = new();

    /// <summary>Gets the characters drawn with this face for want of one the style asks for.</summary>
    public MissingCharacters Fallback { get; } = new();

    /// <summary>Gets or sets a value indicating whether a bold was imitated with it.</summary>
    public bool IsThickened { get; set; }

    /// <summary>Gets or sets a value indicating whether an oblique was.</summary>
    public bool IsLeaned { get; set; }

    /// <summary>Gets a value indicating whether its file can no longer be read to its end: what was drawn with it can no longer be written.</summary>
    public bool IsLost => !opened.Program.IsSourceWhole;

    /// <summary>Gets what its program reported as it was drawn with and written, which does not name it.</summary>
    public IEnumerable<PdfDiagnostic> Reports => opened.Reports;

    /// <inheritdoc/>
    public void Dispose() => opened.Dispose();
}
