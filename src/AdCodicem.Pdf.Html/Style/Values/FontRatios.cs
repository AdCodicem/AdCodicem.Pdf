namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a font's own measures are, for a font size of one (CSS Values 4, section 6.1.1).</summary>
/// <param name="XHeight">The height of an <c>x</c>.</param>
/// <param name="ZeroWidth">The width of a <c>0</c>.</param>
/// <param name="CapHeight">The height of a capital.</param>
/// <param name="IdeographWidth">The width of an ideograph.</param>
/// <param name="LineHeight">How far apart lines are where <c>line-height</c> is <c>normal</c>.</param>
internal readonly record struct FontRatios(double XHeight, double ZeroWidth, double CapHeight, double IdeographWidth, double LineHeight)
{
    /// <summary>What the specification assumes where a font says nothing: half an em, an em, and what most fonts have of the two it gives no number for.</summary>
    internal static readonly FontRatios Assumed = new(0.5, 0.5, 0.7, 1, 1.2);
}
