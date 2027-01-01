namespace AdCodicem.Pdf.Html.Style;

/// <summary>Where a reader is.</summary>
/// <param name="Position">The index of the next token.</param>
/// <param name="Values">How many values were read.</param>
internal readonly record struct ReaderMark(int Position, int Values);
