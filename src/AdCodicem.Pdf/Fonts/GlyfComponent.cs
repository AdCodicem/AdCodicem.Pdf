namespace AdCodicem.Pdf.Fonts;

/// <summary>A glyph a composite glyph is made of.</summary>
/// <param name="Glyph">The glyph.</param>
/// <param name="Offset">Where the composite's data names it, on two bytes.</param>
internal readonly record struct GlyfComponent(int Glyph, int Offset);
