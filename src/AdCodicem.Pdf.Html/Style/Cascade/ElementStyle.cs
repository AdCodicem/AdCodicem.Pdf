using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The style of an element.</summary>
/// <param name="Style">Its own.</param>
/// <param name="Parts">Those of its parts that rules match, <c>::before</c> and <c>::after</c> being there where they have a content.</param>
internal readonly record struct ElementStyle(ComputedStyle Style, IReadOnlyList<PartStyle> Parts);

/// <summary>The style of a part of an element.</summary>
/// <param name="Part">Which.</param>
/// <param name="Style">Its style.</param>
internal readonly record struct PartStyle(CssPseudoElement Part, ComputedStyle Style);

/// <summary>What the styles of a document are measured with.</summary>
/// <param name="Fonts">Gives the measures of fonts.</param>
/// <param name="Width">The width of the first page's area, in CSS pixels.</param>
/// <param name="Height">Its height, in CSS pixels.</param>
internal sealed record StylePage(IFontMeasures Fonts, double Width, double Height);
