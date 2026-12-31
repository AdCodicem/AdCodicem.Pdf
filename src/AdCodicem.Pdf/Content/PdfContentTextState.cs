using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Content;

/// <summary>What of the graphics state says how far showing text moves (ISO 32000-1, 9.3 and 9.4.4), which <c>q</c> saves and <c>Q</c> restores.</summary>
/// <param name="Font">The font; null where none was set, or the one named is not there.</param>
/// <param name="Size">Its size.</param>
/// <param name="CharacterSpacing">What each character adds.</param>
/// <param name="WordSpacing">What each single-byte code 32 adds.</param>
/// <param name="Scale">The horizontal scaling, 1 for none.</param>
/// <param name="Rendering">The rendering mode.</param>
/// <param name="LostClip">Whether text that was to clip what comes after it was taken out.</param>
internal readonly record struct PdfContentTextState(ShownFont? Font, double Size, double CharacterSpacing, double WordSpacing, double Scale, int Rendering, bool LostClip = false)
{
    /// <summary>What a page starts with.</summary>
    public static readonly PdfContentTextState Initial = new(null, 0, 0, 0, 1, 0);

    /// <summary>Gets whether text runs down.</summary>
    public bool IsVertical => Font?.IsVertical == true;

    /// <summary>Gets whether text shown is added to the clip.</summary>
    public bool Clips => Rendering is >= 4 and <= 7;

    /// <summary>Gets how far a number of <c>TJ</c> moves, along the writing direction, for each thousandth it says.</summary>
    public double Unit => Size * (IsVertical ? 1 : Scale) / -1000;

    /// <summary>Gives how far text of <paramref name="advance"/> moves, along the writing direction.</summary>
    public double Move(TextAdvance advance) =>
        ((advance.Glyphs * Size) + (advance.Characters * CharacterSpacing) + (advance.Spaces * WordSpacing)) * (IsVertical ? 1 : Scale);
}
