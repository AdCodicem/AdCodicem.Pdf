using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A text of a line, of one look.</summary>
/// <param name="Text">The text.</param>
/// <param name="Style">How it looks.</param>
/// <param name="Width">How wide it is, in points.</param>
internal readonly record struct LinePiece(string Text, PdfTextStyle Style, double Width);
