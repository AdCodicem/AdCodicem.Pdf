using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>A part of a text an element says the look of.</summary>
/// <param name="Length">How many UTF-16 units it is, from where the one before it ends.</param>
/// <param name="Style">The style of the element.</param>
/// <param name="Language">The language it is in, as its <c>lang</c> says; empty for none.</param>
/// <param name="Kind">What it is to the text before it.</param>
internal readonly record struct TextPart(int Length, ComputedStyle Style, string Language, TextPartKind Kind = TextPartKind.Joined);
