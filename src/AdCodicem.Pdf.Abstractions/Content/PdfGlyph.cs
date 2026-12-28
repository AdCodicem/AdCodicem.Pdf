namespace AdCodicem.Pdf.Content;

/// <summary>A glyph a shaper placed (<see cref="PdfGlyphRun"/>), as HarfBuzz gives it, in units of the face.</summary>
/// <param name="Id">The number of the glyph in its face.</param>
/// <param name="Cluster">Where the characters it draws start in the text of the run. Glyphs that draw them together have the same.</param>
/// <param name="Advance">How far the next glyph is from it.</param>
/// <param name="OffsetX">How far to the right of its place it is drawn, without moving the next.</param>
/// <param name="OffsetY">How far above the baseline it is drawn, without moving the next.</param>
public readonly record struct PdfGlyph(int Id, int Cluster, int Advance, int OffsetX = 0, int OffsetY = 0);
