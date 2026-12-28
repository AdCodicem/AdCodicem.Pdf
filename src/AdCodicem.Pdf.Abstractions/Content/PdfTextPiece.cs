namespace AdCodicem.Pdf.Content;

/// <summary>
/// A piece of text shown and the adjustment that follows it, for a line whose characters are not all set where their widths put
/// them (<see cref="PdfContentWriter.ShowText(ReadOnlySpan{PdfTextPiece})"/>).
/// </summary>
/// <param name="Codes">The character codes shown, as the font encodes them; none, to adjust before the first is.</param>
/// <param name="Adjustment">
/// What the position is moved back by after them, in thousandths of the font's size: negative to leave more room (ISO 32000-1, 9.4.3).
/// </param>
public readonly record struct PdfTextPiece(ReadOnlyMemory<byte> Codes, double Adjustment = 0);
