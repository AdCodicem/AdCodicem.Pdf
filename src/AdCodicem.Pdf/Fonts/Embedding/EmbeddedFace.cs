using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Fonts.Embedding;

/// <summary>A face a document draws with: one font, and another each time the last is full.</summary>
/// <param name="face">The face.</param>
/// <param name="program">Its program, open until the document finishes.</param>
internal sealed class EmbeddedFace(PdfFontFace face, PdfFontProgram program)
{
    private readonly List<PdfFontResource> _fonts = [new PdfFontResource(face, program)];

    /// <summary>Gets the face.</summary>
    public PdfFontFace Face { get; } = face;

    /// <summary>Gets the fonts, in the order they were started.</summary>
    public IReadOnlyList<PdfFontResource> Fonts => _fonts;

    /// <summary>Gets the characters drawn by the glyph a face has for those it lacks.</summary>
    public MissingCharacters Missing { get; } = new();

    /// <summary>Gives the code that shows <paramref name="glyph"/> for <paramref name="text"/>, and the font it is of.</summary>
    public PdfFontResource Use(int glyph, ReadOnlySpan<char> text, out ushort code)
    {
        foreach (var font in _fonts)
        {
            if (font.TryUse(glyph, text, out code))
            {
                return font;
            }
        }

        var next = new PdfFontResource(Face, program);
        _fonts.Add(next);

        // A font just started has room for any glyph and what it is made of: a face has no more of them than a font holds.
        _ = next.TryUse(glyph, text, out code);
        return next;
    }
}
