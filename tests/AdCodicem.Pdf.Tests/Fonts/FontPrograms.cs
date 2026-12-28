using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>Opens font programs for the tests, with what is reported of them.</summary>
internal static class FontPrograms
{
    /// <summary>Opens a face of a font held in memory, under the default guards.</summary>
    public static (PdfFontProgram Program, PdfDiagnostics Diagnostics) Open(byte[] font, int face = 0)
    {
        var diagnostics = new PdfDiagnostics();
        return (PdfFontProgram.Open(PdfFileSource.FromMemory(font), PdfLimitGuard.Default, diagnostics, face), diagnostics);
    }

    /// <summary>Opens a font of which <paramref name="length"/> bytes at most are read.</summary>
    public static (PdfFontProgram Program, PdfDiagnostics Diagnostics) OpenWithin(int length, byte[] font, bool throws = false)
    {
        var diagnostics = new PdfDiagnostics();
        var guard = new PdfLimitGuard(PdfReaderLimits.Default with { MaxFontLength = length }, throws);
        return (PdfFontProgram.Open(PdfFileSource.FromMemory(font), guard, diagnostics), diagnostics);
    }

    /// <summary>Uses all a program gives, and gives what was reported.</summary>
    public static IEnumerable<PdfDiagnosticCode> CodesOnceRead(byte[] font)
    {
        var (program, diagnostics) = Open(font);
        ReadAll(program);
        return diagnostics.Select(entry => entry.Code);
    }

    /// <summary>Reads all a program gives.</summary>
    public static void ReadAll(PdfFontProgram program)
    {
        _ = program.ReadFace();

        for (var glyph = -1; glyph <= program.GlyphCount; glyph++)
        {
            _ = program.AdvanceOf(glyph);
        }

        for (var i = 0; program.ReadCharacterMap(i, out var platform, out _, out _) is var map && platform >= 0 && i < 16; i++)
        {
            _ = map?.MappedTo(program.GlyphCount);
        }

        _ = program.GlyphOf('A');
        _ = program.GlyphOf(0x845B, 0xE0100);
    }
}
