using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>The fonts a dictionary of resources gives, each read when content names it.</summary>
/// <param name="resources">The resources, or null where there are none.</param>
/// <param name="read">What reads them, and keeps the last ones, which other resources may share.</param>
internal sealed class PdfResourceFonts(PdfDictionary? resources, ShownFonts read) : IPdfContentFonts
{
    private static readonly PdfName ExtGState = PdfName.Get("ExtGState");

    private readonly PdfDictionary? _fonts = resources.GetDictionary(PdfName.Font);
    private readonly PdfDictionary? _states = resources.GetDictionary(ExtGState);

    /// <inheritdoc/>
    public ShownFont? Font(PdfName name) => read.Of(_fonts.GetRaw(name));

    /// <inheritdoc/>
    public (ShownFont? Font, double Size)? StateFont(PdfName name) =>
        _states.GetDictionary(name).GetArray(PdfName.Font) is { Count: > 1 } given && given[1].AsNumber() is { } size ? (read.Of(given[0]), size) : null;
}
