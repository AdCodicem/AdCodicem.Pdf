namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>A table as the directory of a WOFF 2.0 file gives it.</summary>
/// <param name="Tag">The table's tag.</param>
/// <param name="Transformed">Whether the data holds a transform of the table rather than the table.</param>
/// <param name="Offset">Where its data starts in the decompressed data.</param>
/// <param name="Stored">The length of its data there.</param>
internal readonly record struct Woff2Table(uint Tag, bool Transformed, int Offset, int Stored);
