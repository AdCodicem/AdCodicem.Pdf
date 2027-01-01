using AdCodicem.Pdf.Html.Layout;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What is around the content of an inline box: on its left and its right it takes room in the line; above and below it takes none (CSS 2.2, section 10.6.1).</summary>
/// <param name="Border">The border.</param>
/// <param name="Padding">The padding.</param>
/// <param name="MarginLeft">The margin on the left.</param>
/// <param name="MarginRight">The margin on the right.</param>
internal readonly record struct InlineEdges(BoxEdges Border, BoxEdges Padding, LayoutUnit MarginLeft, LayoutUnit MarginRight)
{
    /// <summary>Gets what it takes of the line before its content.</summary>
    public double Before => (MarginLeft + Border.Left + Padding.Left).Pixels;

    /// <summary>Gets what it takes after.</summary>
    public double After => (Padding.Right + Border.Right + MarginRight).Pixels;

    /// <summary>Gives them as where the box goes on from the line before.</summary>
    /// <returns>Them.</returns>
    public InlineEdges WithoutLeft() => new(Border with { Left = LayoutUnit.Zero }, Padding with { Left = LayoutUnit.Zero }, LayoutUnit.Zero, MarginRight);

    /// <summary>Gives them as where the box goes on to the line after.</summary>
    /// <returns>Them.</returns>
    public InlineEdges WithoutRight() => new(Border with { Right = LayoutUnit.Zero }, Padding with { Right = LayoutUnit.Zero }, MarginLeft, LayoutUnit.Zero);

    /// <summary>Reads those of a style.</summary>
    /// <param name="style">The style.</param>
    /// <param name="width">What a share is of; null where it is not known.</param>
    /// <returns>Them.</returns>
    public static InlineEdges Of(ComputedStyle style, LayoutUnit? width)
    {
        var (border, box) = (style.Border, style.Box);

        return new InlineEdges(
            new BoxEdges(LayoutUnit.Of(border.BorderTopWidth), LayoutUnit.Of(border.BorderRightWidth), LayoutUnit.Of(border.BorderBottomWidth), LayoutUnit.Of(border.BorderLeftWidth)),
            new BoxEdges(Of(box.PaddingTop), Of(box.PaddingRight), Of(box.PaddingBottom), Of(box.PaddingLeft)),
            Of(box.MarginLeft),
            Of(box.MarginRight));

        LayoutUnit Of(StyleValue value) => BoxSizing.LengthOf(value, width) ?? LayoutUnit.Zero;
    }
}
