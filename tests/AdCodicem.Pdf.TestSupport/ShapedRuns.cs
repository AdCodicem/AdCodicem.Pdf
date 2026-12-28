using System.Security.Cryptography;
using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.Embedding;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>The runs of glyphs HarfBuzz made of a few texts with the test fonts (<c>tests/fonts/shaped-runs.json</c>), and what opens their faces.</summary>
/// <remarks>The faces are those of one instance: a document that draws its runs is given that instance.</remarks>
public sealed class ShapedRuns : IFontProgramSource
{
    /// <summary>The file, among the test fonts.</summary>
    public const string File = "shaped-runs.json";

    private readonly Dictionary<PdfFontFace, byte[]> _fonts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Reads the runs. A font that is no longer the one they were made with is refused.</summary>
    public ShapedRuns()
    {
        var runs = new List<PdfGlyphRun>();

        foreach (var entry in JsonSerializer.Deserialize<Shaped[]>(TestFonts.Read(File), JsonSerializerOptions.Web)!)
        {
            var font = TestFonts.Read(entry.Font);
            Convert.ToHexStringLower(SHA256.HashData(font)).Should().Be(entry.Sha256, "the runs were made with {0} as it was then: tests/fonts/build/shape_runs.py makes them again", entry.Font);
            var face = Read(font, new PdfDiagnostics()).ReadFace();
            _fonts.Add(face, font);
            runs.AddRange(entry.Runs.Select(run => new PdfGlyphRun(face, run.Text, [.. run.Glyphs.Select(glyph => new PdfGlyph(glyph[0], glyph[1], glyph[2], glyph[3], glyph[4]))])));
        }

        Runs = runs;
    }

    /// <summary>Gets the runs, those of a font one after the other.</summary>
    public IReadOnlyList<PdfGlyphRun> Runs { get; }

    /// <inheritdoc/>
    OpenedFont IFontProgramSource.Open(PdfFontFace face) =>
        _fonts.TryGetValue(face, out var font) ? Opened(font, new PdfDiagnostics()) : throw new ArgumentException("The face is not one of the fonts the runs were made with.", nameof(face));

    private static OpenedFont Opened(byte[] font, PdfDiagnostics reports) => new(Read(font, reports), reports, PdfFileSource.FromMemory(font));

    private static PdfFontProgram Read(byte[] font, PdfDiagnostics diagnostics) =>
        PdfFontProgram.Open(PdfFileSource.FromMemory(font), PdfLimitGuard.Default, diagnostics, 0);

    private sealed record Shaped(string Font, string Sha256, ShapedText[] Runs);

    private sealed record ShapedText(string Text, int[][] Glyphs);
}
