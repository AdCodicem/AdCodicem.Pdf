using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds the subsets the library writes to their sources, as fontTools and FreeType draw both, and to what the OpenType Sanitizer takes.</summary>
[Collection(PythonRefereeCollection.Name)]
public class FontSubsetRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly FontReferee _fonts = new(referee, output);

    [Fact]
    public async Task Subsets_of_the_test_fonts_draw_what_their_sources_do_and_are_sound()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // Each face twice: a glyph of three, two texts for some, then a few glyphs alone, then one.
        var subsets = TestFonts.Faces
            .SelectMany(face => new[] { (face.File, face.Face, Step: 3), (face.File, face.Face, Step: 50), (face.File, face.Face, Step: int.MaxValue) })
            .Select(item => (Name: $"{item.File} {item.Face}, a glyph of {item.Step}", Bytes: TestFonts.Read(item.File), item.Face, item.Step))
            .Select(item => (item.Name, item.Bytes, item.Face, Subset: SubsetOf(item.Bytes, item.Face, item.Step)))
            .ToList();

        var answers = await _fonts.CompareAsync([.. subsets.Select(item => (item.Bytes, item.Face, item.Subset))]);

        foreach (var (subset, wrong) in subsets.Zip(answers))
        {
            wrong.Should().BeEmpty(subset.Name);
        }
    }

    [Fact]
    public async Task Subsets_of_every_embedded_font_program_draw_what_their_sources_do_and_are_sound()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var subsets = Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote")
            .SelectMany(file => EmbeddedFonts.Of(file, "FontFile2").Concat(EmbeddedFonts.Of(file, "FontFile3")))
            .SelectMany(font => new[] { (font.Name, font.Bytes, Step: 4), (Name: $"{font.Name}, a glyph alone", font.Bytes, Step: int.MaxValue) })
            .Select(item => (item.Name, item.Bytes, Subset: SubsetOf(item.Bytes, 0, item.Step)))
            .ToList();
        subsets.Should().HaveCountGreaterThan(780);

        var answers = await _fonts.CompareAsync([.. subsets.Select(item => (item.Bytes, 0, item.Subset))]);

        var refused = subsets.Zip(answers).Where(pair => pair.Second.Length > 0).ToDictionary(pair => pair.First.Name, pair => pair.Second, StringComparer.Ordinal);
        foreach (var (font, problem) in Refused)
        {
            var name = refused.Keys.Should().ContainSingle(name => name.EndsWith(font, StringComparison.Ordinal), font).Which;
            refused[name].Should().ContainSingle().Which.Should().Contain(problem);
            refused.Remove(name).Should().BeTrue();
        }

        refused.Select(pair => $"{pair.Key}: {string.Join("; ", pair.Value)}").Should().BeEmpty();
    }

    /// <summary>What the referees refuse of a subset for what its source has.</summary>
    private static readonly (string Font, string Problem)[] Refused =
    [
        ("indesign-irs-pub1-chinese-traditional-195", "reserved bit 7 must be set to zero"),
        ("indesign-irs-pub1-chinese-traditional-195, a glyph alone", "reserved bit 7 must be set to zero"),
    ];

    private static FontSubset SubsetOf(byte[] font, int face, int step)
    {
        var subsetter = new FontSubsetter(PdfFontProgram.Open(PdfFileSource.FromMemory(font), PdfLimitGuard.Default, new PdfDiagnostics(), face));
        var program = PdfFontProgram.Open(PdfFileSource.FromMemory(font), PdfLimitGuard.Default, new PdfDiagnostics(), face);

        // From the last, so that the numbers are not the source's.
        for (var glyph = program.GlyphCount - 1; glyph > 0; glyph -= Math.Min(step, glyph))
        {
            subsetter.TryAdd(glyph, string.Create(CultureInfo.InvariantCulture, $"{glyph}"), out _).Should().BeTrue();

            if (glyph % 5 == 0 && step < glyph)
            {
                subsetter.TryAdd(glyph, "another text", out _).Should().BeTrue();
            }
        }

        return subsetter.Finish();
    }
}
