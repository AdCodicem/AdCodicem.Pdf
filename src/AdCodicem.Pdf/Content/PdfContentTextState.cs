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
/// <param name="Inherited">What is that of whatever draws the content, and is not known.</param>
internal readonly record struct PdfContentTextState(ShownFont? Font, double Size, double CharacterSpacing, double WordSpacing, double Scale, int Rendering, bool LostClip = false, PdfContentTextState.Parameters Inherited = PdfContentTextState.Parameters.None)
{
    /// <summary>What a page starts with.</summary>
    public static readonly PdfContentTextState Initial = new(null, 0, 0, 0, 1, 0);

    /// <summary>What a form starts with: the state in force where it is drawn (ISO 32000-1, 8.10.1), which several contents may do, each with its own.</summary>
    public static readonly PdfContentTextState OfForm = Initial with { Inherited = Parameters.CharacterSpacing | Parameters.WordSpacing | Parameters.Scale };

    /// <summary>What of the state says how far text moves, but for the font, which is null where it is not known.</summary>
    [Flags]
    internal enum Parameters : byte
    {
        /// <summary>None.</summary>
        None = 0,

        /// <summary><see cref="PdfContentTextState.CharacterSpacing"/>.</summary>
        CharacterSpacing = 1,

        /// <summary><see cref="PdfContentTextState.WordSpacing"/>.</summary>
        WordSpacing = 2,

        /// <summary><see cref="PdfContentTextState.Scale"/>.</summary>
        Scale = 4,
    }

    /// <summary>Gets whether text runs down.</summary>
    public bool IsVertical => Font?.IsVertical == true;

    /// <summary>Gets whether text shown is added to the clip.</summary>
    public bool Clips => Rendering is >= 4 and <= 7;

    /// <summary>Gets how far a number of <c>TJ</c> moves, along the writing direction, for each thousandth it says.</summary>
    public double Unit => Size * (IsVertical ? 1 : Scale) / -1000;

    /// <summary>Gets whether the horizontal scaling is not known.</summary>
    public bool IsScaleInherited => Inherited.HasFlag(Parameters.Scale);

    /// <summary>Tells whether how far text of <paramref name="advance"/> moves is known, but for the scaling, which what makes up for it is under too.</summary>
    public bool Knows(TextAdvance advance) =>
        advance.IsKnown && !(advance.Characters > 0 && Inherited.HasFlag(Parameters.CharacterSpacing)) && !(advance.Spaces > 0 && Inherited.HasFlag(Parameters.WordSpacing));

    /// <summary>Gives how far text of <paramref name="advance"/> moves, along the writing direction.</summary>
    public double Move(TextAdvance advance) =>
        ((advance.Glyphs * Size) + (advance.Characters * CharacterSpacing) + (advance.Spaces * WordSpacing)) * (IsVertical ? 1 : Scale);
}
