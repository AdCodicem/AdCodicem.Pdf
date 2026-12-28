namespace AdCodicem.Pdf.Fonts;

/// <summary>One line of an sfnt's table directory: where a table lies, as the font states it.</summary>
/// <param name="Tag">The table's tag.</param>
/// <param name="CheckSum">The sum of the table's 32-bit words.</param>
/// <param name="Offset">Where the table starts, from the start of the font.</param>
/// <param name="Length">How many bytes the table holds, before its padding.</param>
internal readonly record struct FontTableRecord(uint Tag, uint CheckSum, uint Offset, uint Length);
