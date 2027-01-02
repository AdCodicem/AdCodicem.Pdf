using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Rows of a table, whose cells are side by side.</summary>
/// <param name="width">Their width.</param>
/// <param name="height">Their height, what is between two rows in.</param>
/// <param name="children">The cells.</param>
/// <param name="firstLine">Where the first line is, from the top; null where there is none.</param>
/// <param name="backgrounds">What is under the cells and is not theirs: the backgrounds of the rows, of the columns and of their groups, in the order they are painted.</param>
/// <param name="borders">The borders the cells share, which are over them.</param>
internal sealed class BandFragment(LayoutUnit width, LayoutUnit height, IReadOnlyList<PlacedFragment> children, FirstLine? firstLine, IReadOnlyList<ColoredArea> backgrounds, IReadOnlyList<ColoredArea> borders)
    : Fragment(width, height, children, firstLine, ReachOf(height, children))
{
    /// <summary>Gets what is under the cells and is not theirs.</summary>
    internal IReadOnlyList<ColoredArea> Backgrounds { get; } = backgrounds;

    /// <summary>Gets the borders the cells share.</summary>
    internal IReadOnlyList<ColoredArea> Borders { get; } = borders;
}

/// <summary>An area of one color.</summary>
/// <param name="Left">Where it starts, from the left of what it is in.</param>
/// <param name="Top">Where it starts, from the top of it.</param>
/// <param name="Width">Its width.</param>
/// <param name="Height">Its height.</param>
/// <param name="Color">The color.</param>
internal readonly record struct ColoredArea(LayoutUnit Left, LayoutUnit Top, LayoutUnit Width, LayoutUnit Height, ColorValue Color);
