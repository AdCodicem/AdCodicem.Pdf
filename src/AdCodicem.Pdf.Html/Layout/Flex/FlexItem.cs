using AdCodicem.Pdf.Html.Boxes;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>An item of a flexible box being laid out. Its main size is the one in the direction the items are put, its cross size the other, the border in both.</summary>
/// <param name="box">The item.</param>
/// <param name="sizing">The sizes its style asks for.</param>
/// <param name="alignment">Where it goes across its line.</param>
internal sealed class FlexItem(Box box, BoxSizing sizing, SelfAlignment alignment)
{
    /// <summary>The largest factor told from another: the sums of them have to be numbers.</summary>
    private const double MostFactor = 1e12;

    /// <summary>Gets the item.</summary>
    internal Box Box { get; } = box;

    /// <summary>Gets the sizes its style asks for.</summary>
    internal BoxSizing Sizing { get; } = sizing;

    /// <summary>Gets where it goes across its line.</summary>
    internal SelfAlignment Alignment { get; } = alignment;

    /// <summary>Gets how fast it grows.</summary>
    internal double Grow { get; } = Math.Min(box.Style.Flex.FlexGrow, MostFactor);

    /// <summary>Gets how fast it shrinks.</summary>
    internal double Shrink { get; } = Math.Min(box.Style.Flex.FlexShrink, MostFactor);

    /// <summary>Gets or sets its margins in the main direction, those that are <c>auto</c> being none.</summary>
    internal LayoutUnit MainMargins { get; set; }

    /// <summary>Gets or sets its margins in the other direction.</summary>
    internal LayoutUnit CrossMargins { get; set; }

    /// <summary>Gets or sets what its border and its padding take of its main size, which is never less.</summary>
    internal LayoutUnit MainEdges { get; set; }

    /// <summary>Gets or sets its main size before it grows or shrinks.</summary>
    internal LayoutUnit Base { get; set; }

    /// <summary>Gets or sets that size, held between the least and the most.</summary>
    internal LayoutUnit Hypothetical { get; set; }

    /// <summary>Gets or sets its least main size; null until it is asked for, where it is no more than <see cref="Base"/> for sure.</summary>
    internal LayoutUnit? Least { get; set; }

    /// <summary>Gets or sets its most main size.</summary>
    internal LayoutUnit Most { get; set; }

    /// <summary>Gets or sets its main size.</summary>
    internal LayoutUnit Main { get; set; }

    /// <summary>Gets or sets how far holding it between the least and the most took its main size, in 64ths of a pixel.</summary>
    internal long Violation { get; set; }

    /// <summary>Gets or sets its cross size.</summary>
    internal LayoutUnit Cross { get; set; }

    /// <summary>Gets or sets what was made of it.</summary>
    internal BlockResult Result { get; set; }

    /// <summary>Gets or sets where its border starts, from the left of what the container holds.</summary>
    internal LayoutUnit Left { get; set; }

    /// <summary>Gets or sets where it starts from the top of that.</summary>
    internal LayoutUnit Top { get; set; }

    /// <summary>Gets its main size with its margins.</summary>
    internal LayoutUnit OuterMain => Main + MainMargins;

    /// <summary>Gets its cross size with its margins.</summary>
    internal LayoutUnit OuterCross => Cross + CrossMargins;

    /// <summary>Gets whether it is not there, but for the cross size its line has (CSS Flexible Box Layout 1, section 4.4).</summary>
    internal bool IsCollapsed => Box.Style.Text.Visibility == Style.Keyword.Collapse;
}
