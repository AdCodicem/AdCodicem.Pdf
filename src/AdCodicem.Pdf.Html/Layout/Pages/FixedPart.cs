using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>What stays at one place of each page, laid out for the pages of one sheet, and drawn once for all of them.</summary>
/// <param name="level">Its <c>z-index</c>, that of the first box where it has several (<see cref="FixedBox.Level"/>).</param>
/// <param name="boxes">The boxes, one over the other, from the left and the top of the content of the page.</param>
internal sealed class FixedPart(double level, IReadOnlyList<PlacedFragment> boxes)
{
    /// <summary>Gets the boxes, from the left and the top of the content of the page.</summary>
    internal IReadOnlyList<PlacedFragment> Boxes { get; } = boxes;

    /// <summary>Gets its <c>z-index</c>.</summary>
    internal double Level { get; } = level;

    /// <summary>Gets where the first box is among those of the document.</summary>
    internal int Order => Boxes[0].Fragment.Order;

    /// <summary>Gets or sets the drawing that the pages share; null until one is made.</summary>
    internal PdfFormReference? Drawing { get; set; }
}
