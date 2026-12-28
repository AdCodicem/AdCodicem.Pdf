using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>A face a registry holds, and how to read its program again.</summary>
/// <param name="face">What the face is taken for.</param>
/// <param name="open">Opens the font file.</param>
/// <param name="index">Which face of the file it is.</param>
/// <param name="isOwn">Whether it is the library's own, which the limits the caller sets for its fonts are not for.</param>
internal sealed class RegisteredFont(PdfFontFace face, Func<PdfFileSource> open, int index, bool isOwn = false)
{
    /// <summary>Gets what the face is taken for.</summary>
    public PdfFontFace Face { get; } = face;

    /// <summary>Gets what a thread holds while it reads the face's measures.</summary>
    public Lock Reading { get; } = new();

    /// <summary>Reads what a text is measured with: the face's character map and advances.</summary>
    /// <exception cref="IOException">The font file can no longer be read.</exception>
    /// <exception cref="PdfFontFormatException">The font file no longer holds the font.</exception>
    public FontMeasures ReadMeasures(PdfLimitGuard guard)
    {
        // What is wrong with the font was reported when it was registered.
        var reports = new PdfDiagnostics();
        guard = isOwn ? PdfLimitGuard.Default : guard;
        using var source = open();
        var font = WebFontSource.Open(source, guard, reports)
            ?? throw new PdfFontFormatException("The web font registered can no longer be decompressed.");

        if (font == source)
        {
            return new FontMeasures(PdfFontProgram.Open(font, guard, reports, index), Face);
        }

        using var decoded = new DecodedFontSource(font);
        return new FontMeasures(PdfFontProgram.Open(decoded, guard, reports, index), Face);
    }
}
