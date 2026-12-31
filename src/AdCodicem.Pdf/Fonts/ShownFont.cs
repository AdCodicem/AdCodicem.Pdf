using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>
/// A font of a file as content shows text with it: how a string divides into characters, and how far each moves. Read from the font's
/// dictionaries, never from its program.
/// </summary>
internal abstract class ShownFont
{
    private static readonly PdfName Type0 = PdfName.Get("Type0");

    /// <summary>Gets whether text runs down rather than across (ISO 32000-1, 9.7.4.3).</summary>
    public virtual bool IsVertical => false;

    /// <summary>Gets what reading it weighs, in bytes read and made.</summary>
    public virtual long Weight => 512;

    /// <summary>Reads <paramref name="font"/>, a font's dictionary, which may say anything.</summary>
    public static ShownFont Of(PdfDictionary font) =>
        font.GetName(PdfName.Subtype) == Type0 ? new CompositeShownFont(font) : new SimpleShownFont(font);

    /// <summary>Measures <paramref name="codes"/>, the bytes of a string.</summary>
    public abstract TextAdvance Measure(ReadOnlySpan<byte> codes);
}
