namespace AdCodicem.Pdf.Content;

/// <summary>An inline image of a content stream (ISO 32000-1, 8.9.7): where its dictionary and its data lie in the content.</summary>
/// <param name="DictionaryStart">Where its entries start, past <c>BI</c>.</param>
/// <param name="DictionaryEnd">Where they end, before <c>ID</c>.</param>
/// <param name="DataStart">Where its data starts, past the white space <c>ID</c> is followed by.</param>
/// <param name="DataEnd">Where its data ends, the white space before <c>EI</c> left out.</param>
/// <param name="Guessed">Whether its end was looked for, as an <c>EI</c> among its data, rather than known from its length.</param>
internal readonly record struct PdfContentImage(int DictionaryStart, int DictionaryEnd, int DataStart, int DataEnd, bool Guessed);
