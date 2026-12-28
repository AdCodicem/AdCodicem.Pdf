namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>A font of a WOFF 2.0 file.</summary>
/// <param name="Flavor">What its sfnt starts with.</param>
/// <param name="Tables">Its tables, by their index in the file's directory.</param>
internal sealed record Woff2Font(uint Flavor, int[] Tables);
