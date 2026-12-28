using System.Globalization;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// A text already shaped: the glyphs of one face that draw it, from left to right, each with its place and the characters it draws. It is
/// how a text whose script needs shaping, or its ligatures and its kerning, are drawn.
/// </summary>
/// <remarks>The run holds the face, since the number of a glyph says nothing without it.</remarks>
public sealed class PdfGlyphRun
{
    private readonly PdfGlyph[] _glyphs;

    /// <summary>Creates a run.</summary>
    /// <param name="face">The face the glyphs are of, one of those the document was given.</param>
    /// <param name="text">The text they draw, which is what a reader of the document extracts. A run without a glyph draws nothing, whatever its text.</param>
    /// <param name="glyphs">The glyphs, from left to right, their clusters all ascending or all descending, as a shaper gives them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> or <paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// The face lacks a glyph, a cluster starts outside the text, or the clusters go both ways.
    /// </exception>
    public PdfGlyphRun(PdfFontFace face, string text, params ReadOnlySpan<PdfGlyph> glyphs)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(text);
        var (ascends, descends) = (false, false);

        for (var i = 0; i < glyphs.Length; i++)
        {
            var glyph = glyphs[i];

            if ((uint)glyph.Id >= (uint)face.GlyphCount)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Glyph {i} of the run is number {glyph.Id}, and the face has {face.GlyphCount}."), nameof(glyphs));
            }

            if ((uint)glyph.Cluster >= (uint)text.Length)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"Glyph {i} of the run draws the character at {glyph.Cluster}, and the text has {text.Length}."), nameof(glyphs));
            }

            ascends |= i > 0 && glyph.Cluster > glyphs[i - 1].Cluster;
            descends |= i > 0 && glyph.Cluster < glyphs[i - 1].Cluster;
        }

        if (ascends && descends)
        {
            throw new ArgumentException("The clusters of the run go both ways: a text of two directions is two runs or more.", nameof(glyphs));
        }

        Face = face;
        Text = text;
        _glyphs = glyphs.ToArray();
    }

    /// <summary>Gets the face the glyphs are of.</summary>
    public PdfFontFace Face { get; }

    /// <summary>Gets the text the glyphs draw.</summary>
    public string Text { get; }

    /// <summary>Gets the glyphs, from left to right.</summary>
    public ReadOnlySpan<PdfGlyph> Glyphs => _glyphs;
}
