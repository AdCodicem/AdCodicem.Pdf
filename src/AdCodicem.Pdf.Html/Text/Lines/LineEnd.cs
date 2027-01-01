namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>Where a line ends.</summary>
/// <param name="Place">Where the next one starts.</param>
/// <param name="Shown">Where what it shows ends: a white space after it is lost, or goes out of the line.</param>
/// <param name="Kind">What has it end there.</param>
/// <param name="Width">How wide it is, in CSS pixels, with what is before its text and without the white space that is lost.</param>
/// <param name="IsLast">Whether nothing is after it.</param>
internal readonly record struct LineEnd(int Place, int Shown, LineBreakKind Kind, double Width, bool IsLast = false);
