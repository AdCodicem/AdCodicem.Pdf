using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Reads the lengths of the style of a page, and of a box of its margins, where a share is of the side it is along (CSS Paged Media 3, section 7.2).</summary>
internal static class StyledLength
{
    /// <summary>Gives a length.</summary>
    /// <param name="value">The computed value.</param>
    /// <param name="whole">What a share is of, in CSS pixels.</param>
    /// <returns>The length, in CSS pixels, no further from zero than <see cref="StyleValue.MaxPixels"/>; null where the value is a keyword.</returns>
    internal static double? Of(StyleValue value, double whole) => value switch
    {
        LengthValue length => length.Pixels,
        PercentageValue share => Math.Clamp(share.Percent * whole / 100, -StyleValue.MaxPixels, StyleValue.MaxPixels),
        MathValue sum => sum.PixelsOf(whole),
        _ => null,
    };

    /// <summary>Gives the borders of a style.</summary>
    internal static EdgeLengths BorderOf(ComputedStyle style) =>
        new(style.Border.BorderTopWidth, style.Border.BorderRightWidth, style.Border.BorderBottomWidth, style.Border.BorderLeftWidth);

    /// <summary>Gives the padding of a style.</summary>
    /// <param name="style">The style.</param>
    /// <param name="width">What a share of the left and of the right is of.</param>
    /// <param name="height">What one of the top and of the bottom is of.</param>
    internal static EdgeLengths PaddingOf(ComputedStyle style, double width, double height) => new(
        Of(style.Box.PaddingTop, height) ?? 0, Of(style.Box.PaddingRight, width) ?? 0, Of(style.Box.PaddingBottom, height) ?? 0, Of(style.Box.PaddingLeft, width) ?? 0);

    /// <summary>Gives the size of a content that a <c>width</c> or a <c>height</c> asks for.</summary>
    /// <param name="style">The style, whose <c>box-sizing</c> says what the size is of.</param>
    /// <param name="value">The computed value.</param>
    /// <param name="whole">What a share is of.</param>
    /// <param name="edges">What the border and the padding take along it.</param>
    /// <returns>The size, never less than nothing; null where the value is a keyword.</returns>
    internal static double? ContentOf(ComputedStyle style, StyleValue value, double whole, double edges) =>
        Of(value, whole) is { } size ? Math.Max(0, style.Box.BoxSizing == Keyword.BorderBox ? size - edges : size) : null;
}
