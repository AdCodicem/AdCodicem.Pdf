using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts.WebFonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts;

/// <summary>Gives the font a source holds, decoded first where it is a web font, for <see cref="PdfFontProgram"/> to read.</summary>
internal static class WebFontSource
{
    /// <summary>
    /// Gives <paramref name="source"/> itself where it holds no web font, and otherwise the font it decodes to, in memory: once for all
    /// the faces of a collection.
    /// </summary>
    /// <param name="source">The font's bytes, which stay the caller's to dispose.</param>
    /// <param name="guard">The guards the font is read under.</param>
    /// <param name="diagnostics">Where a font the runtime cannot decompress is reported.</param>
    /// <param name="brotli">What decompresses WOFF 2.0, or null for the runtime's own.</param>
    /// <returns>The font, or null where the runtime cannot decompress it, which is reported.</returns>
    /// <exception cref="PdfFontFormatException">The source holds a web font that does not follow its format.</exception>
    /// <exception cref="PdfLimitExceededException">
    /// The web font, or what it decodes to, is longer than <see cref="PdfReaderLimits.MaxFontLength"/>: unlike a font read where it lies,
    /// it gives nothing until it is decoded whole.
    /// </exception>
    public static PdfFileSource? Open(PdfFileSource source, PdfLimitGuard guard, PdfDiagnostics diagnostics, BrotliDecompression? brotli = null)
    {
        Span<byte> signature = stackalloc byte[sizeof(uint)];

        // A source may refuse a read past its length.
        if (source.Length < signature.Length || !WebFontDecoder.IsWebFont(signature[..source.Fill(0, signature)]))
        {
            return source;
        }

        // The guard may stand above what an array holds, where one is rented for the font.
        var maxLength = Math.Min(guard.Bound(PdfLimit.FontLength), Array.MaxLength);

        if (source.Length > maxLength)
        {
            throw guard.Refusal(PdfLimit.FontLength, $"The source holds a web font longer than {PdfLimitGuard.FormatLength(maxLength)}.");
        }

        using var window = source.GetWindow(0, (int)source.Length);
        return WebFontDecoder.Decode(window.Memory.Span, maxLength, brotli) switch
        {
            SfntData font => PdfFileSource.FromMemory(font.Bytes),
            WebFontFault fault => Refuse(fault, guard, diagnostics),
            null => null,
        };
    }

    private static PdfFileSource? Refuse(WebFontFault fault, PdfLimitGuard guard, PdfDiagnostics diagnostics)
    {
        switch (fault.Kind)
        {
            case WebFontFaultKind.TooLong:
                throw guard.Refusal(PdfLimit.FontLength, $"The web font {fault.Message}.");
            case WebFontFaultKind.Unsupported:
                diagnostics.Warn(PdfDiagnosticCode.FontProgramUnsupported, $"The web font {fault.Message}; it is not read.");
                return null;
            default:
                throw new PdfFontFormatException($"The web font {fault.Message}.");
        }
    }
}
