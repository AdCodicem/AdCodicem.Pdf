using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>A box of a line that is in it as a character is, laid out.</summary>
/// <param name="Fragment">The box, from the left and the top of its margins.</param>
/// <param name="Width">How wide it is with them.</param>
/// <param name="Ascent">How far up it goes from where it stands.</param>
/// <param name="Descent">How far down.</param>
internal readonly record struct LineAtomic(PlacedFragment Fragment, double Width, double Ascent, double Descent);
