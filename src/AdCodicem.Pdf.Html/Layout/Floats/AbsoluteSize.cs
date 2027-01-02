namespace AdCodicem.Pdf.Html.Layout;

/// <summary>The size that what contains an absolutely positioned box gives it (CSS 2.2, sections 10.3.7 and 10.6.4).</summary>
/// <param name="Width">The width there is for it, its margins aside.</param>
/// <param name="Height">The height between the two sides that are given, its margins aside; null where one is not.</param>
internal readonly record struct AbsoluteSize(LayoutUnit Width, LayoutUnit? Height);
