namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>An entry of a font's directory.</summary>
/// <param name="Tag">The table's tag, its four characters from the highest byte.</param>
/// <param name="Checksum">The sum of the table's words.</param>
/// <param name="Offset">Where the table starts in the file.</param>
/// <param name="Length">Its length, without what fills its last word.</param>
internal readonly record struct SfntTable(uint Tag, uint Checksum, int Offset, int Length);
