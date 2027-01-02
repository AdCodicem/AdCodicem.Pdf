using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>A border that two boxes of a table share: of all those that are asked for at one place, the one that is seen (CSS 2.2, section 17.6.2.1).</summary>
/// <param name="Weight">What is compared: one of more has the place. Nothing where there is no border.</param>
/// <param name="Width">How wide it is, half of it on each side of the line between the two; nothing for one that is hidden, and that hides the others.</param>
/// <param name="Color">Its color; null where there is none.</param>
internal readonly record struct CollapsedEdge(long Weight, LayoutUnit Width, ColorValue? Color)
{
    /// <summary>Gets half its width, which each of the two boxes has.</summary>
    internal LayoutUnit Half => new(Width.Count / 2);

    /// <summary>Gets what is seen of it, once it is known to be the one: nothing of one that is hidden.</summary>
    internal CollapsedEdge Seen => Color is null ? default : this;

    /// <summary>Gives the border of a side of a box.</summary>
    /// <param name="style">The style of the box.</param>
    /// <param name="side">Which side.</param>
    /// <param name="source">What the box is: of two borders alike, that of a cell is seen before that of a row.</param>
    /// <returns>The border.</returns>
    internal static CollapsedEdge Of(ComputedStyle style, Side side, Source source)
    {
        var border = style.Border;
        var (kind, pixels, color) = side switch
        {
            Side.Top => (border.BorderTopStyle, border.BorderTopWidth, border.BorderTopColor),
            Side.Right => (border.BorderRightStyle, border.BorderRightWidth, border.BorderRightColor),
            Side.Bottom => (border.BorderBottomStyle, border.BorderBottomWidth, border.BorderBottomColor),
            _ => (border.BorderLeftStyle, border.BorderLeftWidth, border.BorderLeftColor),
        };

        if (kind == Keyword.Hidden)
        {
            return new CollapsedEdge(long.MaxValue, LayoutUnit.Zero, null);
        }

        var width = LayoutUnit.Of(pixels);

        return kind == Keyword.None || width <= LayoutUnit.Zero ? default : new CollapsedEdge(((long)width.Count << 16) | (uint)(RankOf(kind) << 8) | (uint)source, width, style.ColorOf(color));
    }

    /// <summary>Gives the one of two that is seen.</summary>
    /// <param name="one">The one of the box on the left, or above: it is seen where nothing tells them apart.</param>
    /// <param name="other">The other.</param>
    /// <returns>The one that is.</returns>
    internal static CollapsedEdge Stronger(in CollapsedEdge one, in CollapsedEdge other) => other.Weight > one.Weight ? other : one;

    private static int RankOf(Keyword kind) => kind switch
    {
        Keyword.Double => 8,
        Keyword.Solid => 7,
        Keyword.Dashed => 6,
        Keyword.Dotted => 5,
        Keyword.Ridge => 4,
        Keyword.Outset => 3,
        Keyword.Groove => 2,
        _ => 1,
    };

    /// <summary>A side of a box.</summary>
    internal enum Side
    {
        /// <summary>Above.</summary>
        Top,

        /// <summary>On the right.</summary>
        Right,

        /// <summary>Below.</summary>
        Bottom,

        /// <summary>On the left.</summary>
        Left,
    }

    /// <summary>What a border is of, from what is seen last.</summary>
    internal enum Source
    {
        /// <summary>The table.</summary>
        Table,

        /// <summary>A group of columns.</summary>
        ColumnGroup,

        /// <summary>A column.</summary>
        Column,

        /// <summary>A group of rows.</summary>
        RowGroup,

        /// <summary>A row.</summary>
        Row,

        /// <summary>A cell.</summary>
        Cell,
    }
}
