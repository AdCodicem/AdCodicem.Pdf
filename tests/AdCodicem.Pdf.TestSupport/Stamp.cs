using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>A document the size of a stamp, whose one text is drawn with the face a registry given no font has.</summary>
public static class Stamp
{
    /// <summary>What it says.</summary>
    public const string Text = "Payé 12 €";

    /// <summary>Generates it.</summary>
    /// <param name="options">How it is written.</param>
    /// <param name="fonts">What the registry is given besides: limits, which are not for the library's own face.</param>
    public static byte[] Generate(PdfGenerationOptions options, Action<PdfFontRegistryOptionsBuilder>? fonts = null)
    {
        var registry = new PdfFontRegistry(fonts ?? (_ => { }));
        var face = registry.Faces.Should().ContainSingle().Subject;
        using var opened = ((IFontProgramSource)registry).Open(face);
        var program = opened.Program;
        var glyphs = Text.Select((character, i) => (Glyph: program.GlyphOf(character), Cluster: i))
            .Select(glyph => new PdfGlyph(glyph.Glyph, glyph.Cluster, program.AdvanceOf(glyph.Glyph)));

        using var file = new MemoryStream();
        var document = new GeneratedDocument(file, options, registry);
        document.AddPage(new PdfPageSize(110, 45)).DrawGlyphs(new PdfGlyphRun(face, Text, [.. glyphs]), 10, 15, PdfTextStyle.CreateBuilder().OfSize(12).Build());
        document.Finish().Diagnostics.Should().BeEmpty();
        return file.ToArray();
    }
}
