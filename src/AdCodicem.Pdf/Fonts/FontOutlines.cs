namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// What a font draws its glyphs by: TrueType outlines (<see cref="GlyfTable"/>) or CFF's (<see cref="CffFont"/>), one or the other. A font
/// that has both tables is drawn by the first.
/// </summary>
internal union FontOutlines(GlyfTable, CffFont);
