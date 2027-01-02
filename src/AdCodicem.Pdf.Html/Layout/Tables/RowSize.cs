namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A row of a table, while its height is looked for.</summary>
/// <param name="Height">Its height so far.</param>
/// <param name="IsGiven">Whether a height is given, by the row or by a cell of it.</param>
/// <param name="Share">The share of the height of the table it asks for, in hundredths; null where it asks for none.</param>
/// <param name="StartsCells">Whether a cell that goes on in the next row starts in it.</param>
internal readonly record struct RowSize(LayoutUnit Height, bool IsGiven, double? Share, bool StartsCells);
