using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Tells the annotations that stay upright whatever the rotation of their page, hung from the upper left corner of their rectangle.</summary>
internal static class UprightAnnotation
{
    /// <summary>The flag of an annotation that asks for it (ISO 32000-1, 12.5.3).</summary>
    private const long NoRotate = 1 << 4;

    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Text = PdfName.Get("Text");

    /// <summary>Whether <paramref name="annotation"/> does: its flag says so, or it is a note, which behaves as if it had the flag (ISO 32000-1, 12.5.6.4).</summary>
    public static bool Is(PdfDictionary annotation) =>
        (annotation.GetInteger(F, 0) & NoRotate) != 0 || annotation.GetName(PdfName.Subtype) == Text;
}
