using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Tells the annotations a reader sees, on a screen or on paper, by their flags (ISO 32000-1, 12.5.3).</summary>
internal static class SeenAnnotation
{
    private const long Hidden = 1 << 1;
    private const long Print = 1 << 2;
    private const long NoView = 1 << 5;

    private static readonly PdfName F = PdfName.Get("F");

    /// <summary>Whether <paramref name="annotation"/> is one: neither hidden, nor both kept from the screen and from print.</summary>
    public static bool Is(PdfDictionary annotation)
    {
        var flags = annotation.GetInteger(F, 0);
        return (flags & Hidden) == 0 && (flags & (NoView | Print)) != NoView;
    }
}
