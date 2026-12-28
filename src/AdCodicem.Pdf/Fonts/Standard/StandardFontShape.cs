namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>What Adobe's metrics say of a standard font as a whole, in thousandths of its size.</summary>
/// <param name="left">The left of the box that holds every glyph.</param>
/// <param name="bottom">Its bottom.</param>
/// <param name="right">Its right.</param>
/// <param name="top">Its top.</param>
/// <param name="ascender">How far the font rises over the baseline; 0 for the two fonts of symbols, which do not say.</param>
/// <param name="descender">How far it falls under it, negative; 0 for those two.</param>
/// <param name="capHeight">The height of a capital; 0 for those two.</param>
/// <param name="xHeight">The height of an x; 0 for those two.</param>
/// <param name="italicAngle">The slant, in degrees counterclockwise from the vertical.</param>
/// <param name="stem">The width of a vertical stem.</param>
/// <param name="underlinePosition">Where the middle of an underline is, from the baseline.</param>
/// <param name="underlineThickness">How thick an underline is.</param>
internal sealed class StandardFontShape(
    int left, int bottom, int right, int top, int ascender, int descender, int capHeight, int xHeight, double italicAngle, int stem, int underlinePosition, int underlineThickness)
{
    /// <summary>Gets the left, the bottom, the right and the top of the box that holds every glyph.</summary>
    public (int Left, int Bottom, int Right, int Top) Box { get; } = (left, bottom, right, top);

    /// <summary>Gets how far the font rises over the baseline: the top of its box for the two fonts of symbols.</summary>
    public int Ascender { get; } = ascender == 0 ? top : ascender;

    /// <summary>Gets how far it falls under the baseline, negative: the bottom of its box for the two fonts of symbols.</summary>
    public int Descender { get; } = descender == 0 ? bottom : descender;

    /// <summary>Gets the height of a capital; 0 for the two fonts of symbols.</summary>
    public int CapHeight { get; } = capHeight;

    /// <summary>Gets the height of an x; 0 for the two fonts of symbols.</summary>
    public int XHeight { get; } = xHeight;

    /// <summary>Gets the slant, in degrees counterclockwise from the vertical: negative where the font leans to the right.</summary>
    public double ItalicAngle { get; } = italicAngle;

    /// <summary>Gets the width of a vertical stem.</summary>
    public int Stem { get; } = stem;

    /// <summary>Gets where the middle of an underline is, from the baseline.</summary>
    public int UnderlinePosition { get; } = underlinePosition;

    /// <summary>Gets how thick an underline is.</summary>
    public int UnderlineThickness { get; } = underlineThickness;
}
