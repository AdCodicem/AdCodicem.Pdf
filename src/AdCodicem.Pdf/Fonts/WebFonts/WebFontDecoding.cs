namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>What decoding a web font led to: the font as an sfnt or a collection, or why there is none.</summary>
internal union WebFontDecoding(SfntData, WebFontFault);
