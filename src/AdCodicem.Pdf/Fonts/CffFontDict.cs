namespace AdCodicem.Pdf.Fonts;

/// <summary>What the glyphs of one Font DICT of a CFF font share: the only one of a font keyed by names, one of those of a font keyed by CIDs.</summary>
/// <param name="DefaultWidth">The width of a glyph that states none.</param>
/// <param name="NominalWidth">What the width a glyph states is added to.</param>
/// <param name="Subroutines">The subroutines these glyphs alone call.</param>
/// <param name="Private">The Private DICT.</param>
/// <param name="Matrix">The DICT's own <c>FontMatrix</c>, six numbers; empty where it has none.</param>
internal sealed record CffFontDict(double DefaultWidth, double NominalWidth, CffIndex Subroutines, ReadOnlyMemory<byte> Private, ReadOnlyMemory<double> Matrix);
