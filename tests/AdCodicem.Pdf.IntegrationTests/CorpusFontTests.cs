using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the library reads of the font programs the corpus embeds to what FreeType and fontTools read of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusFontTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly FontReferee _fonts = new(referee, output);

    [Fact]
    public async Task Every_embedded_font_program_reports_the_advances_freetype_reads()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote")
            .SelectMany(file => EmbeddedFonts.Of(file, "FontFile2"))
            .ToList();
        fonts.Should().HaveCountGreaterThan(300);

        var answers = await _fonts.ReadAsync([.. fonts.Select(font => (font.Bytes, 0))]);

        foreach (var (font, answer) in fonts.Zip(answers))
        {
            var diagnostics = new PdfDiagnostics();
            using var source = PdfFileSource.FromMemory(font.Bytes);
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);
            var face = program.ReadFace();

            answer.Refused.Should().BeNull(font.Name);
            FontComparison.Advances(program).Should().Equal(answer.Advances, font.Name);

            if (answer.Problem is not null)
            {
                // What fontTools refuses is told, by Damaged_font_programs_are_read_as_far_as_they_go.
                diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated, $"fontTools says of {font.Name}: {answer.Problem}");
                continue;
            }

            diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated, font.Name);
            FontComparison.Mappings(program, answer.Maps!.Length).Should().BeEquivalentTo(answer.Maps, options => options.WithStrictOrdering(), font.Name);

            // Without a subtable of Unicode, FreeType makes one from the names of the glyphs, which the library does not.
            if (answer.Maps.Any(map => (map.Platform, map.Encoding) is (3, 1 or 10) or (0, not 5)))
            {
                FontComparison.Characters(program, face.Coverage).Should().Equal(answer.Unicode, font.Name);
            }
        }
    }

    [Theory]
    [InlineData("vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf", 24, 1)]
    [InlineData("vendor/opf-format-corpus/distiller505-va-portland-adjuvant-guidelines.pdf", 0)]
    [InlineData("vendor/opf-format-corpus/distiller505-va-portland-animal-care-guidelines.pdf", 0)]
    public async Task Damaged_font_programs_are_read_as_far_as_they_go(string file, params int[] characters)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = EmbeddedFonts.Of(file, "FontFile2").ToList();

        var answers = await _fonts.ReadAsync([.. fonts.Select(font => (font.Bytes, 0))]);

        var refused = fonts.Zip(answers).Where(pair => pair.Second.Problem is not null).ToList();
        refused.Should().HaveSameCount(characters);
        foreach (var ((font, answer), count) in refused.Zip(characters))
        {
            var diagnostics = new PdfDiagnostics();
            using var source = PdfFileSource.FromMemory(font.Bytes);
            var program = PdfFontProgram.Open(source, PdfLimitGuard.Default, diagnostics);

            // The length the subtable states is six bytes too long, and its runs are whole: the characters counted by hand in its bytes are there.
            answer.Problem.Should().StartWith("TTLibError: cmap subtable is truncated", font.Name);
            program.ReadCoverage().Count.Should().Be(count, font.Name);
            FontComparison.Advances(program).Should().Equal(answer.Advances, font.Name);
            diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.FontProgramTableTruncated).Which.Message.Should().Contain("format 4");
        }
    }
}
