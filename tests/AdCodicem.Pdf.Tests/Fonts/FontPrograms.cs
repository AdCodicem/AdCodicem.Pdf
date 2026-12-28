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
    public static (PdfFontProgram Program, PdfDiagnostics Diagnostics) OpenWithin(int length, byte[] font, bool throws = false) =>
        OpenUnder(PdfReaderLimits.Default with { MaxFontLength = length }, font, throws);

    /// <summary>Opens a font under the given limits.</summary>
    public static (PdfFontProgram Program, PdfDiagnostics Diagnostics) OpenUnder(PdfReaderLimits limits, byte[] font, bool throws = false)
    {
        var diagnostics = new PdfDiagnostics();
        var guard = new PdfLimitGuard(limits, throws);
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
            _ = program.BoxOf(glyph);
        }

        if (program.Glyphs is { } glyphs)
        {
            var components = new GlyfComponents(glyphs);

            for (var glyph = 0; glyph < program.GlyphCount; glyph++)
            {
                components.Add(glyph);
            }
        }

        if (program.Cff is { } cff)
        {
            _ = (cff.CharacterOf(1), cff.GlyphOfCode(65), program.RunCharstring(0, new CffSubroutineUse(cff)));
        }

        if (program.GlyphCount > 0 && (program.Glyphs is not null || program.Cff is not null))
        {
            var subsetter = new FontSubsetter(program);

            for (var glyph = program.GlyphCount - 1; glyph >= 0; glyph--)
            {
                _ = subsetter.TryAdd(glyph, "a", out _) && subsetter.TryAdd(glyph, "b", out _);
            }

            _ = Open(subsetter.Finish().Program.ToArray()).Program.ReadFace();
        }

        for (var i = 0; program.ReadCharacterMap(i, out var platform, out _, out _) is var map && platform >= 0 && i < 16; i++)
        {
            _ = map?.MappedTo(program.GlyphCount);
        }

        _ = program.GlyphOf('A');
        _ = program.GlyphOf(0x845B, 0xE0100);
    }
}
